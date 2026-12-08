using Microsoft.AspNetCore.Mvc;

namespace CinemaNetwork.Pages {

public class IndexModel : AppPage
{
    readonly AppDb db; readonly AnalyticsService analytics; readonly CatalogService catalog;
    public IndexModel(AppDb db, AnalyticsService analytics, CatalogService catalog) { this.db = db; this.analytics = analytics; this.catalog = catalog; }

    public List<Movie> Now { get; set; } = new();
    public List<Movie> Soon { get; set; } = new();
    public List<AnalyticsService.Recommendation> Recommended { get; set; } = new();
    public List<Cinema> Cinemas { get; set; } = new();
    public List<Promotion> Promotions { get; set; } = new();
    public List<CatalogService.SessionInfo> Nearest { get; set; } = new();

    public async Task OnGetAsync()
    {
        var pop = await catalog.PopularityAsync();
        var movies = await db.Movies.Include(m => m.Genre).Where(m => m.RentalEnd >= DateTime.Today).ToListAsync();
        Now = movies.Where(m => m.Status == MovieStatus.InRental).OrderByDescending(m => pop.GetValueOrDefault(m.Id)).ToList();
        Soon = movies.Where(m => m.Status == MovieStatus.Expected).OrderBy(m => m.RentalStart).ToList();
        if (User.Identity?.IsAuthenticated == true && !User.IsStaff()) Recommended = await analytics.RecommendAsync(User.UserId(), 6);
        Cinemas = await db.Cinemas.Include(c => c.Halls).Where(c => c.IsActive).OrderBy(c => c.Name).ToListAsync();
        Promotions = await db.Promotions.Include(p => p.Movie).Include(p => p.Cinema)
            .Where(p => p.IsActive && p.EndDate >= DateTime.Today && p.StartDate <= DateTime.Today.AddDays(7)).OrderByDescending(p => p.DiscountPercent).Take(4).ToListAsync();
        Nearest = (await catalog.SessionsAsync(new CatalogService.Filter { Date = DateTime.Today, Days = 2 })).Where(s => !s.Closed).Take(8).ToList();
    }
}

namespace Movies
{
    public class IndexModel : AppPage
    {
        readonly AppDb db; readonly CatalogService catalog;
        public IndexModel(AppDb db, CatalogService catalog) { this.db = db; this.catalog = catalog; }

        [BindProperty(SupportsGet = true)] public string? Q { get; set; }
        [BindProperty(SupportsGet = true)] public int? Genre { get; set; }
        [BindProperty(SupportsGet = true)] public string? Age { get; set; }
        [BindProperty(SupportsGet = true)] public string Status { get; set; } = "now";
        [BindProperty(SupportsGet = true)] public string Sort { get; set; } = "popular";
        [BindProperty(SupportsGet = true)] public double? MinRating { get; set; }
        public List<Genre> Genres { get; set; } = new();
        public List<Movie> Movies { get; set; } = new();
        public Dictionary<int, int> Popularity { get; set; } = new();

        public async Task OnGetAsync()
        {
            Genres = await db.Genres.OrderBy(g => g.Name).ToListAsync();
            Popularity = await catalog.PopularityAsync();
            var list = (await db.Movies.Include(m => m.Genre).ToListAsync()).AsEnumerable();
            list = Status switch
            {
                "now" => list.Where(m => m.Status == MovieStatus.InRental),
                "soon" => list.Where(m => m.Status == MovieStatus.Expected),
                "finished" => list.Where(m => m.Status == MovieStatus.Finished),
                _ => list,
            };
            if (Genre != null) list = list.Where(m => m.GenreId == Genre);
            if (!string.IsNullOrEmpty(Age))
            {
                int max = int.TryParse(Age.TrimEnd('+'), out var a) ? a : 99;
                list = list.Where(m => int.Parse(m.AgeRating.TrimEnd('+')) <= max);
            }
            if (MinRating != null) list = list.Where(m => m.Rating >= MinRating);
            list = list.Where(m => Search.Match(Q, m.Title, m.Director, m.Cast, m.Genre.Name, m.Country));
            Movies = (Sort switch
            {
                "rating" => list.OrderByDescending(m => m.Rating),
                "title" => list.OrderBy(m => m.Title),
                "new" => list.OrderByDescending(m => m.RentalStart),
                _ => list.OrderByDescending(m => Popularity.GetValueOrDefault(m.Id)).ThenByDescending(m => m.Rating),
            }).ToList();
        }
    }

    public class DetailsModel : AppPage
    {
        readonly AppDb db; readonly CatalogService catalog;
        public DetailsModel(AppDb db, CatalogService catalog) { this.db = db; this.catalog = catalog; }

        public Movie Movie { get; set; } = null!;
        [BindProperty(SupportsGet = true)] public DateTime? Date { get; set; }
        [BindProperty(SupportsGet = true)] public string? City { get; set; }
        public List<DateTime> Days { get; set; } = new();
        public List<string> Cities { get; set; } = new();
        public List<CatalogService.SessionInfo> Sessions { get; set; } = new();
        public string? Trailer { get; set; }
        public int SoldTotal { get; set; }

        public async Task<IActionResult> OnGetAsync(int id)
        {
            var m = await db.Movies.Include(x => x.Genre).FirstOrDefaultAsync(x => x.Id == id);
            if (m == null) return NotFound();
            Movie = m;
            Trailer = CatalogService.TrailerEmbed(m.TrailerUrl);
            var upcoming = await db.Sessions.Where(s => s.MovieId == id && !s.IsCancelled && s.StartTime > DateTime.Now)
                .Select(s => s.StartTime.Date).Distinct().OrderBy(d => d).Take(10).ToListAsync();
            Days = upcoming;
            Date ??= Days.FirstOrDefault(DateTime.Today);
            Cities = await catalog.CitiesAsync();
            Sessions = await catalog.SessionsAsync(new CatalogService.Filter { Date = Date, MovieId = id, City = City });
            SoldTotal = await db.Tickets.CountAsync(t => t.Session.MovieId == id && t.Status == TicketStatus.Paid);
            return Page();
        }
    }
}

namespace Cinemas
{
    public class IndexModel : AppPage
    {
        readonly AppDb db;
        public IndexModel(AppDb db) => this.db = db;
        [BindProperty(SupportsGet = true)] public string? City { get; set; }
        [BindProperty(SupportsGet = true)] public string? Q { get; set; }
        public List<string> Cities { get; set; } = new();
        public List<Cinema> Cinemas { get; set; } = new();
        public Dictionary<int, int> Today { get; set; } = new();

        public async Task OnGetAsync()
        {
            Cities = await db.Cinemas.Where(c => c.IsActive).Select(c => c.City).Distinct().OrderBy(c => c).ToListAsync();
            Cinemas = (await db.Cinemas.Include(c => c.Halls).ThenInclude(h => h.Seats).Where(c => c.IsActive).OrderBy(c => c.City).ThenBy(c => c.Name).ToListAsync())
                .Where(c => (string.IsNullOrEmpty(City) || c.City == City) && Search.Match(Q, c.Name, c.City, c.Address)).ToList();
            var now = DateTime.Now; var end = DateTime.Today.AddDays(1);
            Today = await db.Sessions.Where(s => !s.IsCancelled && s.StartTime > now && s.StartTime < end)
                .GroupBy(s => s.Hall.CinemaId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        }
    }

    public class DetailsModel : AppPage
    {
        readonly AppDb db; readonly CatalogService catalog;
        public DetailsModel(AppDb db, CatalogService catalog) { this.db = db; this.catalog = catalog; }
        public Cinema Cinema { get; set; } = null!;
        [BindProperty(SupportsGet = true)] public DateTime? Date { get; set; }
        public List<CatalogService.SessionInfo> Sessions { get; set; } = new();

        public async Task<IActionResult> OnGetAsync(int id)
        {
            var c = await db.Cinemas.Include(x => x.Halls).ThenInclude(h => h.Seats).ThenInclude(s => s.Category).FirstOrDefaultAsync(x => x.Id == id);
            if (c == null || !c.IsActive) return NotFound();
            Cinema = c;
            Date ??= DateTime.Today;
            Sessions = await catalog.SessionsAsync(new CatalogService.Filter { Date = Date, CinemaId = id });
            return Page();
        }
    }
}

public class ScheduleModel : AppPage
{
    readonly AppDb db; readonly CatalogService catalog;
    public ScheduleModel(AppDb db, CatalogService catalog) { this.db = db; this.catalog = catalog; }

    [BindProperty(SupportsGet = true)] public DateTime? Date { get; set; }
    [BindProperty(SupportsGet = true)] public string? City { get; set; }
    [BindProperty(SupportsGet = true)] public int? Cinema { get; set; }
    [BindProperty(SupportsGet = true)] public int? Movie { get; set; }
    [BindProperty(SupportsGet = true)] public int? Genre { get; set; }
    [BindProperty(SupportsGet = true)] public string? Format { get; set; }
    [BindProperty(SupportsGet = true)] public string? Time { get; set; }
    [BindProperty(SupportsGet = true)] public string Sort { get; set; } = "time";
    public List<string> Cities { get; set; } = new();
    public List<Cinema> CinemaList { get; set; } = new();
    public List<Movie> MovieList { get; set; } = new();
    public List<Genre> Genres { get; set; } = new();
    public List<CatalogService.SessionInfo> Sessions { get; set; } = new();

    public async Task OnGetAsync()
    {
        Date ??= DateTime.Today;
        Cities = await catalog.CitiesAsync();
        CinemaList = await db.Cinemas.Where(c => c.IsActive && (City == null || c.City == City)).OrderBy(c => c.Name).ToListAsync();
        MovieList = await db.Movies.Where(m => m.Sessions.Any(s => s.StartTime > DateTime.Now && !s.IsCancelled)).OrderBy(m => m.Title).ToListAsync();
        Genres = await db.Genres.OrderBy(g => g.Name).ToListAsync();
        var list = await catalog.SessionsAsync(new CatalogService.Filter { Date = Date, City = City, CinemaId = Cinema, MovieId = Movie, GenreId = Genre, Format = Format, Time = Time });
        var pop = await catalog.PopularityAsync();
        Sessions = (Sort switch
        {
            "price" => list.OrderBy(s => s.PriceFrom).ThenBy(s => s.Session.StartTime),
            "popular" => list.OrderByDescending(s => pop.GetValueOrDefault(s.Session.MovieId)).ThenBy(s => s.Session.StartTime),
            _ => list.OrderBy(s => s.Session.StartTime),
        }).ToList();
    }
}

public class PromotionsModel : AppPage
{
    readonly AppDb db;
    public PromotionsModel(AppDb db) => this.db = db;
    public List<Promotion> Items { get; set; } = new();
    public List<Session> Events { get; set; } = new();
    public async Task OnGetAsync()
    {
        Items = await db.Promotions.Include(p => p.Movie).Include(p => p.Cinema)
            .Where(p => p.IsActive && p.EndDate >= DateTime.Today).OrderByDescending(p => p.DiscountPercent).ToListAsync();
        Events = await db.Sessions.Include(s => s.Movie).Include(s => s.Hall).ThenInclude(h => h.Cinema)
            .Where(s => s.EventTitle != null && !s.IsCancelled && s.StartTime > DateTime.Now).OrderBy(s => s.StartTime).ToListAsync();
    }
}

public class SearchModel : AppPage
{
    readonly AppDb db; readonly CatalogService catalog;
    public SearchModel(AppDb db, CatalogService catalog) { this.db = db; this.catalog = catalog; }
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    public List<Movie> Movies { get; set; } = new();
    public List<Cinema> Cinemas { get; set; } = new();
    public List<CatalogService.SessionInfo> Sessions { get; set; } = new();

    public async Task OnGetAsync()
    {
        if (string.IsNullOrWhiteSpace(Q)) return;
        Movies = (await db.Movies.Include(m => m.Genre).Where(m => m.RentalEnd >= DateTime.Today.AddDays(-30)).ToListAsync())
            .Where(m => Search.Match(Q, m.Title, m.Director, m.Cast, m.Genre.Name)).ToList();
        Cinemas = (await db.Cinemas.Where(c => c.IsActive).ToListAsync()).Where(c => Search.Match(Q, c.Name, c.City, c.Address)).ToList();
        var all = await catalog.SessionsAsync(new CatalogService.Filter { Date = DateTime.Today, Days = 7 });
        Sessions = all.Where(s => Search.Match(Q, s.Session.Movie.Title, s.Session.Hall.Cinema.Name, s.Session.Hall.Cinema.City, s.Session.EventTitle)).Take(30).ToList();
    }
}
}
