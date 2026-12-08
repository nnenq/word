using Microsoft.AspNetCore.Mvc;

namespace CinemaNetwork.Pages.Cashier;

/// <summary>Общая часть страниц кассы: текущий кассир, его кинотеатр и открытая смена.</summary>
public abstract class CashierPage : AppPage
{
    protected readonly AppDb db; protected readonly CashService cash;
    protected CashierPage(AppDb db, CashService cash) { this.db = db; this.cash = cash; }
    public User Cashier { get; set; } = null!;
    public CashShift? Shift { get; set; }
    /// <summary>Кинотеатр кассы: кинотеатр сотрудника; администратор сети выбирает его в списке.</summary>
    public int? CinemaId { get; set; }
    public List<Cinema> Cinemas { get; set; } = new();

    protected async Task LoadCashierAsync(int? cinemaChoice = null)
    {
        Cashier = await db.Users.Include(u => u.Role).Include(u => u.Cinema).FirstAsync(u => u.Id == Me);
        Shift = await cash.OpenShiftAsync(Me);
        Cinemas = await db.Cinemas.Where(c => c.IsActive).OrderBy(c => c.Name).ToListAsync();
        CinemaId = Cashier.CinemaId ?? Shift?.CinemaId ?? cinemaChoice ?? Cinemas.FirstOrDefault()?.Id;
    }
}

public class IndexModel : CashierPage
{
    readonly CatalogService catalog;
    public IndexModel(AppDb db, CashService cash, CatalogService catalog) : base(db, cash) => this.catalog = catalog;
    [BindProperty(SupportsGet = true)] public int? Cinema { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? Date { get; set; }
    public List<CatalogService.SessionInfo> Sessions { get; set; } = new();
    public CashService.Summary? Summary { get; set; }

    public async Task OnGetAsync()
    {
        await LoadCashierAsync(Cinema);
        Date ??= DateTime.Today;
        Sessions = await catalog.SessionsAsync(new CatalogService.Filter { Date = Date, CinemaId = CinemaId, IncludeStarted = true });
        if (Shift != null) Summary = await cash.SummaryAsync(Shift);
    }

    public async Task<IActionResult> OnPostOpenAsync(int openingCash)
    {
        var me = await db.Users.FirstAsync(u => u.Id == Me);
        var (_, err) = await cash.OpenAsync(me, openingCash);
        if (err != null) Error(err); else Success("Смена открыта. Можно продавать билеты и товары кинобара.");
        return RedirectToPage();
    }
}

public class SellModel : CashierPage
{
    readonly OrderService orders; readonly PricingService pricing;
    public SellModel(AppDb db, CashService cash, OrderService orders, PricingService pricing) : base(db, cash) { this.orders = orders; this.pricing = pricing; }
    public Session Session { get; set; } = null!;
    public List<OrderService.SeatView> Seats { get; set; } = new();
    public string? Closed { get; set; }
    public double Fill { get; set; }
    public User? Customer { get; set; }

    [BindProperty] public string SeatKeys { get; set; } = "";
    [BindProperty] public string CustomerName { get; set; } = "";
    [BindProperty] public string? CustomerPhone { get; set; }
    /// <summary>Логин, e-mail или телефон зарегистрированного посетителя — чтобы начислить бонусы и применить его скидку.</summary>
    [BindProperty] public string? CustomerAccount { get; set; }
    [BindProperty] public string? PromoCode { get; set; }
    [BindProperty] public int BonusToUse { get; set; }
    [BindProperty] public PaymentMethod Payment { get; set; } = PaymentMethod.Cash;

    async Task<bool> LoadAsync(int id)
    {
        await LoadCashierAsync();
        var s = await db.Sessions.Include(x => x.Movie).Include(x => x.Hall).ThenInclude(h => h.Cinema).FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return false;
        Session = s;
        Seats = await orders.SeatMapAsync(s);
        Closed = OrderService.SaleClosedReason(s);
        Fill = await pricing.FillAsync(id);
        return true;
    }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        if (!await LoadAsync(id)) return NotFound();
        return CanAccessCinema(Session.Hall.CinemaId) ? Page() : Forbid();
    }

    public async Task<IActionResult> OnPostAsync(int id, bool book)
    {
        if (!await LoadAsync(id)) return NotFound();
        if (!CanAccessCinema(Session.Hall.CinemaId)) return Forbid();
        if (!string.IsNullOrWhiteSpace(CustomerAccount))
        {
            var key = CustomerAccount.Trim().ToLower();
            Customer = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Role.Code == RoleCodes.Viewer &&
                (u.Login.ToLower() == key || u.Email.ToLower() == key || u.Phone == CustomerAccount.Trim()));
            if (Customer == null) { ModelState.AddModelError("", "Посетитель с таким логином, e-mail или телефоном не найден."); return Page(); }
        }
        var me = await db.Users.FirstAsync(u => u.Id == Me);
        var (order, error) = await orders.CreateAsync(new OrderService.Request
        {
            SessionId = id, SeatKeys = new() { SeatKeys }, BookOnly = book, Payment = Payment, PromoCode = PromoCode, BonusToUse = BonusToUse,
            Customer = Customer, Cashier = me, CustomerName = string.IsNullOrWhiteSpace(CustomerName) ? Customer?.FullName ?? "Покупатель в кассе" : CustomerName,
            CustomerPhone = CustomerPhone,
        });
        if (order == null) { ModelState.AddModelError("", error!); return Page(); }
        Success(book ? $"Бронь {order.Number} оформлена до {order.BookingExpiresAt:HH:mm}." : $"Продано: заказ {order.Number}, {Fmt.Money(order.Total)} ({Fmt.Payment(order.Payment)}).");
        return Redirect($"/Cabinet/Order/{order.Id}");
    }
}

/// <summary>Поиск заказов: оплата брони на кассе, возврат билетов, печать билетов.</summary>
public class OrdersModel : CashierPage
{
    readonly OrderService orders;
    public OrdersModel(AppDb db, CashService cash, OrderService orders) : base(db, cash) => this.orders = orders;
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }
    public List<Order> Orders { get; set; } = new();

    public async Task OnGetAsync()
    {
        await LoadCashierAsync();
        await orders.ExpireBookingsAsync();
        var q = db.Orders.Include(o => o.Tickets).Include(o => o.Session).ThenInclude(s => s.Movie).Include(o => o.Session).ThenInclude(s => s.Hall).ThenInclude(h => h.Cinema)
            .Where(o => Scope == null || o.Session.Hall.CinemaId == Scope);
        if (Enum.TryParse<OrderStatus>(Status, out var st)) q = q.Where(o => o.Status == st);
        if (string.IsNullOrWhiteSpace(Q))
            q = q.Where(o => o.Session.StartTime >= DateTime.Today && o.Session.StartTime < DateTime.Today.AddDays(2));
        else
        {
            var s = Q.Trim();
            var su = s.ToUpper();
            q = q.Where(o => o.Number.Contains(s) || o.CustomerName.Contains(s) || (o.CustomerPhone != null && o.CustomerPhone.Contains(s)) || o.Tickets.Any(t => t.Code == su));
        }
        Orders = await q.OrderByDescending(o => o.CreatedAt).Take(100).ToListAsync();
    }

    public async Task<IActionResult> OnPostPayAsync(int id, PaymentMethod payment)
    {
        var me = await db.Users.FirstAsync(u => u.Id == Me);
        var err = await orders.PayBookingAsync(id, payment, me);
        if (err != null) Error(err); else Success("Бронь оплачена, билеты можно распечатать.");
        return err == null ? Redirect($"/Cabinet/Order/{id}") : RedirectToPage(new { Q });
    }

    public async Task<IActionResult> OnPostCancelAsync(int id)
    {
        var err = await orders.CancelBookingAsync(id, Me, true);
        if (err != null) Error(err); else Success("Бронь отменена.");
        return RedirectToPage(new { Q });
    }

    public async Task<IActionResult> OnPostReturnAsync(int id, List<int> tickets, string? reason)
    {
        var me = await db.Users.FirstAsync(u => u.Id == Me);
        var (refund, err) = await orders.ReturnAsync(id, tickets, me, true, reason ?? "");
        if (err != null) Error(err); else Success($"Возврат оформлен: {Fmt.Money(refund)}.");
        return RedirectToPage(new { Q });
    }
}

public class BarModel : CashierPage
{
    readonly BarService bar;
    public BarModel(AppDb db, CashService cash, BarService bar) : base(db, cash) => this.bar = bar;
    public List<BarStock> Stock { get; set; } = new();
    public List<BarSale> Recent { get; set; } = new();
    [BindProperty] public string Items { get; set; } = "";
    [BindProperty] public PaymentMethod Payment { get; set; } = PaymentMethod.Cash;

    public async Task OnGetAsync()
    {
        await LoadCashierAsync();
        var cinema = Shift?.CinemaId ?? CinemaId;
        Stock = await db.BarStocks.Include(s => s.Product).Where(s => s.CinemaId == cinema && s.Product.IsActive)
            .OrderBy(s => s.Product.Category).ThenBy(s => s.Product.Name).ToListAsync();
        if (Shift != null)
            Recent = await db.BarSales.Include(s => s.Items).ThenInclude(i => i.Product).Where(s => s.CashShiftId == Shift.Id)
                .OrderByDescending(s => s.CreatedAt).Take(10).ToListAsync();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var items = new Dictionary<int, int>();
        foreach (var part in Items.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Split(':');
            if (p.Length == 2 && int.TryParse(p[0], out var id) && int.TryParse(p[1], out var q) && q > 0) items[id] = items.GetValueOrDefault(id) + q;
        }
        var me = await db.Users.FirstAsync(u => u.Id == Me);
        var (sale, err) = await bar.SellAsync(me, items, Payment);
        if (err != null) Error(err); else Success($"Чек №{sale!.Id}: {Fmt.Money(sale.Total)} ({Fmt.Payment(sale.Payment)}).");
        return RedirectToPage();
    }
}

/// <summary>Текущая смена: итоги, внесение и изъятие наличных, закрытие смены, печать отчёта.</summary>
public class ShiftModel : CashierPage
{
    public ShiftModel(AppDb db, CashService cash) : base(db, cash) { }
    public CashShift? View { get; set; }
    public CashService.Summary? Summary { get; set; }
    public List<CashOperation> Operations { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        await LoadCashierAsync();
        View = id == null ? Shift : await db.CashShifts.Include(s => s.Cinema).Include(s => s.Cashier).FirstOrDefaultAsync(s => s.Id == id);
        if (View == null) { if (id != null) return NotFound(); return Page(); }
        if (View.CashierId != Me && !(User.Is(Access.Analytics) && CanAccessCinema(View.CinemaId))) return Forbid();
        View.Cashier ??= await db.Users.FirstAsync(u => u.Id == View.CashierId);
        Summary = await cash.SummaryAsync(View);
        Operations = await db.CashOperations.Include(o => o.Order).Where(o => o.CashShiftId == View.Id).OrderByDescending(o => o.CreatedAt).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostMoveAsync(bool cashIn, int amount, string? note)
    {
        var shift = await cash.OpenShiftAsync(Me);
        if (shift == null) { Error("Смена не открыта."); return RedirectToPage(); }
        var err = await cash.MoveCashAsync(shift, Me, cashIn, amount, note ?? "");
        if (err != null) Error(err); else Success(cashIn ? "Наличные внесены в кассу." : "Наличные изъяты из кассы.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostCloseAsync(int countedCash, string? note)
    {
        var shift = await cash.OpenShiftAsync(Me);
        if (shift == null) { Error("Смена не открыта."); return RedirectToPage(); }
        var expected = (await cash.SummaryAsync(shift)).ExpectedCash;
        var err = await cash.CloseAsync(shift, countedCash, note ?? "");
        if (err != null) { Error(err); return RedirectToPage(); }
        var diff = countedCash - expected;
        Success(diff == 0 ? "Смена закрыта, наличные сходятся." : $"Смена закрыта. Расхождение наличных: {(diff > 0 ? "+" : "")}{diff} руб.");
        return Redirect($"/Cashier/Shift?id={shift.Id}");
    }
}
