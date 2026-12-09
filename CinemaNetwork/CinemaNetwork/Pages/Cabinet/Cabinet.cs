using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CinemaNetwork.Pages.Cabinet;

/// <summary>Мои заказы: оплата и отмена брони, возврат, переход к электронным билетам.</summary>
public class IndexModel : AppPage
{
    readonly AppDb db; readonly OrderService orders;
    public IndexModel(AppDb db, OrderService orders) { this.db = db; this.orders = orders; }
    [BindProperty(SupportsGet = true)] public string Tab { get; set; } = "active";
    public List<Order> Orders { get; set; } = new();
    public User Me_ { get; set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        if (User.IsStaff()) return Redirect("/Cabinet/Profile");
        await orders.ExpireBookingsAsync();
        Me_ = await db.Users.FirstAsync(u => u.Id == Me);
        var all = await db.Orders.Include(o => o.Tickets).Include(o => o.Session).ThenInclude(s => s.Movie)
            .Include(o => o.Session).ThenInclude(s => s.Hall).ThenInclude(h => h.Cinema)
            .Where(o => o.UserId == Me).OrderByDescending(o => o.CreatedAt).ToListAsync();
        bool Active(Order o) => (o.Status == OrderStatus.Booked || o.Status == OrderStatus.Paid) && o.Session.StartTime.AddMinutes(o.Session.Movie.DurationMin) > DateTime.Now;
        Orders = Tab == "history" ? all.Where(o => !Active(o)).ToList() : all.Where(Active).OrderBy(o => o.Session.StartTime).ToList();
        return Page();
    }

    public async Task<IActionResult> OnPostPayAsync(int id, int bonus)
    {
        if (!await db.Orders.AnyAsync(o => o.Id == id && o.UserId == Me)) return NotFound();
        var err = await orders.PayBookingAsync(id, PaymentMethod.Online, null, bonus);
        if (err != null) Error(err); else Success("Бронь оплачена. Электронные билеты с QR-кодом готовы.");
        return err == null ? Redirect($"/Cabinet/Order/{id}") : RedirectToPage();
    }

    public async Task<IActionResult> OnPostCancelAsync(int id)
    {
        var err = await orders.CancelBookingAsync(id, Me, false);
        if (err != null) Error(err); else Success("Бронь отменена, места освобождены.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostReturnAsync(int id, List<int> tickets)
    {
        var me = await db.Users.FirstAsync(u => u.Id == Me);
        var (refund, err) = await orders.ReturnAsync(id, tickets, me, false);
        if (err != null) Error(err); else Success($"Билеты возвращены. Сумма {Fmt.Money(refund)} вернётся на карту, бонусы — на бонусный счёт.");
        return RedirectToPage();
    }
}

/// <summary>Электронные билеты заказа с QR-кодами и чек.</summary>
public class OrderModel : AppPage
{
    readonly AppDb db;
    public OrderModel(AppDb db) => this.db = db;
    public Order Order { get; set; } = null!;

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var o = await db.Orders.Include(x => x.Tickets).Include(x => x.PromoCode).Include(x => x.Promotion).Include(x => x.Cashier)
            .Include(x => x.Session).ThenInclude(s => s.Movie).Include(x => x.Session).ThenInclude(s => s.Hall).ThenInclude(h => h.Cinema)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (o == null) return NotFound();
        // Посетитель видит только свои заказы; кассир и администратор — заказы своего кинотеатра
        bool own = o.UserId == Me;
        bool staffOk = User.Is(Access.Cashier) && CanAccessCinema(o.Session.Hall.CinemaId) || User.Is(RoleCodes.NetAdmin, RoleCodes.Director);
        if (!own && !staffOk) return Forbid();
        Order = o;
        return Page();
    }
}

public class ProfileModel : AppPage
{
    readonly AppDb db; readonly IPasswordHasher<User> hasher; readonly AuditService audit;
    public ProfileModel(AppDb db, IPasswordHasher<User> hasher, AuditService audit) { this.db = db; this.hasher = hasher; this.audit = audit; }

    public class Input
    {
        [Required(ErrorMessage = "Введите ФИО"), StringLength(100, MinimumLength = 5, ErrorMessage = "ФИО: от 5 до 100 символов")] public string FullName { get; set; } = "";
        [Required(ErrorMessage = "Введите e-mail"), EmailAddress(ErrorMessage = "Неверный формат e-mail")] public string Email { get; set; } = "";
        [RegularExpression(@"^\+?[0-9 ()\-]{7,20}$", ErrorMessage = "Неверный формат телефона")] public string? Phone { get; set; }
        [DataType(DataType.Date)] public DateTime? BirthDate { get; set; }
        public bool WantsNotifications { get; set; }
    }
    [BindProperty] public Input Form { get; set; } = new();
    [BindProperty] public string? OldPassword { get; set; }
    [BindProperty] public string? NewPassword { get; set; }
    public User Account { get; set; } = null!;

    public async Task OnGetAsync()
    {
        Account = await db.Users.Include(u => u.Role).Include(u => u.Cinema).FirstAsync(u => u.Id == Me);
        Form = new Input { FullName = Account.FullName, Email = Account.Email, Phone = Account.Phone, BirthDate = Account.BirthDate, WantsNotifications = Account.WantsNotifications };
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        Account = await db.Users.Include(u => u.Role).Include(u => u.Cinema).FirstAsync(u => u.Id == Me);
        var email = (Form.Email ?? "").Trim();
        if (await db.Users.AnyAsync(u => u.Id != Me && u.Email.ToLower() == email.ToLower())) ModelState.AddModelError("Form.Email", "Этот e-mail уже используется");
        if (Form.BirthDate is DateTime b && (b > DateTime.Today || b < DateTime.Today.AddYears(-110))) ModelState.AddModelError("Form.BirthDate", "Неверная дата рождения");
        foreach (var k in new[] { nameof(OldPassword), nameof(NewPassword) }) ModelState.Remove(k);
        if (!ModelState.IsValid) return Page();
        Account.FullName = Form.FullName.Trim(); Account.Email = email; Account.Phone = Form.Phone?.Trim();
        Account.BirthDate = Form.BirthDate; Account.WantsNotifications = Form.WantsNotifications;
        await db.SaveChangesAsync();
        await audit.LogAsync("Изменение профиля", Account.Login);
        Success("Личные данные сохранены. Новое имя появится в меню после повторного входа.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostPasswordAsync()
    {
        var u = await db.Users.FirstAsync(x => x.Id == Me);
        if (string.IsNullOrEmpty(OldPassword) || hasher.VerifyHashedPassword(u, u.PasswordHash, OldPassword) == PasswordVerificationResult.Failed)
            Error("Текущий пароль введён неверно.");
        else if (string.IsNullOrEmpty(NewPassword) || NewPassword.Length < 6 || !NewPassword.Any(char.IsLetter) || !NewPassword.Any(char.IsDigit))
            Error("Новый пароль: не меньше 6 символов, буквы и цифры.");
        else
        {
            u.PasswordHash = hasher.HashPassword(u, NewPassword);
            await db.SaveChangesAsync();
            await audit.LogAsync("Смена пароля", u.Login);
            Success("Пароль изменён.");
        }
        return RedirectToPage();
    }
}

public class BonusesModel : AppPage
{
    readonly AppDb db;
    public BonusesModel(AppDb db) => this.db = db;
    public User Account { get; set; } = null!;
    public List<BonusTransaction> History { get; set; } = new();
    public int Visits { get; set; }
    public async Task OnGetAsync()
    {
        Account = await db.Users.FirstAsync(u => u.Id == Me);
        History = await db.BonusTransactions.Where(b => b.UserId == Me).OrderByDescending(b => b.CreatedAt).Take(100).ToListAsync();
        Visits = await db.Tickets.Where(t => t.Order.UserId == Me && t.CheckedInAt != null).Select(t => t.SessionId).Distinct().CountAsync();
    }
}

public class NotificationsModel : AppPage
{
    readonly AppDb db;
    public NotificationsModel(AppDb db) => this.db = db;
    public List<Notification> Items { get; set; } = new();
    public async Task OnGetAsync() =>
        Items = await db.Notifications.Where(n => n.UserId == Me).OrderByDescending(n => n.CreatedAt).Take(100).ToListAsync();

    public async Task<IActionResult> OnPostReadAllAsync()
    {
        await db.Notifications.Where(n => n.UserId == Me && !n.IsRead).ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostOpenAsync(int id)
    {
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == Me);
        if (n == null) return NotFound();
        n.IsRead = true;
        await db.SaveChangesAsync();
        return Redirect(string.IsNullOrEmpty(n.Link) || !Url.IsLocalUrl(n.Link) ? "/Cabinet/Notifications" : n.Link);
    }
}
