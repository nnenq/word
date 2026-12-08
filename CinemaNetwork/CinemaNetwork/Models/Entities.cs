using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CinemaNetwork.Models;

// ================= Пользователи и роли =================

public static class RoleCodes
{
    public const string NetAdmin = "netadmin";        // администратор сети
    public const string Director = "director";        // руководитель сети
    public const string CinemaAdmin = "cinemaadmin";  // администратор кинотеатра
    public const string Cashier = "cashier";          // кассир
    public const string Controller = "controller";    // контролёр
    public const string Distributor = "distributor";  // менеджер по прокату
    public const string Viewer = "viewer";            // посетитель

    public static readonly string[] Staff = { NetAdmin, Director, CinemaAdmin, Cashier, Controller, Distributor };
    /// <summary>Роли, привязанные к конкретному кинотеатру: видят и меняют только его данные.</summary>
    public static readonly string[] CinemaBound = { CinemaAdmin, Cashier, Controller };
}

public class Role
{
    public int Id { get; set; }
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(60)] public string Name { get; set; } = "";
    public List<User> Users { get; set; } = new();
}

public class User
{
    public int Id { get; set; }
    [MaxLength(30)] public string Login { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    [MaxLength(100)] public string FullName { get; set; } = "";
    [MaxLength(100)] public string Email { get; set; } = "";
    [MaxLength(20)] public string? Phone { get; set; }
    public DateTime? BirthDate { get; set; }
    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;
    /// <summary>Кинотеатр, к которому закреплён сотрудник (для администратора кинотеатра, кассира, контролёра).</summary>
    public int? CinemaId { get; set; }
    public Cinema? Cinema { get; set; }
    public bool IsBlocked { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    /// <summary>Накопленные бонусные баллы (1 балл = 1 руб.).</summary>
    public int BonusPoints { get; set; }
    /// <summary>Сумма всех оплаченных покупок — по ней определяется уровень лояльности.</summary>
    public int TotalSpent { get; set; }
    public bool WantsNotifications { get; set; } = true;
}

// ================= Кинотеатры и залы =================

public class Cinema
{
    public int Id { get; set; }
    [MaxLength(80)] public string Name { get; set; } = "";
    [MaxLength(60)] public string City { get; set; } = "";
    [MaxLength(150)] public string Address { get; set; } = "";
    [MaxLength(30)] public string Phone { get; set; } = "";
    [MaxLength(100)] public string Email { get; set; } = "";
    public TimeSpan OpensAt { get; set; } = new(9, 0, 0);
    public TimeSpan ClosesAt { get; set; } = new(23, 59, 0);
    [MaxLength(1000)] public string Description { get; set; } = "";
    [MaxLength(200)] public string? Photo { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Hall> Halls { get; set; } = new();

    [NotMapped] public string Hours => $"{OpensAt:hh\\:mm}–{ClosesAt:hh\\:mm}";
}

public class Hall
{
    public int Id { get; set; }
    public int CinemaId { get; set; }
    public Cinema Cinema { get; set; } = null!;
    [MaxLength(50)] public string Name { get; set; } = "";
    public int Rows { get; set; }
    public int SeatsPerRow { get; set; }
    /// <summary>Форматы, которые поддерживает зал, через запятую: 2D,3D,IMAX.</summary>
    [MaxLength(40)] public string Formats { get; set; } = "2D";
    [MaxLength(300)] public string Equipment { get; set; } = "";
    /// <summary>Зал работает. Выключенный зал (ремонт) недоступен для новых сеансов.</summary>
    public bool IsActive { get; set; } = true;
    public List<Seat> Seats { get; set; } = new();
    public List<Session> Sessions { get; set; } = new();

    public bool Supports(string format) => Formats.Split(',', StringSplitOptions.TrimEntries).Contains(format);
}

public class SeatCategory
{
    public int Id { get; set; }
    [MaxLength(10)] public string Code { get; set; } = "";
    [MaxLength(40)] public string Name { get; set; } = "";
    /// <summary>Коэффициент цены в процентах: 100 — обычное место, 160 — VIP.</summary>
    public int PricePercent { get; set; } = 100;
    [MaxLength(10)] public string Color { get; set; } = "#3ea6ff";
}

public class Seat
{
    public int Id { get; set; }
    public int HallId { get; set; }
    public Hall Hall { get; set; } = null!;
    public int Row { get; set; }
    public int Number { get; set; }
    public int SeatCategoryId { get; set; }
    public SeatCategory Category { get; set; } = null!;
    /// <summary>Кресло неисправно — продавать нельзя.</summary>
    public bool IsBroken { get; set; }
}

public enum MaintenanceStatus { Open = 0, InProgress = 1, Done = 2 }

public class MaintenanceRequest
{
    public int Id { get; set; }
    public int HallId { get; set; }
    public Hall Hall { get; set; } = null!;
    [MaxLength(120)] public string Title { get; set; } = "";
    [MaxLength(1000)] public string Description { get; set; } = "";
    [MaxLength(20)] public string Priority { get; set; } = "Средний";
    public MaintenanceStatus Status { get; set; }
    public int CreatedById { get; set; }
    public User CreatedBy { get; set; } = null!;
    public int? AssignedEmployeeId { get; set; }
    public Employee? AssignedEmployee { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? ClosedAt { get; set; }
    [MaxLength(500)] public string Resolution { get; set; } = "";
}

// ================= Фильмы и сеансы =================

public class Genre
{
    public int Id { get; set; }
    [MaxLength(50)] public string Name { get; set; } = "";
    public List<Movie> Movies { get; set; } = new();
}

public enum MovieStatus { Expected, InRental, Finished }

public class Movie
{
    public int Id { get; set; }
    [MaxLength(120)] public string Title { get; set; } = "";
    public int GenreId { get; set; }
    public Genre Genre { get; set; } = null!;
    [MaxLength(100)] public string Director { get; set; } = "";
    [MaxLength(400)] public string Cast { get; set; } = "";
    [MaxLength(60)] public string Country { get; set; } = "";
    public int Year { get; set; }
    public int DurationMin { get; set; }
    [MaxLength(5)] public string AgeRating { get; set; } = "0+";
    [MaxLength(2000)] public string Description { get; set; } = "";
    [MaxLength(200)] public string? Poster { get; set; }
    [MaxLength(300)] public string? TrailerUrl { get; set; }
    /// <summary>Форматы показа через запятую: 2D,3D,IMAX.</summary>
    [MaxLength(40)] public string Formats { get; set; } = "2D";
    /// <summary>Оценка зрителей и критиков, 0–10.</summary>
    public double Rating { get; set; }
    public DateTime RentalStart { get; set; }
    public DateTime RentalEnd { get; set; }
    public List<Session> Sessions { get; set; } = new();

    public static readonly string[] AgeRatings = { "0+", "6+", "12+", "16+", "18+" };
    public static readonly string[] AllFormats = { "2D", "3D", "IMAX" };

    /// <summary>Статус проката считается по датам — его не нужно менять вручную.</summary>
    [NotMapped]
    public MovieStatus Status => DateTime.Today < RentalStart.Date ? MovieStatus.Expected
        : DateTime.Today > RentalEnd.Date ? MovieStatus.Finished : MovieStatus.InRental;

    public bool HasFormat(string f) => Formats.Split(',', StringSplitOptions.TrimEntries).Contains(f);
}

public class Session
{
    public int Id { get; set; }
    public int MovieId { get; set; }
    public Movie Movie { get; set; } = null!;
    public int HallId { get; set; }
    public Hall Hall { get; set; } = null!;
    public DateTime StartTime { get; set; }
    [MaxLength(10)] public string Format { get; set; } = "2D";
    /// <summary>Базовая цена обычного места; итоговая цена считается в PricingService.</summary>
    public int BasePrice { get; set; }
    /// <summary>Название специального показа или тематического мероприятия (если есть).</summary>
    [MaxLength(100)] public string? EventTitle { get; set; }
    public bool IsCancelled { get; set; }
    [MaxLength(200)] public string? CancelReason { get; set; }
    public List<Ticket> Tickets { get; set; } = new();

    public DateTime EndTime(int durationMin) => StartTime.AddMinutes(durationMin);
}

// ================= Заказы и билеты =================

public enum OrderStatus { Booked = 0, Paid = 1, Cancelled = 2, Returned = 3 }
public enum TicketStatus { Booked = 0, Paid = 1, Cancelled = 2, Returned = 3 }
public enum PaymentMethod { None = 0, Cash = 1, Card = 2, Online = 3 }

public class Order
{
    public int Id { get; set; }
    [MaxLength(12)] public string Number { get; set; } = "";
    public int SessionId { get; set; }
    public Session Session { get; set; } = null!;
    public int? UserId { get; set; }
    public User? User { get; set; }
    [MaxLength(100)] public string CustomerName { get; set; } = "";
    [MaxLength(20)] public string? CustomerPhone { get; set; }
    public OrderStatus Status { get; set; }
    [MaxLength(10)] public string Channel { get; set; } = "Сайт";
    public PaymentMethod Payment { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    /// <summary>До какого времени держится бронь (для неоплаченного заказа).</summary>
    public DateTime? BookingExpiresAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public int? CashierId { get; set; }
    public User? Cashier { get; set; }
    public int? CashShiftId { get; set; }
    public CashShift? CashShift { get; set; }
    public int? PromoCodeId { get; set; }
    public PromoCode? PromoCode { get; set; }
    public int? PromotionId { get; set; }
    public Promotion? Promotion { get; set; }
    /// <summary>Сумма по ценам мест без скидок.</summary>
    public int SubTotal { get; set; }
    public int DiscountAmount { get; set; }
    public int BonusUsed { get; set; }
    public int BonusEarned { get; set; }
    /// <summary>К оплате / оплачено.</summary>
    public int Total { get; set; }
    public int RefundedAmount { get; set; }
    public List<Ticket> Tickets { get; set; } = new();
}

public class Ticket
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public int SessionId { get; set; }
    public Session Session { get; set; } = null!;
    public int Row { get; set; }
    public int Seat { get; set; }
    [MaxLength(40)] public string CategoryName { get; set; } = "";
    /// <summary>Цена места до скидок и цена после всех скидок.</summary>
    public int BasePrice { get; set; }
    public int Price { get; set; }
    [MaxLength(12)] public string Code { get; set; } = "";
    /// <summary>Секретная часть QR-кода: без неё билет не пройдёт проверку, даже если номер известен.</summary>
    [MaxLength(32)] public string QrToken { get; set; } = "";
    public TicketStatus Status { get; set; }
    public DateTime? CheckedInAt { get; set; }
    public int? CheckedById { get; set; }
    public User? CheckedBy { get; set; }
}

// ================= Касса =================

public class CashShift
{
    public int Id { get; set; }
    public int CinemaId { get; set; }
    public Cinema Cinema { get; set; } = null!;
    public int CashierId { get; set; }
    public User Cashier { get; set; } = null!;
    public DateTime OpenedAt { get; set; } = DateTime.Now;
    public DateTime? ClosedAt { get; set; }
    public int OpeningCash { get; set; }
    /// <summary>Наличные, пересчитанные кассиром при закрытии смены.</summary>
    public int? ClosingCash { get; set; }
    [MaxLength(300)] public string Note { get; set; } = "";
    public List<CashOperation> Operations { get; set; } = new();
}

public enum CashOperationKind { TicketSale = 0, TicketRefund = 1, BarSale = 2, CashIn = 3, CashOut = 4 }

public class CashOperation
{
    public int Id { get; set; }
    public int? CashShiftId { get; set; }
    public CashShift? CashShift { get; set; }
    public int CinemaId { get; set; }
    public Cinema Cinema { get; set; } = null!;
    public int? UserId { get; set; }
    public User? User { get; set; }
    public CashOperationKind Kind { get; set; }
    public PaymentMethod Method { get; set; }
    /// <summary>Сумма всегда положительная; возвраты и изъятия уменьшают выручку по виду операции.</summary>
    public int Amount { get; set; }
    public int? OrderId { get; set; }
    public Order? Order { get; set; }
    public int? BarSaleId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    [MaxLength(200)] public string Note { get; set; } = "";

    [NotMapped] public int Signed => Kind is CashOperationKind.TicketRefund or CashOperationKind.CashOut ? -Amount : Amount;
}

// ================= Кинобар =================

public class BarProduct
{
    public int Id { get; set; }
    [MaxLength(80)] public string Name { get; set; } = "";
    [MaxLength(40)] public string Category { get; set; } = "";
    public int Price { get; set; }
    [MaxLength(15)] public string Unit { get; set; } = "шт.";
    public bool IsActive { get; set; } = true;
}

public class BarStock
{
    public int Id { get; set; }
    public int CinemaId { get; set; }
    public Cinema Cinema { get; set; } = null!;
    public int BarProductId { get; set; }
    public BarProduct Product { get; set; } = null!;
    public int Quantity { get; set; }
    /// <summary>Минимальный остаток: ниже него товар подсвечивается и предлагается заказать.</summary>
    public int MinQuantity { get; set; }
}

public enum BarMovementKind { Receipt = 0, Sale = 1, WriteOff = 2, Adjustment = 3 }

public class BarMovement
{
    public int Id { get; set; }
    public int CinemaId { get; set; }
    public Cinema Cinema { get; set; } = null!;
    public int BarProductId { get; set; }
    public BarProduct Product { get; set; } = null!;
    public BarMovementKind Kind { get; set; }
    /// <summary>Изменение остатка: + приход, − продажа/списание.</summary>
    public int Quantity { get; set; }
    public int? UserId { get; set; }
    public User? User { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    [MaxLength(200)] public string Note { get; set; } = "";
}

public enum SupplyStatus { Created = 0, Sent = 1, Received = 2, Cancelled = 3 }

public class SupplyOrder
{
    public int Id { get; set; }
    public int CinemaId { get; set; }
    public Cinema Cinema { get; set; } = null!;
    public int BarProductId { get; set; }
    public BarProduct Product { get; set; } = null!;
    public int Quantity { get; set; }
    [MaxLength(100)] public string Supplier { get; set; } = "";
    public SupplyStatus Status { get; set; }
    public int CreatedById { get; set; }
    public User CreatedBy { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? ReceivedAt { get; set; }
}

public class BarSale
{
    public int Id { get; set; }
    public int CinemaId { get; set; }
    public Cinema Cinema { get; set; } = null!;
    public int CashierId { get; set; }
    public User Cashier { get; set; } = null!;
    public int? CashShiftId { get; set; }
    public PaymentMethod Payment { get; set; }
    public int Total { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<BarSaleItem> Items { get; set; } = new();
}

public class BarSaleItem
{
    public int Id { get; set; }
    public int BarSaleId { get; set; }
    public BarSale BarSale { get; set; } = null!;
    public int BarProductId { get; set; }
    public BarProduct Product { get; set; } = null!;
    public int Quantity { get; set; }
    public int Price { get; set; }
}

// ================= Лояльность и акции =================

public class BonusTransaction
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    /// <summary>Начисление (+) или списание (−) баллов.</summary>
    public int Points { get; set; }
    [MaxLength(150)] public string Reason { get; set; } = "";
    public int? OrderId { get; set; }
    public Order? Order { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class Promotion
{
    public int Id { get; set; }
    [MaxLength(100)] public string Name { get; set; } = "";
    [MaxLength(500)] public string Description { get; set; } = "";
    public int DiscountPercent { get; set; }
    /// <summary>Ограничения акции: конкретный фильм и/или кинотеатр (пусто — для всех).</summary>
    public int? MovieId { get; set; }
    public Movie? Movie { get; set; }
    public int? CinemaId { get; set; }
    public Cinema? Cinema { get; set; }
    /// <summary>Дни недели через запятую (1 — понедельник … 7 — воскресенье); пусто — любой день.</summary>
    [MaxLength(20)] public string WeekDays { get; set; } = "";
    /// <summary>Время начала сеанса «с» и «до» (например, утренние сеансы 09:00–12:00).</summary>
    public TimeSpan? TimeFrom { get; set; }
    public TimeSpan? TimeTo { get; set; }
    /// <summary>Минимальное количество билетов в заказе (например, «от 4 билетов — семейная скидка»).</summary>
    public int MinTickets { get; set; } = 1;
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public bool IsActive { get; set; } = true;
}

public class PromoCode
{
    public int Id { get; set; }
    [MaxLength(20)] public string Code { get; set; } = "";
    public int DiscountPercent { get; set; }
    public int MaxUses { get; set; }
    public int UsedCount { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(200)] public string Description { get; set; } = "";
}

public class Notification
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    [MaxLength(120)] public string Title { get; set; } = "";
    [MaxLength(600)] public string Text { get; set; } = "";
    [MaxLength(200)] public string? Link { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public bool IsRead { get; set; }
}

// ================= Персонал =================

public static class Positions
{
    public static readonly string[] All = { "Администратор кинотеатра", "Кассир", "Контролёр", "Технический специалист", "Менеджер по прокату", "Бармен", "Руководитель" };
}

public class Employee
{
    public int Id { get; set; }
    [MaxLength(100)] public string FullName { get; set; } = "";
    [MaxLength(50)] public string Position { get; set; } = "";
    [MaxLength(20)] public string Phone { get; set; } = "";
    [MaxLength(100)] public string Email { get; set; } = "";
    public int? CinemaId { get; set; }
    public Cinema? Cinema { get; set; }
    public DateTime HireDate { get; set; } = DateTime.Today;
    public bool IsActive { get; set; } = true;
    /// <summary>Учётная запись сотрудника в системе (если он в ней работает).</summary>
    public int? UserId { get; set; }
    public User? User { get; set; }
    public List<WorkShift> Shifts { get; set; } = new();
}

public class WorkShift
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    public int CinemaId { get; set; }
    public Cinema Cinema { get; set; } = null!;
    public DateTime Date { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    [MaxLength(200)] public string Note { get; set; } = "";

    [NotMapped] public double Hours => (EndTime > StartTime ? EndTime - StartTime : EndTime + TimeSpan.FromDays(1) - StartTime).TotalHours;
}

// ================= Журнал действий =================

public class AuditEntry
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    [MaxLength(30)] public string UserLogin { get; set; } = "";
    [MaxLength(60)] public string Action { get; set; } = "";
    [MaxLength(1000)] public string Details { get; set; } = "";
    [MaxLength(45)] public string Ip { get; set; } = "";
    public int? CinemaId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
