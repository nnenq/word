using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CinemaNetwork.Pages.Manage;

// ===================== Кинотеатры сети =====================

[Authorize(Policy = "NetAdmin")]
public class CinemasModel : AppPage
{
    readonly AppDb db;
    public CinemasModel(AppDb db) => this.db = db;
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    public List<Cinema> Items { get; set; } = new();
    public async Task OnGetAsync() =>
        Items = (await db.Cinemas.Include(c => c.Halls).OrderBy(c => c.City).ThenBy(c => c.Name).ToListAsync())
            .Where(c => Search.Match(Q, c.Name, c.City, c.Address)).ToList();
}

[Authorize(Policy = "NetAdmin")]
public class CinemaEditModel : AppPage
{
    readonly AppDb db; readonly UploadService uploads; readonly AuditService audit;
    public CinemaEditModel(AppDb db, UploadService uploads, AuditService audit) { this.db = db; this.uploads = uploads; this.audit = audit; }

    public class Input
    {
        [Required(ErrorMessage = "Введите название"), StringLength(80)] public string Name { get; set; } = "";
        [Required(ErrorMessage = "Введите город"), StringLength(60)] public string City { get; set; } = "";
        [Required(ErrorMessage = "Введите адрес"), StringLength(150)] public string Address { get; set; } = "";
        [Required(ErrorMessage = "Введите телефон"), RegularExpression(@"^\+?[0-9 ()\-]{6,30}$", ErrorMessage = "Неверный формат телефона")] public string Phone { get; set; } = "";
        [Required(ErrorMessage = "Введите e-mail"), EmailAddress(ErrorMessage = "Неверный e-mail")] public string Email { get; set; } = "";
        public TimeSpan OpensAt { get; set; } = new(9, 0, 0);
        public TimeSpan ClosesAt { get; set; } = new(23, 59, 0);
        [StringLength(1000)] public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
    }
    [BindProperty] public Input Form { get; set; } = new();
    [BindProperty] public IFormFile? Photo { get; set; }
    public Cinema? Existing { get; set; }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (id == null) return Page();
        Existing = await db.Cinemas.FindAsync(id);
        if (Existing == null) return NotFound();
        Form = new Input { Name = Existing.Name, City = Existing.City, Address = Existing.Address, Phone = Existing.Phone, Email = Existing.Email,
            OpensAt = Existing.OpensAt, ClosesAt = Existing.ClosesAt, Description = Existing.Description, IsActive = Existing.IsActive };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        Existing = id == null ? null : await db.Cinemas.FindAsync(id);
        if (id != null && Existing == null) return NotFound();
        if ((await db.Cinemas.Where(c => c.Id != (id ?? 0)).Select(c => c.Name).ToListAsync()).Any(n => Same(n, Form.Name)))
            ModelState.AddModelError("Form.Name", "Кинотеатр с таким названием уже есть");
        if (Form.ClosesAt <= Form.OpensAt) ModelState.AddModelError("Form.ClosesAt", "Время закрытия должно быть позже открытия");
        var (url, upErr) = await uploads.SaveImageAsync(Photo, "cinema");
        if (upErr != null) ModelState.AddModelError(nameof(Photo), upErr);
        if (!ModelState.IsValid) return Page();
        var c = Existing ?? new Cinema();
        c.Name = Form.Name.Trim(); c.City = Form.City.Trim(); c.Address = Form.Address.Trim(); c.Phone = Form.Phone.Trim(); c.Email = Form.Email.Trim();
        c.OpensAt = Form.OpensAt; c.ClosesAt = Form.ClosesAt; c.Description = Form.Description?.Trim() ?? ""; c.IsActive = Form.IsActive;
        if (url != null) c.Photo = url;
        if (Existing == null) db.Cinemas.Add(c);
        await db.SaveChangesAsync();
        await audit.LogAsync(Existing == null ? "Добавлен кинотеатр" : "Изменён кинотеатр", $"{c.Name}, {c.City}", c.Id);
        Success($"Кинотеатр «{c.Name}» сохранён.");
        return Redirect("/Manage/Cinemas");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var c = await db.Cinemas.Include(x => x.Halls).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (c.Halls.Count > 0 || await db.Users.AnyAsync(u => u.CinemaId == id))
        {
            Error("Нельзя удалить кинотеатр, у которого есть залы или сотрудники. Его можно отключить (снять отметку «Работает»).");
            return Redirect($"/Manage/CinemaEdit/{id}");
        }
        db.Cinemas.Remove(c);
        await db.SaveChangesAsync();
        await audit.LogAsync("Удалён кинотеатр", c.Name);
        Success("Кинотеатр удалён.");
        return Redirect("/Manage/Cinemas");
    }
}

// ===================== Залы и схема мест =====================

[Authorize(Policy = "CinemaManage")]
public class HallsModel : AppPage
{
    readonly AppDb db;
    public HallsModel(AppDb db) => this.db = db;
    public List<Hall> Items { get; set; } = new();
    public Dictionary<int, int> OpenRequests { get; set; } = new();
    public async Task OnGetAsync()
    {
        Items = await db.Halls.Include(h => h.Cinema).Include(h => h.Seats).ThenInclude(s => s.Category)
            .Where(h => Scope == null || h.CinemaId == Scope).OrderBy(h => h.Cinema.Name).ThenBy(h => h.Name).ToListAsync();
        OpenRequests = await db.MaintenanceRequests.Where(r => r.Status != MaintenanceStatus.Done)
            .GroupBy(r => r.HallId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
    }
}

[Authorize(Policy = "CinemaManage")]
public class HallEditModel : AppPage
{
    readonly AppDb db; readonly AuditService audit;
    public HallEditModel(AppDb db, AuditService audit) { this.db = db; this.audit = audit; }

    public class Input
    {
        public int CinemaId { get; set; }
        [Required(ErrorMessage = "Введите название зала"), StringLength(50)] public string Name { get; set; } = "";
        [Range(1, 30, ErrorMessage = "Рядов: от 1 до 30")] public int Rows { get; set; } = 8;
        [Range(1, 40, ErrorMessage = "Мест в ряду: от 1 до 40")] public int SeatsPerRow { get; set; } = 12;
        public List<string> Formats { get; set; } = new();
        [StringLength(300)] public string? Equipment { get; set; }
        public bool IsActive { get; set; } = true;
    }
    [BindProperty] public Input Form { get; set; } = new();
    /// <summary>Схема мест из редактора: [{k:"ряд-место", c:категория, b:неисправно}].</summary>
    [BindProperty] public string? SeatsJson { get; set; }
    public Hall? Existing { get; set; }
    public List<Cinema> Cinemas { get; set; } = new();
    public List<SeatCategory> Categories { get; set; } = new();
    public bool HasFutureTickets { get; set; }

    async Task LoadAsync(int? id)
    {
        Cinemas = await db.Cinemas.Where(c => Scope == null || c.Id == Scope).OrderBy(c => c.Name).ToListAsync();
        Categories = await db.SeatCategories.OrderBy(c => c.PricePercent).ToListAsync();
        if (id != null)
        {
            Existing = await db.Halls.Include(h => h.Seats).ThenInclude(s => s.Category).Include(h => h.Cinema).FirstOrDefaultAsync(h => h.Id == id);
            if (Existing != null)
                HasFutureTickets = await db.Tickets.AnyAsync(t => t.Session.HallId == id && t.Session.StartTime > DateTime.Now
                                                                   && (t.Status == TicketStatus.Paid || t.Status == TicketStatus.Booked));
        }
    }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        await LoadAsync(id);
        if (id != null && (Existing == null || !CanAccessCinema(Existing.CinemaId))) return NotFound();
        if (Existing != null)
            Form = new Input { CinemaId = Existing.CinemaId, Name = Existing.Name, Rows = Existing.Rows, SeatsPerRow = Existing.SeatsPerRow,
                Formats = Existing.Formats.Split(',').ToList(), Equipment = Existing.Equipment, IsActive = Existing.IsActive };
        else { Form.CinemaId = Scope ?? Cinemas.FirstOrDefault()?.Id ?? 0; Form.Formats = new() { "2D" }; }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        await LoadAsync(id);
        if (id != null && (Existing == null || !CanAccessCinema(Existing.CinemaId))) return NotFound();
        if (!CanAccessCinema(Form.CinemaId) || !Cinemas.Any(c => c.Id == Form.CinemaId)) ModelState.AddModelError("Form.CinemaId", "Выберите кинотеатр");
        Form.Formats = Form.Formats.Where(Movie.AllFormats.Contains).Distinct().ToList();
        if (Form.Formats.Count == 0) ModelState.AddModelError("Form.Formats", "Отметьте хотя бы один формат");
        if ((await db.Halls.Where(h => h.Id != (id ?? 0) && h.CinemaId == Form.CinemaId).Select(h => h.Name).ToListAsync()).Any(n => Same(n, Form.Name)))
            ModelState.AddModelError("Form.Name", "В этом кинотеатре уже есть зал с таким названием");
        bool sizeChanged = Existing != null && (Existing.Rows != Form.Rows || Existing.SeatsPerRow != Form.SeatsPerRow);
        bool shrinks = Existing != null && (Form.Rows < Existing.Rows || Form.SeatsPerRow < Existing.SeatsPerRow);
        if (shrinks && HasFutureTickets) ModelState.AddModelError("Form.Rows", "Нельзя уменьшить зал, пока на будущие сеансы проданы или забронированы билеты. Добавлять ряды и места можно.");
        if (!ModelState.IsValid) return Page();

        using var tx = await db.Database.BeginTransactionAsync();
        var h = Existing ?? new Hall();
        h.CinemaId = Form.CinemaId; h.Name = Form.Name.Trim(); h.Rows = Form.Rows; h.SeatsPerRow = Form.SeatsPerRow;
        h.Formats = string.Join(",", Movie.AllFormats.Where(Form.Formats.Contains)); h.Equipment = Form.Equipment?.Trim() ?? ""; h.IsActive = Form.IsActive;
        if (Existing == null) db.Halls.Add(h);
        await db.SaveChangesAsync();

        // Места: при создании или изменении размера схема строится заново (категории существующих мест сохраняются)
        var cats = Categories.ToArray();
        var old = h.Seats.ToDictionary(s => (s.Row, s.Number));
        // Схема всегда приводится к размеру зала: лишние места удаляются, недостающие добавляются
        // (так же исправляются залы, у которых размер и места когда-то разошлись)
        bool seatsMismatch = h.Seats.Count != h.Rows * h.SeatsPerRow || h.Seats.Any(s => s.Row > h.Rows || s.Number > h.SeatsPerRow);
        if (Existing == null || sizeChanged || seatsMismatch)
        {
            var extra = h.Seats.Where(s => s.Row > h.Rows || s.Number > h.SeatsPerRow).ToList();
            if (extra.Count > 0 && HasFutureTickets)
            {
                await tx.RollbackAsync();
                ModelState.AddModelError("Form.Rows", "Нельзя уменьшить зал, пока на будущие сеансы проданы или забронированы билеты.");
                return Page();
            }
            db.Seats.RemoveRange(extra);
            foreach (var s in Seed.BuildSeats(h, new[] { cats.First(c => c.Code == "STD"), cats.First(c => c.Code == "CMF"), cats.First(c => c.Code == "VIP") }))
                if (!old.ContainsKey((s.Row, s.Number))) db.Seats.Add(s);
            await db.SaveChangesAsync();
        }
        if (Existing != null && !string.IsNullOrEmpty(SeatsJson))
        {
            var items = JsonSerializer.Deserialize<List<SeatEdit>>(SeatsJson) ?? new();
            foreach (var e in items.Where(x => !string.IsNullOrEmpty(x.k)))
            {
                var p = e.k.Split('-');
                if (p.Length == 2 && int.TryParse(p[0], out var r) && int.TryParse(p[1], out var n) && old.TryGetValue((r, n), out var seat) && cats.Any(c => c.Id == e.c))
                {
                    seat.SeatCategoryId = e.c;
                    seat.IsBroken = e.b;
                }
            }
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        await audit.LogAsync(Existing == null ? "Добавлен зал" : "Изменён зал", $"{h.Name}: {h.Rows}×{h.SeatsPerRow}, {h.Formats}, {(h.IsActive ? "работает" : "выключен")}", h.CinemaId);
        Success($"Зал «{h.Name}» сохранён.");
        return Redirect(Existing == null ? $"/Manage/HallEdit/{h.Id}" : "/Manage/Halls");
    }

    public record SeatEdit(string k, int c, bool b);
}

// ===================== Фильмы =====================

[Authorize(Policy = "Schedule")]
public class MoviesModel : AppPage
{
    readonly AppDb db; readonly AuditService audit;
    public MoviesModel(AppDb db, AuditService audit) { this.db = db; this.audit = audit; }
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }
    public List<Movie> Items { get; set; } = new();
    public List<Genre> Genres { get; set; } = new();
    public Dictionary<int, int> SessionCounts { get; set; } = new();
    [BindProperty] public string? NewGenre { get; set; }

    public async Task OnGetAsync()
    {
        Genres = await db.Genres.Include(g => g.Movies).OrderBy(g => g.Name).ToListAsync();
        var list = (await db.Movies.Include(m => m.Genre).OrderByDescending(m => m.RentalStart).ToListAsync())
            .Where(m => Search.Match(Q, m.Title, m.Director, m.Cast, m.Genre.Name));
        if (Enum.TryParse<MovieStatus>(Status, out var st)) list = list.Where(m => m.Status == st);
        Items = list.ToList();
        SessionCounts = await db.Sessions.Where(s => !s.IsCancelled && s.StartTime > DateTime.Now)
            .GroupBy(s => s.MovieId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
    }

    public async Task<IActionResult> OnPostGenreAsync()
    {
        var name = (NewGenre ?? "").Trim();
        if (name.Length < 2 || name.Length > 50) Error("Название жанра: от 2 до 50 символов.");
        else if ((await db.Genres.Select(g => g.Name).ToListAsync()).Any(n => Same(n, name))) Error("Такой жанр уже есть.");
        else
        {
            db.Genres.Add(new Genre { Name = name });
            await db.SaveChangesAsync();
            await audit.LogAsync("Добавлен жанр", name);
            Success($"Жанр «{name}» добавлен.");
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteGenreAsync(int id)
    {
        var g = await db.Genres.Include(x => x.Movies).FirstOrDefaultAsync(x => x.Id == id);
        if (g == null) return NotFound();
        if (g.Movies.Count > 0) Error("Нельзя удалить жанр, у которого есть фильмы.");
        else { db.Genres.Remove(g); await db.SaveChangesAsync(); Success("Жанр удалён."); }
        return RedirectToPage();
    }
}

[Authorize(Policy = "Schedule")]
public class MovieEditModel : AppPage
{
    readonly AppDb db; readonly UploadService uploads; readonly AuditService audit; readonly NotificationService notify;
    public MovieEditModel(AppDb db, UploadService uploads, AuditService audit, NotificationService notify) { this.db = db; this.uploads = uploads; this.audit = audit; this.notify = notify; }

    public class Input
    {
        [Required(ErrorMessage = "Введите название"), StringLength(120)] public string Title { get; set; } = "";
        [Range(1, int.MaxValue, ErrorMessage = "Выберите жанр")] public int GenreId { get; set; }
        [Required(ErrorMessage = "Укажите режиссёра"), StringLength(100)] public string Director { get; set; } = "";
        [StringLength(400)] public string? Cast { get; set; }
        [StringLength(60)] public string? Country { get; set; }
        [Range(1900, 2100, ErrorMessage = "Год: от 1900 до 2100")] public int Year { get; set; } = DateTime.Today.Year;
        [Range(30, 400, ErrorMessage = "Длительность: от 30 до 400 минут")] public int DurationMin { get; set; } = 110;
        [Required] public string AgeRating { get; set; } = "12+";
        [StringLength(2000)] public string? Description { get; set; }
        [Url(ErrorMessage = "Неверная ссылка"), StringLength(300)] public string? TrailerUrl { get; set; }
        public List<string> Formats { get; set; } = new();
        [Range(0, 10, ErrorMessage = "Рейтинг: от 0 до 10")] public double Rating { get; set; }
        [DataType(DataType.Date)] public DateTime RentalStart { get; set; } = DateTime.Today;
        [DataType(DataType.Date)] public DateTime RentalEnd { get; set; } = DateTime.Today.AddDays(28);
    }
    [BindProperty] public Input Form { get; set; } = new();
    [BindProperty] public IFormFile? Poster { get; set; }
    public Movie? Existing { get; set; }
    public List<Genre> Genres { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        Genres = await db.Genres.OrderBy(g => g.Name).ToListAsync();
        if (id == null) { Form.Formats = new() { "2D" }; return Page(); }
        Existing = await db.Movies.FindAsync(id);
        if (Existing == null) return NotFound();
        var m = Existing;
        Form = new Input { Title = m.Title, GenreId = m.GenreId, Director = m.Director, Cast = m.Cast, Country = m.Country, Year = m.Year, DurationMin = m.DurationMin,
            AgeRating = m.AgeRating, Description = m.Description, TrailerUrl = m.TrailerUrl, Formats = m.Formats.Split(',').ToList(), Rating = m.Rating,
            RentalStart = m.RentalStart, RentalEnd = m.RentalEnd };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        Genres = await db.Genres.OrderBy(g => g.Name).ToListAsync();
        Existing = id == null ? null : await db.Movies.FindAsync(id);
        if (id != null && Existing == null) return NotFound();
        if (!Movie.AgeRatings.Contains(Form.AgeRating)) ModelState.AddModelError("Form.AgeRating", "Выберите возрастное ограничение");
        Form.Formats = Form.Formats.Where(Movie.AllFormats.Contains).Distinct().ToList();
        if (Form.Formats.Count == 0) ModelState.AddModelError("Form.Formats", "Отметьте хотя бы один формат");
        if (Form.RentalEnd < Form.RentalStart) ModelState.AddModelError("Form.RentalEnd", "Окончание проката раньше начала");
        if ((await db.Movies.Where(m => m.Id != (id ?? 0) && m.Year == Form.Year).Select(m => m.Title).ToListAsync()).Any(n => Same(n, Form.Title)))
            ModelState.AddModelError("Form.Title", "Фильм с таким названием и годом уже есть в каталоге");
        if (Existing != null && Form.DurationMin != Existing.DurationMin && await db.Sessions.AnyAsync(s => s.MovieId == id && s.StartTime > DateTime.Now && !s.IsCancelled))
            ModelState.AddModelError("Form.DurationMin", "Длительность нельзя менять, пока у фильма есть будущие сеансы (поменяется расписание залов).");
        var (url, upErr) = await uploads.SaveImageAsync(Poster, "poster");
        if (upErr != null) ModelState.AddModelError(nameof(Poster), upErr);
        if (!ModelState.IsValid) return Page();
        var m = Existing ?? new Movie();
        m.Title = Form.Title.Trim(); m.GenreId = Form.GenreId; m.Director = Form.Director.Trim(); m.Cast = Form.Cast?.Trim() ?? ""; m.Country = Form.Country?.Trim() ?? "";
        m.Year = Form.Year; m.DurationMin = Form.DurationMin; m.AgeRating = Form.AgeRating; m.Description = Form.Description?.Trim() ?? "";
        m.TrailerUrl = string.IsNullOrWhiteSpace(Form.TrailerUrl) ? null : Form.TrailerUrl.Trim(); m.Formats = string.Join(",", Movie.AllFormats.Where(Form.Formats.Contains));
        m.Rating = Math.Round(Form.Rating, 1); m.RentalStart = Form.RentalStart.Date; m.RentalEnd = Form.RentalEnd.Date;
        if (url != null) m.Poster = url;
        if (Existing == null) db.Movies.Add(m);
        await db.SaveChangesAsync();
        if (Existing == null)
        {
            // Уведомляем посетителей, которые смотрели фильмы этого жанра
            var fans = await db.Tickets.Where(t => t.Status == TicketStatus.Paid && t.Session.Movie.GenreId == m.GenreId && t.Order.UserId != null)
                .Select(t => t.Order.UserId!.Value).Distinct().ToListAsync();
            var genre = Genres.First(g => g.Id == m.GenreId).Name;
            var sent = await notify.BroadcastAsync($"Новый фильм: «{m.Title}»", $"Новинка в жанре «{genre}», который вам нравится. В прокате с {m.RentalStart:dd.MM.yyyy}.", $"/Movies/Details/{m.Id}", fans);
            Success($"Фильм «{m.Title}» добавлен. Уведомления отправлены {sent} посетителям, которые любят жанр «{genre}».");
        }
        else Success($"Фильм «{m.Title}» сохранён.");
        await audit.LogAsync(Existing == null ? "Добавлен фильм" : "Изменён фильм", $"{m.Title} ({m.Year}), прокат {m.RentalStart:dd.MM} – {m.RentalEnd:dd.MM}");
        return Redirect("/Manage/Movies");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var m = await db.Movies.FindAsync(id);
        if (m == null) return NotFound();
        if (await db.Sessions.AnyAsync(s => s.MovieId == id))
        {
            Error("Нельзя удалить фильм, у которого есть сеансы (история продаж сохраняется). Завершите прокат, изменив дату окончания.");
            return Redirect($"/Manage/MovieEdit/{id}");
        }
        db.Movies.Remove(m);
        await db.SaveChangesAsync();
        await audit.LogAsync("Удалён фильм", m.Title);
        Success("Фильм удалён.");
        return Redirect("/Manage/Movies");
    }
}

// ===================== Сеансы =====================

[Authorize(Policy = "Schedule")]
public class SessionsModel : AppPage
{
    readonly AppDb db; readonly CatalogService catalog;
    public SessionsModel(AppDb db, CatalogService catalog) { this.db = db; this.catalog = catalog; }
    [BindProperty(SupportsGet = true)] public DateTime? Date { get; set; }
    [BindProperty(SupportsGet = true)] public int? Cinema { get; set; }
    [BindProperty(SupportsGet = true)] public int? Movie { get; set; }
    [BindProperty(SupportsGet = true)] public bool ShowCancelled { get; set; }
    public List<Cinema> Cinemas { get; set; } = new();
    public List<Movie> Movies { get; set; } = new();
    public List<CatalogService.SessionInfo> Items { get; set; } = new();
    public List<Hall> Halls { get; set; } = new();

    public async Task OnGetAsync()
    {
        Date ??= DateTime.Today;
        Cinemas = await db.Cinemas.Where(c => Scope == null || c.Id == Scope).OrderBy(c => c.Name).ToListAsync();
        var cinema = Scope ?? Cinema;
        Movies = await db.Movies.Where(m => m.RentalEnd >= DateTime.Today.AddDays(-30)).OrderBy(m => m.Title).ToListAsync();
        var q = db.Sessions.Include(s => s.Movie).Include(s => s.Hall).ThenInclude(h => h.Cinema)
            .Where(s => s.StartTime >= Date.Value.Date && s.StartTime < Date.Value.Date.AddDays(1));
        if (cinema != null) q = q.Where(s => s.Hall.CinemaId == cinema);
        if (Movie != null) q = q.Where(s => s.MovieId == Movie);
        if (!ShowCancelled) q = q.Where(s => !s.IsCancelled);
        Items = await catalog.DecorateAsync(await q.OrderBy(s => s.Hall.Cinema.Name).ThenBy(s => s.Hall.Name).ThenBy(s => s.StartTime).ToListAsync());
        Halls = await db.Halls.Include(h => h.Cinema).Where(h => cinema == null || h.CinemaId == cinema).OrderBy(h => h.Cinema.Name).ThenBy(h => h.Name).ToListAsync();
    }
}

[Authorize(Policy = "Schedule")]
public class SessionEditModel : AppPage
{
    readonly AppDb db; readonly ScheduleService schedule; readonly OrderService orders; readonly AuditService audit; readonly NotificationService notify;
    public SessionEditModel(AppDb db, ScheduleService schedule, OrderService orders, AuditService audit, NotificationService notify)
    { this.db = db; this.schedule = schedule; this.orders = orders; this.audit = audit; this.notify = notify; }

    public class Input
    {
        [Range(1, int.MaxValue, ErrorMessage = "Выберите фильм")] public int MovieId { get; set; }
        [Range(1, int.MaxValue, ErrorMessage = "Выберите зал")] public int HallId { get; set; }
        [DataType(DataType.Date)] public DateTime Date { get; set; } = DateTime.Today.AddDays(1);
        /// <summary>Время начала; для серии — несколько через запятую: 10:00, 13:30, 19:00.</summary>
        [Required(ErrorMessage = "Укажите время начала")] public string Times { get; set; } = "19:00";
        /// <summary>Для серии сеансов: последний день (включительно).</summary>
        [DataType(DataType.Date)] public DateTime? DateTo { get; set; }
        [Required] public string Format { get; set; } = "2D";
        [Range(50, 5000, ErrorMessage = "Базовая цена: от 50 до 5000 руб.")] public int BasePrice { get; set; } = 150;
        [StringLength(100)] public string? EventTitle { get; set; }
    }
    [BindProperty] public Input Form { get; set; } = new();
    [BindProperty] public string? CancelReason { get; set; }
    public Session? Existing { get; set; }
    public int TicketsSold { get; set; }
    public List<Movie> Movies { get; set; } = new();
    public List<Hall> Halls { get; set; } = new();
    public List<string> Created { get; set; } = new();

    async Task LoadAsync(int? id)
    {
        Movies = await db.Movies.Where(m => m.RentalEnd >= DateTime.Today).OrderBy(m => m.Title).ToListAsync();
        Halls = await db.Halls.Include(h => h.Cinema).Where(h => h.IsActive && (Scope == null || h.CinemaId == Scope)).OrderBy(h => h.Cinema.Name).ThenBy(h => h.Name).ToListAsync();
        if (id != null)
        {
            Existing = await db.Sessions.Include(s => s.Movie).Include(s => s.Hall).ThenInclude(h => h.Cinema).FirstOrDefaultAsync(s => s.Id == id);
            if (Existing != null)
            {
                TicketsSold = await db.Tickets.CountAsync(t => t.SessionId == id && (t.Status == TicketStatus.Paid || t.Status == TicketStatus.Booked));
                if (!Movies.Any(m => m.Id == Existing.MovieId)) Movies.Insert(0, Existing.Movie);
                if (!Halls.Any(h => h.Id == Existing.HallId)) Halls.Insert(0, Existing.Hall);
            }
        }
    }

    public async Task<IActionResult> OnGetAsync(int? id, int? hall, DateTime? date, int? movie)
    {
        await LoadAsync(id);
        if (id != null && (Existing == null || !CanAccessCinema(Existing.Hall.CinemaId))) return NotFound();
        if (Existing != null)
            Form = new Input { MovieId = Existing.MovieId, HallId = Existing.HallId, Date = Existing.StartTime.Date, Times = Existing.StartTime.ToString("HH:mm"),
                Format = Existing.Format, BasePrice = Existing.BasePrice, EventTitle = Existing.EventTitle };
        else
        {
            if (hall != null) Form.HallId = hall.Value;
            if (date != null) Form.Date = date.Value;
            if (movie != null) Form.MovieId = movie.Value;
            var h = Halls.FirstOrDefault(x => x.Id == Form.HallId);
            if (h != null) Form.Times = (await schedule.NextFreeAsync(h, Form.Date)).ToString("HH:mm");
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        await LoadAsync(id);
        if (id != null && (Existing == null || !CanAccessCinema(Existing.Hall.CinemaId))) return NotFound();
        if (!ModelState.IsValid) return Page();
        var movie = await db.Movies.FindAsync(Form.MovieId);
        var hall = Halls.FirstOrDefault(h => h.Id == Form.HallId);
        if (movie == null || hall == null || !CanAccessCinema(hall.CinemaId)) { ModelState.AddModelError("", "Выберите фильм и зал."); return Page(); }
        var times = new List<TimeSpan>();
        foreach (var part in Form.Times.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            if (TimeSpan.TryParse(part, out var t) && t >= TimeSpan.Zero && t < TimeSpan.FromDays(1)) times.Add(t);
            else { ModelState.AddModelError("Form.Times", $"Неверное время «{part}». Пример: 10:00, 13:30, 19:00"); return Page(); }
        if (times.Count == 0) { ModelState.AddModelError("Form.Times", "Укажите время начала"); return Page(); }

        if (Existing != null)
        {
            var start = Form.Date.Date + times[0];
            if (TicketsSold > 0 && (Existing.MovieId != Form.MovieId || Existing.HallId != Form.HallId || Existing.Format != Form.Format))
            { ModelState.AddModelError("", "На сеанс уже проданы билеты: фильм, зал и формат менять нельзя. Можно перенести время или отменить сеанс."); return Page(); }
            if (start <= DateTime.Now) { ModelState.AddModelError("Form.Times", "Нельзя перенести сеанс в прошлое."); return Page(); }
            var err = await schedule.ValidateAsync(Existing.Id, movie, hall, start, Form.Format, Form.BasePrice);
            if (err != null) { ModelState.AddModelError("", err); return Page(); }
            bool moved = Existing.StartTime != start;
            var oldStart = Existing.StartTime;
            Existing.MovieId = Form.MovieId; Existing.HallId = Form.HallId; Existing.StartTime = start; Existing.Format = Form.Format;
            Existing.BasePrice = Form.BasePrice; Existing.EventTitle = string.IsNullOrWhiteSpace(Form.EventTitle) ? null : Form.EventTitle.Trim();
            await db.SaveChangesAsync();
            if (moved)
            {
                // Уведомление владельцам билетов о переносе сеанса
                var holders = await db.Orders.Where(o => o.SessionId == Existing.Id && o.UserId != null && (o.Status == OrderStatus.Paid || o.Status == OrderStatus.Booked))
                    .Select(o => o.UserId!.Value).Distinct().ToListAsync();
                foreach (var u in holders)
                    notify.Add(u, "Сеанс перенесён", $"Сеанс «{movie.Title}» перенесён с {oldStart:dd.MM HH:mm} на {start:dd.MM HH:mm}. Ваши билеты действительны; если время не подходит — билет можно вернуть.", "/Cabinet");
                await db.SaveChangesAsync();
                Success($"Сеанс перенесён на {start:dd.MM HH:mm}. Уведомлено посетителей: {holders.Count}.");
            }
            else Success("Сеанс сохранён.");
            await audit.LogAsync("Изменён сеанс", $"{movie.Title}, {hall.Name}, {start:dd.MM.yyyy HH:mm}, {Form.Format}, {Form.BasePrice} руб.", hall.CinemaId);
            return Redirect($"/Manage/Sessions?Date={start:yyyy-MM-dd}");
        }

        // Создание: один сеанс или серия на несколько дней и времён
        var dateTo = Form.DateTo is DateTime dt && dt.Date >= Form.Date.Date ? dt.Date : Form.Date.Date;
        if ((dateTo - Form.Date.Date).TotalDays > 31) { ModelState.AddModelError("Form.DateTo", "Серию можно создать не больше чем на 31 день."); return Page(); }
        var errors = new List<string>();
        int created = 0;
        for (var d = Form.Date.Date; d <= dateTo; d = d.AddDays(1))
            foreach (var t in times.OrderBy(x => x))
            {
                var start = d + t;
                if (start <= DateTime.Now) { errors.Add($"{start:dd.MM HH:mm}: время уже прошло"); continue; }
                var err = await schedule.ValidateAsync(null, movie, hall, start, Form.Format, Form.BasePrice);
                if (err != null) { errors.Add($"{start:dd.MM HH:mm}: {err}"); continue; }
                db.Sessions.Add(new Session { MovieId = movie.Id, HallId = hall.Id, StartTime = start, Format = Form.Format, BasePrice = Form.BasePrice,
                    EventTitle = string.IsNullOrWhiteSpace(Form.EventTitle) ? null : Form.EventTitle.Trim() });
                await db.SaveChangesAsync(); // сразу сохраняем, чтобы следующие сеансы серии проверялись с учётом этого
                created++;
            }
        if (created > 0)
            await audit.LogAsync("Добавлены сеансы", $"{movie.Title}, {hall.Cinema.Name}, {hall.Name}: {created} шт. с {Form.Date:dd.MM} по {dateTo:dd.MM} ({Form.Times})", hall.CinemaId);
        if (errors.Count == 0) { Success($"Создано сеансов: {created}."); return Redirect($"/Manage/Sessions?Date={Form.Date:yyyy-MM-dd}"); }
        ModelState.AddModelError("", $"Создано сеансов: {created}. Не создано: {errors.Count}.");
        Created = errors;
        return Page();
    }

    public async Task<IActionResult> OnPostCancelAsync(int id)
    {
        await LoadAsync(id);
        if (Existing == null || !CanAccessCinema(Existing.Hall.CinemaId)) return NotFound();
        if (Existing.IsCancelled) { Error("Сеанс уже отменён."); return Redirect($"/Manage/SessionEdit/{id}"); }
        if (Existing.StartTime <= DateTime.Now) { Error("Сеанс уже начался — отменить его нельзя."); return Redirect($"/Manage/SessionEdit/{id}"); }
        if (string.IsNullOrWhiteSpace(CancelReason)) { Error("Укажите причину отмены — её увидят посетители."); return Redirect($"/Manage/SessionEdit/{id}"); }
        var me = await db.Users.FirstAsync(u => u.Id == Me);
        var (count, refund) = await orders.CancelSessionAsync(Existing, CancelReason.Trim(), me);
        Success($"Сеанс отменён. Затронуто заказов: {count}, возвращено {Fmt.Money(refund)}. Посетители получили уведомления.");
        return Redirect($"/Manage/Sessions?Date={Existing.StartTime:yyyy-MM-dd}");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        await LoadAsync(id);
        if (Existing == null || !CanAccessCinema(Existing.Hall.CinemaId)) return NotFound();
        if (await db.Tickets.AnyAsync(t => t.SessionId == id)) { Error("На сеанс оформлялись билеты — удалить нельзя, только отменить."); return Redirect($"/Manage/SessionEdit/{id}"); }
        db.Sessions.Remove(Existing);
        await db.SaveChangesAsync();
        await audit.LogAsync("Удалён сеанс", $"{Existing.Movie.Title}, {Existing.StartTime:dd.MM.yyyy HH:mm}", Existing.Hall.CinemaId);
        Success("Сеанс удалён.");
        return Redirect($"/Manage/Sessions?Date={Existing.StartTime:yyyy-MM-dd}");
    }
}
