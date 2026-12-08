using QRCoder;

namespace CinemaNetwork.Services;

/// <summary>Кассовые смены: открытие, закрытие, внесение/изъятие наличных, итоги смены.</summary>
public class CashService
{
    readonly AppDb db;
    public CashService(AppDb db) => this.db = db;

    public Task<CashShift?> OpenShiftAsync(int cashierId) =>
        db.CashShifts.Include(s => s.Cinema).FirstOrDefaultAsync(s => s.CashierId == cashierId && s.ClosedAt == null);

    public async Task<(CashShift? Shift, string? Error)> OpenAsync(User cashier, int openingCash)
    {
        if (cashier.CinemaId == null) return (null, "Сотрудник не закреплён за кинотеатром — смену открыть нельзя.");
        if (openingCash < 0) return (null, "Сумма в кассе на начало смены не может быть отрицательной.");
        if (await OpenShiftAsync(cashier.Id) != null) return (null, "У вас уже есть открытая смена.");
        var shift = new CashShift { CinemaId = cashier.CinemaId.Value, CashierId = cashier.Id, OpeningCash = openingCash };
        db.CashShifts.Add(shift);
        await db.SaveChangesAsync();
        return (shift, null);
    }

    public record Summary(int TicketSales, int TicketRefunds, int BarSales, int CashIn, int CashOut,
        int CashSales, int CardSales, int CashRefunds, int CardRefunds, int ExpectedCash, int Tickets, int Operations);

    public async Task<Summary> SummaryAsync(CashShift shift)
    {
        var ops = await db.CashOperations.Where(o => o.CashShiftId == shift.Id).ToListAsync();
        int S(CashOperationKind k, PaymentMethod? m = null) => ops.Where(o => o.Kind == k && (m == null || o.Method == m)).Sum(o => o.Amount);
        int cashSales = S(CashOperationKind.TicketSale, PaymentMethod.Cash) + S(CashOperationKind.BarSale, PaymentMethod.Cash);
        int cardSales = S(CashOperationKind.TicketSale, PaymentMethod.Card) + S(CashOperationKind.BarSale, PaymentMethod.Card);
        int cashRefunds = S(CashOperationKind.TicketRefund, PaymentMethod.Cash);
        int cardRefunds = S(CashOperationKind.TicketRefund, PaymentMethod.Card) + S(CashOperationKind.TicketRefund, PaymentMethod.Online);
        int tickets = await db.Tickets.CountAsync(t => t.Order.CashShiftId == shift.Id && t.Status == TicketStatus.Paid);
        return new Summary(S(CashOperationKind.TicketSale), S(CashOperationKind.TicketRefund), S(CashOperationKind.BarSale),
            S(CashOperationKind.CashIn), S(CashOperationKind.CashOut), cashSales, cardSales, cashRefunds, cardRefunds,
            shift.OpeningCash + cashSales - cashRefunds + S(CashOperationKind.CashIn) - S(CashOperationKind.CashOut), tickets, ops.Count);
    }

    public async Task<string?> MoveCashAsync(CashShift shift, int userId, bool cashIn, int amount, string note)
    {
        if (amount <= 0) return "Сумма должна быть больше нуля.";
        if (!cashIn && amount > (await SummaryAsync(shift)).ExpectedCash) return "В кассе нет такой суммы наличных.";
        db.CashOperations.Add(new CashOperation
        {
            CashShiftId = shift.Id, CinemaId = shift.CinemaId, UserId = userId, Amount = amount, Method = PaymentMethod.Cash,
            Kind = cashIn ? CashOperationKind.CashIn : CashOperationKind.CashOut, Note = note,
        });
        await db.SaveChangesAsync();
        return null;
    }

    public async Task<string?> CloseAsync(CashShift shift, int countedCash, string note)
    {
        if (shift.ClosedAt != null) return "Смена уже закрыта.";
        if (countedCash < 0) return "Сумма наличных не может быть отрицательной.";
        shift.ClosedAt = DateTime.Now;
        shift.ClosingCash = countedCash;
        shift.Note = note;
        await db.SaveChangesAsync();
        return null;
    }
}

/// <summary>Кинобар: продажи, поступления, списания, контроль минимальных остатков, заказы поставщикам.</summary>
public class BarService
{
    readonly AppDb db;
    readonly CashService cash;
    readonly AuditService audit;
    public BarService(AppDb db, CashService cash, AuditService audit) { this.db = db; this.cash = cash; this.audit = audit; }

    public async Task<(BarSale? Sale, string? Error)> SellAsync(User cashier, Dictionary<int, int> items, PaymentMethod payment)
    {
        items = items.Where(i => i.Value > 0).ToDictionary(i => i.Key, i => i.Value);
        if (items.Count == 0) return (null, "Добавьте товары в чек.");
        if (payment is not (PaymentMethod.Cash or PaymentMethod.Card)) return (null, "Выберите оплату: наличные или карта.");
        var shift = await cash.OpenShiftAsync(cashier.Id);
        if (shift == null) return (null, "Сначала откройте кассовую смену.");
        var ids = items.Keys.ToList();
        var stocks = await db.BarStocks.Include(s => s.Product).Where(s => s.CinemaId == shift.CinemaId && ids.Contains(s.BarProductId)).ToListAsync();
        foreach (var (pid, qty) in items)
        {
            var st = stocks.FirstOrDefault(s => s.BarProductId == pid);
            if (st == null || !st.Product.IsActive) return (null, "Товар не продаётся в этом кинотеатре.");
            if (st.Quantity < qty) return (null, $"Недостаточно «{st.Product.Name}» на складе: осталось {st.Quantity} {st.Product.Unit}");
        }
        var sale = new BarSale { CinemaId = shift.CinemaId, CashierId = cashier.Id, CashShiftId = shift.Id, Payment = payment };
        foreach (var (pid, qty) in items)
        {
            var st = stocks.First(s => s.BarProductId == pid);
            st.Quantity -= qty;
            sale.Items.Add(new BarSaleItem { BarProductId = pid, Quantity = qty, Price = st.Product.Price });
            db.BarMovements.Add(new BarMovement { CinemaId = shift.CinemaId, BarProductId = pid, Kind = BarMovementKind.Sale, Quantity = -qty, UserId = cashier.Id, Note = "Продажа на кассе" });
        }
        sale.Total = sale.Items.Sum(i => i.Price * i.Quantity);
        db.BarSales.Add(sale);
        await db.SaveChangesAsync();
        db.CashOperations.Add(new CashOperation
        {
            CashShiftId = shift.Id, CinemaId = shift.CinemaId, UserId = cashier.Id, Kind = CashOperationKind.BarSale,
            Method = payment, Amount = sale.Total, BarSaleId = sale.Id, Note = $"Чек кинобара №{sale.Id}",
        });
        await db.SaveChangesAsync();
        await audit.LogAsync("Продажа кинобара", $"Чек №{sale.Id}: {Fmt.Money(sale.Total)}, {Fmt.Payment(payment)}", shift.CinemaId);
        return (sale, null);
    }

    /// <summary>Изменение остатка: поступление (+), списание (−) или корректировка по инвентаризации.</summary>
    public async Task<string?> MoveAsync(int cinemaId, int productId, BarMovementKind kind, int quantity, int userId, string note)
    {
        if (quantity == 0) return "Укажите количество.";
        var st = await db.BarStocks.Include(s => s.Product).FirstOrDefaultAsync(s => s.CinemaId == cinemaId && s.BarProductId == productId);
        if (st == null)
        {
            st = new BarStock { CinemaId = cinemaId, BarProductId = productId, MinQuantity = 10 };
            db.BarStocks.Add(st);
        }
        int delta = kind switch { BarMovementKind.Receipt => Math.Abs(quantity), BarMovementKind.WriteOff => -Math.Abs(quantity), _ => quantity };
        if (st.Quantity + delta < 0) return "Остаток не может стать отрицательным.";
        st.Quantity += delta;
        db.BarMovements.Add(new BarMovement { CinemaId = cinemaId, BarProductId = productId, Kind = kind, Quantity = delta, UserId = userId, Note = note });
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Получение заказа у поставщика: товар поступает на склад.</summary>
    public async Task<string?> ReceiveAsync(SupplyOrder so, int userId)
    {
        if (so.Status is SupplyStatus.Received or SupplyStatus.Cancelled) return "Заказ уже закрыт.";
        var err = await MoveAsync(so.CinemaId, so.BarProductId, BarMovementKind.Receipt, so.Quantity, userId, $"Поступление по заказу №{so.Id} ({so.Supplier})");
        if (err != null) return err;
        so.Status = SupplyStatus.Received;
        so.ReceivedAt = DateTime.Now;
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Товары ниже минимального остатка.</summary>
    public Task<List<BarStock>> LowStockAsync(int? cinemaId) =>
        db.BarStocks.Include(s => s.Product).Include(s => s.Cinema)
            .Where(s => (cinemaId == null || s.CinemaId == cinemaId) && s.Quantity <= s.MinQuantity && s.Product.IsActive)
            .OrderBy(s => s.Cinema.Name).ThenBy(s => s.Product.Name).ToListAsync();
}

/// <summary>QR-коды электронных билетов и их проверка на входе в зал.</summary>
public class TicketCheckService
{
    /// <summary>Пройти в зал можно за 40 минут до начала и до конца сеанса.</summary>
    public const int EntryOpensMinutes = 40;
    readonly AppDb db;
    readonly AuditService audit;
    public TicketCheckService(AppDb db, AuditService audit) { this.db = db; this.audit = audit; }

    /// <summary>Содержимое QR-кода: номер билета и секретный ключ.</summary>
    public static string Payload(Ticket t) => $"CN-{t.Code}-{t.QrToken}";

    public static byte[] QrPng(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(8);
    }

    public record Result(bool Ok, string Title, string Message, Ticket? Ticket);

    /// <summary>
    /// Проверка билета контролёром. Принимает содержимое QR-кода или номер билета (при ручном вводе).
    /// mark = true — отметить проход (повторно пройти по билету нельзя).
    /// </summary>
    public async Task<Result> CheckAsync(string input, User controller, bool mark)
    {
        input = (input ?? "").Trim();
        string code, token = "";
        if (input.StartsWith("CN-", StringComparison.OrdinalIgnoreCase))
        {
            var parts = input.Split('-');
            if (parts.Length != 3) return new(false, "Неверный QR-код", "Это не билет нашей сети кинотеатров.", null);
            code = parts[1].ToUpperInvariant(); token = parts[2];
        }
        else code = input.ToUpperInvariant();
        if (code.Length == 0) return new(false, "Пусто", "Отсканируйте QR-код или введите номер билета.", null);

        var t = await db.Tickets.Include(x => x.Order).Include(x => x.Session).ThenInclude(s => s.Movie)
            .Include(x => x.Session).ThenInclude(s => s.Hall).ThenInclude(h => h.Cinema)
            .FirstOrDefaultAsync(x => x.Code == code);
        if (t == null) return new(false, "Билет не найден", $"Билета с номером {code} нет в системе.", null);
        if (token.Length > 0 && token != t.QrToken)
            return new(false, "Поддельный QR-код", "Номер билета существует, но секретный ключ не совпадает. Возможна подделка.", t);
        if (t.Status == TicketStatus.Booked) return new(false, "Билет не оплачен", "Это бронь: её нужно оплатить в кассе.", t);
        if (t.Status != TicketStatus.Paid) return new(false, "Билет недействителен", $"Статус билета: {Fmt.Status(t.Status).ToLower()}.", t);
        var s = t.Session;
        if (s.IsCancelled) return new(false, "Сеанс отменён", "Сеанс отменён, билет недействителен.", t);
        if (controller.CinemaId != null && controller.CinemaId != s.Hall.CinemaId)
            return new(false, "Другой кинотеатр", $"Билет в кинотеатр «{s.Hall.Cinema.Name}».", t);
        var now = DateTime.Now;
        var end = s.StartTime.AddMinutes(s.Movie.DurationMin);
        if (now < s.StartTime.AddMinutes(-EntryOpensMinutes))
            return new(false, "Слишком рано", $"Вход на сеанс открывается в {s.StartTime.AddMinutes(-EntryOpensMinutes):HH:mm} ({s.StartTime:dd.MM}).", t);
        if (now > end) return new(false, "Сеанс закончился", $"Сеанс закончился в {end:HH:mm} {end:dd.MM}.", t);
        if (t.CheckedInAt != null)
            return new(false, "Билет уже использован", $"По этому билету уже прошли в {t.CheckedInAt:HH:mm}. Повторный проход запрещён.", t);
        if (mark)
        {
            t.CheckedInAt = now;
            t.CheckedById = controller.Id;
            await db.SaveChangesAsync();
            await audit.LogAsync("Проход по билету", $"Билет {t.Code}: {s.Movie.Title}, {s.Hall.Name}, ряд {t.Row}, место {t.Seat}", s.Hall.CinemaId);
        }
        return new(true, "Проход разрешён", $"{s.Movie.Title} ({s.Movie.AgeRating}), {s.Hall.Name}, ряд {t.Row}, место {t.Seat}, {t.CategoryName}", t);
    }
}

/// <summary>Расписание: проверка пересечения сеансов в зале с учётом длительности фильма и уборки.</summary>
public class ScheduleService
{
    /// <summary>Перерыв между сеансами в одном зале (уборка, реклама).</summary>
    public const int BreakMinutes = 15;
    readonly AppDb db;
    public ScheduleService(AppDb db) => this.db = db;

    public async Task<string?> ValidateAsync(int? sessionId, Movie movie, Hall hall, DateTime start, string format, int basePrice)
    {
        if (!hall.IsActive) return "Зал выключен (ремонт или обслуживание) — новые сеансы в нём ставить нельзя.";
        if (!movie.HasFormat(format)) return $"Фильм не выпускается в формате {format}.";
        if (!hall.Supports(format)) return $"Зал «{hall.Name}» не поддерживает формат {format}.";
        if (basePrice < 50 || basePrice > 5000) return "Базовая цена должна быть от 50 до 5000 руб.";
        if (start.Date < movie.RentalStart.Date || start.Date > movie.RentalEnd.Date)
            return $"Сеанс вне периода проката фильма ({movie.RentalStart:dd.MM.yyyy} – {movie.RentalEnd:dd.MM.yyyy}).";
        var cinema = await db.Cinemas.FirstAsync(c => c.Id == hall.CinemaId);
        if (start.TimeOfDay < cinema.OpensAt) return $"Кинотеатр открывается в {cinema.OpensAt:hh\\:mm}.";
        var end = start.AddMinutes(movie.DurationMin + BreakMinutes);
        var dayFrom = start.Date.AddDays(-1);
        var dayTo = start.Date.AddDays(2);
        var others = await db.Sessions.Include(s => s.Movie)
            .Where(s => s.HallId == hall.Id && !s.IsCancelled && s.Id != (sessionId ?? 0) && s.StartTime >= dayFrom && s.StartTime < dayTo)
            .ToListAsync();
        var clash = others.FirstOrDefault(o => start < o.StartTime.AddMinutes(o.Movie.DurationMin + BreakMinutes) && o.StartTime < end);
        if (clash != null)
            return $"Пересечение с сеансом «{clash.Movie.Title}» {clash.StartTime:dd.MM HH:mm}–{clash.StartTime.AddMinutes(clash.Movie.DurationMin):HH:mm} " +
                   $"(с учётом перерыва {BreakMinutes} мин). Выберите другое время или зал.";
        return null;
    }

    /// <summary>Ближайшее свободное время в зале после указанного (для подсказки менеджеру).</summary>
    public async Task<DateTime> NextFreeAsync(Hall hall, DateTime day)
    {
        var last = await db.Sessions.Include(s => s.Movie)
            .Where(s => s.HallId == hall.Id && !s.IsCancelled && s.StartTime >= day.Date && s.StartTime < day.Date.AddDays(1))
            .OrderByDescending(s => s.StartTime).FirstOrDefaultAsync();
        if (last == null) return day.Date.AddHours(10);
        var t = last.StartTime.AddMinutes(last.Movie.DurationMin + BreakMinutes);
        return t.Date.Add(TimeSpan.FromMinutes(Math.Ceiling(t.TimeOfDay.TotalMinutes / 5) * 5));
    }
}

/// <summary>Фоновая служба: раз в минуту снимает просроченные брони.</summary>
public class BookingExpiryService : BackgroundService
{
    readonly IServiceProvider services;
    readonly ILogger<BookingExpiryService> log;
    public BookingExpiryService(IServiceProvider services, ILogger<BookingExpiryService> log) { this.services = services; this.log = log; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = services.CreateScope();
                var n = await scope.ServiceProvider.GetRequiredService<OrderService>().ExpireBookingsAsync();
                if (n > 0) log.LogInformation("Снято просроченных броней: {Count}", n);
            }
            catch (Exception ex) { log.LogWarning(ex, "Ошибка при снятии просроченных броней"); }
            try { await Task.Delay(TimeSpan.FromMinutes(1), stop); } catch (TaskCanceledException) { }
        }
    }
}
