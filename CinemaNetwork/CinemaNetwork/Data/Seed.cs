using Microsoft.AspNetCore.Identity;

namespace CinemaNetwork.Data;

/// <summary>
/// Демонстрационные данные: 3 кинотеатра, 7 залов, фильмы, расписание (2 недели истории + неделя вперёд),
/// продажи, кинобар, персонал, акции, посетители. Заполняется один раз, если база пустая.
/// </summary>
public static class Seed
{
    public const int HistoryDays = 14;
    public const int FutureDays = 7;

    public static async Task RunAsync(AppDb db, IPasswordHasher<User> hasher)
    {
        if (await db.Roles.AnyAsync()) return;
        var rnd = new Random(42);
        db.ChangeTracker.AutoDetectChangesEnabled = false;

        // ---------- роли ----------
        var roles = new Dictionary<string, Role>
        {
            [RoleCodes.NetAdmin] = new() { Code = RoleCodes.NetAdmin, Name = "Администратор сети" },
            [RoleCodes.Director] = new() { Code = RoleCodes.Director, Name = "Руководитель сети" },
            [RoleCodes.CinemaAdmin] = new() { Code = RoleCodes.CinemaAdmin, Name = "Администратор кинотеатра" },
            [RoleCodes.Cashier] = new() { Code = RoleCodes.Cashier, Name = "Кассир" },
            [RoleCodes.Controller] = new() { Code = RoleCodes.Controller, Name = "Контролёр" },
            [RoleCodes.Distributor] = new() { Code = RoleCodes.Distributor, Name = "Менеджер по прокату" },
            [RoleCodes.Viewer] = new() { Code = RoleCodes.Viewer, Name = "Посетитель" },
        };
        db.Roles.AddRange(roles.Values);

        var cats = new[]
        {
            new SeatCategory { Code = "STD", Name = "Стандарт", PricePercent = 100, Color = "#3ea6ff" },
            new SeatCategory { Code = "CMF", Name = "Комфорт", PricePercent = 130, Color = "#22c55e" },
            new SeatCategory { Code = "VIP", Name = "VIP", PricePercent = 170, Color = "#f5b301" },
        };
        db.SeatCategories.AddRange(cats);

        // ---------- кинотеатры и залы ----------
        var cinemas = new[]
        {
            new Cinema { Name = "Звезда", City = "Тирасполь", Address = "ул. 25 Октября, 110", Phone = "+373 533 2-10-10", Email = "zvezda@kinoset.local",
                OpensAt = new(9, 0, 0), ClosesAt = new(23, 59, 0), Description = "Флагманский кинотеатр сети: зал IMAX, VIP-зал с креслами-реклайнерами, кинобар." },
            new Cinema { Name = "Космос", City = "Бендеры", Address = "ул. Ленина, 15", Phone = "+373 552 2-20-20", Email = "kosmos@kinoset.local",
                OpensAt = new(10, 0, 0), ClosesAt = new(23, 30, 0), Description = "Уютный кинотеатр в центре города, два зала с поддержкой 3D." },
            new Cinema { Name = "Аврора", City = "Рыбница", Address = "ул. Кирова, 7", Phone = "+373 555 3-30-30", Email = "avrora@kinoset.local",
                OpensAt = new(10, 0, 0), ClosesAt = new(23, 0, 0), Description = "Семейный кинотеатр: мультфильмы по утрам, тематические показы по выходным." },
        };
        db.Cinemas.AddRange(cinemas);
        await db.SaveChangesAsync();

        var halls = new List<Hall>
        {
            new() { CinemaId = cinemas[0].Id, Name = "Зал 1 IMAX", Rows = 10, SeatsPerRow = 14, Formats = "2D,3D,IMAX", Equipment = "Лазерный проектор IMAX, звук Dolby Atmos, экран 22 м" },
            new() { CinemaId = cinemas[0].Id, Name = "Зал 2", Rows = 8, SeatsPerRow = 12, Formats = "2D,3D", Equipment = "Проектор Christie 4K, звук 7.1" },
            new() { CinemaId = cinemas[0].Id, Name = "VIP-зал", Rows = 4, SeatsPerRow = 8, Formats = "2D", Equipment = "Кресла-реклайнеры, обслуживание официантом, проектор 4K" },
            new() { CinemaId = cinemas[1].Id, Name = "Большой зал", Rows = 9, SeatsPerRow = 12, Formats = "2D,3D", Equipment = "Проектор Barco 4K, звук 7.1" },
            new() { CinemaId = cinemas[1].Id, Name = "Малый зал", Rows = 6, SeatsPerRow = 10, Formats = "2D", Equipment = "Проектор Full HD, звук 5.1" },
            new() { CinemaId = cinemas[2].Id, Name = "Зал «Солнечный»", Rows = 8, SeatsPerRow = 12, Formats = "2D,3D", Equipment = "Проектор NEC 4K, звук 7.1" },
            new() { CinemaId = cinemas[2].Id, Name = "Зал «Уютный»", Rows = 5, SeatsPerRow = 8, Formats = "2D", Equipment = "Проектор Full HD, звук 5.1, диваны" },
        };
        db.Halls.AddRange(halls);
        await db.SaveChangesAsync();
        foreach (var h in halls) db.Seats.AddRange(BuildSeats(h, cats));
        await db.SaveChangesAsync();
        var broken = await db.Seats.FirstAsync(s => s.HallId == halls[1].Id && s.Row == 3 && s.Number == 5);
        broken.IsBroken = true;
        db.Update(broken);

        // ---------- фильмы ----------
        var genres = new[] { "Фантастика", "Комедия", "Драма", "Мультфильм", "Боевик", "Ужасы", "Приключения", "Триллер" }
            .ToDictionary(n => n, n => new Genre { Name = n });
        db.Genres.AddRange(genres.Values);
        var today = DateTime.Today;
        Movie M(string title, string genre, int dur, string age, double rating, string formats, string? poster, int startDays, int endDays,
                string director, string cast, string country, string desc) => new()
        {
            Title = title, Genre = genres[genre], DurationMin = dur, AgeRating = age, Rating = rating, Formats = formats, Poster = poster,
            RentalStart = today.AddDays(startDays), RentalEnd = today.AddDays(endDays), Year = today.AddDays(startDays).Year,
            Director = director, Cast = cast, Country = country, Description = desc,
        };
        var movies = new[]
        {
            M("Звёздный рубеж", "Фантастика", 142, "12+", 8.4, "2D,3D,IMAX", "/posters/star.jpg", -20, 25, "А. Вершинин", "М. Соколов, Е. Ларина, П. Зуев", "Россия",
              "Экипаж исследовательского корабля получает сигнал с края галактики и отправляется туда, откуда ещё никто не возвращался."),
            M("Бабушка на связи", "Комедия", 98, "6+", 7.6, "2D", "/posters/grandma.jpg", -18, 20, "Е. Котова", "Л. Артемьева, И. Гусев", "Россия",
              "Бабушка осваивает смартфон и случайно становится звездой соцсетей. Внуки в шоке, соседи в восторге."),
            M("Тихий берег", "Драма", 117, "16+", 7.9, "2D", "/posters/shore.jpg", -16, 15, "М. Лаврентьев", "А. Белова, С. Крылов", "Беларусь",
              "Двое взрослых детей возвращаются в дом у моря, чтобы разобраться с прошлым семьи."),
            M("Котёнок Тим и большой город", "Мультфильм", 85, "0+", 8.1, "2D,3D", "/posters/kitten.jpg", -21, 30, "О. Рябова", "Голоса: Д. Нечаев, В. Ланская", "Россия",
              "Маленький котёнок теряется в огромном городе и находит друзей там, где не ждал."),
            M("Последний рубеж", "Боевик", 128, "18+", 7.2, "2D,IMAX", "/posters/action.jpg", -12, 18, "Д. Громов", "К. Орлов, Т. Мирная", "США",
              "Бывший спецназовец получает последнее задание — и оно оказывается личным."),
            M("Дом на холме", "Ужасы", 104, "18+", 6.8, "2D", "/posters/house.jpg", -14, 10, "С. Орлов", "Н. Вербицкая, Р. Ахмедов", "Великобритания",
              "Семья покупает старый дом по подозрительно низкой цене. Теперь понятно почему."),
            M("Тайна северного маяка", "Приключения", 111, "12+", 8.0, "2D,3D", "/posters/lighthouse.jpg", -10, 28, "И. Белова", "Г. Сазонов, М. Ким", "Норвегия",
              "Школьники находят карту в старом маяке и попадают в настоящее приключение."),
            M("Старый фильм", "Драма", 95, "12+", 7.0, "2D", "/posters/old.jpg", -45, -15, "Н. Петров", "О. Смирнова, В. Карпов", "Россия",
              "Киномеханик провинциального кинотеатра пытается спасти его от закрытия. Прокат завершён."),
            M("Код доступа", "Триллер", 119, "16+", 0, "2D,IMAX", null, 5, 40, "В. Ремез", "А. Луговой, Д. Чайка", "Россия",
              "Хакер случайно получает доступ к системе, которую лучше было не трогать. Скоро в прокате."),
            M("Лето в Каникулярске", "Комедия", 92, "6+", 0, "2D", null, 9, 45, "Ю. Степанова", "Е. Вольская, К. Петров", "Россия",
              "Весёлая семейная комедия о лете, которое пошло не по плану. Скоро в прокате."),
        };
        db.Movies.AddRange(movies);
        await db.SaveChangesAsync();

        // ---------- пользователи ----------
        User U(string login, string pass, string name, string email, string role, Cinema? c = null, string? phone = null) =>
            new() { Login = login, FullName = name, Email = email, Role = roles[role], CinemaId = c?.Id, Phone = phone, PasswordHash = hasher.HashPassword(null!, pass) };
        var admin = U("admin", "Admin123", "Сергеев Андрей Викторович", "admin@kinoset.local", RoleCodes.NetAdmin);
        var director = U("director", "Director123", "Волкова Елена Сергеевна", "director@kinoset.local", RoleCodes.Director);
        var zAdmin = U("zvezda", "Admin123", "Ткаченко Олег Иванович", "zvezda.admin@kinoset.local", RoleCodes.CinemaAdmin, cinemas[0]);
        var kAdmin = U("kosmos", "Admin123", "Бойко Наталья Петровна", "kosmos.admin@kinoset.local", RoleCodes.CinemaAdmin, cinemas[1]);
        var cashiers = new[]
        {
            U("kassa1", "Cashier123", "Мельник Ирина Андреевна", "kassa1@kinoset.local", RoleCodes.Cashier, cinemas[0]),
            U("kassa2", "Cashier123", "Руденко Павел Олегович", "kassa2@kinoset.local", RoleCodes.Cashier, cinemas[1]),
            U("kassa3", "Cashier123", "Гуцу Марина Викторовна", "kassa3@kinoset.local", RoleCodes.Cashier, cinemas[2]),
        };
        var control = U("kontrol", "Control123", "Лупашко Дмитрий Сергеевич", "kontrol@kinoset.local", RoleCodes.Controller, cinemas[0]);
        var prokat = U("prokat", "Prokat123", "Исаева Анна Михайловна", "prokat@kinoset.local", RoleCodes.Distributor);
        var viewer = U("viewer", "Viewer123", "Петров Иван Николаевич", "viewer@mail.ru", RoleCodes.Viewer, phone: "+373 777 11111");
        viewer.BirthDate = new DateTime(2004, 5, 12);
        db.Users.AddRange(admin, director, zAdmin, kAdmin, control, prokat, viewer);
        db.Users.AddRange(cashiers);
        string[] first = { "Анна", "Дмитрий", "Мария", "Алексей", "Екатерина", "Никита", "Ольга", "Артём", "Виктория", "Максим", "Дарья", "Кирилл", "Юлия", "Илья", "Полина" };
        string[] last = { "Иванов", "Смирнов", "Кузнецов", "Попов", "Васильев", "Морозов", "Новиков", "Фёдоров", "Козлов", "Лебедев" };
        var viewers = new List<User> { viewer };
        for (int i = 0; i < 24; i++)
        {
            var f = first[i % first.Length];
            var female = f.EndsWith("а") || f.EndsWith("я");
            var l = last[(i * 7) % last.Length] + (female ? "а" : "");
            var u = U($"user{i + 1:D2}", "Viewer123", $"{l} {f}", $"user{i + 1:D2}@mail.ru", RoleCodes.Viewer, phone: $"+373 777 2{i:D4}");
            u.BirthDate = today.AddYears(-rnd.Next(14, 60)).AddDays(-rnd.Next(365));
            u.CreatedAt = today.AddDays(-rnd.Next(1, 120));
            viewers.Add(u);
        }
        db.Users.AddRange(viewers.Skip(1));
        await db.SaveChangesAsync();

        // ---------- персонал и графики ----------
        var employees = new List<Employee>
        {
            new() { FullName = zAdmin.FullName, Position = "Администратор кинотеатра", Phone = "+373 777 30001", Email = zAdmin.Email, CinemaId = cinemas[0].Id, UserId = zAdmin.Id, HireDate = today.AddYears(-3) },
            new() { FullName = kAdmin.FullName, Position = "Администратор кинотеатра", Phone = "+373 777 30002", Email = kAdmin.Email, CinemaId = cinemas[1].Id, UserId = kAdmin.Id, HireDate = today.AddYears(-2) },
            new() { FullName = cashiers[0].FullName, Position = "Кассир", Phone = "+373 777 30003", Email = cashiers[0].Email, CinemaId = cinemas[0].Id, UserId = cashiers[0].Id, HireDate = today.AddYears(-1) },
            new() { FullName = cashiers[1].FullName, Position = "Кассир", Phone = "+373 777 30004", Email = cashiers[1].Email, CinemaId = cinemas[1].Id, UserId = cashiers[1].Id, HireDate = today.AddMonths(-8) },
            new() { FullName = cashiers[2].FullName, Position = "Кассир", Phone = "+373 777 30005", Email = cashiers[2].Email, CinemaId = cinemas[2].Id, UserId = cashiers[2].Id, HireDate = today.AddMonths(-5) },
            new() { FullName = control.FullName, Position = "Контролёр", Phone = "+373 777 30006", Email = control.Email, CinemaId = cinemas[0].Id, UserId = control.Id, HireDate = today.AddMonths(-10) },
            new() { FullName = prokat.FullName, Position = "Менеджер по прокату", Phone = "+373 777 30007", Email = prokat.Email, UserId = prokat.Id, HireDate = today.AddYears(-2) },
            new() { FullName = director.FullName, Position = "Руководитель", Phone = "+373 777 30008", Email = director.Email, UserId = director.Id, HireDate = today.AddYears(-5) },
            new() { FullName = "Чебан Виталий Петрович", Position = "Технический специалист", Phone = "+373 777 30009", Email = "tech1@kinoset.local", CinemaId = cinemas[0].Id, HireDate = today.AddYears(-4) },
            new() { FullName = "Попеску Роман Ильич", Position = "Технический специалист", Phone = "+373 777 30010", Email = "tech2@kinoset.local", CinemaId = cinemas[1].Id, HireDate = today.AddYears(-1) },
            new() { FullName = "Зайцева Алина Олеговна", Position = "Бармен", Phone = "+373 777 30011", Email = "bar1@kinoset.local", CinemaId = cinemas[0].Id, HireDate = today.AddMonths(-6) },
            new() { FullName = "Ковальчук Денис Андреевич", Position = "Контролёр", Phone = "+373 777 30012", Email = "kontrol2@kinoset.local", CinemaId = cinemas[1].Id, HireDate = today.AddMonths(-3) },
        };
        db.Employees.AddRange(employees);
        await db.SaveChangesAsync();
        foreach (var e in employees.Where(e => e.CinemaId != null))
            for (int d = -3; d < FutureDays; d++)
            {
                var day = today.AddDays(d);
                if ((d + e.Id) % 7 is 5 or 6) continue; // два выходных в неделю
                bool morning = (d + e.Id) % 2 == 0;
                db.WorkShifts.Add(new WorkShift
                {
                    EmployeeId = e.Id, CinemaId = e.CinemaId!.Value, Date = day,
                    StartTime = morning ? new TimeSpan(9, 0, 0) : new TimeSpan(15, 0, 0),
                    EndTime = morning ? new TimeSpan(17, 0, 0) : new TimeSpan(23, 30, 0),
                });
            }

        // ---------- кинобар ----------
        var products = new[]
        {
            new BarProduct { Name = "Попкорн солёный, большой", Category = "Попкорн", Price = 60 },
            new BarProduct { Name = "Попкорн карамельный, большой", Category = "Попкорн", Price = 70 },
            new BarProduct { Name = "Попкорн солёный, малый", Category = "Попкорн", Price = 40 },
            new BarProduct { Name = "Кола 0,5 л", Category = "Напитки", Price = 30 },
            new BarProduct { Name = "Вода без газа 0,5 л", Category = "Напитки", Price = 15 },
            new BarProduct { Name = "Сок апельсиновый 0,3 л", Category = "Напитки", Price = 25 },
            new BarProduct { Name = "Кофе капучино", Category = "Напитки", Price = 35 },
            new BarProduct { Name = "Начос с сырным соусом", Category = "Снеки", Price = 55 },
            new BarProduct { Name = "Шоколадный батончик", Category = "Снеки", Price = 20 },
            new BarProduct { Name = "Хот-дог", Category = "Снеки", Price = 45 },
        };
        db.BarProducts.AddRange(products);
        await db.SaveChangesAsync();
        foreach (var c in cinemas)
            foreach (var p in products)
                db.BarStocks.Add(new BarStock { CinemaId = c.Id, BarProductId = p.Id, Quantity = rnd.Next(40, 150), MinQuantity = 20 });
        await db.SaveChangesAsync();
        // Несколько товаров заканчиваются — для демонстрации контроля минимальных остатков
        foreach (var st in await db.BarStocks.Where(s => s.CinemaId == cinemas[0].Id && (s.BarProductId == products[1].Id || s.BarProductId == products[7].Id)).ToListAsync())
        {
            st.Quantity = 8;
            db.Update(st);
        }
        db.SupplyOrders.Add(new SupplyOrder { CinemaId = cinemas[0].Id, BarProductId = products[1].Id, Quantity = 100, Supplier = "ООО «Попкорн-Снаб»", Status = SupplyStatus.Sent, CreatedById = zAdmin.Id, CreatedAt = today.AddDays(-1) });

        // ---------- акции и промокоды ----------
        db.Promotions.AddRange(
            new Promotion { Name = "Утренние сеансы", Description = "Скидка 20 % на сеансы до 12:00 каждый день.", DiscountPercent = 20, TimeFrom = new(0, 0, 0), TimeTo = new(11, 59, 0), StartDate = today.AddDays(-30), EndDate = today.AddDays(60) },
            new Promotion { Name = "Кино-среда", Description = "Каждую среду скидка 15 % на все сеансы сети.", DiscountPercent = 15, WeekDays = "3", StartDate = today.AddDays(-30), EndDate = today.AddDays(60) },
            new Promotion { Name = "Семейный поход", Description = "От 4 билетов в одном заказе — скидка 10 %.", DiscountPercent = 10, MinTickets = 4, StartDate = today.AddDays(-30), EndDate = today.AddDays(60) },
            new Promotion { Name = "Мультфильм выходного дня", Description = "Скидка 25 % на «Котёнок Тим» в кинотеатре «Аврора».", DiscountPercent = 25, MovieId = movies[3].Id, CinemaId = cinemas[2].Id, WeekDays = "6,7", StartDate = today.AddDays(-7), EndDate = today.AddDays(30) });
        db.PromoCodes.AddRange(
            new PromoCode { Code = "KINO2026", DiscountPercent = 10, MaxUses = 500, ValidFrom = today.AddDays(-30), ValidTo = today.AddDays(90), Description = "Промокод из рекламы в соцсетях" },
            new PromoCode { Code = "WELCOME", DiscountPercent = 30, MaxUses = 100, ValidFrom = today.AddDays(-30), ValidTo = today.AddDays(60), Description = "Скидка на первый заказ" },
            new PromoCode { Code = "SUMMER25", DiscountPercent = 25, MaxUses = 50, ValidFrom = today.AddDays(-120), ValidTo = today.AddDays(-60), Description = "Летняя акция (истекла)" });

        // ---------- расписание ----------
        var times = new[] { new TimeSpan(10, 0, 0), new TimeSpan(13, 0, 0), new TimeSpan(16, 30, 0), new TimeSpan(20, 0, 0) };
        var sessions = new List<Session>();
        for (int d = -HistoryDays; d < FutureDays; d++)
        {
            var day = today.AddDays(d);
            for (int hi = 0; hi < halls.Count; hi++)
            {
                var h = halls[hi];
                for (int ti = 0; ti < times.Length; ti++)
                {
                    var start = day.Add(times[ti]);
                    var candidates = movies.Where(m => m.RentalStart.Date <= day && m.RentalEnd.Date >= day).ToList();
                    if (ti == 0) candidates = candidates.Where(m => m.AgeRating is "0+" or "6+" or "12+").ToList(); // утром — семейные фильмы
                    if (candidates.Count == 0) continue;
                    var m = candidates[(d + 30 + hi * 3 + ti) % candidates.Count];
                    var format = h.Supports("IMAX") && m.HasFormat("IMAX") && ti >= 2 ? "IMAX"
                        : h.Supports("3D") && m.HasFormat("3D") && ti == 1 ? "3D" : "2D";
                    int basePrice = format switch { "IMAX" => 200, "3D" => 160, _ => 120 } + (h.Name.StartsWith("VIP") ? 40 : 0);
                    sessions.Add(new Session { MovieId = m.Id, HallId = h.Id, StartTime = start, Format = format, BasePrice = basePrice });
                }
            }
        }
        var night = sessions.First(s => s.StartTime.Date == today.AddDays(2) && s.HallId == halls[0].Id && s.StartTime.Hour == 20);
        night.EventTitle = "Ночь фантастики: показ с лекцией";
        db.Sessions.AddRange(sessions);
        await db.SaveChangesAsync();

        // ---------- история продаж (прошедшие сеансы и уже проданные билеты на будущие) ----------
        var allSeats = await db.Seats.Include(s => s.Category).ToListAsync();
        var seatsByHall = allSeats.GroupBy(s => s.HallId).ToDictionary(g => g.Key, g => g.Where(s => !s.IsBroken).ToList());
        var popularity = movies.ToDictionary(m => m.Id, m => 0.25 + m.Rating / 20.0);
        var cashierByCinema = cashiers.ToDictionary(c => c.CinemaId!.Value);
        var shifts = new Dictionary<(int, DateTime), CashShift>();
        var orders = new List<Order>();
        var ops = new List<CashOperation>();
        var bonus = new List<BonusTransaction>();
        int orderNo = 1, ticketNo = 1;
        var now = DateTime.Now;
        foreach (var s in sessions.Where(s => s.StartTime < today.AddDays(3)))
        {
            var hall = halls.First(h => h.Id == s.HallId);
            var free = seatsByHall[hall.Id].OrderBy(_ => rnd.Next()).ToList();
            double fill = popularity[s.MovieId] * (s.StartTime.Hour >= 18 ? 1.3 : s.StartTime.Hour < 12 ? 0.6 : 1.0)
                          * (s.StartTime.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 1.25 : 1.0) * (0.6 + rnd.NextDouble() * 0.5);
            if (s.StartTime > now) fill *= s.StartTime < now.AddDays(1) ? 0.5 : 0.25;
            int target = (int)Math.Min(free.Count, Math.Round(free.Count * Math.Min(0.97, fill)));
            int idx = 0;
            while (idx < target)
            {
                int n = Math.Min(target - idx, rnd.Next(1, 5));
                var chosen = free.Skip(idx).Take(n).ToList();
                idx += n;
                var created = s.StartTime.AddHours(-rnd.Next(1, 72)).AddMinutes(-rnd.Next(60));
                if (created > now) created = now.AddMinutes(-rnd.Next(5, 120));
                bool online = rnd.NextDouble() < 0.55;
                var customer = online || rnd.NextDouble() < 0.3 ? viewers[rnd.Next(viewers.Count)] : null;
                if (online && customer == null) customer = viewers[rnd.Next(viewers.Count)];
                var cashier = online ? null : cashierByCinema[hall.CinemaId];
                CashShift? shift = null;
                if (cashier != null)
                {
                    var key = (hall.CinemaId, created.Date);
                    if (!shifts.TryGetValue(key, out shift))
                    {
                        shift = new CashShift
                        {
                            CinemaId = hall.CinemaId, CashierId = cashier.Id, OpenedAt = created.Date.AddHours(9), OpeningCash = 500,
                            ClosedAt = created.Date < today ? created.Date.AddHours(23).AddMinutes(45) : null,
                        };
                        shifts[key] = shift;
                    }
                }
                var prices = chosen.Select(c => PricingService.SeatPrice(s.BasePrice, c.Category.PricePercent, s.StartTime, 0.3)).ToList();
                int sub = prices.Sum();
                int disc = s.StartTime.Hour < 12 ? sub * 20 / 100 : 0;
                int total = sub - disc;
                var payment = online ? PaymentMethod.Online : rnd.NextDouble() < 0.5 ? PaymentMethod.Cash : PaymentMethod.Card;
                bool returned = s.StartTime < now && rnd.NextDouble() < 0.03;
                var o = new Order
                {
                    Number = $"{created:yyMMdd}{orderNo++:D5}", SessionId = s.Id, UserId = customer?.Id,
                    CustomerName = customer?.FullName ?? "Покупатель в кассе", Status = returned ? OrderStatus.Returned : OrderStatus.Paid,
                    Channel = online ? "Сайт" : "Касса", Payment = payment, CreatedAt = created, PaidAt = created, CashierId = cashier?.Id,
                    CashShift = shift, SubTotal = sub, DiscountAmount = disc, Total = total, RefundedAmount = returned ? total : 0,
                };
                var shares = PricingService.Distribute(total, prices);
                for (int i = 0; i < chosen.Count; i++)
                    o.Tickets.Add(new Ticket
                    {
                        Session = s, Row = chosen[i].Row, Seat = chosen[i].Number, CategoryName = chosen[i].Category.Name,
                        BasePrice = prices[i], Price = shares[i], Code = $"D{ticketNo++:D7}", QrToken = Guid.NewGuid().ToString("N"),
                        Status = returned ? TicketStatus.Returned : TicketStatus.Paid,
                        CheckedInAt = !returned && s.StartTime < now && rnd.NextDouble() < 0.85 ? s.StartTime.AddMinutes(-rnd.Next(1, 30)) : null,
                    });
                if (returned) idx -= n; // места снова свободны
                orders.Add(o);
                ops.Add(new CashOperation { CashShift = shift, CinemaId = hall.CinemaId, UserId = cashier?.Id ?? customer?.Id, Kind = CashOperationKind.TicketSale, Method = payment, Amount = total, Order = o, CreatedAt = created, Note = $"Заказ {o.Number}" });
                if (returned)
                    ops.Add(new CashOperation { CashShift = shift, CinemaId = hall.CinemaId, UserId = cashier?.Id ?? customer?.Id, Kind = CashOperationKind.TicketRefund, Method = payment, Amount = total, Order = o, CreatedAt = created.AddHours(1), Note = $"Возврат по заказу {o.Number}" });
                else if (customer != null)
                {
                    var level = Loyalty.Of(customer.TotalSpent);
                    o.BonusEarned = total * level.BonusPercent / 100;
                    customer.BonusPoints += o.BonusEarned;
                    customer.TotalSpent += total;
                    if (o.BonusEarned > 0) bonus.Add(new BonusTransaction { User = customer, Points = o.BonusEarned, Reason = $"Начисление за заказ {o.Number} ({level.BonusPercent} %)", Order = o, CreatedAt = created });
                }
                if (returned) break;
            }
        }
        db.ChangeTracker.AutoDetectChangesEnabled = true;
        db.CashShifts.AddRange(shifts.Values);
        db.Orders.AddRange(orders);
        db.CashOperations.AddRange(ops);
        db.BonusTransactions.AddRange(bonus);
        foreach (var v in viewers) db.Update(v);
        await db.SaveChangesAsync();

        // ---------- продажи кинобара ----------
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        foreach (var ((cinemaId, day), shift) in shifts)
        {
            int checks = rnd.Next(8, 20);
            for (int i = 0; i < checks; i++)
            {
                var t = day.AddHours(rnd.Next(10, 22)).AddMinutes(rnd.Next(60));
                if (t > now) continue;
                var sale = new BarSale { CinemaId = cinemaId, CashierId = shift.CashierId, CashShiftId = shift.Id, Payment = rnd.NextDouble() < 0.5 ? PaymentMethod.Cash : PaymentMethod.Card, CreatedAt = t };
                foreach (var p in products.OrderBy(_ => rnd.Next()).Take(rnd.Next(1, 4)))
                    sale.Items.Add(new BarSaleItem { BarProductId = p.Id, Quantity = rnd.Next(1, 3), Price = p.Price });
                sale.Total = sale.Items.Sum(x => x.Price * x.Quantity);
                db.BarSales.Add(sale);
                db.CashOperations.Add(new CashOperation { CashShiftId = shift.Id, CinemaId = cinemaId, UserId = shift.CashierId, Kind = CashOperationKind.BarSale, Method = sale.Payment, Amount = sale.Total, CreatedAt = t, Note = "Чек кинобара" });
            }
        }
        db.ChangeTracker.AutoDetectChangesEnabled = true;
        await db.SaveChangesAsync();

        // ---------- заявки на обслуживание и уведомления ----------
        db.MaintenanceRequests.AddRange(
            new MaintenanceRequest { HallId = halls[1].Id, Title = "Сломано кресло: ряд 3, место 5", Description = "Не откидывается спинка, кресло выведено из продажи.", Priority = "Средний", Status = MaintenanceStatus.InProgress, CreatedById = control.Id, AssignedEmployeeId = employees[8].Id, CreatedAt = today.AddDays(-2) },
            new MaintenanceRequest { HallId = halls[0].Id, Title = "Шум в левом канале звука", Description = "На громких сценах слышен треск в левых колонках.", Priority = "Высокий", Status = MaintenanceStatus.Open, CreatedById = zAdmin.Id, CreatedAt = today.AddHours(-5) },
            new MaintenanceRequest { HallId = halls[3].Id, Title = "Замена лампы проектора", Description = "Плановая замена по наработке.", Priority = "Низкий", Status = MaintenanceStatus.Done, CreatedById = kAdmin.Id, AssignedEmployeeId = employees[9].Id, CreatedAt = today.AddDays(-9), ClosedAt = today.AddDays(-8), Resolution = "Лампа заменена, яркость в норме." });
        db.Notifications.AddRange(
            new Notification { UserId = viewer.Id, Title = "Добро пожаловать!", Text = "Спасибо за регистрацию. За каждую покупку начисляются бонусы, которыми можно оплатить до 30 % заказа.", Link = "/Cabinet/Bonuses", CreatedAt = today.AddDays(-10), IsRead = true },
            new Notification { UserId = viewer.Id, Title = "Скоро в прокате: «Код доступа»", Text = $"Новый триллер выходит {movies[8].RentalStart:dd.MM}. Билеты уже в продаже.", Link = $"/Movies/Details/{movies[8].Id}" },
            new Notification { UserId = viewer.Id, Title = "Кино-среда", Text = "Каждую среду скидка 15 % на все сеансы сети.", Link = "/Promotions" });
        db.AuditLog.Add(new AuditEntry { UserLogin = "система", Action = "Создание базы", Details = "База данных создана и заполнена демонстрационными данными." });
        await db.SaveChangesAsync();
    }

    /// <summary>Места зала: последний ряд — VIP, предпоследний — «Комфорт», в VIP-зале все места VIP.</summary>
    public static IEnumerable<Seat> BuildSeats(Hall h, SeatCategory[] cats)
    {
        for (int r = 1; r <= h.Rows; r++)
            for (int n = 1; n <= h.SeatsPerRow; n++)
            {
                var cat = h.Name.StartsWith("VIP") || r == h.Rows ? cats[2] : r == h.Rows - 1 ? cats[1] : cats[0];
                yield return new Seat { HallId = h.Id, Row = r, Number = n, SeatCategoryId = cat.Id };
            }
    }
}
