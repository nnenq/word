using Microsoft.AspNetCore.Mvc;

namespace CinemaNetwork.Pages.Control;

/// <summary>Проверка электронных билетов на входе в зал (QR-код с камеры или номер билета вручную).</summary>
public class IndexModel : AppPage
{
    readonly AppDb db; readonly TicketCheckService checker;
    public IndexModel(AppDb db, TicketCheckService checker) { this.db = db; this.checker = checker; }
    [BindProperty] public string Code { get; set; } = "";
    public TicketCheckService.Result? Result { get; set; }
    public List<Ticket> Recent { get; set; } = new();
    public int TodayCount { get; set; }

    public async Task OnGetAsync() => await LoadRecentAsync();

    public async Task OnPostAsync()
    {
        var me = await db.Users.FirstAsync(u => u.Id == Me);
        Result = await checker.CheckAsync(Code, me, mark: true);
        Code = "";
        ModelState.Clear();
        await LoadRecentAsync();
    }

    async Task LoadRecentAsync()
    {
        var today = DateTime.Today;
        var q = db.Tickets.Include(t => t.Session).ThenInclude(s => s.Movie).Include(t => t.Session).ThenInclude(s => s.Hall)
            .Where(t => t.CheckedById == Me && t.CheckedInAt >= today);
        TodayCount = await q.CountAsync();
        Recent = await q.OrderByDescending(t => t.CheckedInAt).Take(15).ToListAsync();
    }
}
