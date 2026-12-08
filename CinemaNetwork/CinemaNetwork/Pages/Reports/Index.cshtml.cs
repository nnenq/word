using Microsoft.AspNetCore.Mvc;

namespace CinemaNetwork.Pages.Reports;

/// <summary>Отчёты и аналитика по сети кинотеатров: просмотр, графики, экспорт в Excel, печать (PDF).</summary>
public class IndexModel : AppPage
{
    readonly AppDb db; readonly AnalyticsService a;
    public IndexModel(AppDb db, AnalyticsService a) { this.db = db; this.a = a; }

    public static readonly (string Key, string Name, string Icon)[] Tabs =
    {
        ("sales", "Выручка и продажи", "bi-cash-stack"), ("movies", "Фильмы", "bi-film"), ("halls", "Загрузка залов", "bi-grid-3x3"),
        ("bar", "Кинобар", "bi-cup-straw"), ("visitors", "Посетители", "bi-people"), ("staff", "Персонал", "bi-person-badge"),
        ("promo", "Акции", "bi-percent"), ("forecast", "Прогноз", "bi-graph-up-arrow"),
    };

    [BindProperty(SupportsGet = true)] public string Tab { get; set; } = "sales";
    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }
    [BindProperty(SupportsGet = true)] public int? Cinema { get; set; }
    public List<Cinema> Cinemas { get; set; } = new();
    public string CinemaName { get; set; } = "Вся сеть";

    public AnalyticsService.SalesReport? Sales { get; set; }
    public List<AnalyticsService.MovieRow> Movies { get; set; } = new();
    public AnalyticsService.HallLoadReport? Halls { get; set; }
    public (List<AnalyticsService.BarRow> Products, List<AnalyticsService.BarRow> Categories, int Total, int Checks) Bar { get; set; }
    public (int Total, int New, int Active, Dictionary<string, int> Levels, List<AnalyticsService.VisitorRow> Top, Dictionary<string, int> Ages) Visitors { get; set; }
    public List<AnalyticsService.StaffRow> Staff { get; set; } = new();
    public List<AnalyticsService.PromoRow> Promo { get; set; } = new();
    public List<AnalyticsService.Forecast> Forecast { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(bool export = false)
    {
        From ??= DateTime.Today.AddDays(-13); To ??= DateTime.Today;
        if (To < From) (From, To) = (To, From);
        Cinemas = await db.Cinemas.Where(c => Scope == null || c.Id == Scope).OrderBy(c => c.Name).ToListAsync();
        if (Scope != null) Cinema = Scope;
        if (Cinema != null) CinemaName = Cinemas.FirstOrDefault(c => c.Id == Cinema)?.Name ?? CinemaName;
        if (!Tabs.Any(t => t.Key == Tab)) Tab = "sales";
        var p = new AnalyticsService.Period(From.Value, To.Value, Cinema);
        switch (Tab)
        {
            case "sales": Sales = await a.SalesAsync(p); break;
            case "movies": Movies = await a.MoviesAsync(p); break;
            case "halls": Halls = await a.HallLoadAsync(p); break;
            case "bar": Bar = await a.BarAsync(p); break;
            case "visitors": Visitors = await a.VisitorsAsync(p); break;
            case "staff": Staff = await a.StaffAsync(p); break;
            case "promo": Promo = await a.PromotionsAsync(p); break;
            case "forecast": Forecast = await a.ForecastAsync(Cinema); break;
        }
        return export ? Export() : Page();
    }

    IActionResult Export()
    {
        var title = $"{Tabs.First(t => t.Key == Tab).Name} — {CinemaName}, {From:dd.MM.yyyy} – {To:dd.MM.yyyy}";
        (string[] h, IEnumerable<object?[]> rows) = Tab switch
        {
            "sales" => (new[] { "Кинотеатр", "Выручка", "Билеты, руб.", "Кинобар, руб.", "Продано билетов", "Возвратов", "Загрузка залов, %" },
                Sales!.ByCinema.Select(c => new object?[] { c.Cinema, c.Revenue, c.TicketRevenue, c.BarRevenue, c.Tickets, c.Refunds, Math.Round(c.Load * 100, 1) })
                    .Concat(new[] { new object?[] { "ИТОГО", Sales.Revenue, Sales.TicketRevenue, Sales.BarRevenue, Sales.TicketsSold, Sales.TicketsReturned, Math.Round(Sales.AvgLoad * 100, 1) } })
                    .Concat(new[] { new object?[] { "" } })
                    .Concat(Sales.ByDay.Select(d => new object?[] { d.Day.ToString("dd.MM.yyyy"), d.TicketRevenue + d.BarRevenue, d.TicketRevenue, d.BarRevenue, d.Tickets }))),
            "movies" => (new[] { "Место", "Фильм", "Жанр", "Билетов", "Выручка, руб.", "Сеансов", "Средняя загрузка, %", "Возвратов" },
                Movies.Select((m, i) => new object?[] { i + 1, m.Title, m.Genre, m.Tickets, m.Revenue, m.Sessions, Math.Round(m.Load * 100, 1), m.Returns })),
            "halls" => (new[] { "Кинотеатр", "Зал", "Сеансов", "Мест всего", "Занято", "Загрузка, %" },
                Halls!.Halls.Select(x => new object?[] { x.Cinema, x.Hall, x.Sessions, x.Seats, x.Taken, Math.Round(x.Load * 100, 1) })),
            "bar" => (new[] { "Товар", "Категория", "Продано", "Выручка, руб." }, Bar.Products.Select(x => new object?[] { x.Product, x.Category, x.Quantity, x.Revenue })),
            "visitors" => (new[] { "Посетитель", "E-mail", "Уровень", "Заказов", "Потрачено, руб.", "Бонусов" },
                Visitors.Top.Select(x => new object?[] { x.Name, x.Email, x.Level, x.Orders, x.Spent, x.Bonus })),
            "staff" => (new[] { "Сотрудник", "Роль", "Кинотеатр", "Продано билетов", "Продажи, руб.", "Возвратов", "Чеков бара", "Проверено билетов", "Смен" },
                Staff.Select(x => new object?[] { x.Name, x.Role, x.Cinema, x.TicketsSold, x.SalesAmount, x.Refunds, x.BarChecks, x.Checked, x.Shifts })),
            "promo" => (new[] { "Акция / промокод", "Тип", "Заказов", "Билетов", "Скидка, руб.", "Выручка, руб." }, Promo.Select(x => new object?[] { x.Name, x.Kind, x.Orders, x.Tickets, x.Discount, x.Revenue })),
            _ => (new[] { "Сеанс", "Фильм", "Кинотеатр, зал", "Мест", "Продано", "Прогноз загрузки, %", "Ожидается зрителей", "Основание" },
                Forecast.Select(f => new object?[] { f.Session.StartTime, f.Session.Movie.Title, f.Session.Hall.Cinema.Name + ", " + f.Session.Hall.Name, f.Seats, f.Taken, Math.Round(f.ExpectedLoad * 100, 1), f.ExpectedTickets, f.Basis })),
        };
        return File(AnalyticsService.ToExcel(Tabs.First(t => t.Key == Tab).Name, title, h, rows),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"report-{Tab}-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
    }
}
