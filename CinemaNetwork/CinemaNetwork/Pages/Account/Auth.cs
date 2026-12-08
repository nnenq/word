using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CinemaNetwork.Pages.Account;

public class LoginModel : AppPage
{
    readonly AppDb db; readonly IPasswordHasher<User> hasher; readonly AuditService audit;
    public LoginModel(AppDb db, IPasswordHasher<User> hasher, AuditService audit) { this.db = db; this.hasher = hasher; this.audit = audit; }

    [BindProperty, Required(ErrorMessage = "Введите логин или e-mail")] public string Login { get; set; } = "";
    [BindProperty, Required(ErrorMessage = "Введите пароль"), DataType(DataType.Password)] public string Password { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        var key = Login.Trim().ToLower();
        var user = await db.Users.Include(u => u.Role).Include(u => u.Cinema).FirstOrDefaultAsync(u => u.Login.ToLower() == key || u.Email.ToLower() == key);
        if (user == null || hasher.VerifyHashedPassword(user, user.PasswordHash, Password) == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError("", "Неверный логин или пароль.");
            return Page();
        }
        if (user.IsBlocked)
        {
            ModelState.AddModelError("", "Учётная запись заблокирована. Обратитесь к администратору сети.");
            return Page();
        }
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AuthClaims.Build(user));
        HttpContext.User = AuthClaims.Build(user);
        await audit.LogAsync("Вход в систему", $"{user.FullName} ({user.Role.Name})", user.CinemaId);
        if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)) return LocalRedirect(ReturnUrl);
        return Redirect(user.Role.Code == RoleCodes.Viewer ? "/" : "/Manage");
    }
}

public class RegisterModel : AppPage
{
    readonly AppDb db; readonly IPasswordHasher<User> hasher; readonly AuditService audit;
    public const int WelcomeBonus = 100;
    public RegisterModel(AppDb db, IPasswordHasher<User> hasher, AuditService audit) { this.db = db; this.hasher = hasher; this.audit = audit; }

    public class Input
    {
        [Required(ErrorMessage = "Введите ФИО"), StringLength(100, MinimumLength = 5, ErrorMessage = "ФИО: от 5 до 100 символов")]
        [RegularExpression(@"^[А-ЯЁа-яёA-Za-z\- ']+$", ErrorMessage = "ФИО может содержать только буквы, пробел и дефис")]
        public string FullName { get; set; } = "";
        [Required(ErrorMessage = "Введите логин"), RegularExpression(@"^[A-Za-z0-9_.\-]{3,30}$", ErrorMessage = "Логин: 3–30 латинских букв, цифр, точек, дефисов или подчёркиваний")]
        public string Login { get; set; } = "";
        [Required(ErrorMessage = "Введите e-mail"), EmailAddress(ErrorMessage = "Неверный формат e-mail"), StringLength(100)]
        public string Email { get; set; } = "";
        [RegularExpression(@"^\+?[0-9 ()\-]{7,20}$", ErrorMessage = "Телефон: цифры, пробелы, скобки, дефис, от 7 символов")]
        public string? Phone { get; set; }
        [DataType(DataType.Date)] public DateTime? BirthDate { get; set; }
        [Required(ErrorMessage = "Введите пароль"), StringLength(64, MinimumLength = 6, ErrorMessage = "Пароль: не меньше 6 символов"), DataType(DataType.Password)]
        [RegularExpression(@"^(?=.*[A-Za-zА-Яа-я])(?=.*\d).+$", ErrorMessage = "Пароль должен содержать буквы и цифры")]
        public string Password { get; set; } = "";
        [Compare(nameof(Password), ErrorMessage = "Пароли не совпадают"), DataType(DataType.Password)]
        public string Confirm { get; set; } = "";
        public bool WantsNotifications { get; set; } = true;
    }
    [BindProperty] public Input Form { get; set; } = new();

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (Form.BirthDate is DateTime b && (b > DateTime.Today || b < DateTime.Today.AddYears(-110)))
            ModelState.AddModelError("Form.BirthDate", "Неверная дата рождения");
        if (await db.Users.AnyAsync(u => u.Login.ToLower() == Form.Login.ToLower())) ModelState.AddModelError("Form.Login", "Такой логин уже занят");
        if (await db.Users.AnyAsync(u => u.Email.ToLower() == Form.Email.Trim().ToLower())) ModelState.AddModelError("Form.Email", "Этот e-mail уже зарегистрирован");
        if (!ModelState.IsValid) return Page();
        var role = await db.Roles.FirstAsync(r => r.Code == RoleCodes.Viewer);
        var user = new User
        {
            Login = Form.Login.Trim(), FullName = Form.FullName.Trim(), Email = Form.Email.Trim(), Phone = Form.Phone?.Trim(),
            BirthDate = Form.BirthDate, Role = role, WantsNotifications = Form.WantsNotifications, BonusPoints = WelcomeBonus,
        };
        user.PasswordHash = hasher.HashPassword(user, Form.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        db.BonusTransactions.Add(new BonusTransaction { UserId = user.Id, Points = WelcomeBonus, Reason = "Приветственные бонусы за регистрацию" });
        db.Notifications.Add(new Notification { UserId = user.Id, Title = "Добро пожаловать в КиноСеть!",
            Text = $"Вам начислено {WelcomeBonus} приветственных бонусов. Бонусами можно оплатить до {Loyalty.MaxBonusPayPercent} % заказа.", Link = "/Cabinet/Bonuses" });
        await db.SaveChangesAsync();
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AuthClaims.Build(user));
        await audit.LogAsync("Регистрация", $"Новый посетитель {user.FullName} ({user.Login})");
        Success($"Регистрация прошла успешно! Вам начислено {WelcomeBonus} бонусов.");
        return Redirect("/");
    }
}

[IgnoreAntiforgeryToken(Order = 1001)]
public class LogoutModel : AppPage
{
    public async Task<IActionResult> OnPostAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect("/");
    }
    public IActionResult OnGet() => Redirect("/");
}

public class AccessDeniedModel : AppPage { public void OnGet() { } }
