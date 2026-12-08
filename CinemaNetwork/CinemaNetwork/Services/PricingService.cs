namespace CinemaNetwork.Services;

/// <summary>
/// Расчёт стоимости билетов.
/// Цена места = базовая цена сеанса × категория места × время сеанса × спрос (заполненность зала), округление до 10 руб.
/// Затем применяются скидки: лучшая из «акция / промокод» + персональная скидка уровня лояльности (всего не больше 50 %),
/// и при желании часть суммы (до 30 %) оплачивается бонусными баллами.
/// </summary>
public class PricingService
{
    public const int MaxTotalDiscountPercent = 50;
    readonly AppDb db;
    public PricingService(AppDb db) => this.db = db;

    // ---------- динамическая цена места ----------

    /// <summary>Коэффициент времени: утренние сеансы дешевле, вечерние и выходные — дороже.</summary>
    public static int TimePercent(DateTime start)
    {
        int p = start.Hour < 12 ? 80 : start.Hour >= 18 ? 115 : 100;
        if (start.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) p += 10;
        return p;
    }

    /// <summary>Коэффициент спроса: чем меньше свободных мест, тем дороже оставшиеся.</summary>
    public static int DemandPercent(double fill) => fill >= 0.9 ? 125 : fill >= 0.7 ? 110 : 100;

    public static int RoundTo10(double price) => (int)(Math.Round(price / 10.0, MidpointRounding.AwayFromZero) * 10);

    public static int SeatPrice(int basePrice, int categoryPercent, DateTime start, double fill) =>
        RoundTo10(basePrice * categoryPercent / 100.0 * TimePercent(start) / 100.0 * DemandPercent(fill) / 100.0);

    public static string Explain(int basePrice, DateTime start, double fill)
    {
        var parts = new List<string> { $"базовая цена {basePrice} руб." };
        var t = TimePercent(start);
        if (t != 100) parts.Add(t < 100 ? $"утренний сеанс −{100 - t} %" : $"{(start.Hour >= 18 ? "вечерний сеанс" : "выходной день")} +{t - 100} %");
        var d = DemandPercent(fill);
        if (d != 100) parts.Add($"высокий спрос +{d - 100} %");
        return string.Join(", ", parts);
    }

    /// <summary>Заполненность зала на сеанс: доля занятых (проданных и забронированных) исправных мест.</summary>
    public async Task<double> FillAsync(int sessionId)
    {
        var hallId = await db.Sessions.Where(s => s.Id == sessionId).Select(s => s.HallId).FirstAsync();
        var seats = await db.Seats.CountAsync(s => s.HallId == hallId && !s.IsBroken);
        if (seats == 0) return 0;
        var taken = await db.Tickets.CountAsync(t => t.SessionId == sessionId && (t.Status == TicketStatus.Paid || t.Status == TicketStatus.Booked));
        return (double)taken / seats;
    }

    // ---------- скидки ----------

    /// <summary>Действует ли акция для сеанса и количества билетов.</summary>
    public static bool Applies(Promotion p, Session s, int tickets)
    {
        if (!p.IsActive || s.StartTime.Date < p.StartDate.Date || s.StartTime.Date > p.EndDate.Date) return false;
        if (p.MovieId != null && p.MovieId != s.MovieId) return false;
        if (p.CinemaId != null && p.CinemaId != s.Hall.CinemaId) return false;
        if (tickets < p.MinTickets) return false;
        if (!string.IsNullOrWhiteSpace(p.WeekDays))
        {
            int day = s.StartTime.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)s.StartTime.DayOfWeek;
            if (!p.WeekDays.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Contains(day.ToString())) return false;
        }
        var time = s.StartTime.TimeOfDay;
        if (p.TimeFrom != null && time < p.TimeFrom) return false;
        if (p.TimeTo != null && time > p.TimeTo) return false;
        return true;
    }

    public async Task<Promotion?> BestPromotionAsync(Session s, int tickets)
    {
        var day = s.StartTime.Date;
        var list = await db.Promotions.Where(p => p.IsActive && p.StartDate <= day && p.EndDate >= day).ToListAsync();
        return list.Where(p => Applies(p, s, tickets)).OrderByDescending(p => p.DiscountPercent).FirstOrDefault();
    }

    /// <summary>Проверка промокода. Возвращает промокод или текст ошибки.</summary>
    public async Task<(PromoCode? Code, string? Error)> CheckPromoAsync(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return (null, null);
        var norm = code.Trim().ToUpperInvariant();
        var p = await db.PromoCodes.FirstOrDefaultAsync(x => x.Code == norm);
        if (p == null || !p.IsActive) return (null, "Промокод не найден.");
        if (DateTime.Today < p.ValidFrom.Date || DateTime.Today > p.ValidTo.Date) return (null, "Срок действия промокода истёк или ещё не начался.");
        if (p.MaxUses > 0 && p.UsedCount >= p.MaxUses) return (null, "Промокод уже использован максимальное количество раз.");
        return (p, null);
    }

    public record SeatQuote(Seat Seat, int Price);

    public class Quote
    {
        public List<SeatQuote> Seats { get; init; } = new();
        public int SubTotal { get; init; }
        public Promotion? Promotion { get; set; }
        public PromoCode? PromoCode { get; set; }
        public int LoyaltyPercent { get; set; }
        public int DiscountPercent { get; set; }
        public int DiscountAmount { get; set; }
        public int BonusAvailable { get; set; }
        public int BonusMax { get; set; }
        public int BonusUsed { get; set; }
        public int Total { get; set; }
        public int BonusEarned { get; set; }
        public string DiscountSource { get; set; } = "";
    }

    /// <summary>Полный расчёт заказа на выбранные места.</summary>
    public async Task<Quote> QuoteAsync(Session session, List<Seat> seats, User? customer, PromoCode? promo, int bonusWanted)
    {
        var fill = await FillAsync(session.Id);
        var cats = await db.SeatCategories.ToDictionaryAsync(c => c.Id);
        var lines = seats.Select(s => new SeatQuote(s, SeatPrice(session.BasePrice, cats[s.SeatCategoryId].PricePercent, session.StartTime, fill))).ToList();
        var q = new Quote { Seats = lines, SubTotal = lines.Sum(l => l.Price) };

        // Акция и промокод не суммируются — берётся большая скидка. Персональная скидка уровня добавляется к ней.
        q.Promotion = await BestPromotionAsync(session, seats.Count);
        int promoPercent = q.Promotion?.DiscountPercent ?? 0;
        if (promo != null && promo.DiscountPercent > promoPercent)
        {
            q.PromoCode = promo;
            q.Promotion = null;
            promoPercent = promo.DiscountPercent;
        }
        var level = customer != null && customer.Role?.Code is null or RoleCodes.Viewer ? Loyalty.Of(customer!.TotalSpent) : null;
        q.LoyaltyPercent = level?.DiscountPercent ?? 0;
        q.DiscountPercent = Math.Min(MaxTotalDiscountPercent, promoPercent + q.LoyaltyPercent);
        q.DiscountAmount = (int)Math.Round(q.SubTotal * q.DiscountPercent / 100.0, MidpointRounding.AwayFromZero);
        var parts = new List<string>();
        if (q.Promotion != null) parts.Add($"акция «{q.Promotion.Name}» {q.Promotion.DiscountPercent} %");
        if (q.PromoCode != null) parts.Add($"промокод {q.PromoCode.Code} {q.PromoCode.DiscountPercent} %");
        if (q.LoyaltyPercent > 0) parts.Add($"{level!.Name.ToLower()} уровень {q.LoyaltyPercent} %");
        q.DiscountSource = string.Join(" + ", parts);

        int afterDiscount = q.SubTotal - q.DiscountAmount;
        q.BonusAvailable = customer?.BonusPoints ?? 0;
        q.BonusMax = Math.Min(q.BonusAvailable, afterDiscount * Loyalty.MaxBonusPayPercent / 100);
        q.BonusUsed = Math.Clamp(bonusWanted, 0, q.BonusMax);
        q.Total = afterDiscount - q.BonusUsed;
        q.BonusEarned = level == null ? 0 : q.Total * level.BonusPercent / 100;
        return q;
    }

    /// <summary>
    /// Распределяет итоговую сумму заказа по билетам пропорционально цене мест
    /// (нужно, чтобы при возврате одного билета вернуть ровно его долю).
    /// </summary>
    public static List<int> Distribute(int total, IReadOnlyList<int> prices)
    {
        int sum = prices.Sum();
        var result = new List<int>();
        int rest = total;
        for (int i = 0; i < prices.Count; i++)
        {
            int part = i == prices.Count - 1 ? rest : (int)Math.Round((double)total * prices[i] / Math.Max(1, sum));
            result.Add(part);
            rest -= part;
        }
        return result;
    }
}
