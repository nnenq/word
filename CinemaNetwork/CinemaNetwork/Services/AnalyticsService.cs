using ClosedXML.Excel;

namespace CinemaNetwork.Services;

/// <summary>
/// Аналитика и отчёты: выручка, билеты, популярность фильмов, загрузка залов, кинобар, посетители, персонал, акции,
/// а также прогноз посещаемости и рекомендации фильмов. Все отчёты можно ограничить периодом и кинотеатром.
/// </summary>
public class AnalyticsService
{
    readonly AppDb db;
    public AnalyticsService(AppDb db) => this.db = db;

    public record Period(DateTime From, DateTime To, int? CinemaId)
    {
        public DateTime ToExclusive => To.Date.AddDays(1);
    }

    // ---------- данные ----------

    async Task<List<CashOperation>> OpsAsync(Period p) =>
        await db.CashOperations.Include(o => o.Cinema)
            .Where(o => o.CreatedAt >= p.From.Date && o.CreatedAt < p.ToExclusive && (p.CinemaId == null || o.CinemaId == p.CinemaId)).ToListAsync();

    /// <summary>Билеты заказов, созданных в периоде (оплаченные, забронированные, возвращённые).</summary>
    async Task<List<Ticket>> TicketsAsync(Period p) =>
        await db.Tickets.Include(t => t.Order).Include(t => t.Session).ThenInclude(s => s.Movie).ThenInclude(m => m.Genre)
            .Include(t => t.Session).ThenInclude(s => s.Hall).ThenInclude(h => h.Cinema)
            .Where(t => t.Order.CreatedAt >= p.From.Date && t.Order.CreatedAt < p.ToExclusive
                        && (p.CinemaId == null || t.Session.Hall.CinemaId == p.CinemaId)).ToListAsync();

    // ---------- сводка (информационная панель) ----------

    public record CinemaRow(int CinemaId, string Cinema, int Revenue, int TicketRevenue, int BarRevenue, int Tickets, int Refunds, double Load);
    public record DayPoint(DateTime Day, int TicketRevenue, int BarRevenue, int Tickets);

    public class SalesReport
    {
        public int Revenue, TicketRevenue, BarRevenue, RefundAmount;
        public int TicketsSold, TicketsBooked, TicketsReturned, Orders, OnlineOrders, CashierOrders;
        public int CashAmount, CardAmount, OnlineAmount;
        public double AvgLoad;
        public List<CinemaRow> ByCinema = new();
        public List<DayPoint> ByDay = new();
    }

    public async Task<SalesReport> SalesAsync(Period p)
    {
        var ops = await OpsAsync(p);
        var tickets = await TicketsAsync(p);
        var r = new SalesReport
        {
            TicketRevenue = ops.Where(o => o.Kind == CashOperationKind.TicketSale).Sum(o => o.Amount) - ops.Where(o => o.Kind == CashOperationKind.TicketRefund).Sum(o => o.Amount),
            BarRevenue = ops.Where(o => o.Kind == CashOperationKind.BarSale).Sum(o => o.Amount),
            RefundAmount = ops.Where(o => o.Kind == CashOperationKind.TicketRefund).Sum(o => o.Amount),
            TicketsSold = tickets.Count(t => t.Status == TicketStatus.Paid),
            TicketsBooked = tickets.Count(t => t.Status == TicketStatus.Booked),
            TicketsReturned = tickets.Count(t => t.Status == TicketStatus.Returned),
            Orders = tickets.Select(t => t.OrderId).Distinct().Count(),
            OnlineOrders = tickets.Where(t => t.Order.Channel == "Сайт").Select(t => t.OrderId).Distinct().Count(),
            CashierOrders = tickets.Where(t => t.Order.Channel == "Касса").Select(t => t.OrderId).Distinct().Count(),
        };
        int In(PaymentMethod m) => ops.Where(o => o.Method == m && o.Kind is CashOperationKind.TicketSale or CashOperationKind.BarSale).Sum(o => o.Amount)
                                   - ops.Where(o => o.Method == m && o.Kind == CashOperationKind.TicketRefund).Sum(o => o.Amount);
        r.CashAmount = In(PaymentMethod.Cash); r.CardAmount = In(PaymentMethod.Card); r.OnlineAmount = In(PaymentMethod.Online);
        r.Revenue = r.TicketRevenue + r.BarRevenue;

        var loads = await HallLoadAsync(p);
        r.AvgLoad = loads.Sessions == 0 ? 0 : loads.Halls.Sum(h => h.Load * h.Sessions) / Math.Max(1, loads.Halls.Sum(h => h.Sessions));
        var cinemas = await db.Cinemas.Where(c => p.CinemaId == null || c.Id == p.CinemaId).OrderBy(c => c.Name).ToListAsync();
        r.ByCinema = cinemas.Select(c =>
        {
            var co = ops.Where(o => o.CinemaId == c.Id).ToList();
            int tr = co.Where(o => o.Kind == CashOperationKind.TicketSale).Sum(o => o.Amount) - co.Where(o => o.Kind == CashOperationKind.TicketRefund).Sum(o => o.Amount);
            int br = co.Where(o => o.Kind == CashOperationKind.BarSale).Sum(o => o.Amount);
            var hl = loads.Halls.Where(h => h.CinemaId == c.Id).ToList();
            double load = hl.Sum(h => h.Sessions) == 0 ? 0 : hl.Sum(h => h.Load * h.Sessions) / hl.Sum(h => h.Sessions);
            return new CinemaRow(c.Id, c.Name, tr + br, tr, br,
                tickets.Count(t => t.Session.Hall.CinemaId == c.Id && t.Status == TicketStatus.Paid),
                tickets.Count(t => t.Session.Hall.CinemaId == c.Id && t.Status == TicketStatus.Returned), load);
        }).ToList();
        for (var d = p.From.Date; d <= p.To.Date; d = d.AddDays(1))
        {
            var day = d;
            var dop = ops.Where(o => o.CreatedAt.Date == day).ToList();
            r.ByDay.Add(new DayPoint(day,
                dop.Where(o => o.Kind == CashOperationKind.TicketSale).Sum(o => o.Amount) - dop.Where(o => o.Kind == CashOperationKind.TicketRefund).Sum(o => o.Amount),
                dop.Where(o => o.Kind == CashOperationKind.BarSale).Sum(o => o.Amount),
                tickets.Count(t => t.Order.CreatedAt.Date == day && t.Status == TicketStatus.Paid)));
        }
        return r;
    }

    // ---------- фильмы ----------

    public record MovieRow(int MovieId, string Title, string Genre, int Tickets, int Revenue, int Sessions, double Load, int Returns);

    public async Task<List<MovieRow>> MoviesAsync(Period p)
    {
        var tickets = await TicketsAsync(p);
        var sessions = await SessionsWithLoadAsync(p);
        return tickets.GroupBy(t => t.Session.Movie).Select(g =>
        {
            var ss = sessions.Where(s => s.Session.MovieId == g.Key.Id).ToList();
            return new MovieRow(g.Key.Id, g.Key.Title, g.Key.Genre.Name,
                g.Count(t => t.Status == TicketStatus.Paid), g.Where(t => t.Status == TicketStatus.Paid).Sum(t => t.Price),
                ss.Count, ss.Count == 0 ? 0 : ss.Average(s => s.Load), g.Count(t => t.Status == TicketStatus.Returned));
        }).OrderByDescending(m => m.Tickets).ThenByDescending(m => m.Revenue).ToList();
    }

    // ---------- загрузка залов ----------

    public record SessionLoad(Session Session, int Seats, int Taken, double Load);
    public record HallRow(int HallId, int CinemaId, string Cinema, string Hall, int Sessions, int Seats, int Taken, double Load);
    public record HallLoadReport(List<HallRow> Halls, int Sessions, Dictionary<int, double> ByHour);

    async Task<List<SessionLoad>> SessionsWithLoadAsync(Period p)
    {
        var sessions = await db.Sessions.Include(s => s.Movie).Include(s => s.Hall).ThenInclude(h => h.Cinema)
            .Where(s => !s.IsCancelled && s.StartTime >= p.From.Date && s.StartTime < p.ToExclusive && (p.CinemaId == null || s.Hall.CinemaId == p.CinemaId))
            .ToListAsync();
        var ids = sessions.Select(s => s.Id).ToList();
        var taken = await db.Tickets.Where(t => ids.Contains(t.SessionId) && (t.Status == TicketStatus.Paid || t.Status == TicketStatus.Booked))
            .GroupBy(t => t.SessionId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var hallIds = sessions.Select(s => s.HallId).Distinct().ToList();
        var seats = await db.Seats.Where(s => hallIds.Contains(s.HallId) && !s.IsBroken).GroupBy(s => s.HallId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        return sessions.Select(s =>
        {
            int n = seats.GetValueOrDefault(s.HallId), t = taken.GetValueOrDefault(s.Id);
            return new SessionLoad(s, n, t, n == 0 ? 0 : (double)t / n);
        }).ToList();
    }

    public async Task<HallLoadReport> HallLoadAsync(Period p)
    {
        var list = await SessionsWithLoadAsync(p);
        var halls = list.GroupBy(s => s.Session.Hall).Select(g => new HallRow(g.Key.Id, g.Key.CinemaId, g.Key.Cinema.Name, g.Key.Name,
                g.Count(), g.Sum(x => x.Seats), g.Sum(x => x.Taken), g.Sum(x => x.Seats) == 0 ? 0 : (double)g.Sum(x => x.Taken) / g.Sum(x => x.Seats)))
            .OrderBy(h => h.Cinema).ThenBy(h => h.Hall).ToList();
        var byHour = list.GroupBy(s => s.Session.StartTime.Hour).OrderBy(g => g.Key)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Seats) == 0 ? 0 : (double)g.Sum(x => x.Taken) / g.Sum(x => x.Seats));
        return new HallLoadReport(halls, list.Count, byHour);
    }

    /// <summary>Текущее расписание с загрузкой (для информационной панели).</summary>
    public Task<List<SessionLoad>> UpcomingLoadAsync(int? cinemaId, int hours = 12) =>
        SessionsWithLoadAsync(new Period(DateTime.Today, DateTime.Today.AddDays(1), cinemaId))
            .ContinueWith(t => t.Result.Where(s => s.Session.StartTime.AddMinutes(s.Session.Movie.DurationMin) > DateTime.Now
                                                   && s.Session.StartTime < DateTime.Now.AddHours(hours))
                .OrderBy(s => s.Session.StartTime).ToList());

    // ---------- кинобар ----------

    public record BarRow(string Product, string Category, int Quantity, int Revenue);

    public async Task<(List<BarRow> Products, List<BarRow> Categories, int Total, int Checks)> BarAsync(Period p)
    {
        var items = await db.BarSaleItems.Include(i => i.Product).Include(i => i.BarSale)
            .Where(i => i.BarSale.CreatedAt >= p.From.Date && i.BarSale.CreatedAt < p.ToExclusive && (p.CinemaId == null || i.BarSale.CinemaId == p.CinemaId))
            .ToListAsync();
        var products = items.GroupBy(i => i.Product).Select(g => new BarRow(g.Key.Name, g.Key.Category, g.Sum(i => i.Quantity), g.Sum(i => i.Quantity * i.Price)))
            .OrderByDescending(r => r.Revenue).ToList();
        var cats = items.GroupBy(i => i.Product.Category).Select(g => new BarRow("", g.Key, g.Sum(i => i.Quantity), g.Sum(i => i.Quantity * i.Price)))
            .OrderByDescending(r => r.Revenue).ToList();
        return (products, cats, items.Sum(i => i.Quantity * i.Price), items.Select(i => i.BarSaleId).Distinct().Count());
    }

    // ---------- посетители ----------

    public record VisitorRow(string Name, string Email, string Level, int Orders, int Spent, int Bonus);

    public async Task<(int Total, int New, int Active, Dictionary<string, int> Levels, List<VisitorRow> Top, Dictionary<string, int> Ages)> VisitorsAsync(Period p)
    {
        var viewers = await db.Users.Where(u => u.Role.Code == RoleCodes.Viewer).ToListAsync();
        var orders = await db.Orders.Where(o => o.UserId != null && o.Status == OrderStatus.Paid && o.CreatedAt >= p.From.Date && o.CreatedAt < p.ToExclusive
                                                && (p.CinemaId == null || o.Session.Hall.CinemaId == p.CinemaId))
            .Select(o => new { o.UserId, o.Total }).ToListAsync();
        var levels = Loyalty.Levels.ToDictionary(l => l.Name, l => viewers.Count(v => Loyalty.Of(v.TotalSpent).Name == l.Name));
        var top = orders.GroupBy(o => o.UserId).Select(g =>
        {
            var u = viewers.FirstOrDefault(v => v.Id == g.Key);
            return u == null ? null : new VisitorRow(u.FullName, u.Email, Loyalty.Of(u.TotalSpent).Name, g.Count(), g.Sum(o => o.Total), u.BonusPoints);
        }).Where(x => x != null).Select(x => x!).OrderByDescending(x => x.Spent).Take(10).ToList();
        string AgeGroup(DateTime? b)
        {
            if (b == null) return "не указан";
            var age = DateTime.Today.Year - b.Value.Year - (DateTime.Today.DayOfYear < b.Value.DayOfYear ? 1 : 0);
            return age < 18 ? "до 18" : age < 25 ? "18–24" : age < 35 ? "25–34" : age < 50 ? "35–49" : "50+";
        }
        var ages = viewers.GroupBy(v => AgeGroup(v.BirthDate)).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count());
        return (viewers.Count, viewers.Count(v => v.CreatedAt >= p.From.Date && v.CreatedAt < p.ToExclusive),
            orders.Select(o => o.UserId).Distinct().Count(), levels, top, ages);
    }

    // ---------- персонал ----------

    public record StaffRow(string Name, string Role, string Cinema, int TicketsSold, int SalesAmount, int Refunds, int BarChecks, int Checked, int Shifts);

    public async Task<List<StaffRow>> StaffAsync(Period p)
    {
        var staff = await db.Users.Include(u => u.Role).Include(u => u.Cinema)
            .Where(u => (u.Role.Code == RoleCodes.Cashier || u.Role.Code == RoleCodes.Controller || u.Role.Code == RoleCodes.CinemaAdmin)
                        && (p.CinemaId == null || u.CinemaId == p.CinemaId)).ToListAsync();
        var ops = await OpsAsync(p);
        var checkedTickets = await db.Tickets.Where(t => t.CheckedById != null && t.CheckedInAt >= p.From.Date && t.CheckedInAt < p.ToExclusive)
            .GroupBy(t => t.CheckedById).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key!.Value, x => x.N);
        var sold = await db.Tickets.Where(t => t.Order.CashierId != null && t.Order.PaidAt >= p.From.Date && t.Order.PaidAt < p.ToExclusive && t.Status != TicketStatus.Booked)
            .GroupBy(t => t.Order.CashierId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key!.Value, x => x.N);
        var shifts = await db.CashShifts.Where(s => s.OpenedAt >= p.From.Date && s.OpenedAt < p.ToExclusive)
            .GroupBy(s => s.CashierId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        return staff.Select(u => new StaffRow(u.FullName, u.Role.Name, u.Cinema?.Name ?? "—",
                sold.GetValueOrDefault(u.Id),
                ops.Where(o => o.UserId == u.Id && o.Kind is CashOperationKind.TicketSale or CashOperationKind.BarSale).Sum(o => o.Amount),
                ops.Count(o => o.UserId == u.Id && o.Kind == CashOperationKind.TicketRefund),
                ops.Count(o => o.UserId == u.Id && o.Kind == CashOperationKind.BarSale),
                checkedTickets.GetValueOrDefault(u.Id), shifts.GetValueOrDefault(u.Id)))
            .OrderBy(r => r.Cinema).ThenBy(r => r.Name).ToList();
    }

    // ---------- акции ----------

    public record PromoRow(string Name, string Kind, int Orders, int Tickets, int Discount, int Revenue);

    public async Task<List<PromoRow>> PromotionsAsync(Period p)
    {
        var orders = await db.Orders.Include(o => o.Promotion).Include(o => o.PromoCode).Include(o => o.Tickets)
            .Where(o => o.Status == OrderStatus.Paid && o.CreatedAt >= p.From.Date && o.CreatedAt < p.ToExclusive
                        && (o.PromotionId != null || o.PromoCodeId != null) && (p.CinemaId == null || o.Session.Hall.CinemaId == p.CinemaId))
            .ToListAsync();
        var a = orders.Where(o => o.Promotion != null).GroupBy(o => o.Promotion!.Name)
            .Select(g => new PromoRow(g.Key, "Акция", g.Count(), g.Sum(o => o.Tickets.Count), g.Sum(o => o.DiscountAmount), g.Sum(o => o.Total)));
        var c = orders.Where(o => o.PromoCode != null).GroupBy(o => o.PromoCode!.Code)
            .Select(g => new PromoRow(g.Key, "Промокод", g.Count(), g.Sum(o => o.Tickets.Count), g.Sum(o => o.DiscountAmount), g.Sum(o => o.Total)));
        return a.Concat(c).OrderByDescending(r => r.Revenue).ToList();
    }

    // ---------- прогноз посещаемости ----------

    public record Forecast(Session Session, int Seats, int Taken, double ExpectedLoad, int ExpectedTickets, string Basis);

    static string Slot(DateTime t) => (t.Hour < 12 ? "утро" : t.Hour < 18 ? "день" : "вечер") + (t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? ", выходной" : ", будни");

    /// <summary>
    /// Прогноз загрузки будущих сеансов по истории продаж: средняя итоговая заполненность прошлых сеансов
    /// этого фильма и средняя заполненность в такое же время (утро/день/вечер, будни/выходные).
    /// </summary>
    public async Task<List<Forecast>> ForecastAsync(int? cinemaId, int days = 7)
    {
        var past = await SessionsWithLoadAsync(new Period(DateTime.Today.AddDays(-60), DateTime.Today.AddDays(-1), cinemaId));
        past = past.Where(s => s.Session.StartTime < DateTime.Now).ToList();
        var future = (await SessionsWithLoadAsync(new Period(DateTime.Today, DateTime.Today.AddDays(days), cinemaId)))
            .Where(s => s.Session.StartTime > DateTime.Now).OrderBy(s => s.Session.StartTime).ToList();
        double overall = past.Count == 0 ? 0.3 : past.Average(s => s.Load);
        var bySlot = past.GroupBy(s => Slot(s.Session.StartTime)).ToDictionary(g => g.Key, g => g.Average(s => s.Load));
        var byMovie = past.GroupBy(s => s.Session.MovieId).Where(g => g.Count() >= 2).ToDictionary(g => g.Key, g => g.Average(s => s.Load));
        return future.Select(f =>
        {
            var slot = Slot(f.Session.StartTime);
            double slotLoad = bySlot.GetValueOrDefault(slot, overall);
            double expected;
            string basis;
            if (byMovie.TryGetValue(f.Session.MovieId, out var ml))
            {
                expected = 0.6 * ml + 0.4 * slotLoad;
                basis = $"фильм в среднем {ml:P0}, слот «{slot}» {slotLoad:P0}";
            }
            else
            {
                expected = slotLoad;
                basis = $"новый фильм: средняя загрузка слота «{slot}» {slotLoad:P0}";
            }
            expected = Math.Clamp(Math.Max(expected, f.Load), 0, 1); // не меньше уже проданного
            return new Forecast(f.Session, f.Seats, f.Taken, expected, (int)Math.Round(expected * f.Seats), basis);
        }).ToList();
    }

    // ---------- рекомендации ----------

    public record Recommendation(Movie Movie, string Reason, double Score);

    /// <summary>Подбор фильмов по жанрам, которые посетитель смотрел чаще всего, и по рейтингу фильмов.</summary>
    public async Task<List<Recommendation>> RecommendAsync(int? userId, int take = 6)
    {
        var watched = userId == null ? new() : await db.Tickets.Where(t => t.Order.UserId == userId && t.Status == TicketStatus.Paid)
            .Select(t => new { t.Session.MovieId, t.Session.Movie.GenreId, Genre = t.Session.Movie.Genre.Name }).ToListAsync();
        var genreWeight = watched.GroupBy(w => w.GenreId).ToDictionary(g => g.Key, g => (Count: g.Select(x => x.MovieId).Distinct().Count(), Name: g.First().Genre));
        var seenMovies = watched.Select(w => w.MovieId).ToHashSet();
        var now = DateTime.Now;
        var candidates = await db.Movies.Include(m => m.Genre)
            .Where(m => m.RentalEnd >= DateTime.Today && m.Sessions.Any(s => !s.IsCancelled && s.StartTime > now)).ToListAsync();
        return candidates.Where(m => !seenMovies.Contains(m.Id)).Select(m =>
        {
            if (genreWeight.TryGetValue(m.GenreId, out var g))
                return new Recommendation(m, $"Вы смотрели {g.Count} {Fmt.Plural(g.Count, "фильм", "фильма", "фильмов")} жанра «{g.Name}»", g.Count * 3 + m.Rating);
            return new Recommendation(m, m.Rating >= 8 ? $"Высокий рейтинг: {m.Rating:0.0}" : "Сейчас в прокате", m.Rating);
        }).OrderByDescending(r => r.Score).Take(take).ToList();
    }

    // ---------- экспорт в Excel ----------

    public static byte[] ToExcel(string sheet, string title, IEnumerable<string> headers, IEnumerable<IEnumerable<object?>> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(sheet.Length > 31 ? sheet[..31] : sheet);
        ws.Cell(1, 1).Value = title;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = $"Сформирован: {DateTime.Now:dd.MM.yyyy HH:mm}";
        int c = 1;
        foreach (var h in headers)
        {
            var cell = ws.Cell(4, c++);
            cell.Value = h;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE6F5");
        }
        int r = 5;
        foreach (var row in rows)
        {
            c = 1;
            foreach (var v in row)
            {
                var cell = ws.Cell(r, c++);
                switch (v)
                {
                    case int i: cell.Value = i; break;
                    case double d: cell.Value = d; break;
                    case DateTime dt: cell.Value = dt; cell.Style.DateFormat.Format = "dd.MM.yyyy HH:mm"; break;
                    default: cell.Value = v?.ToString() ?? ""; break;
                }
            }
            r++;
        }
        ws.Range(4, 1, Math.Max(4, r - 1), Math.Max(1, c - 1)).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        ws.Range(4, 1, Math.Max(4, r - 1), Math.Max(1, c - 1)).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
