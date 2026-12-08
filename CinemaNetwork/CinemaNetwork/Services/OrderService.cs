using System.Security.Cryptography;

namespace CinemaNetwork.Services;

/// <summary>
/// Бронирование, продажа, оплата брони, отмена и возврат билетов.
/// Используется посетителем (сайт) и кассиром (касса кинотеатра).
/// </summary>
public class OrderService
{
    /// <summary>Сколько минут держится неоплаченная бронь.</summary>
    public const int HoldMinutes = 15;
    /// <summary>Бронь сгорает не позже чем за 30 минут до начала сеанса, и в последние 30 минут бронировать нельзя — только покупать.</summary>
    public const int BookingCloseMinutes = 30;
    public const int MaxSeatsOnline = 8;
    /// <summary>Посетитель может вернуть билет на сайте не позже чем за час до начала сеанса.</summary>
    public const int ViewerReturnMinutes = 60;

    readonly AppDb db;
    readonly PricingService pricing;
    readonly CashService cash;
    readonly AuditService audit;
    readonly NotificationService notify;

    public OrderService(AppDb db, PricingService pricing, CashService cash, AuditService audit, NotificationService notify)
    {
        this.db = db; this.pricing = pricing; this.cash = cash; this.audit = audit; this.notify = notify;
    }

    // ---------- схема зала ----------

    public enum SeatState { Free, Booked, Sold, Broken }
    public record SeatView(Seat Seat, SeatState State, int Price);

    public async Task<List<SeatView>> SeatMapAsync(Session session)
    {
        await ExpireBookingsAsync();
        var seats = await db.Seats.Include(s => s.Category).Where(s => s.HallId == session.HallId)
            .OrderBy(s => s.Row).ThenBy(s => s.Number).ToListAsync();
        var taken = await db.Tickets.Where(t => t.SessionId == session.Id && (t.Status == TicketStatus.Paid || t.Status == TicketStatus.Booked))
            .Select(t => new { t.Row, t.Seat, t.Status }).ToListAsync();
        var map = taken.ToDictionary(t => (t.Row, t.Seat), t => t.Status);
        var fill = await pricing.FillAsync(session.Id);
        return seats.Select(s => new SeatView(s,
            s.IsBroken ? SeatState.Broken
            : map.TryGetValue((s.Row, s.Number), out var st) ? (st == TicketStatus.Paid ? SeatState.Sold : SeatState.Booked) : SeatState.Free,
            PricingService.SeatPrice(session.BasePrice, s.Category.PricePercent, session.StartTime, fill))).ToList();
    }

    /// <summary>Причина, по которой продажа на сеанс закрыта, или null.</summary>
    public static string? SaleClosedReason(Session s)
    {
        if (s.IsCancelled) return "Сеанс отменён" + (string.IsNullOrEmpty(s.CancelReason) ? "." : ": " + s.CancelReason);
        if (s.StartTime <= DateTime.Now) return "Сеанс уже начался — продажа закрыта.";
        if (!s.Hall.IsActive) return "Зал временно не работает.";
        return null;
    }

    public static bool CanBook(Session s) => s.StartTime - DateTime.Now > TimeSpan.FromMinutes(BookingCloseMinutes);

    // ---------- оформление заказа ----------

    public class Request
    {
        public int SessionId { get; set; }
        public List<string> SeatKeys { get; set; } = new();   // "ряд-место"
        public bool BookOnly { get; set; }
        public PaymentMethod Payment { get; set; } = PaymentMethod.Online;
        public string? PromoCode { get; set; }
        public int BonusToUse { get; set; }
        public string CustomerName { get; set; } = "";
        public string? CustomerPhone { get; set; }
        /// <summary>Посетитель (покупает сам или кассир привязал заказ к его аккаунту для бонусов).</summary>
        public User? Customer { get; set; }
        /// <summary>Кассир, если продажа через кассу.</summary>
        public User? Cashier { get; set; }
    }

    public async Task<(Order? Order, string? Error)> CreateAsync(Request r)
    {
        await ExpireBookingsAsync();
        var session = await db.Sessions.Include(s => s.Hall).ThenInclude(h => h.Cinema).Include(s => s.Movie)
            .FirstOrDefaultAsync(s => s.Id == r.SessionId);
        if (session == null) return (null, "Сеанс не найден.");
        if (SaleClosedReason(session) is string closed) return (null, closed);
        if (r.Cashier != null && r.Cashier.CinemaId != null && r.Cashier.CinemaId != session.Hall.CinemaId)
            return (null, "Кассир может продавать билеты только на сеансы своего кинотеатра.");

        // Разбор и проверка мест
        var keys = r.SeatKeys.SelectMany(k => k.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Distinct().ToList();
        if (keys.Count == 0) return (null, "Выберите хотя бы одно место на схеме зала.");
        if (r.Cashier == null && keys.Count > MaxSeatsOnline) return (null, $"За один заказ на сайте можно купить не больше {MaxSeatsOnline} билетов.");
        var hallSeats = await db.Seats.Include(s => s.Category).Where(s => s.HallId == session.HallId).ToListAsync();
        var chosen = new List<Seat>();
        foreach (var key in keys)
        {
            var p = key.Split('-');
            var seat = p.Length == 2 && int.TryParse(p[0], out var row) && int.TryParse(p[1], out var num)
                ? hallSeats.FirstOrDefault(s => s.Row == row && s.Number == num) : null;
            if (seat == null) return (null, $"Неверное место: {key}.");
            if (seat.IsBroken) return (null, $"Место ряд {seat.Row}, место {seat.Number} неисправно и не продаётся.");
            chosen.Add(seat);
        }
        var busy = await db.Tickets.Where(t => t.SessionId == session.Id && (t.Status == TicketStatus.Paid || t.Status == TicketStatus.Booked))
            .Select(t => new { t.Row, t.Seat }).ToListAsync();
        var conflicts = chosen.Where(c => busy.Any(b => b.Row == c.Row && b.Seat == c.Number)).ToList();
        if (conflicts.Count > 0)
            return (null, "Места уже заняты: " + string.Join(", ", conflicts.Select(c => $"ряд {c.Row}, место {c.Number}")) + ". Выберите другие.");

        // Кто покупает
        var name = (r.Customer?.FullName ?? r.CustomerName).Trim();
        if (r.Cashier != null && !string.IsNullOrWhiteSpace(r.CustomerName)) name = r.CustomerName.Trim();
        if (string.IsNullOrWhiteSpace(name)) return (null, "Укажите имя покупателя.");
        if (r.BookOnly)
        {
            if (!CanBook(session)) return (null, $"Бронирование закрывается за {BookingCloseMinutes} минут до начала сеанса — можно только купить билет.");
            if (r.Customer == null && string.IsNullOrWhiteSpace(r.CustomerPhone)) return (null, "Для брони через кассу укажите телефон покупателя.");
        }
        else
        {
            if (r.Payment == PaymentMethod.None) return (null, "Выберите способ оплаты.");
            if (r.Cashier == null && r.Payment != PaymentMethod.Online) return (null, "На сайте доступна только онлайн-оплата.");
            if (r.Cashier != null && r.Payment == PaymentMethod.Online) return (null, "На кассе принимаются наличные или банковская карта.");
        }

        CashShift? shift = null;
        if (r.Cashier != null && !r.BookOnly)
        {
            shift = await cash.OpenShiftAsync(r.Cashier.Id);
            if (shift == null) return (null, "Сначала откройте кассовую смену.");
            if (shift.CinemaId != session.Hall.CinemaId) return (null, "Открытая смена относится к другому кинотеатру.");
        }

        var (promo, promoError) = await pricing.CheckPromoAsync(r.PromoCode);
        if (promoError != null) return (null, promoError);
        if (r.BonusToUse < 0) return (null, "Количество бонусов не может быть отрицательным.");
        var q = await pricing.QuoteAsync(session, chosen, r.Customer, promo, r.BookOnly ? 0 : r.BonusToUse);
        if (r.BonusToUse > q.BonusMax && !r.BookOnly)
            return (null, $"Бонусами можно оплатить не больше {q.BonusMax} руб. (до {Loyalty.MaxBonusPayPercent} % заказа, на счёте {q.BonusAvailable}).");

        var now = DateTime.Now;
        var order = new Order
        {
            Number = await NewOrderNumberAsync(),
            SessionId = session.Id,
            UserId = r.Customer?.Id,
            CustomerName = name,
            CustomerPhone = string.IsNullOrWhiteSpace(r.CustomerPhone) ? r.Customer?.Phone : r.CustomerPhone.Trim(),
            Status = r.BookOnly ? OrderStatus.Booked : OrderStatus.Paid,
            Channel = r.Cashier == null ? "Сайт" : "Касса",
            Payment = r.BookOnly ? PaymentMethod.None : r.Payment,
            CreatedAt = now,
            BookingExpiresAt = r.BookOnly ? Min(now.AddMinutes(HoldMinutes), session.StartTime.AddMinutes(-BookingCloseMinutes)) : null,
            CashierId = r.Cashier?.Id,
            CashShiftId = shift?.Id,
            PromoCodeId = q.PromoCode?.Id,
            PromotionId = q.Promotion?.Id,
            SubTotal = q.SubTotal,
            DiscountAmount = q.DiscountAmount,
            BonusUsed = q.BonusUsed,
            Total = q.Total,
        };
        var shares = PricingService.Distribute(q.Total, q.Seats.Select(s => s.Price).ToList());
        for (int i = 0; i < q.Seats.Count; i++)
        {
            var s = q.Seats[i];
            order.Tickets.Add(new Ticket
            {
                SessionId = session.Id, Row = s.Seat.Row, Seat = s.Seat.Number, CategoryName = s.Seat.Category.Name,
                BasePrice = s.Price, Price = shares[i], Code = await NewTicketCodeAsync(order.Tickets.Select(t => t.Code)),
                QrToken = Guid.NewGuid().ToString("N"),
                Status = r.BookOnly ? TicketStatus.Booked : TicketStatus.Paid,
            });
        }
        if (q.PromoCode != null) q.PromoCode.UsedCount++;

        using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            if (!r.BookOnly) ApplyPayment(order, session, r.Customer, r.Cashier, shift);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException)
        {
            // Пока покупатель выбирал места, их купил кто-то другой: сработал уникальный индекс базы данных
            await tx.RollbackAsync();
            db.ChangeTracker.Clear();
            return (null, "Пока вы выбирали, одно из мест заняли. Обновите схему зала и выберите другие места.");
        }
        await audit.LogAsync(r.BookOnly ? "Бронирование" : "Продажа билетов",
            $"Заказ {order.Number}: {session.Movie.Title}, {session.StartTime:dd.MM HH:mm}, {session.Hall.Cinema.Name}, {session.Hall.Name}, " +
            $"мест {order.Tickets.Count}, {(r.BookOnly ? "бронь до " + order.BookingExpiresAt?.ToString("HH:mm") : Fmt.Money(order.Total) + ", " + Fmt.Payment(order.Payment))}",
            session.Hall.CinemaId);
        return (order, null);
    }

    static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    /// <summary>Действия при оплате: кассовая операция, бонусы, сумма покупок посетителя.</summary>
    void ApplyPayment(Order order, Session session, User? customer, User? cashier, CashShift? shift)
    {
        order.PaidAt = DateTime.Now;
        db.CashOperations.Add(new CashOperation
        {
            CashShiftId = shift?.Id, CinemaId = session.Hall.CinemaId, UserId = cashier?.Id ?? customer?.Id,
            Kind = CashOperationKind.TicketSale, Method = order.Payment, Amount = order.Total, OrderId = order.Id,
            Note = $"Заказ {order.Number}",
        });
        if (customer != null)
        {
            if (order.BonusUsed > 0)
            {
                if (customer.BonusPoints < order.BonusUsed) throw new InvalidOperationException("Недостаточно бонусов.");
                customer.BonusPoints -= order.BonusUsed;
                db.BonusTransactions.Add(new BonusTransaction { UserId = customer.Id, Points = -order.BonusUsed, Reason = $"Оплата заказа {order.Number}", OrderId = order.Id });
            }
            var level = Loyalty.Of(customer.TotalSpent);
            order.BonusEarned = order.Total * level.BonusPercent / 100;
            if (order.BonusEarned > 0)
            {
                customer.BonusPoints += order.BonusEarned;
                db.BonusTransactions.Add(new BonusTransaction { UserId = customer.Id, Points = order.BonusEarned, Reason = $"Начисление за заказ {order.Number} ({level.BonusPercent} %)", OrderId = order.Id });
            }
            customer.TotalSpent += order.Total;
            var newLevel = Loyalty.Of(customer.TotalSpent);
            if (newLevel.Name != level.Name)
                notify.Add(customer.Id, $"Новый уровень: {newLevel.Name}!",
                    $"Теперь ваша персональная скидка {newLevel.DiscountPercent} %, а бонусы начисляются {newLevel.BonusPercent} % от покупок.", "/Cabinet/Bonuses");
        }
    }

    /// <summary>Оплата брони (посетитель онлайн или кассир на кассе).</summary>
    public async Task<string?> PayBookingAsync(int orderId, PaymentMethod method, User? cashier, int bonusToUse = 0)
    {
        await ExpireBookingsAsync();
        var order = await db.Orders.Include(o => o.Tickets).Include(o => o.User).ThenInclude(u => u!.Role)
            .Include(o => o.Session).ThenInclude(s => s.Hall).ThenInclude(h => h.Cinema).Include(o => o.Session.Movie)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order == null) return "Заказ не найден.";
        if (order.Status != OrderStatus.Booked) return "Оплатить можно только действующую бронь.";
        if (SaleClosedReason(order.Session) is string closed) return closed;
        if (cashier == null && method != PaymentMethod.Online) return "На сайте доступна только онлайн-оплата.";
        if (cashier != null && method is not (PaymentMethod.Cash or PaymentMethod.Card)) return "На кассе принимаются наличные или банковская карта.";
        CashShift? shift = null;
        if (cashier != null)
        {
            shift = await cash.OpenShiftAsync(cashier.Id);
            if (shift == null) return "Сначала откройте кассовую смену.";
            if (shift.CinemaId != order.Session.Hall.CinemaId) return "Бронь относится к другому кинотеатру.";
        }
        // Бонусы списываются при оплате: пересчитываем итог с учётом выбранных баллов
        if (bonusToUse > 0 && order.User != null)
        {
            int afterDiscount = order.SubTotal - order.DiscountAmount;
            int max = Math.Min(order.User.BonusPoints, afterDiscount * Loyalty.MaxBonusPayPercent / 100);
            if (bonusToUse > max) return $"Бонусами можно оплатить не больше {max} руб.";
            order.BonusUsed = bonusToUse;
            order.Total = afterDiscount - bonusToUse;
            var shares = PricingService.Distribute(order.Total, order.Tickets.OrderBy(t => t.Id).Select(t => t.BasePrice).ToList());
            int i = 0;
            foreach (var t in order.Tickets.OrderBy(t => t.Id)) t.Price = shares[i++];
        }
        order.Status = OrderStatus.Paid;
        order.Payment = method;
        order.BookingExpiresAt = null;
        order.CashierId ??= cashier?.Id;
        order.CashShiftId = shift?.Id;
        foreach (var t in order.Tickets) t.Status = TicketStatus.Paid;
        ApplyPayment(order, order.Session, order.User, cashier, shift);
        await db.SaveChangesAsync();
        await audit.LogAsync("Оплата брони", $"Заказ {order.Number}: {Fmt.Money(order.Total)}, {Fmt.Payment(method)}", order.Session.Hall.CinemaId);
        return null;
    }

    /// <summary>Отмена брони посетителем или кассиром — места сразу освобождаются.</summary>
    public async Task<string?> CancelBookingAsync(int orderId, int byUserId, bool isStaff)
    {
        var order = await db.Orders.Include(o => o.Tickets).Include(o => o.PromoCode).Include(o => o.Session).ThenInclude(s => s.Hall)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order == null) return "Заказ не найден.";
        if (!isStaff && order.UserId != byUserId) return "Можно отменить только свою бронь.";
        if (order.Status != OrderStatus.Booked) return "Отменить можно только неоплаченную бронь.";
        Cancel(order);
        await db.SaveChangesAsync();
        await audit.LogAsync("Отмена брони", $"Заказ {order.Number}", order.Session.Hall.CinemaId);
        return null;
    }

    void Cancel(Order order)
    {
        order.Status = OrderStatus.Cancelled;
        foreach (var t in order.Tickets) t.Status = TicketStatus.Cancelled;
        if (order.PromoCode != null && order.PromoCode.UsedCount > 0) order.PromoCode.UsedCount--;
    }

    /// <summary>Снимает просроченные брони. Вызывается фоновой службой раз в минуту и перед показом схемы зала.</summary>
    public async Task<int> ExpireBookingsAsync()
    {
        var now = DateTime.Now;
        var expired = await db.Orders.Include(o => o.Tickets).Include(o => o.PromoCode).Include(o => o.Session).ThenInclude(s => s.Movie)
            .Where(o => o.Status == OrderStatus.Booked && o.BookingExpiresAt != null && o.BookingExpiresAt < now).ToListAsync();
        foreach (var o in expired)
        {
            Cancel(o);
            if (o.UserId != null)
                notify.Add(o.UserId.Value, "Бронь снята", $"Бронь {o.Number} на «{o.Session.Movie.Title}» ({o.Session.StartTime:dd.MM HH:mm}) не была оплачена вовремя и снята.", "/Cabinet");
        }
        if (expired.Count > 0) await db.SaveChangesAsync();
        return expired.Count;
    }

    // ---------- возврат ----------

    /// <summary>Можно ли вернуть билет. null — можно, иначе причина.</summary>
    public static string? CanReturn(Ticket t, Order o, int userId, bool isStaff)
    {
        if (t.Status != TicketStatus.Paid) return "билет не оплачен или уже возвращён.";
        if (t.CheckedInAt != null) return "по билету уже прошли в зал.";
        if (!isStaff && o.UserId != userId) return "можно вернуть только свой билет.";
        var s = o.Session;
        if (s.StartTime <= DateTime.Now && !s.IsCancelled) return "сеанс уже начался, вернуть билет нельзя.";
        if (!isStaff && !s.IsCancelled && s.StartTime - DateTime.Now < TimeSpan.FromMinutes(ViewerReturnMinutes))
            return $"на сайте билет можно вернуть не позже чем за {ViewerReturnMinutes} минут до начала. Обратитесь в кассу кинотеатра.";
        return null;
    }

    /// <summary>
    /// Возврат выбранных билетов заказа (или всех, если список пуст). Возвращаются деньги в доле билетов,
    /// бонусы, потраченные на эти билеты, и отменяются начисленные за них бонусы.
    /// Либо возвращаются все выбранные билеты, либо ни одного.
    /// </summary>
    public async Task<(int Refund, string? Error)> ReturnAsync(int orderId, IEnumerable<int>? ticketIds, User by, bool isStaff, string reason = "", bool requireShift = true)
    {
        var order = await db.Orders.Include(o => o.Tickets).Include(o => o.User)
            .Include(o => o.Session).ThenInclude(s => s.Hall).ThenInclude(h => h.Cinema).Include(o => o.Session.Movie)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order == null) return (0, "Заказ не найден.");
        if (isStaff && by.CinemaId != null && by.CinemaId != order.Session.Hall.CinemaId) return (0, "Заказ относится к другому кинотеатру.");
        var ids = ticketIds?.ToList() ?? new();
        var tickets = ids.Count == 0 ? order.Tickets.Where(t => t.Status == TicketStatus.Paid).ToList()
                                     : order.Tickets.Where(t => ids.Contains(t.Id)).ToList();
        if (tickets.Count == 0) return (0, "Нет билетов для возврата.");
        if (ids.Count > 0 && tickets.Count != ids.Count) return (0, "Билет не найден в заказе.");
        foreach (var t in tickets)
            if (CanReturn(t, order, by.Id, isStaff) is string why) return (0, $"Билет {t.Code}: {why}");

        CashShift? shift = null;
        if (isStaff && order.Payment == PaymentMethod.Cash)
        {
            shift = await cash.OpenShiftAsync(by.Id);
            if (shift == null && requireShift) return (0, "Заказ оплачен наличными: для возврата денег откройте кассовую смену.");
        }

        int refund = tickets.Sum(t => t.Price);
        int baseShare = tickets.Sum(t => t.BasePrice);
        int bonusBack = order.SubTotal == 0 ? 0 : (int)Math.Round((double)order.BonusUsed * baseShare / order.SubTotal);
        int bonusRemove = order.Total == 0 ? 0 : (int)Math.Round((double)order.BonusEarned * refund / order.Total);
        foreach (var t in tickets) t.Status = TicketStatus.Returned;
        order.RefundedAmount += refund;
        if (order.Tickets.All(t => t.Status != TicketStatus.Paid)) order.Status = OrderStatus.Returned;

        if (order.User != null)
        {
            if (bonusBack > 0)
            {
                order.User.BonusPoints += bonusBack;
                db.BonusTransactions.Add(new BonusTransaction { UserId = order.User.Id, Points = bonusBack, Reason = $"Возврат бонусов по заказу {order.Number}", OrderId = order.Id });
            }
            if (bonusRemove > 0)
            {
                var take = Math.Min(bonusRemove, order.User.BonusPoints);
                order.User.BonusPoints -= take;
                db.BonusTransactions.Add(new BonusTransaction { UserId = order.User.Id, Points = -take, Reason = $"Отмена начисления по возвращённым билетам {order.Number}", OrderId = order.Id });
            }
            order.User.TotalSpent = Math.Max(0, order.User.TotalSpent - refund);
        }
        if (refund > 0)
            db.CashOperations.Add(new CashOperation
            {
                CashShiftId = shift?.Id, CinemaId = order.Session.Hall.CinemaId, UserId = by.Id,
                Kind = CashOperationKind.TicketRefund, Method = order.Payment, Amount = refund, OrderId = order.Id,
                Note = $"Возврат по заказу {order.Number}" + (string.IsNullOrWhiteSpace(reason) ? "" : $": {reason}"),
            });
        await db.SaveChangesAsync();
        await audit.LogAsync("Возврат билетов", $"Заказ {order.Number}: билетов {tickets.Count}, {Fmt.Money(refund)}, {Fmt.Payment(order.Payment)}", order.Session.Hall.CinemaId);
        return (refund, null);
    }

    /// <summary>
    /// Отмена сеанса: брони снимаются, оплаченные билеты возвращаются автоматически, посетители получают уведомления.
    /// </summary>
    public async Task<(int Orders, int Refund)> CancelSessionAsync(Session s, string reason, User by)
    {
        s.IsCancelled = true;
        s.CancelReason = reason;
        await db.SaveChangesAsync();
        var orders = await db.Orders.Include(o => o.Tickets).Include(o => o.PromoCode)
            .Where(o => o.SessionId == s.Id && (o.Status == OrderStatus.Booked || o.Status == OrderStatus.Paid)).ToListAsync();
        int refundTotal = 0;
        foreach (var o in orders)
        {
            if (o.Status == OrderStatus.Booked) { Cancel(o); await db.SaveChangesAsync(); }
            else
            {
                var (refund, _) = await ReturnAsync(o.Id, null, by, true, "сеанс отменён", requireShift: false);
                refundTotal += refund;
            }
            if (o.UserId != null)
                notify.Add(o.UserId.Value, "Сеанс отменён",
                    $"Сеанс «{s.Movie.Title}» {s.StartTime:dd.MM HH:mm} отменён ({reason}). " +
                    (o.Status == OrderStatus.Cancelled ? "Бронь снята." : "Деньги за билеты возвращены."), "/Cabinet");
        }
        await db.SaveChangesAsync();
        await audit.LogAsync("Отмена сеанса", $"{s.Movie.Title} {s.StartTime:dd.MM.yyyy HH:mm}: {reason}. Заказов {orders.Count}, возвращено {Fmt.Money(refundTotal)}", s.Hall.CinemaId);
        return (orders.Count, refundTotal);
    }

    // ---------- номера ----------

    const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    async Task<string> NewOrderNumberAsync()
    {
        while (true)
        {
            var n = $"{DateTime.Now:yyMMdd}{RandomNumberGenerator.GetInt32(1000, 9999)}";
            if (!await db.Orders.AnyAsync(o => o.Number == n)) return n;
        }
    }

    async Task<string> NewTicketCodeAsync(IEnumerable<string> pending)
    {
        while (true)
        {
            var code = new string(Enumerable.Range(0, 8).Select(_ => Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]).ToArray());
            if (!pending.Contains(code) && !await db.Tickets.AnyAsync(t => t.Code == code)) return code;
        }
    }
}
