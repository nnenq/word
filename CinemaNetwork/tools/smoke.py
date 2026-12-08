# Быстрая проверка: все страницы открываются без ошибок под разными ролями.
import re, sys, http.cookiejar, urllib.request, urllib.parse
BASE = sys.argv[1] if len(sys.argv) > 1 else "http://127.0.0.1:5090"

def session():
    cj = http.cookiejar.CookieJar()
    return urllib.request.build_opener(urllib.request.HTTPCookieProcessor(cj), NoRedirect())

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *a, **k): return None

def get(op, path):
    try:
        r = op.open(BASE + urllib.parse.quote(path, safe="/?=&:%")); return r.status, r.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8", "replace")

def login(op, user, pwd):
    _, html = get(op, "/Account/Login")
    token = re.search(r'name="__RequestVerificationToken" type="hidden" value="([^"]+)"', html).group(1)
    data = urllib.parse.urlencode({"Login": user, "Password": pwd, "__RequestVerificationToken": token}).encode()
    try: op.open(BASE + "/Account/Login", data)
    except urllib.error.HTTPError as e: return e.code
    return 200

pages = {
    None: ["/", "/Movies", "/Movies?Status=all&Sort=rating", "/Movies/Details/1", "/Cinemas", "/Cinemas/Details/1", "/Schedule", "/Schedule?Time=evening&Sort=price", "/Promotions", "/Search?q=звезд", "/Account/Login", "/Account/Register"],
    ("viewer", "Viewer123"): ["/Cabinet", "/Cabinet?Tab=history", "/Cabinet/Profile", "/Cabinet/Bonuses", "/Cabinet/Notifications", "/Tickets/Buy/{sid}"],
    ("kassa1", "Cashier123"): ["/Manage", "/Cashier", "/Cashier/Sell/{csid}", "/Cashier/Orders", "/Cashier/Bar", "/Cashier/Shift"],
    ("kontrol", "Control123"): ["/Manage", "/Control"],
    ("admin", "Admin123"): ["/Manage", "/Cashier", "/Control"] + [p for p in sys.argv[2:]],
    ("director", "Director123"): ["/Manage"],
}
bad = 0
for who, plist in pages.items():
    op = session()
    if who: login(op, *who)
    for p in plist:
        if "{csid}" in p:
            _, html = get(op, "/Cashier")
            m = re.findall(r'/Cashier/Sell/(\d+)', html)
            p = p.replace("{csid}", m[-1]) if m else "/Cashier"
        if "{sid}" in p:
            _, html = get(op, "/Schedule?Date=" + __import__("datetime").date.today().isoformat())
            m = re.findall(r'/Tickets/Buy/(\d+)', html)
            if not m:
                _, html = get(op, "/Schedule?Date=" + (__import__("datetime").date.today() + __import__("datetime").timedelta(days=1)).isoformat())
                m = re.findall(r'/Tickets/Buy/(\d+)', html)
            p = p.replace("{sid}", m[-1])
        code, html = get(op, p)
        ok = code == 200
        if not ok: bad += 1
        err = ""
        if not ok:
            m = re.search(r'<h1[^>]*>(.*?)</h1>', html, re.S)
            ex = re.search(r'class="titleerror">(.*?)<', html, re.S) or re.search(r'(\w+Exception: [^<\n]{0,300})', html)
            err = (ex.group(1) if ex else (m.group(1) if m else ""))[:300]
        print(("OK  " if ok else "FAIL"), code, who[0] if who else "гость", p, err)
print("Ошибок:", bad)
