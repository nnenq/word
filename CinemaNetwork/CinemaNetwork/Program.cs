using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.Extensions.WebEncoders;

var builder = WebApplication.CreateBuilder(args);

// ---------- База данных: SQLite (файл, ничего устанавливать не нужно) или SQL Server — в appsettings.json ----------
var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
builder.Services.AddDbContext<AppDb>(o =>
{
    if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
        o.UseSqlServer(builder.Configuration["Database:SqlServer"], x => x.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
    else
    {
        var cs = builder.Configuration["Database:Sqlite"] ?? "Data Source=App_Data/cinema.db";
        var file = cs.Replace("Data Source=", "", StringComparison.OrdinalIgnoreCase).Trim();
        if (!Path.IsPathRooted(file))
        {
            file = Path.Combine(builder.Environment.ContentRootPath, file);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            cs = $"Data Source={file}";
        }
        // Несколько Include-коллекций грузим отдельными запросами — без «декартова взрыва» строк
        o.UseSqlite(cs, x => x.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
    }
});

// ---------- Сервисы бизнес-логики ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<PricingService>();
builder.Services.AddScoped<CashService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<BarService>();
builder.Services.AddScoped<TicketCheckService>();
builder.Services.AddScoped<ScheduleService>();
builder.Services.AddScoped<AnalyticsService>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<BackupService>();
builder.Services.AddSingleton<UploadService>();
builder.Services.AddHostedService<BookingExpiryService>();

// ---------- Вход по cookie ----------
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.LogoutPath = "/Account/Logout";
        o.AccessDeniedPath = "/Account/AccessDenied";
        o.ExpireTimeSpan = TimeSpan.FromHours(10);
        o.SlidingExpiration = true;
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        // При каждом запросе проверяем: пользователь не удалён, не заблокирован, роль и кинотеатр не изменились
        o.Events.OnValidatePrincipal = async ctx =>
        {
            var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDb>();
            var id = ctx.Principal?.UserId() ?? 0;
            var user = await db.Users.Include(u => u.Role).AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            if (user == null || user.IsBlocked || user.Role.Code != ctx.Principal?.Role() || user.CinemaId != ctx.Principal?.CinemaId())
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });

// ---------- Разграничение прав доступа ----------
builder.Services.AddAuthorization(o =>
{
    o.AddPolicy("NetAdmin", p => p.RequireRole(Access.NetAdmin));
    o.AddPolicy("Staff", p => p.RequireRole(RoleCodes.Staff));
    o.AddPolicy("Analytics", p => p.RequireRole(Access.Analytics));
    o.AddPolicy("CinemaManage", p => p.RequireRole(Access.CinemaManage));
    o.AddPolicy("Schedule", p => p.RequireRole(Access.Schedule));
    o.AddPolicy("Marketing", p => p.RequireRole(Access.Marketing));
    o.AddPolicy("Cashier", p => p.RequireRole(Access.Cashier));
    o.AddPolicy("Control", p => p.RequireRole(Access.Control));
    o.AddPolicy("Maintenance", p => p.RequireRole(Access.Maintenance));
});

// Русский текст выводится в HTML как есть, без кодирования в &#x...;
builder.Services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/Cabinet");
    o.Conventions.AuthorizeFolder("/Tickets");
    o.Conventions.AuthorizeFolder("/Cashier", "Cashier");
    o.Conventions.AuthorizeFolder("/Control", "Control");
    o.Conventions.AuthorizeFolder("/Manage", "Staff");
    o.Conventions.AuthorizeFolder("/Reports", "Analytics");
}).AddMvcOptions(o =>
{
    o.ModelBinderProviders.Insert(0, new InvariantNumberBinderProvider());
    o.ModelBinderProviders.Insert(1, new SaneDateBinderProvider());
    // пустые обязательные строки — "", а не null; сообщения «обязательно» задаются явно атрибутами [Required] на русском
    o.ModelMetadataDetailsProviders.Add(new EmptyStringMetadataProvider());
    o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    db.Database.EnsureCreated();
    await Seed.RunAsync(db, scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>());
}

var ru = new CultureInfo("ru-RU");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(ru),
    SupportedCultures = new[] { ru },
    SupportedUICultures = new[] { ru },
});

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Error");
app.UseStatusCodePagesWithReExecute("/Error", "?code={0}");
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();

// Картинка QR-кода билета (содержимое формирует сам сайт: номер билета и секретный ключ)
app.MapGet("/qr", (string d) =>
    d.Length is > 0 and <= 100 ? Results.File(TicketCheckService.QrPng(d), "image/png") : Results.BadRequest())
    .RequireAuthorization();

// Проверка работоспособности: открывается ли база данных
app.MapGet("/health", async (AppDb db) =>
{
    bool ok;
    try { ok = await db.Database.CanConnectAsync(); } catch { ok = false; }
    return Results.Json(new { status = ok ? "ok" : "db-error", database = db.Database.ProviderName, time = DateTime.Now },
        statusCode: ok ? 200 : 503);
});

app.Run();

/// <summary>Вспомогательные данные для входа: заявки (claims) пользователя.</summary>
public static class AuthClaims
{
    public static ClaimsPrincipal Build(User u) => new(new ClaimsIdentity(new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, u.Id.ToString()),
        new(ClaimTypes.Name, u.Login),
        new(ClaimTypes.Role, u.Role.Code),
        new("FullName", u.FullName),
        new("RoleName", u.Role.Name),
        new("CinemaId", u.CinemaId?.ToString() ?? ""),
        new("CinemaName", u.Cinema?.Name ?? ""),
    }, CookieAuthenticationDefaults.AuthenticationScheme));
}
