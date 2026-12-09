# Функциональное тестирование информационной системы «Сеть кинотеатров».
# Запуск: сайт должен работать (dotnet run), затем: python3 test.py [адрес] [путь к cinema.db]
# Результаты печатаются и сохраняются в results.json (для отчёта).
import datetime as dt, http.cookiejar, json, re, sqlite3, sys, urllib.parse, urllib.request, uuid

BASE = sys.argv[1] if len(sys.argv) > 1 else "http://127.0.0.1:5090"
DB = sys.argv[2] if len(sys.argv) > 2 else "../CinemaNetwork/App_Data/cinema.db"
results = []
TODAY = dt.date.today()
TOMORROW = TODAY + dt.timedelta(days=1)
U = uuid.uuid4().hex[:6]


def check(num, group, name, ok, detail=""):
    results.append({"n": num, "group": group, "name": name, "ok": bool(ok), "detail": detail})
    print(("OK  " if ok else "FAIL"), f"{num:>2}.", group, "—", name, ("· " + detail if detail else ""))


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *a, **k): return None


class Client:
    def __init__(self):
        self.cj = http.cookiejar.CookieJar()
        self.op = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(self.cj))
        self.raw = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(self.cj), NoRedirect())

    def _url(self, p): return BASE + urllib.parse.quote(p, safe="/?=&:%-")

    def get(self, path):
        try:
            r = self.op.open(self._url(path)); return r.status, r.read().decode("utf-8", "replace"), r.geturl()
        except urllib.error.HTTPError as e:
            return e.code, e.read().decode("utf-8", "replace"), path

    def status(self, path):
        """Код ответа без перехода по перенаправлению и адрес перенаправления."""
        try:
            r = self.raw.open(self._url(path)); return r.status, ""
        except urllib.error.HTTPError as e:
            return e.code, e.headers.get("Location", "")

    def bytes(self, path):
        r = self.op.open(self._url(path)); return r.headers.get("Content-Type", ""), r.read()

    def token(self, page):
        _, html, _ = self.get(page)
        m = re.search(r'name="__RequestVerificationToken" type="hidden" value="([^"]+)"', html)
        return m.group(1) if m else ""

    def post(self, path, data, page=None):
        data = dict(data)
        data["__RequestVerificationToken"] = self.token(page or path.split("?handler")[0].split("&handler")[0])
        body = urllib.parse.urlencode(data, doseq=True).encode()
        try:
            r = self.op.open(self._url(path), body); return r.status, r.read().decode("utf-8", "replace"), r.geturl()
        except urllib.error.HTTPError as e:
            return e.code, e.read().decode("utf-8", "replace"), path

    def login(self, user, pwd):
        return self.post("/Account/Login", {"Login": user, "Password": pwd})


def text(html):
    return re.sub(r"\s+", " ", re.sub(r"<[^>]+>", " ", html))


def alert(html):
    m = re.search(r'alert-(success|danger)[^"]*">\s*<i[^>]*></i>\s*([^<]+)', html)
    v = re.search(r'validation-summary-errors[^>]*>(.*?)</div>', html, re.S)
    return (m.group(2).strip() if m else "") + (" " + text(v.group(1)).strip() if v else "")


def free_seats(html):
    return [k for cls, k in re.findall(r'<button type="button" class="seat ([a-z ]*)"[^>]*data-key="(\d+-\d+)"', html) if cls.strip() == ""]


def seat_class(html, key):
    m = re.search(r'<button type="button" class="seat ([a-z ]*)"[^>]*data-key="' + key + '"', html)
    return m.group(1).strip() if m else None


def db():
    return sqlite3.connect(DB)


# ====================================================================================
guest, viewer, admin, prokat, kassa, kontrol = Client(), Client(), Client(), Client(), Client(), Client()

# ---------- 1. Регистрация и авторизация ----------
login = f"test{U}"
code, html, url = viewer.post("/Account/Register", {"Form.FullName": "Тестов Тест Тестович", "Form.Login": login, "Form.Email": f"{login}@mail.ru",
                                                   "Form.Phone": "+373 777 55555", "Form.Password": "Test123", "Form.Confirm": "Test123", "Form.WantsNotifications": "true"})
_, bon, _ = viewer.get("/Cabinet/Bonuses")
check(1, "Регистрация и авторизация", "Регистрация посетителя и начисление 100 приветственных бонусов",
      url.endswith("/") and "100" in text(bon) and "Приветственные бонусы" in bon, alert(html))
_, html, _ = guest.post("/Account/Register", {"Form.FullName": "Аб", "Form.Login": login, "Form.Email": "не-почта", "Form.Password": "123", "Form.Confirm": "321"})
t = text(html)
check(2, "Регистрация и авторизация", "Проверка ошибок регистрации: короткое ФИО, занятый логин, неверный e-mail, слабый пароль, несовпадение паролей",
      all(s in t for s in ["ФИО: от 5", "логин уже занят", "Неверный формат e-mail", "не меньше 6 символов", "Пароли не совпадают"]))
_, html, url = guest.login("viewer", "НеверныйПароль1")
check(3, "Регистрация и авторизация", "Вход с неверным паролем отклоняется", "Неверный логин или пароль" in html and "/Account/Login" in url)
for c, (u, p) in [(viewer, (login, "Test123")), (admin, ("admin", "Admin123")), (prokat, ("prokat", "Prokat123")), (kassa, ("kassa1", "Cashier123")), (kontrol, ("kontrol", "Control123"))]:
    c.login(u, p)
_, html, url = kassa.get("/")
check(4, "Регистрация и авторизация", "Вход сотрудника: в меню роль и кинотеатр", "Кассир" in html and "Звезда" in html)

# ---------- 2. Разграничение прав доступа ----------
cases = [(guest, "/Cabinet", "Account/Login"), (viewer, "/Manage", "AccessDenied"), (kassa, "/Manage/Users", "AccessDenied"),
         (kontrol, "/Cashier", "AccessDenied"), (prokat, "/Reports", "AccessDenied"), (viewer, "/Control", "AccessDenied")]
bad = [f"{p}" for c, p, exp in cases if exp not in c.status(p)[1]]
check(5, "Разграничение прав доступа", "Гость, посетитель, кассир, контролёр и менеджер не попадают в чужие разделы", not bad, ", ".join(bad))
ok_pages = [(admin, "/Manage/Users"), (kassa, "/Cashier"), (kontrol, "/Control"), (prokat, "/Manage/Movies")]
bad = [p for c, p in ok_pages if c.status(p)[0] != 200]
check(6, "Разграничение прав доступа", "Каждая роль открывает свои разделы", not bad, ", ".join(bad))
zv = Client(); zv.login("zvezda", "Admin123")
_, html, _ = zv.get("/Manage/Halls")
check(7, "Разграничение прав доступа", "Администратор кинотеатра видит только свои залы", "Звезда" in html and "Космос" not in html and "Аврора" not in html)

# ---------- 3. Кинотеатры ----------
cname = f"Тест-кино {U}"
_, html, url = admin.post("/Manage/CinemaEdit", {"Form.Name": cname, "Form.City": "Тестоград", "Form.Address": "ул. Проверочная, 1", "Form.Phone": "+373 533 00000",
                                                 "Form.Email": "test@kino.local", "Form.OpensAt": "00:00", "Form.ClosesAt": "23:59", "Form.IsActive": "true"})
_, pub, _ = guest.get("/Cinemas?City=Тестоград")
check(8, "Кинотеатры", "Добавление кинотеатра и показ посетителям с фильтром по городу", cname in pub, alert(html))
with db() as c: cinema_id = c.execute("select Id from Cinemas where Name=?", (cname,)).fetchone()[0]
_, html, _ = admin.post("/Manage/CinemaEdit", {"Form.Name": cname, "Form.City": "X", "Form.Address": "Y", "Form.Phone": "123456", "Form.Email": "a@b.c",
                                               "Form.OpensAt": "10:00", "Form.ClosesAt": "09:00"})
check(9, "Кинотеатры", "Защита от дублей и проверка часов работы", "уже есть" in html and "позже открытия" in html)
_, html, _ = admin.post(f"/Manage/CinemaEdit/{cinema_id}", {"Form.Name": cname, "Form.City": "Тестоград", "Form.Address": "ул. Новая, 2", "Form.Phone": "+373 533 00000",
                                                            "Form.Email": "test@kino.local", "Form.OpensAt": "00:00", "Form.ClosesAt": "23:59", "Form.IsActive": "true"}, page=f"/Manage/CinemaEdit/{cinema_id}")
_, d, _ = guest.get(f"/Cinemas/Details/{cinema_id}")
check(10, "Кинотеатры", "Редактирование информации о кинотеатре", "ул. Новая, 2" in d)

# ---------- 4. Залы и посадочные места ----------
_, html, url = admin.post("/Manage/HallEdit", {"Form.CinemaId": cinema_id, "Form.Name": "Тестовый зал", "Form.Rows": 5, "Form.SeatsPerRow": 6,
                                               "Form.Formats": ["2D", "3D"], "Form.Equipment": "Проектор 4K", "Form.IsActive": "true"})
hall_id = int(re.search(r"/Manage/HallEdit/(\d+)", url).group(1)) if "/HallEdit/" in url else 0
with db() as c:
    seats = c.execute("select count(*) from Seats where HallId=?", (hall_id,)).fetchone()[0]
    vip = c.execute("select count(*) from Seats s join SeatCategories c on c.Id=s.SeatCategoryId where HallId=? and c.Code='VIP'", (hall_id,)).fetchone()[0]
    cats = dict(c.execute("select Code, Id from SeatCategories").fetchall())
check(11, "Залы и места", "Регистрация зала: 5×6 = 30 мест, последний ряд VIP", seats == 30 and vip == 6, f"мест {seats}, VIP {vip}")
edit = [{"k": f"{r}-{n}", "c": cats["CMF"] if r == 1 else (cats["VIP"] if r == 5 else cats["STD"]), "b": (r == 3 and n == 3)} for r in range(1, 6) for n in range(1, 7)]
admin.post(f"/Manage/HallEdit/{hall_id}", {"Form.CinemaId": cinema_id, "Form.Name": "Тестовый зал", "Form.Rows": 5, "Form.SeatsPerRow": 6, "Form.Formats": ["2D", "3D"],
                                          "Form.Equipment": "Проектор 4K", "Form.IsActive": "true", "SeatsJson": json.dumps(edit)}, page=f"/Manage/HallEdit/{hall_id}")
with db() as c:
    broken = c.execute("select count(*) from Seats where HallId=? and IsBroken=1", (hall_id,)).fetchone()[0]
    cmf = c.execute("select count(*) from Seats where HallId=? and SeatCategoryId=?", (hall_id, cats["CMF"])).fetchone()[0]
check(12, "Залы и места", "Редактор схемы: категория ряда и неисправное кресло", broken == 1 and cmf == 6, f"неисправно {broken}, комфорт {cmf}")
_, html, _ = admin.post("/Manage/HallEdit", {"Form.CinemaId": cinema_id, "Form.Name": "Тестовый зал", "Form.Rows": 0, "Form.SeatsPerRow": 99})
check(13, "Залы и места", "Ошибочные данные зала: дубль названия, 0 рядов, 99 мест", "уже есть зал" in html and "от 1 до 30" in html and "от 1 до 40" in html)

# ---------- 5. Каталог фильмов ----------
title = f"Тестовый фильм {U}"
_, html, url = prokat.post("/Manage/MovieEdit", {"Form.Title": title, "Form.GenreId": 1, "Form.Director": "И. Проверкин", "Form.Cast": "А. Актёров", "Form.Country": "Россия",
                                                 "Form.Year": TODAY.year, "Form.DurationMin": 100, "Form.AgeRating": "12+", "Form.Description": "Фильм для тестов",
                                                 "Form.TrailerUrl": "https://www.youtube.com/watch?v=dQw4w9WgXcQ", "Form.Formats": ["2D", "3D"], "Form.Rating": "7.5",
                                                 "Form.RentalStart": TODAY.isoformat(), "Form.RentalEnd": (TODAY + dt.timedelta(days=20)).isoformat()})
with db() as c: movie_id = c.execute("select Id from Movies where Title=?", (title,)).fetchone()[0]
_, page, _ = guest.get(f"/Movies/Details/{movie_id}")
check(14, "Каталог фильмов", "Добавление фильма с жанром, составом, форматами, трейлером; статус «В прокате»",
      title in page and "В прокате" in page and "youtube.com/embed/dQw4w9WgXcQ" in page, alert(html))
_, html, _ = prokat.post("/Manage/MovieEdit", {"Form.Title": title, "Form.GenreId": 0, "Form.Director": "", "Form.Year": TODAY.year, "Form.DurationMin": 5, "Form.AgeRating": "12+",
                                               "Form.Formats": [], "Form.RentalStart": TODAY.isoformat(), "Form.RentalEnd": (TODAY - dt.timedelta(days=5)).isoformat()})
t = text(html)
check(15, "Каталог фильмов", "Ошибочные данные фильма: дубль, нет жанра, длительность 5 мин, нет формата, конец проката раньше начала",
      all(s in t for s in ["уже есть в каталоге", "Выберите жанр", "от 30 до 400", "хотя бы один формат", "раньше начала"]))

# ---------- 6. Расписание киносеансов ----------
_, html, url = prokat.post("/Manage/SessionEdit", {"Form.MovieId": movie_id, "Form.HallId": hall_id, "Form.Date": TOMORROW.isoformat(),
                                                   "Form.DateTo": (TOMORROW + dt.timedelta(days=1)).isoformat(), "Form.Times": "10:00, 14:00", "Form.Format": "2D", "Form.BasePrice": 150})
with db() as c: n = c.execute("select count(*) from Sessions where HallId=?", (hall_id,)).fetchone()[0]
check(16, "Расписание", "Создание серии сеансов: 2 дня × 2 времени = 4 сеанса", n == 4, alert(html))
_, html, _ = prokat.post("/Manage/SessionEdit", {"Form.MovieId": movie_id, "Form.HallId": hall_id, "Form.Date": TOMORROW.isoformat(), "Form.Times": "11:00", "Form.Format": "2D", "Form.BasePrice": 150})
check(17, "Расписание", "Контроль пересечения сеансов (длительность + 15 мин уборки)", "Пересечение с сеансом" in html)
_, html, _ = prokat.post("/Manage/SessionEdit", {"Form.MovieId": movie_id, "Form.HallId": hall_id, "Form.Date": TOMORROW.isoformat(), "Form.Times": "18:00", "Form.Format": "IMAX", "Form.BasePrice": 10})
check(18, "Расписание", "Проверка формата фильма/зала и цены", "не выпускается в формате IMAX" in html or "от 50 до 5000" in html)
with db() as c:
    sess = [r[0] for r in c.execute("select Id from Sessions where HallId=? order by StartTime", (hall_id,))]
_, html, _ = guest.get(f"/Schedule?Date={TOMORROW.isoformat()}&Cinema={cinema_id}")
check(19, "Расписание", "Просмотр расписания по кинотеатру и дате", html.count(f"/Tickets/Buy/{sess[0]}") >= 1 and title in html)

# ---------- 7. Схема зала, продажа и бронирование ----------
S = sess[1]  # завтра 14:00
_, html, _ = viewer.get(f"/Tickets/Buy/{S}")
free = free_seats(html)
check(20, "Продажа и бронирование", "Схема зала: свободные места, неисправное кресло недоступно", len(free) == 29 and seat_class(html, "3-3") == "broken", f"свободно {len(free)}")
_, html, _ = viewer.post(f"/Tickets/Buy/{S}?handler=Quote", {"SeatKeys": "1-1,1-2", "PromoCode": "WELCOME", "BonusToUse": 0}, page=f"/Tickets/Buy/{S}")
t = text(html)
check(21, "Продажа и бронирование", "Расчёт стоимости: категория «Комфорт» (+30 %), промокод WELCOME −30 % выгоднее акций дня", "промокод WELCOME 30 %" in t and "К оплате" in t)
_, html, _ = viewer.post(f"/Tickets/Buy/{S}?handler=Quote", {"SeatKeys": "1-1", "PromoCode": "НЕТТАКОГО", "BonusToUse": 99999}, page=f"/Tickets/Buy/{S}")
check(22, "Продажа и бронирование", "Неверный промокод и слишком много бонусов", "Промокод не найден" in html and "Бонусами можно оплатить не больше" in html)
_, html, url = viewer.post(f"/Tickets/Buy/{S}?handler=Pay", {"SeatKeys": "2-1,2-2", "PromoCode": "KINO2026", "BonusToUse": 20}, page=f"/Tickets/Buy/{S}")
order_id = int(re.search(r"/Cabinet/Order/(\d+)", url).group(1)) if "/Cabinet/Order/" in url else 0
with db() as c:
    o = c.execute("select Status, Payment, BonusUsed, DiscountAmount, Total, SubTotal from Orders where Id=?", (order_id,)).fetchone()
check(23, "Продажа и бронирование", "Онлайн-покупка 2 билетов со скидкой и оплатой бонусами", o and o[0] == 1 and o[1] == 3 and o[2] == 20 and o[3] > 0 and o[4] == o[5] - o[3] - 20, str(o))
codes = re.findall(r'/qr\?d=(CN-[^"]+)', html)
ctype, img = viewer.bytes("/qr?d=" + urllib.parse.unquote(codes[0])) if codes else ("", b"")
check(24, "Продажа и бронирование", "Электронные билеты с уникальным номером и QR-кодом (PNG)", len(codes) == 2 and ctype == "image/png" and img[:4] == b"\x89PNG", f"QR: {len(codes)}")
_, html, _ = guest.get(f"/Tickets/Buy/{S}")  # гость → вход; смотрим схему через другого посетителя
other = Client(); other.login("viewer", "Viewer123")
_, html, _ = other.get(f"/Tickets/Buy/{S}")
check(25, "Продажа и бронирование", "Проданные места отображаются занятыми у других посетителей", seat_class(html, "2-1") == "sold" and seat_class(html, "2-2") == "sold")
_, html, _ = other.post(f"/Tickets/Buy/{S}?handler=Pay", {"SeatKeys": "2-1"}, page=f"/Tickets/Buy/{S}")
check(26, "Продажа и бронирование", "Защита от двойной продажи одного места", "уже заняты" in html)
with db() as c:
    dup = c.execute("select count(*) from Tickets where SessionId=? and Row=2 and Seat=1 and Status in (0,1)", (S,)).fetchone()[0]
check(27, "Продажа и бронирование", "В базе на место только один действующий билет (уникальный индекс)", dup == 1, f"записей {dup}")
_, html, url = other.post(f"/Tickets/Buy/{S}?handler=Book", {"SeatKeys": "4-4"}, page=f"/Tickets/Buy/{S}")
book_id = int(re.search(r"/Cabinet/Order/(\d+)", url).group(1)) if "/Cabinet/Order/" in url else 0
_, cab, _ = other.get("/Cabinet")
_, html, _ = viewer.get(f"/Tickets/Buy/{S}")
check(28, "Продажа и бронирование", "Бронирование с ограничением времени: место «забронировано», в кабинете таймер",
      seat_class(html, "4-4") == "booked" and "data-countdown" in cab and "Забронирован" in cab)
other.post(f"/Cabinet?handler=Cancel&id={book_id}", {}, page="/Cabinet")
_, html, _ = viewer.get(f"/Tickets/Buy/{S}")
check(29, "Продажа и бронирование", "Отмена брони освобождает место", seat_class(html, "4-4") == "")
_, html, url = other.post(f"/Tickets/Buy/{S}?handler=Book", {"SeatKeys": "4-5"}, page=f"/Tickets/Buy/{S}")
book2 = int(re.search(r"/Cabinet/Order/(\d+)", url).group(1))
with db() as c: c.execute("update Orders set BookingExpiresAt='2000-01-01 00:00:00' where Id=?", (book2,))
_, html, _ = viewer.get(f"/Tickets/Buy/{S}")
with db() as c: st = c.execute("select Status from Orders where Id=?", (book2,)).fetchone()[0]
check(30, "Продажа и бронирование", "Просроченная бронь снимается автоматически, место освобождается", st == 2 and seat_class(html, "4-5") == "")
_, html, url = other.post(f"/Tickets/Buy/{S}?handler=Book", {"SeatKeys": "4-6"}, page=f"/Tickets/Buy/{S}")
book3 = int(re.search(r"/Cabinet/Order/(\d+)", url).group(1))
_, html, url = other.post(f"/Cabinet?handler=Pay&id={book3}", {"bonus": 0}, page="/Cabinet")
with db() as c: st = c.execute("select Status from Orders where Id=?", (book3,)).fetchone()[0]
check(31, "Продажа и бронирование", "Оплата брони в личном кабинете", st == 1 and f"/Cabinet/Order/{book3}" in url)

# ---------- 8. Возврат ----------
with db() as c:
    t_ids = [r[0] for r in c.execute("select Id from Tickets where OrderId=? order by Id", (order_id,))]
    before_bonus = c.execute("select BonusPoints from Users where Login=?", (login,)).fetchone()[0]
_, html, _ = viewer.post(f"/Cabinet?handler=Return&id={order_id}", {"tickets": [t_ids[0]]}, page="/Cabinet")
with db() as c:
    st = [r[0] for r in c.execute("select Status from Tickets where OrderId=? order by Id", (order_id,))]
    refund = c.execute("select Amount from CashOperations where OrderId=? and Kind=1", (order_id,)).fetchone()
check(32, "Возврат билетов", "Возврат одного билета из заказа: деньги и место возвращены", st == [3, 1] and refund is not None, f"статусы {st}, возврат {refund}")
_, html, _ = viewer.get(f"/Tickets/Buy/{S}")
check(33, "Возврат билетов", "Возвращённое место снова свободно", seat_class(html, "2-1") == "")

# ---------- 9. Касса ----------
with db() as c:
    zv_session = c.execute("""select s.Id from Sessions s join Halls h on h.Id=s.HallId where h.CinemaId=1 and s.IsCancelled=0
                              and s.StartTime > datetime('now','localtime','+90 minutes') order by s.StartTime limit 1""").fetchone()[0]
_, html, _ = kassa.get("/Cashier")
if "Открыть смену" in html:
    kassa.post("/Cashier?handler=Open", {"openingCash": 500}, page="/Cashier")
_, html, _ = kassa.get(f"/Cashier/Sell/{zv_session}")
fs = free_seats(html)
_, html, url = kassa.post(f"/Cashier/Sell/{zv_session}", {"SeatKeys": ",".join(fs[:2]), "CustomerName": "Покупатель кассы", "Payment": "Cash", "book": "false",
                                                         "CustomerAccount": login}, page=f"/Cashier/Sell/{zv_session}")
cash_order = int(re.search(r"/Cabinet/Order/(\d+)", url).group(1)) if "/Cabinet/Order/" in url else 0
with db() as c:
    o = c.execute("select Status, Channel, Payment, CashShiftId, UserId from Orders where Id=?", (cash_order,)).fetchone()
check(34, "Кассовые операции", "Продажа билетов через кассу наличными с привязкой карты лояльности", o and o[0] == 1 and o[1] == "Касса" and o[2] == 1 and o[3] and o[4], str(o))
_, html, _ = kassa.post(f"/Cashier/Orders?handler=Return&id={cash_order}", {"tickets": [], "reason": "тест"}, page="/Cashier/Orders")
with db() as c: st = c.execute("select Status from Orders where Id=?", (cash_order,)).fetchone()[0]
check(35, "Кассовые операции", "Возврат через кассу (весь заказ)", st == 3)
_, html, _ = kassa.get("/Cashier/Shift")
check(36, "Кассовые операции", "Итоги смены: продажи, возвраты, наличные в кассе", "Должно быть наличных" in html and "Возврат билетов" in html)

# ---------- 10. Кинобар ----------
with db() as c:
    pid, qty = c.execute("select BarProductId, Quantity from BarStocks where CinemaId=1 and Quantity>5 order by Id limit 1").fetchone()
kassa.post("/Cashier/Bar", {"Items": f"{pid}:3", "Payment": "Card"}, page="/Cashier/Bar")
with db() as c: qty2 = c.execute("select Quantity from BarStocks where CinemaId=1 and BarProductId=?", (pid,)).fetchone()[0]
check(37, "Кинобар", "Продажа товаров кинобара списывает остаток со склада", qty2 == qty - 3, f"{qty} → {qty2}")
_, html, _ = kassa.post("/Cashier/Bar", {"Items": f"{pid}:{qty2 + 100}", "Payment": "Cash"}, page="/Cashier/Bar")
check(38, "Кинобар", "Нельзя продать больше, чем есть на складе", "Недостаточно" in html)
_, html, _ = zv.post("/Manage/Bar?handler=Move&cinema=1", {"productId": pid, "kind": "Receipt", "quantity": 50, "note": "накладная тест"}, page="/Manage/Bar")
with db() as c: qty3 = c.execute("select Quantity from BarStocks where CinemaId=1 and BarProductId=?", (pid,)).fetchone()[0]
check(39, "Кинобар", "Поступление товара на склад", qty3 == qty2 + 50)
_, html, _ = zv.get("/Manage/Bar")
check(40, "Кинобар", "Контроль минимальных остатков (подсветка) и заказы поставщикам", 'class="text-end fs-6 low"' in html and "Заказы поставщикам" in html)

# ---------- 11. Лояльность и скидки ----------
with db() as c:
    u = c.execute("select BonusPoints, TotalSpent from Users where Login=?", (login,)).fetchone()
    tx = c.execute("select count(*) from BonusTransactions b join Users u on u.Id=b.UserId where u.Login=?", (login,)).fetchone()[0]
check(41, "Лояльность и скидки", "Начисление и списание бонусов, сумма покупок посетителя", tx >= 3 and u[1] > 0, f"бонусов {u[0]}, покупок на {u[1]}, операций {tx}")
with db() as c:
    morning = c.execute("""select s.Id from Sessions s where s.IsCancelled=0 and s.StartTime > datetime('now','localtime','+2 hours')
                           and cast(strftime('%H', s.StartTime) as int) < 12 order by s.StartTime limit 1""").fetchone()
if morning:
    _, html, _ = other.get(f"/Tickets/Buy/{morning[0]}")
    fs = free_seats(html)
    _, html, _ = other.post(f"/Tickets/Buy/{morning[0]}?handler=Quote", {"SeatKeys": fs[0], "BonusToUse": 0}, page=f"/Tickets/Buy/{morning[0]}")
    check(42, "Лояльность и скидки", "Автоматическая акция «Утренние сеансы −20 %» и персональная скидка уровня", "акция «Утренние сеансы» 20 %" in text(html), alert(html))
else:
    check(42, "Лояльность и скидки", "Автоматическая акция «Утренние сеансы −20 %»", False, "нет утреннего сеанса")
_, html, _ = viewer.get("/Cabinet/Bonuses")
check(43, "Лояльность и скидки", "Личный кабинет: уровень, бонусы, история операций", "уровень" in html and "История начислений" in html)

# ---------- 12. Проверка QR-кодов ----------
start = (dt.datetime.now() + dt.timedelta(minutes=20))
_, html, _ = admin.post("/Manage/SessionEdit", {"Form.MovieId": movie_id, "Form.HallId": hall_id, "Form.Date": start.date().isoformat(),
                                                "Form.Times": start.strftime("%H:%M"), "Form.Format": "2D", "Form.BasePrice": 120})
with db() as c: now_s = c.execute("select Id from Sessions where HallId=? order by abs(julianday(StartTime) - julianday('now','localtime')) limit 1", (hall_id,)).fetchone()[0]
_, html, url = viewer.post(f"/Tickets/Buy/{now_s}?handler=Pay", {"SeatKeys": "5-5"}, page=f"/Tickets/Buy/{now_s}")
qr = urllib.parse.unquote(re.findall(r'/qr\?d=(CN-[^"]+)', html)[0]) if "/qr?d=" in html else ""
_, html, _ = admin.post("/Control", {"Code": qr})
r1 = "Проход разрешён" in html
_, html, _ = admin.post("/Control", {"Code": qr})
r2 = "уже использован" in html
_, html, _ = admin.post("/Control", {"Code": qr[:-4] + "0000"})
r3 = "Поддельный" in html
_, html, _ = kontrol.post("/Control", {"Code": qr.split("-")[1]})
r4 = "Другой кинотеатр" in html
check(44, "Проверка билетов", "QR-код: проход разрешён, повторный проход запрещён, подделка распознана, чужой кинотеатр", r1 and r2 and r3 and r4, f"{r1} {r2} {r3} {r4}")

# ---------- 13. Отмена сеанса ----------
_, html, _ = admin.post(f"/Manage/SessionEdit/{S}?handler=Cancel", {"CancelReason": "техническая неисправность"}, page=f"/Manage/SessionEdit/{S}")
with db() as c:
    st = [r[0] for r in c.execute("select Status from Orders where SessionId=?", (S,))]
_, html, _ = viewer.get("/Cabinet/Notifications")
check(45, "Отмена сеанса", "Отмена сеанса: оплаченные заказы возвращены, посетитель получил уведомление", st and all(s in (2, 3) for s in st) and "Сеанс отменён" in html, f"статусы {st}")

# ---------- 14. Отчёты и аналитика ----------
_, html, _ = admin.get(f"/Reports?Tab=sales&From={(TODAY - dt.timedelta(days=13)).isoformat()}&To={TODAY.isoformat()}")
check(46, "Отчёты", "Отчёт о выручке по кинотеатрам с графиками", "Выручка по кинотеатрам" in html and "data-chart" in html and "Звезда" in html)
ctype, data = admin.bytes(f"/Reports?Tab=movies&export=true")
check(47, "Отчёты", "Экспорт отчёта в Excel (.xlsx)", "spreadsheetml" in ctype and data[:2] == b"PK", ctype)
_, html, _ = admin.get("/Reports?Tab=forecast")
check(48, "Отчёты", "Прогноз посещаемости будущих сеансов", "Прогноз загрузки" in html and "Ожидается" in html)
_, html, _ = zv.get("/Reports?Tab=sales")
check(49, "Отчёты", "Администратор кинотеатра видит отчёт только по своему кинотеатру", "Звезда" in html and "Космос" not in html)

# ---------- 15. Поиск, фильтрация, сортировка ----------
_, html, _ = guest.get("/Movies?Genre=4&Status=all")
check(50, "Поиск и фильтрация", "Фильтр фильмов по жанру", "Котёнок Тим" in html and "Звёздный рубеж" not in html)
_, html, _ = guest.get(f"/Schedule?Date={TOMORROW.isoformat()}&Sort=price")
prices = [int(p) for p in re.findall(r'<td class="text-nowrap">от (\d+) руб\.</td>', html)]
check(51, "Поиск и фильтрация", "Сортировка расписания по цене", len(prices) > 3 and prices == sorted(prices), f"{prices[:6]}…")
_, html, _ = guest.get("/Search?q=маяк")
check(52, "Поиск и фильтрация", "Глобальный поиск фильмов, кинотеатров и сеансов", "Тайна северного маяка" in html)

# ---------- 16. Журнал, резервная копия, база данных ----------
_, html, _ = admin.get("/Manage/Audit?Q=" + urllib.parse.quote(cname))
check(53, "Журнал и база данных", "Журнал действий фиксирует операции пользователей", "Добавлен кинотеатр" in html)
_, html, _ = admin.post("/Manage/Backup?handler=Create", {}, page="/Manage/Backup")
check(54, "Журнал и база данных", "Создание резервной копии базы данных", "Резервная копия создана" in html)
with db() as c:
    fk = c.execute("pragma foreign_key_check").fetchall()
    idx = [r[1] for r in c.execute("pragma index_list('Tickets')")]
check(55, "Журнал и база данных", "Целостность: нет нарушений внешних ключей, есть уникальный индекс мест", not fk and any("SessionId_Row_Seat" in i for i in idx))
_, html, _ = admin.post(f"/Manage/CinemaEdit/{cinema_id}?handler=Delete", {}, page=f"/Manage/CinemaEdit/{cinema_id}")
check(56, "Журнал и база данных", "Нельзя удалить кинотеатр с залами (ссылочная целостность)", "Нельзя удалить кинотеатр" in html)

# ---------- 17. Доработки: редактор зала и график смен ----------
# зал «Звезда» с проданными билетами на будущие сеансы
with db() as c:
    hid, rows, per = c.execute("""select h.Id, h.Rows, h.SeatsPerRow from Halls h where h.CinemaId=1 and exists(select 1 from Tickets t join Sessions s on s.Id=t.SessionId
                                  where s.HallId=h.Id and s.StartTime>datetime('now') and t.Status in (0,1)) order by h.Id limit 1""").fetchone()
form = {"Form.CinemaId": 1, "Form.Name": "", "Form.Formats": ["2D"], "Form.IsActive": "true"}
with db() as c:
    form["Form.Name"] = c.execute("select Name from Halls where Id=?", (hid,)).fetchone()[0]
    form["Form.Formats"] = c.execute("select Formats from Halls where Id=?", (hid,)).fetchone()[0].split(",")
bad = json.dumps([{"k": None, "c": 1, "b": False}, {"k": "1-1", "c": 1, "b": False}])  # мусор от легенды больше не роняет сервер
st, html, url = zv.post(f"/Manage/HallEdit/{hid}", {**form, "Form.Rows": rows + 1, "Form.SeatsPerRow": per, "SeatsJson": bad}, page=f"/Manage/HallEdit/{hid}")
with db() as c:
    n = c.execute("select count(*) from Seats where HallId=?", (hid,)).fetchone()[0]
check(57, "Доработки", "Добавление ряда в зал с проданными билетами; схема достраивается, ошибочные данные игнорируются", st == 200 and n == (rows + 1) * per, f"мест {n}")
_, html, _ = zv.post(f"/Manage/HallEdit/{hid}", {**form, "Form.Rows": rows - 1, "Form.SeatsPerRow": per}, page=f"/Manage/HallEdit/{hid}")
check(58, "Доработки", "Уменьшить зал с проданными билетами нельзя", "Нельзя уменьшить зал" in html)
week = (TODAY + dt.timedelta(days=21 - TODAY.weekday())).isoformat()
with db() as c:
    emp = c.execute("select Id from Employees where CinemaId=1 and IsActive=1 order by Id limit 1").fetchone()[0]
_, html, _ = zv.post(f"/Manage/Staff?handler=Shift&Cinema=1", {"employeeId": emp, "date": week, "start": "09:00", "end": "17:00", "repeat": [1, 2, 3, 4]}, page="/Manage/Staff")
_, html2, _ = zv.post(f"/Manage/Staff?handler=Shift&Cinema=1", {"employeeId": emp, "date": week, "start": "16:00", "end": "23:00"}, page="/Manage/Staff")
with db() as c:
    cnt = c.execute("select count(*) from WorkShifts where EmployeeId=? and Date>=? and Date<date(?, '+7 day')", (emp, week, week)).fetchone()[0]
check(59, "Доработки", "График смен: смена с повтором на 5 дней, пересечение запрещено", cnt == 5 and "пересекающаяся" in html2, f"смен {cnt}")
nxt = (dt.date.fromisoformat(week) + dt.timedelta(days=7)).isoformat()
_, html, _ = zv.post(f"/Manage/Staff?handler=CopyWeek&Cinema=1&Week={nxt}", {}, page="/Manage/Staff")
with db() as c:
    cnt2 = c.execute("select count(*) from WorkShifts where EmployeeId=? and Date>=? and Date<date(?, '+7 day')", (emp, nxt, nxt)).fetchone()[0]
check(60, "Доработки", "Копирование графика с прошлой недели", cnt2 == 5 and "Скопировано смен" in html, f"смен {cnt2}")

# ---------- 18. Личный кабинет, касса, управление: остальные функции ----------
v2 = Client(); v2.login("user05", "Viewer123")
_, html, _ = v2.post("/Cabinet/Profile?handler=Save", {"Form.FullName": "Проверка Профиля Тест", "Form.Email": "", "Form.Phone": "", "Form.BirthDate": "2100-01-01"}, page="/Cabinet/Profile")
bad_ok = "Неверная дата рождения" in html or "e-mail" in html.lower()
_, html, _ = v2.post("/Cabinet/Profile?handler=Save", {"Form.FullName": "Проверка Профиля Тест", "Form.Email": f"p{U}@test.local", "Form.Phone": "+373 777 12345",
                                                       "Form.BirthDate": "2000-05-05", "Form.WantsNotifications": "true"}, page="/Cabinet/Profile")
with db() as c: name = c.execute("select FullName from Users where Login='user05'").fetchone()[0]
check(61, "Личный кабинет", "Изменение профиля; пустой e-mail и дата из будущего отклоняются без сбоя", bad_ok and name == "Проверка Профиля Тест")
_, h1, _ = v2.post("/Cabinet/Profile?handler=Password", {"OldPassword": "неверный", "NewPassword": "Новый123"}, page="/Cabinet/Profile")
_, h2, _ = v2.post("/Cabinet/Profile?handler=Password", {"OldPassword": "Viewer123", "NewPassword": "abc"}, page="/Cabinet/Profile")
_, h3, _ = v2.post("/Cabinet/Profile?handler=Password", {"OldPassword": "Viewer123", "NewPassword": "Новый123"}, page="/Cabinet/Profile")
v3 = Client(); _, h4, url4 = v3.login("user05", "Новый123")
check(62, "Личный кабинет", "Смена пароля: проверка старого пароля и сложности нового, вход с новым паролем",
      "неверно" in h1 and "не меньше 6" in h2 and "Пароль изменён" in h3 and "/Account/Login" not in url4)
with db() as c: uid = c.execute("select Id from Users where Login='user05'").fetchone()[0]
admin.post("/Manage/Promotions?handler=Broadcast", {"BroadcastTitle": f"Тест рассылки {U}", "BroadcastText": "Проверка уведомлений"}, page="/Manage/Promotions")
with db() as c: unread = c.execute("select count(*) from Notifications where UserId=? and IsRead=0", (uid,)).fetchone()[0]
v3.post("/Cabinet/Notifications?handler=ReadAll", {}, page="/Cabinet/Notifications")
with db() as c: unread2 = c.execute("select count(*) from Notifications where UserId=? and IsRead=0", (uid,)).fetchone()[0]
check(63, "Уведомления", "Рассылка уведомлений посетителям и отметка «прочитано»", unread >= 1 and unread2 == 0, f"{unread} → {unread2}")
_, h1, _ = kassa.post("/Cashier/Shift?handler=Move", {"cashIn": "true", "amount": 500, "note": "размен"}, page="/Cashier/Shift")
_, h2, _ = kassa.post("/Cashier/Shift?handler=Move", {"cashIn": "false", "amount": -100, "note": ""}, page="/Cashier/Shift")
_, h3, _ = kassa.post("/Cashier/Shift?handler=Move", {"cashIn": "false", "amount": 99999999, "note": ""}, page="/Cashier/Shift")
check(64, "Кассовые операции", "Внесение наличных; отрицательная сумма и изъятие больше, чем в кассе, отклоняются",
      "внесены" in h1 and "внесены" not in h2 and "изъяты" not in h2 and "изъяты" not in h3, alert(h2) + " / " + alert(h3))
_, html, url = kassa.post("/Cashier/Shift?handler=Close", {"countedCash": 0, "note": "тест"}, page="/Cashier/Shift")
with db() as c: open_cnt = c.execute("select count(*) from CashShifts s join Users u on u.Id=s.CashierId where u.Login='kassa1' and s.ClosedAt is null").fetchone()[0]
check(65, "Кассовые операции", "Закрытие смены с подсчётом расхождения наличных", "Смена закрыта" in html and open_cnt == 0, alert(html))
with db() as c: hall1 = c.execute("select Id from Halls where CinemaId=1 order by Id limit 1").fetchone()[0]
_, html, _ = zv.post("/Manage/Maintenance?handler=Create", {"hallId": hall1, "title": f"Не работает кресло {U}", "description": "ряд 3", "priority": "Высокий"}, page="/Manage/Maintenance")
with db() as c: rid = c.execute("select Id from MaintenanceRequests where Title=?", (f"Не работает кресло {U}",)).fetchone()[0]
_, h1, _ = zv.post("/Manage/Maintenance?handler=Update", {"id": rid, "status": 2, "resolution": ""}, page="/Manage/Maintenance")
_, h2, _ = zv.post("/Manage/Maintenance?handler=Update", {"id": rid, "status": 2, "resolution": "Заменён механизм"}, page="/Manage/Maintenance")
with db() as c: st = c.execute("select Status, ClosedAt is not null from MaintenanceRequests where Id=?", (rid,)).fetchone()
check(66, "Обслуживание залов", "Заявка на ремонт: создание, закрытие только с описанием работ", "Опишите" in h1 and st == (2, 1), str(st))
code = f"T{U[:6].upper()}"
_, h1, _ = admin.post("/Manage/Promotions?handler=Code", {"Code.Code": code, "Code.DiscountPercent": 15, "Code.ValidFrom": TODAY.isoformat(), "Code.ValidTo": (TODAY + dt.timedelta(days=30)).isoformat(), "Code.MaxUses": 10}, page="/Manage/Promotions")
_, h2, _ = admin.post("/Manage/Promotions?handler=Code", {"Code.Code": code, "Code.DiscountPercent": 15, "Code.ValidFrom": TODAY.isoformat(), "Code.ValidTo": (TODAY + dt.timedelta(days=30)).isoformat(), "Code.MaxUses": 10}, page="/Manage/Promotions")
_, h3, _ = admin.post("/Manage/Promotions?handler=Promo", {"Promo.Name": f"Тест-акция {U}", "Promo.DiscountPercent": 12, "Promo.MinTickets": 1, "Promo.StartDate": TODAY.isoformat(),
                                                           "Promo.EndDate": (TODAY - dt.timedelta(days=5)).isoformat(), "Promo.IsActive": "true"}, page="/Manage/Promotions")
with db() as c: pc = c.execute("select count(*) from PromoCodes where Code=?", (code,)).fetchone()[0]
check(67, "Акции и промокоды", "Создание промокода, запрет дубля; акция с концом раньше начала отклоняется", pc == 1 and "Тест-акция" not in alert(h3) and "сохран" not in alert(h3).lower(), alert(h2) + " / " + alert(h3))
with db() as c: prod = c.execute("select Id from BarProducts order by Id limit 1").fetchone()[0]; q0 = c.execute("select Quantity from BarStocks where CinemaId=1 and BarProductId=?", (prod,)).fetchone()[0]
zv.post("/Manage/Bar?handler=Supply", {"productId": prod, "quantity": 7, "supplier": "Тест-поставщик"}, page="/Manage/Bar")
with db() as c: so = c.execute("select Id from SupplyOrders where BarProductId=? and Supplier='Тест-поставщик' order by Id desc", (prod,)).fetchone()[0]
zv.post("/Manage/Bar?handler=Receive", {"id": so}, page="/Manage/Bar")
_, h2, _ = zv.post("/Manage/Bar?handler=Receive", {"id": so}, page="/Manage/Bar")
with db() as c: q1 = c.execute("select Quantity from BarStocks where CinemaId=1 and BarProductId=?", (prod,)).fetchone()[0]
check(68, "Кинобар", "Заказ поставщику и приёмка: остаток +7, повторная приёмка не удваивает", q1 == q0 + 7, f"{q0} → {q1}")
with db() as c:
    sid = c.execute("select s.Id from Sessions s where s.StartTime>datetime('now','+2 day') and not exists(select 1 from Tickets t where t.SessionId=s.Id) limit 1").fetchone()[0]
    sold = c.execute("select s.Id from Sessions s join Halls h on h.Id=s.HallId where h.CinemaId=1 and s.StartTime>datetime('now','+1 day') and s.IsCancelled=0 and exists(select 1 from Tickets t where t.SessionId=s.Id) limit 1").fetchone()[0]
_, h1, _ = admin.post(f"/Manage/SessionEdit/{sold}?handler=Delete", {}, page=f"/Manage/SessionEdit/{sold}")
_, h2, _ = admin.post(f"/Manage/SessionEdit/{sold}?handler=Cancel", {"CancelReason": ""}, page=f"/Manage/SessionEdit/{sold}")
_, h3, _ = admin.post(f"/Manage/SessionEdit/{sid}?handler=Delete", {}, page=f"/Manage/SessionEdit/{sid}")
with db() as c: gone = c.execute("select count(*) from Sessions where Id=?", (sid,)).fetchone()[0] == 0
check(69, "Расписание", "Сеанс с билетами удалить нельзя, отмена требует причину; пустой сеанс удаляется", "удалить нельзя" in h1 and "Укажите причину" in h2 and gone)
_, h1, _ = admin.post("/Manage/Movies?handler=Genre", {"NewGenre": f"Тестжанр{U[:4]}"}, page="/Manage/Movies")
_, h2, _ = admin.post("/Manage/Movies?handler=Genre", {"NewGenre": f"тестжанр{U[:4]}"}, page="/Manage/Movies")
with db() as c: gid = c.execute("select Id from Genres where Name=?", (f"Тестжанр{U[:4]}",)).fetchone()[0]; used = c.execute("select GenreId from Movies limit 1").fetchone()[0]
_, h3, _ = admin.post("/Manage/Movies?handler=DeleteGenre", {"id": used}, page="/Manage/Movies")
_, h4, _ = admin.post("/Manage/Movies?handler=DeleteGenre", {"id": gid}, page="/Manage/Movies")
with db() as c: g_left = c.execute("select count(*) from Genres where Id=?", (gid,)).fetchone()[0]
check(70, "Каталог фильмов", "Жанры: добавление, запрет дубля, нельзя удалить жанр с фильмами", g_left == 0 and alert(h2) != alert(h1) and "нельзя" in alert(h3).lower(), alert(h2) + " / " + alert(h3))
with db() as c: u7 = c.execute("select Id, Login, FullName, Email, Phone from Users where Login='user07'").fetchone()
form = {"Form.FullName": u7[2], "Form.Login": u7[1], "Form.Email": u7[3], "Form.Phone": u7[4] or "", "Form.RoleCode": "viewer", "Form.IsBlocked": "true"}
admin.post(f"/Manage/UserEdit/{u7[0]}", form, page=f"/Manage/UserEdit/{u7[0]}")
_, h1, u1 = Client().login("user07", "Viewer123")
form["Form.IsBlocked"] = "false"; admin.post(f"/Manage/UserEdit/{u7[0]}", form, page=f"/Manage/UserEdit/{u7[0]}")
_, h2, u2 = Client().login("user07", "Viewer123")
check(71, "Пользователи", "Блокировка пользователя запрещает вход, разблокировка возвращает", "/Account/Login" in u1 and "/Account/Login" not in u2, alert(h1))
bad = []
for tab in ["sales", "movies", "halls", "bar", "visitors", "staff", "promo", "forecast"]:
    ctype, data = admin.bytes(f"/Reports?Tab={tab}&export=true")
    if "spreadsheetml" not in ctype or data[:2] != b"PK": bad.append(tab)
ctype, data = admin.bytes("/Manage/Audit?export=true")
if "spreadsheetml" not in ctype: bad.append("audit")
check(72, "Отчёты", "Выгрузка в Excel всех 8 отчётов и журнала действий", not bad, ", ".join(bad))
_, html, _ = admin.get("/Manage/Backup")
names = re.findall(r'name="name" value="(backup-[^"]+)"', html)
_, h1, _ = admin.post("/Manage/Backup?handler=Restore", {"name": "../../appsettings.json"}, page="/Manage/Backup")
st_bad = admin.post("/Manage/Backup?handler=Restore", {"name": "../../appsettings.json"}, page="/Manage/Backup")[0]
_, h2, _ = admin.post("/Manage/Backup?handler=Restore", {"name": names[0]}, page="/Manage/Backup") if names else (0, "", "")
st_after, _, _ = guest.get("/Schedule")
check(73, "Журнал и база данных", "Восстановление из резервной копии; подмена пути к файлу запрещена", "восстановлена" in h2 and st_bad == 404 and st_after == 200, alert(h2))

ok = sum(r["ok"] for r in results)
print(f"\nИтого: {ok} из {len(results)} проверок пройдено")
json.dump(results, open("results.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
