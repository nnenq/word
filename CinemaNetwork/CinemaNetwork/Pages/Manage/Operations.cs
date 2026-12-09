using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CinemaNetwork.Pages.Manage;

// ===================== Акции, промокоды, рассылка =====================

[Authorize(Policy = "Marketing")]
public class PromotionsModel : AppPage
{
    readonly AppDb db; readonly AuditService audit; readonly NotificationService notify;
    public PromotionsModel(AppDb db, AuditService audit, NotificationService notify) { this.db = db; this.audit = audit; this.notify = notify; }

    public List<Promotion> Items { get; set; } = new();
    public List<PromoCode> Codes { get; set; } = new();
    public List<Movie> Movies { get; set; } = new();
    public List<Cinema> Cinemas { get; set; } = new();
    public Dictionary<int, int> UsesByPromotion { get; set; } = new();

    public class PromoInput
    {
        public int? Id { get; set; }
        [Required(ErrorMessage = "Название акции"), StringLength(100)] public string Name { get; set; } = "";
        [StringLength(500)] public string? Description { get; set; }
        [Range(1, 90, ErrorMessage = "Скидка: от 1 до 90 %")] public int DiscountPercent { get; set; } = 10;
        public int? MovieId { get; set; }
        public int? CinemaId { get; set; }
        public List<int> WeekDays { get; set; } = new();
        public TimeSpan? TimeFrom { get; set; }
        public TimeSpan? TimeTo { get; set; }
        [Range(1, 50)] public int MinTickets { get; set; } = 1;
        public DateTime StartDate { get; set; } = DateTime.Today;
        public DateTime EndDate { get; set; } = DateTime.Today.AddDays(30);
        public bool IsActive { get; set; } = true;
        public bool Notify { get; set; }
    }
    public class CodeInput
    {
        [Required(ErrorMessage = "Код"), RegularExpression("^[A-Za-z0-9]{3,20}$", ErrorMessage = "Код: 3–20 латинских букв и цифр")] public string Code { get; set; } = "";
        [Range(1, 90, ErrorMessage = "Скидка: от 1 до 90 %")] public int DiscountPercent { get; set; } = 10;
        [Range(0, 100000, ErrorMessage = "Количество использований: 0 — без ограничения")] public int MaxUses { get; set; } = 100;
        public DateTime ValidFrom { get; set; } = DateTime.Today;
        public DateTime ValidTo { get; set; } = DateTime.Today.AddDays(30);
        [StringLength(200)] public string? Description { get; set; }
    }
    [BindProperty] public PromoInput Promo { get; set; } = new();
    [BindProperty] public CodeInput Code { get; set; } = new();
    [BindProperty] public string? BroadcastTitle { get; set; }
    [BindProperty] public string? BroadcastText { get; set; }

    async Task LoadAsync()
    {
        Items = await db.Promotions.Include(p => p.Movie).Include(p => p.Cinema)
            .Where(p => Scope == null || p.CinemaId == Scope || p.CinemaId == null).OrderByDescending(p => p.EndDate).ToListAsync();
        Codes = await db.PromoCodes.OrderByDescending(c => c.ValidTo).ToListAsync();
        Movies = await db.Movies.Where(m => m.RentalEnd >= DateTime.Today).OrderBy(m => m.Title).ToListAsync();
        Cinemas = await db.Cinemas.Where(c => Scope == null || c.Id == Scope).OrderBy(c => c.Name).ToListAsync();
        UsesByPromotion = await db.Orders.Where(o => o.PromotionId != null && o.Status == OrderStatus.Paid)
            .GroupBy(o => o.PromotionId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key!.Value, x => x.N);
    }

    public async Task OnGetAsync(int? edit)
    {
        await LoadAsync();
        var p = edit == null ? null : Items.FirstOrDefault(x => x.Id == edit);
        if (p != null)
            Promo = new PromoInput { Id = p.Id, Name = p.Name, Description = p.Description, DiscountPercent = p.DiscountPercent, MovieId = p.MovieId, CinemaId = p.CinemaId,
                WeekDays = p.WeekDays.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList(), TimeFrom = p.TimeFrom, TimeTo = p.TimeTo,
                MinTickets = p.MinTickets, StartDate = p.StartDate, EndDate = p.EndDate, IsActive = p.IsActive };
        else if (Scope != null) Promo.CinemaId = Scope;
    }

    public async Task<IActionResult> OnPostPromoAsync()
    {
        // на странице несколько форм: учитываем ошибки только формы акции (у пустой чужой формы ключи бывают и без префикса)
        foreach (var k in ModelState.Keys.Where(k => !k.StartsWith("Promo.")).ToList()) ModelState.Remove(k);
        if (Promo.EndDate < Promo.StartDate) ModelState.AddModelError("Promo.EndDate", "Окончание раньше начала");
        if (Promo.TimeFrom != null && Promo.TimeTo != null && Promo.TimeTo <= Promo.TimeFrom) ModelState.AddModelError("Promo.TimeTo", "Время «до» должно быть позже «с»");
        if (Scope != null) Promo.CinemaId = Scope; // администратор кинотеатра создаёт акции только для своего кинотеатра
        if (!ModelState.IsValid) { await LoadAsync(); return Page(); }
        var p = Promo.Id == null ? new Promotion() : await db.Promotions.FindAsync(Promo.Id);
        if (p == null || (Promo.Id != null && Scope != null && p.CinemaId != Scope)) return NotFound();
        p.Name = Promo.Name.Trim(); p.Description = Promo.Description?.Trim() ?? ""; p.DiscountPercent = Promo.DiscountPercent; p.MovieId = Promo.MovieId;
        p.CinemaId = Promo.CinemaId; p.WeekDays = string.Join(",", Promo.WeekDays.Where(d => d is >= 1 and <= 7).Distinct().OrderBy(d => d));
        p.TimeFrom = Promo.TimeFrom; p.TimeTo = Promo.TimeTo; p.MinTickets = Promo.MinTickets; p.StartDate = Promo.StartDate.Date; p.EndDate = Promo.EndDate.Date; p.IsActive = Promo.IsActive;
        if (Promo.Id == null) db.Promotions.Add(p);
        await db.SaveChangesAsync();
        await audit.LogAsync(Promo.Id == null ? "Создана акция" : "Изменена акция", $"{p.Name}: −{p.DiscountPercent} %, {p.StartDate:dd.MM}–{p.EndDate:dd.MM}");
        var sent = Promo.Notify ? await notify.BroadcastAsync($"Акция: {p.Name}", $"Скидка {p.DiscountPercent} %. {p.Description}", "/Promotions") : 0;
        Success($"Акция «{p.Name}» сохранена." + (Promo.Notify ? $" Уведомления отправлены: {sent}." : ""));
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostCodeAsync()
    {
        foreach (var k in ModelState.Keys.Where(k => !k.StartsWith("Code.")).ToList()) ModelState.Remove(k);
        var code = Code.Code.Trim().ToUpperInvariant();
        if (await db.PromoCodes.AnyAsync(c => c.Code == code)) ModelState.AddModelError("Code.Code", "Такой промокод уже есть");
        if (Code.ValidTo < Code.ValidFrom) ModelState.AddModelError("Code.ValidTo", "Окончание раньше начала");
        if (!ModelState.IsValid) { await LoadAsync(); return Page(); }
        db.PromoCodes.Add(new PromoCode { Code = code, DiscountPercent = Code.DiscountPercent, MaxUses = Code.MaxUses, ValidFrom = Code.ValidFrom.Date, ValidTo = Code.ValidTo.Date, Description = Code.Description?.Trim() ?? "" });
        await db.SaveChangesAsync();
        await audit.LogAsync("Создан промокод", $"{code}: −{Code.DiscountPercent} %");
        Success($"Промокод {code} создан.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleCodeAsync(int id)
    {
        var c = await db.PromoCodes.FindAsync(id);
        if (c == null) return NotFound();
        c.IsActive = !c.IsActive;
        await db.SaveChangesAsync();
        Success($"Промокод {c.Code} {(c.IsActive ? "включён" : "выключен")}.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostBroadcastAsync()
    {
        if (string.IsNullOrWhiteSpace(BroadcastTitle) || string.IsNullOrWhiteSpace(BroadcastText) || BroadcastTitle.Length > 120 || BroadcastText.Length > 600)
        { Error("Заполните заголовок (до 120 символов) и текст (до 600 символов)."); return RedirectToPage(); }
        var n = await notify.BroadcastAsync(BroadcastTitle.Trim(), BroadcastText.Trim(), "/Promotions");
        await audit.LogAsync("Рассылка уведомлений", $"{BroadcastTitle}: {n} получателей");
        Success($"Уведомление отправлено {n} посетителям.");
        return RedirectToPage();
    }
}

// ===================== Склад кинобара =====================

[Authorize(Policy = "CinemaManage")]
public class BarModel : AppPage
{
    readonly AppDb db; readonly BarService bar; readonly AuditService audit;
    public BarModel(AppDb db, BarService bar, AuditService audit) { this.db = db; this.bar = bar; this.audit = audit; }
    [BindProperty(SupportsGet = true)] public int? Cinema { get; set; }
    public int CinemaId { get; set; }
    public List<Cinema> Cinemas { get; set; } = new();
    public List<BarProduct> Products { get; set; } = new();
    public List<BarStock> Stock { get; set; } = new();
    public List<BarMovement> Movements { get; set; } = new();
    public List<SupplyOrder> Supplies { get; set; } = new();

    async Task LoadAsync()
    {
        Cinemas = await db.Cinemas.Where(c => Scope == null || c.Id == Scope).OrderBy(c => c.Name).ToListAsync();
        CinemaId = Scope ?? Cinema ?? Cinemas.First().Id;
        Products = await db.BarProducts.OrderBy(p => p.Category).ThenBy(p => p.Name).ToListAsync();
        Stock = await db.BarStocks.Include(s => s.Product).Where(s => s.CinemaId == CinemaId).OrderBy(s => s.Product.Category).ThenBy(s => s.Product.Name).ToListAsync();
        Movements = await db.BarMovements.Include(m => m.Product).Include(m => m.User).Where(m => m.CinemaId == CinemaId)
            .OrderByDescending(m => m.CreatedAt).Take(30).ToListAsync();
        Supplies = await db.SupplyOrders.Include(s => s.Product).Where(s => s.CinemaId == CinemaId).OrderByDescending(s => s.CreatedAt).Take(20).ToListAsync();
    }

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostMoveAsync(int productId, BarMovementKind kind, int quantity, string? note)
    {
        await LoadAsync();
        var err = await bar.MoveAsync(CinemaId, productId, kind, quantity, Me, note ?? "");
        if (err != null) Error(err);
        else { Success($"{Fmt.Kind(kind)} проведено."); await audit.LogAsync("Склад кинобара", $"{Fmt.Kind(kind)}: товар #{productId}, {quantity} ({note})", CinemaId); }
        return RedirectToPage(new { Cinema = CinemaId });
    }

    public async Task<IActionResult> OnPostMinAsync(int stockId, int min)
    {
        var st = await db.BarStocks.FindAsync(stockId);
        if (st == null || !CanAccessCinema(st.CinemaId)) return NotFound();
        if (min < 0) { Error("Минимальный остаток не может быть отрицательным."); return RedirectToPage(new { Cinema = st.CinemaId }); }
        st.MinQuantity = min;
        await db.SaveChangesAsync();
        Success("Минимальный остаток изменён.");
        return RedirectToPage(new { Cinema = st.CinemaId });
    }

    public async Task<IActionResult> OnPostSupplyAsync(int productId, int quantity, string? supplier)
    {
        await LoadAsync();
        if (quantity <= 0 || string.IsNullOrWhiteSpace(supplier)) { Error("Укажите количество и поставщика."); return RedirectToPage(new { Cinema = CinemaId }); }
        db.SupplyOrders.Add(new SupplyOrder { CinemaId = CinemaId, BarProductId = productId, Quantity = quantity, Supplier = supplier.Trim(), CreatedById = Me, Status = SupplyStatus.Sent });
        await db.SaveChangesAsync();
        await audit.LogAsync("Заказ поставщику", $"Товар #{productId}: {quantity} шт., {supplier}", CinemaId);
        Success("Заказ поставщику оформлен.");
        return RedirectToPage(new { Cinema = CinemaId });
    }

    /// <summary>Автозаказ: по всем товарам ниже минимального остатка — заказ до двойного минимума.</summary>
    public async Task<IActionResult> OnPostAutoSupplyAsync(string? supplier)
    {
        await LoadAsync();
        var low = Stock.Where(s => s.Quantity <= s.MinQuantity && s.Product.IsActive).ToList();
        var pending = Supplies.Where(s => s.Status is SupplyStatus.Created or SupplyStatus.Sent).Select(s => s.BarProductId).ToHashSet();
        int n = 0;
        foreach (var s in low.Where(s => !pending.Contains(s.BarProductId)))
        {
            db.SupplyOrders.Add(new SupplyOrder { CinemaId = CinemaId, BarProductId = s.BarProductId, Quantity = Math.Max(10, s.MinQuantity * 2 - s.Quantity),
                Supplier = string.IsNullOrWhiteSpace(supplier) ? "Основной поставщик" : supplier.Trim(), CreatedById = Me, Status = SupplyStatus.Sent });
            n++;
        }
        await db.SaveChangesAsync();
        Success(n == 0 ? "Все товары выше минимального остатка или уже заказаны." : $"Сформировано заказов: {n}.");
        return RedirectToPage(new { Cinema = CinemaId });
    }

    public async Task<IActionResult> OnPostReceiveAsync(int id)
    {
        var so = await db.SupplyOrders.FindAsync(id);
        if (so == null || !CanAccessCinema(so.CinemaId)) return NotFound();
        var err = await bar.ReceiveAsync(so, Me);
        if (err != null) Error(err); else Success("Товар принят на склад.");
        return RedirectToPage(new { Cinema = so.CinemaId });
    }

    public async Task<IActionResult> OnPostCancelSupplyAsync(int id)
    {
        var so = await db.SupplyOrders.FindAsync(id);
        if (so == null || !CanAccessCinema(so.CinemaId)) return NotFound();
        if (so.Status is SupplyStatus.Received or SupplyStatus.Cancelled) Error("Заказ уже закрыт.");
        else { so.Status = SupplyStatus.Cancelled; await db.SaveChangesAsync(); Success("Заказ отменён."); }
        return RedirectToPage(new { Cinema = so.CinemaId });
    }

    public async Task<IActionResult> OnPostProductAsync(int? id, string name, string category, int price, string unit, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(category) || price <= 0 || price > 10000 || string.IsNullOrWhiteSpace(unit))
        { Error("Заполните название, категорию, единицу и цену (от 1 до 10 000 руб.)."); return RedirectToPage(new { Cinema }); }
        if ((await db.BarProducts.Where(p => p.Id != (id ?? 0)).Select(p => p.Name).ToListAsync()).Any(n => Same(n, name))) { Error("Товар с таким названием уже есть."); return RedirectToPage(new { Cinema }); }
        var p = id == null ? new BarProduct() : await db.BarProducts.FindAsync(id);
        if (p == null) return NotFound();
        p.Name = name.Trim(); p.Category = category.Trim(); p.Price = price; p.Unit = unit.Trim(); p.IsActive = isActive;
        if (id == null) db.BarProducts.Add(p);
        await db.SaveChangesAsync();
        await audit.LogAsync(id == null ? "Новый товар кинобара" : "Изменён товар кинобара", $"{p.Name}: {p.Price} руб.");
        Success($"Товар «{p.Name}» сохранён.");
        return RedirectToPage(new { Cinema });
    }
}

// ===================== Персонал и графики =====================

[Authorize(Policy = "CinemaManage")]
public class StaffModel : AppPage
{
    readonly AppDb db; readonly AuditService audit;
    public StaffModel(AppDb db, AuditService audit) { this.db = db; this.audit = audit; }
    [BindProperty(SupportsGet = true)] public int? Cinema { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? Week { get; set; }
    public List<Cinema> Cinemas { get; set; } = new();
    public List<Employee> Employees { get; set; } = new();
    public List<WorkShift> Shifts { get; set; } = new();
    public List<User> Accounts { get; set; } = new();
    public DateTime WeekStart { get; set; }

    public class EmployeeInput
    {
        public int? Id { get; set; }
        [Required(ErrorMessage = "ФИО"), StringLength(100, MinimumLength = 5, ErrorMessage = "ФИО: от 5 символов")] public string FullName { get; set; } = "";
        [Required(ErrorMessage = "Должность")] public string Position { get; set; } = "";
        [Required(ErrorMessage = "Телефон"), RegularExpression(@"^\+?[0-9 ()\-]{6,20}$", ErrorMessage = "Неверный телефон")] public string Phone { get; set; } = "";
        [EmailAddress(ErrorMessage = "Неверный e-mail")] public string? Email { get; set; }
        public int? CinemaId { get; set; }
        public DateTime HireDate { get; set; } = DateTime.Today;
        public bool IsActive { get; set; } = true;
        public int? UserId { get; set; }
    }
    [BindProperty] public EmployeeInput Emp { get; set; } = new();

    async Task LoadAsync()
    {
        Cinemas = await db.Cinemas.Where(c => Scope == null || c.Id == Scope).OrderBy(c => c.Name).ToListAsync();
        var cinema = Scope ?? Cinema;
        WeekStart = (Week is DateTime w && w.Year is >= 2000 and <= 2100 ? w : DateTime.Today).Date;
        WeekStart = WeekStart.AddDays(-(((int)WeekStart.DayOfWeek + 6) % 7));
        Employees = await db.Employees.Include(e => e.Cinema).Include(e => e.User).ThenInclude(u => u!.Role)
            .Where(e => cinema == null ? (Scope == null) : e.CinemaId == cinema).OrderByDescending(e => e.IsActive).ThenBy(e => e.Position).ThenBy(e => e.FullName).ToListAsync();
        var ids = Employees.Select(e => e.Id).ToList();
        Shifts = await db.WorkShifts.Where(s => ids.Contains(s.EmployeeId) && s.Date >= WeekStart && s.Date < WeekStart.AddDays(7)).ToListAsync();
        Accounts = await db.Users.Include(u => u.Role).Where(u => u.Role.Code != RoleCodes.Viewer && (Scope == null || u.CinemaId == Scope)).OrderBy(u => u.FullName).ToListAsync();
    }

    public async Task OnGetAsync(int? edit)
    {
        await LoadAsync();
        var e = edit == null ? null : Employees.FirstOrDefault(x => x.Id == edit);
        if (e != null) Emp = new EmployeeInput { Id = e.Id, FullName = e.FullName, Position = e.Position, Phone = e.Phone, Email = e.Email, CinemaId = e.CinemaId, HireDate = e.HireDate, IsActive = e.IsActive, UserId = e.UserId };
        else Emp.CinemaId = Scope ?? Cinema;
    }

    public async Task<IActionResult> OnPostEmployeeAsync()
    {
        if (!Positions.All.Contains(Emp.Position)) ModelState.AddModelError("Emp.Position", "Выберите должность");
        if (Scope != null) Emp.CinemaId = Scope;
        if (Emp.UserId != null && await db.Employees.AnyAsync(x => x.UserId == Emp.UserId && x.Id != (Emp.Id ?? 0))) ModelState.AddModelError("Emp.UserId", "Эта учётная запись уже привязана к другому сотруднику");
        if (!ModelState.IsValid) { await LoadAsync(); return Page(); }
        var e = Emp.Id == null ? new Employee() : await db.Employees.FindAsync(Emp.Id);
        if (e == null || (Emp.Id != null && Scope != null && e.CinemaId != Scope)) return NotFound();
        e.FullName = Emp.FullName.Trim(); e.Position = Emp.Position; e.Phone = Emp.Phone.Trim(); e.Email = Emp.Email?.Trim() ?? "";
        e.CinemaId = Emp.CinemaId; e.HireDate = Emp.HireDate.Date; e.IsActive = Emp.IsActive; e.UserId = Emp.UserId;
        if (Emp.Id == null) db.Employees.Add(e);
        await db.SaveChangesAsync();
        await audit.LogAsync(Emp.Id == null ? "Новый сотрудник" : "Изменён сотрудник", $"{e.FullName}, {e.Position}", e.CinemaId);
        Success($"Сотрудник {e.FullName} сохранён.");
        return RedirectToPage(new { Cinema = e.CinemaId });
    }

    /// <summary>Интервал смены в минутах от начала дня; смена через полночь заканчивается после 24:00.</summary>
    static (double From, double To) Span(TimeSpan s, TimeSpan e) => (s.TotalMinutes, e > s ? e.TotalMinutes : e.TotalMinutes + 1440);
    static bool Overlaps(WorkShift x, TimeSpan s, TimeSpan e)
    {
        var a = Span(x.StartTime, x.EndTime); var b = Span(s, e);
        return a.From < b.To && b.From < a.To;
    }

    object Back(int? cinema, DateTime date) => new { Cinema = cinema, Week = date.ToString("yyyy-MM-dd") };

    /// <summary>Добавление или изменение смены. При добавлении можно повторить смену на другие дни этой недели.</summary>
    public async Task<IActionResult> OnPostShiftAsync(int? id, int employeeId, DateTime date, TimeSpan start, TimeSpan end, string? note, int[]? repeat)
    {
        var e = await db.Employees.FindAsync(employeeId);
        if (e == null || e.CinemaId == null || !CanAccessCinema(e.CinemaId.Value)) return NotFound();
        if (date.Year < 2000 || date.Year > 2100) { Error("Укажите дату смены."); return RedirectToPage(new { Cinema = e.CinemaId }); }
        WorkShift? edit = null;
        if (id != null)
        {
            edit = await db.WorkShifts.FindAsync(id);
            if (edit == null || !CanAccessCinema(edit.CinemaId)) return NotFound();
        }
        if (end == start) { Error("Время окончания смены совпадает с началом."); return RedirectToPage(Back(e.CinemaId, date)); }
        var hours = (Span(start, end).To - Span(start, end).From) / 60;
        if (hours > 16) { Error("Смена не может быть длиннее 16 часов."); return RedirectToPage(Back(e.CinemaId, date)); }

        // дни, на которые ставим смену: выбранная дата и (только при добавлении) отмеченные дни этой недели
        var weekStart = date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
        var dates = new List<DateTime> { date.Date };
        if (edit == null && repeat != null)
            dates.AddRange(repeat.Where(i => i is >= 0 and < 7).Select(i => weekStart.AddDays(i)));
        dates = dates.Distinct().OrderBy(d => d).ToList();

        var existing = await db.WorkShifts.Where(s => s.EmployeeId == employeeId && dates.Contains(s.Date) && s.Id != (id ?? 0)).ToListAsync();
        var added = new List<DateTime>(); var skipped = new List<DateTime>();
        foreach (var d in dates)
        {
            if (existing.Any(s => s.Date == d && Overlaps(s, start, end))) { skipped.Add(d); continue; }
            if (edit != null)
            {
                edit.EmployeeId = employeeId; edit.CinemaId = e.CinemaId.Value; edit.Date = d; edit.StartTime = start; edit.EndTime = end; edit.Note = note?.Trim() ?? "";
            }
            else db.WorkShifts.Add(new WorkShift { EmployeeId = employeeId, CinemaId = e.CinemaId.Value, Date = d, StartTime = start, EndTime = end, Note = note?.Trim() ?? "" });
            added.Add(d);
        }
        if (added.Count == 0)
        {
            Error($"У сотрудника {e.FullName} уже есть смена {date:dd.MM}, пересекающаяся по времени.");
            return RedirectToPage(Back(e.CinemaId, date));
        }
        await db.SaveChangesAsync();
        var when = string.Join(", ", added.Select(d => d.ToString("dd.MM")));
        await audit.LogAsync(edit == null ? "Смена добавлена" : "Смена изменена", $"{e.FullName}: {when} {start:hh\\:mm}–{end:hh\\:mm}", e.CinemaId);
        Success($"{(edit == null ? "Добавлено смен" : "Смена изменена")}{(edit == null ? ": " + added.Count : "")} — {e.FullName}, {when}, {start:hh\\:mm}–{end:hh\\:mm}."
                + (skipped.Count > 0 ? $" Пропущены из-за пересечения: {string.Join(", ", skipped.Select(d => d.ToString("dd.MM")))}." : ""));
        return RedirectToPage(Back(e.CinemaId, date));
    }

    /// <summary>Копирует смены прошлой недели на выбранную неделю (уволенные и пересекающиеся пропускаются).</summary>
    public async Task<IActionResult> OnPostCopyWeekAsync()
    {
        await LoadAsync();
        var cinema = Scope ?? Cinema;
        if (cinema == null) { Error("Выберите кинотеатр."); return RedirectToPage(Back(Cinema, WeekStart)); }
        var ids = Employees.Where(e => e.IsActive && e.CinemaId == cinema).Select(e => e.Id).ToList();
        var from = WeekStart.AddDays(-7);
        var source = await db.WorkShifts.Where(s => ids.Contains(s.EmployeeId) && s.Date >= from && s.Date < WeekStart).ToListAsync();
        int added = 0, skipped = 0;
        foreach (var s in source)
        {
            var d = s.Date.AddDays(7);
            if (Shifts.Any(x => x.EmployeeId == s.EmployeeId && x.Date == d && Overlaps(x, s.StartTime, s.EndTime))) { skipped++; continue; }
            var copy = new WorkShift { EmployeeId = s.EmployeeId, CinemaId = s.CinemaId, Date = d, StartTime = s.StartTime, EndTime = s.EndTime, Note = s.Note };
            db.WorkShifts.Add(copy); Shifts.Add(copy); added++;
        }
        await db.SaveChangesAsync();
        if (source.Count == 0) Error("На прошлой неделе смен нет — копировать нечего.");
        else
        {
            await audit.LogAsync("Копирование графика", $"Неделя с {WeekStart:dd.MM}: добавлено {added}, пропущено {skipped}", cinema);
            Success($"Скопировано смен: {added}" + (skipped > 0 ? $", пропущено (уже есть пересекающиеся): {skipped}." : "."));
        }
        return RedirectToPage(Back(cinema, WeekStart));
    }

    public async Task<IActionResult> OnPostDeleteShiftAsync(int id)
    {
        var s = await db.WorkShifts.FindAsync(id);
        if (s == null) { Error("Смена не найдена — возможно, её уже удалили."); return RedirectToPage(new { Cinema }); }
        if (!CanAccessCinema(s.CinemaId)) return NotFound();
        db.WorkShifts.Remove(s);
        await db.SaveChangesAsync();
        await audit.LogAsync("Смена удалена", $"{s.Date:dd.MM} {s.StartTime:hh\\:mm}–{s.EndTime:hh\\:mm}", s.CinemaId);
        Success("Смена удалена.");
        return RedirectToPage(new { Cinema = s.CinemaId, Week = s.Date.ToString("yyyy-MM-dd") });
    }
}

// ===================== Заявки на обслуживание залов =====================

[Authorize(Policy = "Maintenance")]
public class MaintenanceModel : AppPage
{
    readonly AppDb db; readonly AuditService audit;
    public MaintenanceModel(AppDb db, AuditService audit) { this.db = db; this.audit = audit; }
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }
    public List<MaintenanceRequest> Items { get; set; } = new();
    public List<Hall> Halls { get; set; } = new();
    public List<Employee> Technicians { get; set; } = new();
    public bool CanManage => User.Is(Access.CinemaManage);

    public async Task OnGetAsync()
    {
        Halls = await db.Halls.Include(h => h.Cinema).Where(h => Scope == null || h.CinemaId == Scope).OrderBy(h => h.Cinema.Name).ThenBy(h => h.Name).ToListAsync();
        var q = db.MaintenanceRequests.Include(r => r.Hall).ThenInclude(h => h.Cinema).Include(r => r.CreatedBy).Include(r => r.AssignedEmployee)
            .Where(r => Scope == null || r.Hall.CinemaId == Scope);
        if (Enum.TryParse<MaintenanceStatus>(Status, out var st)) q = q.Where(r => r.Status == st);
        Items = await q.OrderBy(r => r.Status).ThenByDescending(r => r.CreatedAt).ToListAsync();
        Technicians = await db.Employees.Where(e => e.IsActive && (Scope == null || e.CinemaId == Scope)).OrderBy(e => e.FullName).ToListAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync(int hallId, string title, string? description, string priority)
    {
        var h = await db.Halls.FindAsync(hallId);
        if (h == null || !CanAccessCinema(h.CinemaId)) return NotFound();
        if (string.IsNullOrWhiteSpace(title) || title.Length > 120) { Error("Опишите неисправность (до 120 символов)."); return RedirectToPage(); }
        db.MaintenanceRequests.Add(new MaintenanceRequest { HallId = hallId, Title = title.Trim(), Description = description?.Trim() ?? "",
            Priority = new[] { "Низкий", "Средний", "Высокий" }.Contains(priority) ? priority : "Средний", CreatedById = Me });
        await db.SaveChangesAsync();
        await audit.LogAsync("Заявка на обслуживание", $"{h.Name}: {title}", h.CinemaId);
        Success("Заявка зарегистрирована.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync(int id, MaintenanceStatus status, int? employeeId, string? resolution)
    {
        if (!CanManage) return Forbid();
        var r = await db.MaintenanceRequests.Include(x => x.Hall).FirstOrDefaultAsync(x => x.Id == id);
        if (r == null || !CanAccessCinema(r.Hall.CinemaId)) return NotFound();
        if (!Enum.IsDefined(status)) { Error("Неверный статус заявки."); return RedirectToPage(); }
        if (employeeId != null && !await db.Employees.AnyAsync(e => e.Id == employeeId && e.IsActive && (e.CinemaId == null || e.CinemaId == r.Hall.CinemaId)))
        { Error("Исполнитель должен быть сотрудником этого кинотеатра."); return RedirectToPage(); }
        if (status == MaintenanceStatus.Done && string.IsNullOrWhiteSpace(resolution)) { Error("Опишите, что сделано, чтобы закрыть заявку."); return RedirectToPage(); }
        r.Status = status; r.AssignedEmployeeId = employeeId; r.Resolution = resolution?.Trim() ?? r.Resolution;
        r.ClosedAt = status == MaintenanceStatus.Done ? DateTime.Now : null;
        await db.SaveChangesAsync();
        await audit.LogAsync("Заявка обновлена", $"#{r.Id} {r.Title}: {Fmt.Status(status)}", r.Hall.CinemaId);
        Success("Заявка обновлена.");
        return RedirectToPage();
    }
}

// ===================== Кассовые смены =====================

[Authorize(Policy = "Analytics")]
public class CashShiftsModel : AppPage
{
    readonly AppDb db; readonly CashService cash;
    public CashShiftsModel(AppDb db, CashService cash) { this.db = db; this.cash = cash; }
    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }
    public List<(CashShift Shift, CashService.Summary Sum)> Items { get; set; } = new();

    public async Task OnGetAsync()
    {
        From ??= DateTime.Today.AddDays(-7); To ??= DateTime.Today;
        var shifts = await db.CashShifts.Include(s => s.Cinema).Include(s => s.Cashier)
            .Where(s => s.OpenedAt >= From.Value.Date && s.OpenedAt < To.Value.Date.AddDays(1) && (Scope == null || s.CinemaId == Scope))
            .OrderByDescending(s => s.OpenedAt).ToListAsync();
        foreach (var s in shifts) Items.Add((s, await cash.SummaryAsync(s)));
    }
}

// ===================== Пользователи и роли =====================

[Authorize(Policy = "NetAdmin")]
public class UsersModel : AppPage
{
    readonly AppDb db;
    public UsersModel(AppDb db) => this.db = db;
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public string? Role { get; set; }
    public List<User> Items { get; set; } = new();
    public List<Role> Roles { get; set; } = new();
    public async Task OnGetAsync()
    {
        Roles = await db.Roles.OrderBy(r => r.Id).ToListAsync();
        Items = (await db.Users.Include(u => u.Role).Include(u => u.Cinema).OrderBy(u => u.Role.Id).ThenBy(u => u.FullName).ToListAsync())
            .Where(u => (string.IsNullOrEmpty(Role) || u.Role.Code == Role) && Search.Match(Q, u.FullName, u.Login, u.Email, u.Phone)).ToList();
    }
}

[Authorize(Policy = "NetAdmin")]
public class UserEditModel : AppPage
{
    readonly AppDb db; readonly IPasswordHasher<User> hasher; readonly AuditService audit;
    public UserEditModel(AppDb db, IPasswordHasher<User> hasher, AuditService audit) { this.db = db; this.hasher = hasher; this.audit = audit; }

    public class Input
    {
        [Required(ErrorMessage = "ФИО"), StringLength(100, MinimumLength = 5, ErrorMessage = "ФИО: от 5 символов")] public string FullName { get; set; } = "";
        [Required(ErrorMessage = "Логин"), RegularExpression(@"^[A-Za-z0-9_.\-]{3,30}$", ErrorMessage = "Логин: 3–30 латинских букв и цифр")] public string Login { get; set; } = "";
        [Required(ErrorMessage = "E-mail"), EmailAddress(ErrorMessage = "Неверный e-mail")] public string Email { get; set; } = "";
        [RegularExpression(@"^\+?[0-9 ()\-]{7,20}$", ErrorMessage = "Неверный телефон")] public string? Phone { get; set; }
        [Required] public string RoleCode { get; set; } = RoleCodes.Cashier;
        public int? CinemaId { get; set; }
        public bool IsBlocked { get; set; }
        public string? NewPassword { get; set; }
    }
    [BindProperty] public Input Form { get; set; } = new();
    public User? Existing { get; set; }
    public List<Role> Roles { get; set; } = new();
    public List<Cinema> Cinemas { get; set; } = new();
    public List<AuditEntry> Actions { get; set; } = new();

    async Task LoadAsync(int? id)
    {
        Roles = await db.Roles.OrderBy(r => r.Id).ToListAsync();
        Cinemas = await db.Cinemas.OrderBy(c => c.Name).ToListAsync();
        if (id != null)
        {
            Existing = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id);
            Actions = await db.AuditLog.Where(a => a.UserId == id).OrderByDescending(a => a.CreatedAt).Take(15).ToListAsync();
        }
    }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        await LoadAsync(id);
        if (id != null && Existing == null) return NotFound();
        if (Existing != null)
            Form = new Input { FullName = Existing.FullName, Login = Existing.Login, Email = Existing.Email, Phone = Existing.Phone, RoleCode = Existing.Role.Code, CinemaId = Existing.CinemaId, IsBlocked = Existing.IsBlocked };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        await LoadAsync(id);
        if (id != null && Existing == null) return NotFound();
        var role = Roles.FirstOrDefault(r => r.Code == Form.RoleCode);
        if (role == null) ModelState.AddModelError("Form.RoleCode", "Выберите роль");
        if (RoleCodes.CinemaBound.Contains(Form.RoleCode) && Form.CinemaId == null) ModelState.AddModelError("Form.CinemaId", "Для этой роли нужно выбрать кинотеатр");
        if (!RoleCodes.CinemaBound.Contains(Form.RoleCode)) Form.CinemaId = null;
        if (await db.Users.AnyAsync(u => u.Id != (id ?? 0) && u.Login.ToLower() == Form.Login.ToLower())) ModelState.AddModelError("Form.Login", "Логин занят");
        if (await db.Users.AnyAsync(u => u.Id != (id ?? 0) && u.Email.ToLower() == Form.Email.Trim().ToLower())) ModelState.AddModelError("Form.Email", "E-mail уже используется");
        if (Existing == null && string.IsNullOrEmpty(Form.NewPassword)) ModelState.AddModelError("Form.NewPassword", "Задайте пароль");
        if (!string.IsNullOrEmpty(Form.NewPassword) && (Form.NewPassword.Length < 6 || !Form.NewPassword.Any(char.IsLetter) || !Form.NewPassword.Any(char.IsDigit)))
            ModelState.AddModelError("Form.NewPassword", "Пароль: не меньше 6 символов, буквы и цифры");
        if (Existing?.Id == Me && (Form.IsBlocked || Form.RoleCode != RoleCodes.NetAdmin)) ModelState.AddModelError("", "Нельзя заблокировать себя или снять с себя роль администратора сети.");
        if (!ModelState.IsValid) return Page();
        var u = Existing ?? new User();
        var oldRole = Existing?.Role.Name;
        u.FullName = Form.FullName.Trim(); u.Login = Form.Login.Trim(); u.Email = Form.Email.Trim(); u.Phone = Form.Phone?.Trim();
        u.RoleId = role!.Id; u.CinemaId = Form.CinemaId; u.IsBlocked = Form.IsBlocked;
        if (!string.IsNullOrEmpty(Form.NewPassword)) u.PasswordHash = hasher.HashPassword(u, Form.NewPassword);
        if (Existing == null) db.Users.Add(u);
        await db.SaveChangesAsync();
        await audit.LogAsync(Existing == null ? "Создан пользователь" : "Изменён пользователь",
            $"{u.Login}: {role.Name}{(oldRole != null && oldRole != role.Name ? $" (было: {oldRole})" : "")}{(u.IsBlocked ? ", заблокирован" : "")}", u.CinemaId);
        Success($"Пользователь {u.Login} сохранён.");
        return Redirect("/Manage/Users");
    }
}

// ===================== Журнал действий =====================

[Authorize(Policy = "NetAdmin")]
public class AuditModel : AppPage
{
    readonly AppDb db;
    public AuditModel(AppDb db) => this.db = db;
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? To { get; set; }
    public List<AuditEntry> Items { get; set; } = new();
    public Dictionary<int, string> CinemaNames { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(bool export = false)
    {
        From ??= DateTime.Today.AddDays(-7); To ??= DateTime.Today;
        CinemaNames = await db.Cinemas.ToDictionaryAsync(c => c.Id, c => c.Name);
        Items = (await db.AuditLog.Where(a => a.CreatedAt >= From.Value.Date && a.CreatedAt < To.Value.Date.AddDays(1)).OrderByDescending(a => a.CreatedAt).Take(2000).ToListAsync())
            .Where(a => Search.Match(Q, a.UserLogin, a.Action, a.Details)).ToList();
        if (export)
            return File(AnalyticsService.ToExcel("Журнал", $"Журнал действий {From:dd.MM.yyyy} – {To:dd.MM.yyyy}",
                new[] { "Время", "Пользователь", "Действие", "Подробности", "Кинотеатр", "IP" },
                Items.Select(a => new object?[] { a.CreatedAt, a.UserLogin, a.Action, a.Details, a.CinemaId is int c ? CinemaNames.GetValueOrDefault(c) : "", a.Ip })),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"audit-{DateTime.Now:yyyyMMdd}.xlsx");
        return Page();
    }
}

// ===================== Резервные копии =====================

[Authorize(Policy = "NetAdmin")]
public class BackupModel : AppPage
{
    readonly BackupService backup; readonly AuditService audit;
    public BackupModel(BackupService backup, AuditService audit) { this.backup = backup; this.audit = audit; }
    public List<FileInfo> Files { get; set; } = new();
    public bool IsSqlite => backup.IsSqlite;
    public string Folder => backup.Folder;
    public void OnGet() => Files = backup.List().ToList();

    public async Task<IActionResult> OnPostCreateAsync()
    {
        try
        {
            var f = await backup.CreateAsync();
            await audit.LogAsync("Резервная копия", f.Name);
            Success($"Резервная копия создана: {f.Name} ({f.Length / 1024} КБ).");
        }
        catch (Exception ex) { Error("Не удалось создать копию: " + ex.Message); }
        return RedirectToPage();
    }

    public IActionResult OnGetDownload(string name)
    {
        var path = backup.Find(name);
        return path == null ? NotFound() : PhysicalFile(path, "application/octet-stream", name);
    }

    public async Task<IActionResult> OnPostRestoreAsync(string name)
    {
        var path = backup.Find(name);
        if (path == null) return NotFound();
        var err = await backup.RestoreAsync(path);
        if (err != null) Error(err);
        else { await audit.LogAsync("Восстановление из копии", name); Success($"База восстановлена из копии {name}. Текущее состояние перед восстановлением тоже сохранено в копию."); }
        return RedirectToPage();
    }
}
