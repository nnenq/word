namespace CinemaNetwork.Services;

/// <summary>Поиск сеансов для афиши и расписания: цена «от», свободные места, загрузка зала, популярность фильмов.</summary>
public class CatalogService
{
    readonly AppDb db;
    public CatalogService(AppDb db) => this.db = db;

    public record SessionInfo(Session Session, int PriceFrom, int Free, int Seats, double Load)
    {
        public bool Closed => OrderService.SaleClosedReason(Session) != null;
    }

    public class Filter
    {
        public DateTime? Date { get; set; }
        public int Days { get; set; } = 1;
        public string? City { get; set; }
        public int? CinemaId { get; set; }
        public int? MovieId { get; set; }
        public int? GenreId { get; set; }
        public string? Format { get; set; }
        /// <summary>morning — до 12:00, day — 12–18, evening — после 18:00.</summary>
        public string? Time { get; set; }
        public bool IncludeStarted { get; set; }
    }

    public async Task<List<SessionInfo>> SessionsAsync(Filter f)
    {
        var from = (f.Date ?? DateTime.Today).Date;
        var to = from.AddDays(Math.Max(1, f.Days));
        var q = db.Sessions.Include(s => s.Movie).ThenInclude(m => m.Genre).Include(s => s.Hall).ThenInclude(h => h.Cinema)
            .Where(s => !s.IsCancelled && s.StartTime >= from && s.StartTime < to && s.Hall.Cinema.IsActive);
        if (!f.IncludeStarted) { var now = DateTime.Now; q = q.Where(s => s.StartTime > now); }
        if (!string.IsNullOrWhiteSpace(f.City)) q = q.Where(s => s.Hall.Cinema.City == f.City);
        if (f.CinemaId != null) q = q.Where(s => s.Hall.CinemaId == f.CinemaId);
        if (f.MovieId != null) q = q.Where(s => s.MovieId == f.MovieId);
        if (f.GenreId != null) q = q.Where(s => s.Movie.GenreId == f.GenreId);
        if (!string.IsNullOrWhiteSpace(f.Format)) q = q.Where(s => s.Format == f.Format);
        var list = await q.OrderBy(s => s.StartTime).ToListAsync();
        list = f.Time switch
        {
            "morning" => list.Where(s => s.StartTime.Hour < 12).ToList(),
            "day" => list.Where(s => s.StartTime.Hour >= 12 && s.StartTime.Hour < 18).ToList(),
            "evening" => list.Where(s => s.StartTime.Hour >= 18).ToList(),
            _ => list,
        };
        return await DecorateAsync(list);
    }

    public async Task<List<SessionInfo>> DecorateAsync(List<Session> list)
    {
        var ids = list.Select(s => s.Id).ToList();
        var taken = await db.Tickets.Where(t => ids.Contains(t.SessionId) && (t.Status == TicketStatus.Paid || t.Status == TicketStatus.Booked))
            .GroupBy(t => t.SessionId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var hallIds = list.Select(s => s.HallId).Distinct().ToList();
        var seats = await db.Seats.Where(s => hallIds.Contains(s.HallId) && !s.IsBroken)
            .GroupBy(s => s.HallId).Select(g => new { g.Key, N = g.Count(), MinPct = g.Min(x => x.Category.PricePercent) })
            .ToDictionaryAsync(x => x.Key, x => (x.N, x.MinPct));
        return list.Select(s =>
        {
            var (n, minPct) = seats.GetValueOrDefault(s.HallId, (0, 100));
            int t = taken.GetValueOrDefault(s.Id);
            double load = n == 0 ? 0 : (double)t / n;
            return new SessionInfo(s, PricingService.SeatPrice(s.BasePrice, minPct, s.StartTime, load), n - t, n, load);
        }).ToList();
    }

    /// <summary>Популярность фильмов: количество проданных билетов за последние 14 дней.</summary>
    public async Task<Dictionary<int, int>> PopularityAsync()
    {
        var since = DateTime.Today.AddDays(-14);
        return await db.Tickets.Where(t => t.Status == TicketStatus.Paid && t.Order.CreatedAt >= since)
            .GroupBy(t => t.Session.MovieId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
    }

    public Task<List<string>> CitiesAsync() => db.Cinemas.Where(c => c.IsActive).Select(c => c.City).Distinct().OrderBy(c => c).ToListAsync();

    /// <summary>Ссылка для встраивания трейлера YouTube (watch?v=…, youtu.be/…) или null.</summary>
    public static string? TrailerEmbed(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var u = url.Trim();
        string? id = null;
        if (u.Contains("youtube.com/watch") && u.Contains("v=")) id = u[(u.IndexOf("v=") + 2)..].Split('&')[0];
        else if (u.Contains("youtu.be/")) id = u[(u.IndexOf("youtu.be/") + 9)..].Split('?')[0];
        else if (u.Contains("youtube.com/embed/")) return u;
        return id != null && System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z0-9_-]{6,20}$") ? $"https://www.youtube.com/embed/{id}" : null;
    }
}
