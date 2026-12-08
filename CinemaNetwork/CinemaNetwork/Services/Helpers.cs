using System.Globalization;
using System.Security.Claims;
using CinemaNetwork.Data;
using CinemaNetwork.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CinemaNetwork.Services;

public static class UserExtensions
{
    public static int? UserId(this ClaimsPrincipal p) =>
        int.TryParse(p.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    /// <summary>Кинотеатр сотрудника (только для ролей, привязанных к кинотеатру).</summary>
    public static int? CinemaId(this ClaimsPrincipal p) =>
        int.TryParse(p.FindFirstValue("CinemaId"), out var id) ? id : null;

    public static string Role(this ClaimsPrincipal p) => p.FindFirstValue(ClaimTypes.Role) ?? "";
    public static bool Is(this ClaimsPrincipal p, params string[] roles) => roles.Any(p.IsInRole);
    public static bool IsStaff(this ClaimsPrincipal p) => p.Is(RoleCodes.Staff);
    public static string FullName(this ClaimsPrincipal p) => p.FindFirstValue("FullName") ?? p.Identity?.Name ?? "";
    public static string RoleName(this ClaimsPrincipal p) => p.FindFirstValue("RoleName") ?? "";
    public static string CinemaName(this ClaimsPrincipal p) => p.FindFirstValue("CinemaName") ?? "";

    /// <summary>
    /// Ограничение по кинотеатру: администратор кинотеатра, кассир и контролёр работают только со своим кинотеатром,
    /// остальные сотрудники — со всей сетью (null).
    /// </summary>
    public static int? ScopeCinemaId(this ClaimsPrincipal p) => p.Is(RoleCodes.CinemaBound) ? p.CinemaId() ?? -1 : null;
}

/// <summary>Базовая страница: сообщения об успехе и ошибке, которые показываются после перенаправления.</summary>
public abstract class AppPage : PageModel
{
    protected void Success(string text) => TempData["Success"] = text;
    protected void Error(string text) => TempData["Error"] = text;
    protected int Me => User.UserId() ?? 0;
    /// <summary>Кинотеатр, которым ограничен текущий сотрудник (null — вся сеть).</summary>
    protected int? Scope => User.ScopeCinemaId();
    /// <summary>Может ли текущий сотрудник работать с данными этого кинотеатра.</summary>
    protected bool CanAccessCinema(int cinemaId) => Scope == null || Scope == cinemaId;
    /// <summary>Сравнение названий без учёта регистра и лишних пробелов (SQLite не умеет так сравнивать кириллицу, поэтому сравниваем в программе).</summary>
    protected static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.CurrentCultureIgnoreCase);
}

public static class Search
{
    static string N(string? s) => (s ?? "").ToLowerInvariant().Replace('ё', 'е');

    /// <summary>Есть ли строка поиска хотя бы в одном из полей (без учёта регистра, «е» и «ё» равны).</summary>
    public static bool Match(string? query, params string?[] fields)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var q = N(query.Trim());
        return fields.Any(f => N(f).Contains(q));
    }
}

public static class Fmt
{
    public static readonly CultureInfo Ru = new("ru-RU");
    public static string Money(int rub) => rub.ToString("N0", Ru) + " руб.";
    public static string Money(double rub) => Math.Round(rub).ToString("N0", Ru) + " руб.";
    public static string Duration(int min) => $"{min / 60} ч {min % 60:D2} мин";
    public static string Day(DateTime d) =>
        d.Date == DateTime.Today ? "Сегодня" : d.Date == DateTime.Today.AddDays(1) ? "Завтра" : d.ToString("ddd, d MMMM", Ru);
    // «Сегодня, 8 декабря» / «чт, 10 декабря» — без повтора даты
    public static string DayFull(DateTime d) =>
        d.Date == DateTime.Today || d.Date == DateTime.Today.AddDays(1) ? Day(d) + d.ToString(", d MMMM", Ru) : Day(d);
    public static string DayTime(DateTime d) => DayFull(d) + d.ToString(", HH:mm", Ru);
    public static string DateTimeShort(DateTime d) => d.ToString("dd.MM.yyyy HH:mm", Ru);
    public static int Hue(int id) => id * 47 % 360;
    public static string Plural(int n, string one, string few, string many) =>
        (n % 100 is >= 11 and <= 14) ? many : (n % 10) switch { 1 => one, >= 2 and <= 4 => few, _ => many };

    public static string Status(MovieStatus s) => s switch
    {
        MovieStatus.Expected => "Ожидается", MovieStatus.InRental => "В прокате", _ => "Прокат завершён",
    };
    public static string Status(OrderStatus s) => s switch
    {
        OrderStatus.Booked => "Забронирован", OrderStatus.Paid => "Оплачен", OrderStatus.Cancelled => "Бронь отменена", _ => "Возвращён",
    };
    public static string Status(TicketStatus s) => s switch
    {
        TicketStatus.Booked => "Бронь", TicketStatus.Paid => "Оплачен", TicketStatus.Cancelled => "Отменён", _ => "Возвращён",
    };
    public static string Status(MaintenanceStatus s) => s switch
    {
        MaintenanceStatus.Open => "Открыта", MaintenanceStatus.InProgress => "В работе", _ => "Выполнена",
    };
    public static string Status(SupplyStatus s) => s switch
    {
        SupplyStatus.Created => "Создан", SupplyStatus.Sent => "Отправлен поставщику", SupplyStatus.Received => "Получен", _ => "Отменён",
    };
    public static string Payment(PaymentMethod m) => m switch
    {
        PaymentMethod.Cash => "Наличные", PaymentMethod.Card => "Банковская карта", PaymentMethod.Online => "Онлайн-оплата", _ => "—",
    };
    public static string Kind(CashOperationKind k) => k switch
    {
        CashOperationKind.TicketSale => "Продажа билетов", CashOperationKind.TicketRefund => "Возврат билетов",
        CashOperationKind.BarSale => "Продажа кинобара", CashOperationKind.CashIn => "Внесение наличных", _ => "Изъятие наличных",
    };
    public static string Kind(BarMovementKind k) => k switch
    {
        BarMovementKind.Receipt => "Поступление", BarMovementKind.Sale => "Продажа", BarMovementKind.WriteOff => "Списание", _ => "Корректировка",
    };
    /// <summary>CSS-класс плашки статуса.</summary>
    public static string Badge(OrderStatus s) => s switch
    {
        OrderStatus.Booked => "st-booked", OrderStatus.Paid => "st-paid", OrderStatus.Cancelled => "st-cancel", _ => "st-return",
    };
}

/// <summary>Журнал действий пользователей.</summary>
public class AuditService
{
    readonly AppDb db;
    readonly IHttpContextAccessor http;
    public AuditService(AppDb db, IHttpContextAccessor http) { this.db = db; this.http = http; }

    public async Task LogAsync(string action, string details, int? cinemaId = null)
    {
        var ctx = http.HttpContext;
        db.AuditLog.Add(new AuditEntry
        {
            UserId = ctx?.User.UserId(),
            UserLogin = ctx?.User.Identity?.Name ?? "система",
            Action = action,
            Details = details.Length > 1000 ? details[..1000] : details,
            Ip = ctx?.Connection.RemoteIpAddress?.ToString() ?? "",
            CinemaId = cinemaId ?? ctx?.User.CinemaId(),
        });
        await db.SaveChangesAsync();
    }
}

/// <summary>Уведомления посетителям: изменения расписания, новые фильмы любимых жанров, акции.</summary>
public class NotificationService
{
    readonly AppDb db;
    public NotificationService(AppDb db) => this.db = db;

    public void Add(int userId, string title, string text, string? link = null) =>
        db.Notifications.Add(new Notification { UserId = userId, Title = title, Text = text, Link = link });

    /// <summary>Рассылка всем посетителям, которые согласились получать уведомления.</summary>
    public async Task<int> BroadcastAsync(string title, string text, string? link, IEnumerable<int>? onlyUsers = null)
    {
        var q = db.Users.Where(u => u.Role.Code == RoleCodes.Viewer && u.WantsNotifications && !u.IsBlocked);
        if (onlyUsers != null)
        {
            var ids = onlyUsers.ToList();
            q = q.Where(u => ids.Contains(u.Id));
        }
        var users = await q.Select(u => u.Id).ToListAsync();
        foreach (var id in users) Add(id, title, text, link);
        await db.SaveChangesAsync();
        return users.Count;
    }

    public Task<int> UnreadAsync(int userId) => db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead);
}

/// <summary>Программа лояльности: уровни по сумме покупок, персональная скидка и процент начисления бонусов.</summary>
public static class Loyalty
{
    public record Level(string Name, int From, int DiscountPercent, int BonusPercent, string Css);

    public static readonly Level[] Levels =
    {
        new("Бронзовый", 0, 0, 3, "lv-bronze"),
        new("Серебряный", 3000, 3, 5, "lv-silver"),
        new("Золотой", 10000, 5, 7, "lv-gold"),
    };

    public static Level Of(int totalSpent) => Levels.Last(l => totalSpent >= l.From);
    public static Level? Next(int totalSpent) => Levels.FirstOrDefault(l => l.From > totalSpent);
    /// <summary>Бонусами можно оплатить не больше 30 % стоимости заказа.</summary>
    public const int MaxBonusPayPercent = 30;
}

/// <summary>Кто к каким разделам имеет доступ (используется в политиках доступа и в меню).</summary>
public static class Access
{
    public static readonly string[] NetAdmin = { RoleCodes.NetAdmin };
    public static readonly string[] Analytics = { RoleCodes.NetAdmin, RoleCodes.Director, RoleCodes.CinemaAdmin };
    public static readonly string[] CinemaManage = { RoleCodes.NetAdmin, RoleCodes.CinemaAdmin };
    public static readonly string[] Schedule = { RoleCodes.NetAdmin, RoleCodes.CinemaAdmin, RoleCodes.Distributor };
    public static readonly string[] Marketing = { RoleCodes.NetAdmin, RoleCodes.CinemaAdmin, RoleCodes.Distributor };
    public static readonly string[] Cashier = { RoleCodes.NetAdmin, RoleCodes.CinemaAdmin, RoleCodes.Cashier };
    public static readonly string[] Control = { RoleCodes.NetAdmin, RoleCodes.CinemaAdmin, RoleCodes.Controller };
    public static readonly string[] Maintenance = { RoleCodes.NetAdmin, RoleCodes.CinemaAdmin, RoleCodes.Controller, RoleCodes.Cashier };
}
