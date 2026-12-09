using Microsoft.AspNetCore.Mvc;

namespace CinemaNetwork.Pages.Tickets;

/// <summary>Покупка и бронирование билетов посетителем: схема зала, расчёт скидок, оплата онлайн или бронь.</summary>
public class BuyModel : AppPage
{
    readonly AppDb db; readonly OrderService orders; readonly PricingService pricing;
    public BuyModel(AppDb db, OrderService orders, PricingService pricing) { this.db = db; this.orders = orders; this.pricing = pricing; }

    public Session Session { get; set; } = null!;
    public List<OrderService.SeatView> Seats { get; set; } = new();
    public List<SeatCategory> Categories { get; set; } = new();
    public User Customer { get; set; } = null!;
    public string? Closed { get; set; }
    public bool CanBook { get; set; }
    public double Fill { get; set; }
    public PricingService.Quote? Quote { get; set; }
    public Promotion? Promotion { get; set; }

    [BindProperty] public string SeatKeys { get; set; } = "";
    [BindProperty] public string? PromoCode { get; set; }
    [BindProperty] public int BonusToUse { get; set; }

    async Task<bool> LoadAsync(int id)
    {
        var s = await db.Sessions.Include(x => x.Movie).ThenInclude(m => m.Genre).Include(x => x.Hall).ThenInclude(h => h.Cinema).FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return false;
        Session = s;
        Customer = await db.Users.Include(u => u.Role).FirstAsync(u => u.Id == Me);
        Seats = await orders.SeatMapAsync(s);
        Categories = await db.SeatCategories.OrderBy(c => c.PricePercent).ToListAsync();
        Closed = OrderService.SaleClosedReason(s);
        CanBook = OrderService.CanBook(s);
        Fill = await pricing.FillAsync(s.Id);
        Promotion = await pricing.BestPromotionAsync(s, 1);
        return true;
    }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        // Кассир продаёт билеты через своё рабочее место
        if (User.Is(Access.Cashier)) return Redirect($"/Cashier/Sell/{id}");
        return await LoadAsync(id) ? Page() : NotFound();
    }

    /// <summary>Предварительный расчёт: проверить промокод и бонусы, ничего не покупая.</summary>
    public async Task<IActionResult> OnPostQuoteAsync(int id)
    {
        if (!await LoadAsync(id)) return NotFound();
        var keys = (SeatKeys ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
        var chosen = Seats.Where(s => keys.Contains($"{s.Seat.Row}-{s.Seat.Number}") && s.State == OrderService.SeatState.Free).Select(s => s.Seat).ToList();
        if (chosen.Count == 0) { ModelState.AddModelError("", "Выберите места на схеме зала."); return Page(); }
        var (promo, err) = await pricing.CheckPromoAsync(PromoCode);
        if (err != null) ModelState.AddModelError(nameof(PromoCode), err);
        Quote = await pricing.QuoteAsync(Session, chosen, Customer, promo, BonusToUse);
        if (BonusToUse > Quote.BonusMax) ModelState.AddModelError(nameof(BonusToUse), $"Бонусами можно оплатить не больше {Quote.BonusMax} руб.");
        return Page();
    }

    public Task<IActionResult> OnPostPayAsync(int id) => CreateAsync(id, false);
    public Task<IActionResult> OnPostBookAsync(int id) => CreateAsync(id, true);

    async Task<IActionResult> CreateAsync(int id, bool book)
    {
        var me = await db.Users.Include(u => u.Role).FirstAsync(u => u.Id == Me);
        var (order, error) = await orders.CreateAsync(new OrderService.Request
        {
            SessionId = id, SeatKeys = new() { SeatKeys ?? "" }, BookOnly = book, Payment = PaymentMethod.Online,
            PromoCode = PromoCode, BonusToUse = BonusToUse, Customer = me, CustomerName = me.FullName,
        });
        if (order == null)
        {
            if (!await LoadAsync(id)) return NotFound();
            ModelState.AddModelError("", error!);
            return Page();
        }
        Success(book ? $"Места забронированы до {order.BookingExpiresAt:HH:mm}. Оплатите бронь в личном кабинете или в кассе кинотеатра."
                     : $"Оплата прошла успешно! Заказ {order.Number}, начислено бонусов: {order.BonusEarned}.");
        return Redirect($"/Cabinet/Order/{order.Id}");
    }
}
