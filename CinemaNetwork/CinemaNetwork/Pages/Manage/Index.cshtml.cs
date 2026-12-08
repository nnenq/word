namespace CinemaNetwork.Pages.Manage;

/// <summary>Информационная панель: основные показатели сети (или своего кинотеатра) и текущая загрузка залов.</summary>
public class IndexModel : AppPage
{
    readonly AppDb db; readonly AnalyticsService analytics; readonly BarService bar;
    public IndexModel(AppDb db, AnalyticsService analytics, BarService bar) { this.db = db; this.analytics = analytics; this.bar = bar; }

    public AnalyticsService.SalesReport Today { get; set; } = null!;
    public AnalyticsService.SalesReport Week { get; set; } = null!;
    public List<AnalyticsService.SessionLoad> Upcoming { get; set; } = new();
    public List<BarStock> LowStock { get; set; } = new();
    public List<MaintenanceRequest> Requests { get; set; } = new();
    public int ActiveBookings { get; set; }
    public int MoviesInRental { get; set; }
    public int Viewers { get; set; }
    public string ScopeName { get; set; } = "вся сеть";

    public async Task OnGetAsync()
    {
        var scope = Scope;
        if (scope != null) ScopeName = "кинотеатр «" + (await db.Cinemas.FirstOrDefaultAsync(c => c.Id == scope))?.Name + "»";
        Today = await analytics.SalesAsync(new(DateTime.Today, DateTime.Today, scope));
        Week = await analytics.SalesAsync(new(DateTime.Today.AddDays(-6), DateTime.Today, scope));
        Upcoming = await analytics.UpcomingLoadAsync(scope, 10);
        LowStock = await bar.LowStockAsync(scope);
        Requests = await db.MaintenanceRequests.Include(r => r.Hall).ThenInclude(h => h.Cinema)
            .Where(r => r.Status != MaintenanceStatus.Done && (scope == null || r.Hall.CinemaId == scope)).OrderByDescending(r => r.CreatedAt).Take(5).ToListAsync();
        ActiveBookings = await db.Orders.CountAsync(o => o.Status == OrderStatus.Booked && (scope == null || o.Session.Hall.CinemaId == scope));
        MoviesInRental = await db.Movies.CountAsync(m => m.RentalStart <= DateTime.Today && m.RentalEnd >= DateTime.Today);
        Viewers = await db.Users.CountAsync(u => u.Role.Code == RoleCodes.Viewer);
    }
}
