using CinemaNetwork.Models;
using Microsoft.EntityFrameworkCore;

namespace CinemaNetwork.Data;

/// <summary>
/// База данных сети кинотеатров: таблицы и связи между ними.
/// Работает с SQLite (по умолчанию, файл App_Data/cinema.db) и с Microsoft SQL Server (настройка в appsettings.json).
/// </summary>
public class AppDb : DbContext
{
    public AppDb(DbContextOptions<AppDb> options) : base(options) { }

    /// <summary>
    /// Страховка: строка длиннее, чем разрешено в столбце ([MaxLength]), обрезается перед сохранением.
    /// SQLite длину не проверяет, а SQL Server отклонил бы такую запись с ошибкой.
    /// </summary>
    void TrimLongStrings()
    {
        foreach (var e in ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified))
            foreach (var p in e.Properties.Where(p => p.Metadata.ClrType == typeof(string)))
                if (p.CurrentValue is string s && p.Metadata.GetMaxLength() is int max && s.Length > max)
                    p.CurrentValue = s[..max];
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) { TrimLongStrings(); return base.SaveChanges(acceptAllChangesOnSuccess); }
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default) { TrimLongStrings(); return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct); }

    public DbSet<Role> Roles => Set<Role>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Cinema> Cinemas => Set<Cinema>();
    public DbSet<Hall> Halls => Set<Hall>();
    public DbSet<SeatCategory> SeatCategories => Set<SeatCategory>();
    public DbSet<Seat> Seats => Set<Seat>();
    public DbSet<MaintenanceRequest> MaintenanceRequests => Set<MaintenanceRequest>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<Movie> Movies => Set<Movie>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<CashShift> CashShifts => Set<CashShift>();
    public DbSet<CashOperation> CashOperations => Set<CashOperation>();
    public DbSet<BarProduct> BarProducts => Set<BarProduct>();
    public DbSet<BarStock> BarStocks => Set<BarStock>();
    public DbSet<BarMovement> BarMovements => Set<BarMovement>();
    public DbSet<SupplyOrder> SupplyOrders => Set<SupplyOrder>();
    public DbSet<BarSale> BarSales => Set<BarSale>();
    public DbSet<BarSaleItem> BarSaleItems => Set<BarSaleItem>();
    public DbSet<BonusTransaction> BonusTransactions => Set<BonusTransaction>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<PromoCode> PromoCodes => Set<PromoCode>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<WorkShift> WorkShifts => Set<WorkShift>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Каскадно удаляются только «части» записи: места зала, билеты заказа, позиции продажи бара
        b.Entity<Seat>().HasOne(s => s.Hall).WithMany(h => h.Seats).HasForeignKey(s => s.HallId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Ticket>().HasOne(t => t.Order).WithMany(o => o.Tickets).HasForeignKey(t => t.OrderId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<BarSaleItem>().HasOne(i => i.BarSale).WithMany(s => s.Items).HasForeignKey(i => i.BarSaleId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<CashOperation>().HasOne(o => o.CashShift).WithMany(s => s.Operations).HasForeignKey(o => o.CashShiftId).OnDelete(DeleteBehavior.Restrict);

        // Уникальность — защита от дублирования записей
        b.Entity<Role>().HasIndex(r => r.Code).IsUnique();
        b.Entity<User>().HasIndex(u => u.Login).IsUnique();
        b.Entity<User>().HasIndex(u => u.Email).IsUnique();
        b.Entity<Cinema>().HasIndex(c => c.Name).IsUnique();
        b.Entity<Hall>().HasIndex(h => new { h.CinemaId, h.Name }).IsUnique();
        b.Entity<SeatCategory>().HasIndex(c => c.Code).IsUnique();
        b.Entity<Seat>().HasIndex(s => new { s.HallId, s.Row, s.Number }).IsUnique();
        b.Entity<Genre>().HasIndex(g => g.Name).IsUnique();
        b.Entity<Movie>().HasIndex(m => new { m.Title, m.Year }).IsUnique();
        b.Entity<Order>().HasIndex(o => o.Number).IsUnique();
        b.Entity<Ticket>().HasIndex(t => t.Code).IsUnique();
        b.Entity<BarProduct>().HasIndex(p => p.Name).IsUnique();
        b.Entity<BarStock>().HasIndex(s => new { s.CinemaId, s.BarProductId }).IsUnique();
        b.Entity<PromoCode>().HasIndex(p => p.Code).IsUnique();

        // Главная защита от двойного бронирования: на одно место сеанса может быть только один
        // действующий билет (забронирован или оплачен). Даже если два человека нажмут «Купить» одновременно,
        // база данных пропустит только первого.
        b.Entity<Ticket>().HasIndex(t => new { t.SessionId, t.Row, t.Seat }).IsUnique().HasFilter("Status IN (0, 1)");

        // Индексы для быстрого поиска и отчётов
        b.Entity<Session>().HasIndex(s => s.StartTime);
        b.Entity<Order>().HasIndex(o => o.CreatedAt);
        b.Entity<Order>().HasIndex(o => o.Status);
        b.Entity<CashOperation>().HasIndex(o => o.CreatedAt);
        b.Entity<AuditEntry>().HasIndex(a => a.CreatedAt);
        b.Entity<Notification>().HasIndex(n => new { n.UserId, n.IsRead });
        b.Entity<WorkShift>().HasIndex(w => new { w.CinemaId, w.Date });

        b.Entity<User>().HasOne(u => u.Role).WithMany(r => r.Users).HasForeignKey(u => u.RoleId);
        b.Entity<Order>().HasOne(o => o.User).WithMany().HasForeignKey(o => o.UserId);
        b.Entity<Order>().HasOne(o => o.Cashier).WithMany().HasForeignKey(o => o.CashierId);
        b.Entity<Ticket>().HasOne(t => t.CheckedBy).WithMany().HasForeignKey(t => t.CheckedById);
        b.Entity<Employee>().HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId);

        // Все остальные связи: удаление запрещено, если есть зависимые записи (например, нельзя удалить фильм,
        // у которого есть сеансы). Это защищает целостность данных и подходит для SQL Server, где несколько
        // каскадных путей к одной таблице недопустимы.
        var cascadeAllowed = new[] { (typeof(Seat), typeof(Hall)), (typeof(Ticket), typeof(Order)), (typeof(BarSaleItem), typeof(BarSale)) };
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
            if (!cascadeAllowed.Contains((fk.DeclaringEntityType.ClrType, fk.PrincipalEntityType.ClrType)))
                fk.DeleteBehavior = DeleteBehavior.Restrict;
    }
}
