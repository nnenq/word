// Переключение светлой и тёмной темы (выбор запоминается в браузере)
document.querySelectorAll("[data-theme-toggle]").forEach(btn => btn.addEventListener("click", () => {
    const html = document.documentElement;
    const next = html.getAttribute("data-bs-theme") === "dark" ? "light" : "dark";
    html.setAttribute("data-bs-theme", next);
    try { localStorage.setItem("theme", next); } catch (e) { }
    window.dispatchEvent(new Event("themechange"));
}));

// Подтверждение действий: форма или кнопка с data-confirm показывает окно «Да / Отмена»
(() => {
    const el = document.getElementById("confirmModal");
    if (!el) return;
    const modal = new bootstrap.Modal(el);
    let pending = null;
    document.addEventListener("submit", e => {
        const msg = (e.submitter && e.submitter.dataset.confirm) || e.target.dataset.confirm;
        if (!msg || e.target.dataset.confirmed) return;
        e.preventDefault();
        pending = { form: e.target, submitter: e.submitter };
        document.getElementById("confirmText").textContent = msg;
        modal.show();
    });
    document.getElementById("confirmOk").addEventListener("click", () => {
        if (!pending) return;
        pending.form.dataset.confirmed = "1";
        modal.hide();
        pending.form.requestSubmit ? pending.form.requestSubmit(pending.submitter) : pending.form.submit();
    });
})();

// Схема зала: выбор мест, подсчёт суммы, передача выбранных мест в форму
(() => {
    const hall = document.querySelector("[data-seat-map]");
    if (!hall) return;
    const max = Number(hall.dataset.max || 8);
    const input = document.getElementById(hall.dataset.input);
    const list = document.getElementById("selList");
    const sum = document.getElementById("selSum");
    const count = document.getElementById("selCount");
    const submit = document.querySelectorAll("[data-need-seats]");
    const selected = new Map();
    const money = n => n.toLocaleString("ru-RU") + " руб.";
    function render() {
        input.value = [...selected.keys()].join(",");
        list.innerHTML = selected.size === 0 ? '<span class="text-muted">Места не выбраны — нажмите на свободное кресло на схеме.</span>'
            : [...selected.values()].map(s => `<div class="d-flex justify-content-between"><span>Ряд ${s.row}, место ${s.num} <small class="text-muted">· ${s.cat}</small></span><b>${money(s.price)}</b></div>`).join("");
        const total = [...selected.values()].reduce((a, s) => a + s.price, 0);
        sum.textContent = money(total);
        count.textContent = selected.size;
        submit.forEach(b => b.disabled = selected.size === 0);
    }
    hall.addEventListener("click", e => {
        const b = e.target.closest(".seat[data-key]");
        if (!b || b.disabled) return;
        const key = b.dataset.key;
        if (selected.has(key)) { selected.delete(key); b.classList.remove("sel"); }
        else {
            if (selected.size >= max) { alert(`За один заказ можно выбрать не больше ${max} мест.`); return; }
            selected.set(key, { row: b.dataset.row, num: b.dataset.num, cat: b.dataset.cat, price: Number(b.dataset.price) });
            b.classList.add("sel");
        }
        render();
    });
    (input.value || "").split(",").filter(Boolean).forEach(k => hall.querySelector(`.seat[data-key="${k}"]`)?.click());
    render();
})();

// Обратный отсчёт до окончания брони
document.querySelectorAll("[data-countdown]").forEach(el => {
    const end = Date.now() + Number(el.dataset.countdown) * 1000;
    function tick() {
        const left = Math.max(0, Math.round((end - Date.now()) / 1000));
        el.textContent = String(Math.floor(left / 60)).padStart(2, "0") + ":" + String(left % 60).padStart(2, "0");
        if (left === 0) { el.textContent = "время вышло"; setTimeout(() => location.reload(), 1500); return; }
        setTimeout(tick, 1000);
    }
    tick();
});

// Графики: <canvas data-chart='{"type":"bar","labels":[...],"datasets":[...]}'>
(() => {
    if (!window.Chart) return;
    const palette = ["#2563eb", "#f59e0b", "#16a34a", "#7c3aed", "#ef4444", "#0ea5e9", "#db2777", "#84cc16", "#64748b", "#14b8a6"];
    const charts = [];
    function draw() {
        charts.forEach(c => c.destroy());
        charts.length = 0;
        const dark = document.documentElement.getAttribute("data-bs-theme") === "dark";
        Chart.defaults.color = dark ? "#cbd5e1" : "#475467";
        Chart.defaults.borderColor = dark ? "#293146" : "#e5e7eb";
        Chart.defaults.font.family = "system-ui, -apple-system, Segoe UI, Roboto, sans-serif";
        document.querySelectorAll("canvas[data-chart]").forEach(cv => {
            const cfg = JSON.parse(cv.dataset.chart);
            const pie = cfg.type === "doughnut" || cfg.type === "pie";
            cfg.datasets.forEach((d, i) => {
                if (pie) d.backgroundColor = d.backgroundColor || palette;
                else { d.backgroundColor = d.backgroundColor || palette[i % palette.length]; d.borderColor = d.borderColor || palette[i % palette.length]; }
                if (cfg.type === "line") { d.tension = .3; d.fill = false; d.pointRadius = 3; }
                d.borderRadius = cfg.type === "bar" ? 6 : undefined;
            });
            charts.push(new Chart(cv, {
                type: cfg.type,
                data: { labels: cfg.labels, datasets: cfg.datasets },
                options: {
                    responsive: true, maintainAspectRatio: false, indexAxis: cfg.horizontal ? "y" : "x",
                    plugins: { legend: { display: pie || cfg.datasets.length > 1, position: "bottom" } },
                    scales: pie ? {} : { x: { stacked: !!cfg.stacked }, y: { stacked: !!cfg.stacked, beginAtZero: true } },
                },
            }));
        });
    }
    draw();
    window.addEventListener("themechange", draw);
})();

// Сканер QR-кодов камерой телефона (страница контролёра)
(() => {
    const box = document.getElementById("qr-reader");
    if (!box || !window.Html5Qrcode) return;
    const input = document.getElementById(box.dataset.input);
    const form = input.form;
    const btn = document.getElementById("startScan");
    let scanner = null;
    btn?.addEventListener("click", async () => {
        if (scanner) { await scanner.stop(); scanner = null; btn.textContent = "Включить камеру"; return; }
        scanner = new Html5Qrcode("qr-reader");
        btn.textContent = "Выключить камеру";
        try {
            await scanner.start({ facingMode: "environment" }, { fps: 10, qrbox: 220 }, text => {
                input.value = text;
                scanner.stop().then(() => form.submit());
            });
        } catch (e) {
            alert("Камера недоступна: " + e + "\nВведите номер билета вручную.");
            scanner = null; btn.textContent = "Включить камеру";
        }
    });
})();

// Касса кинобара: добавление товаров в чек
(() => {
    const pos = document.querySelector("[data-pos]");
    if (!pos) return;
    const lines = document.getElementById("posLines");
    const total = document.getElementById("posTotal");
    const hidden = document.getElementById("posItems");
    const submit = document.getElementById("posSubmit");
    const cart = new Map();
    function render() {
        hidden.value = [...cart.entries()].map(([id, x]) => `${id}:${x.qty}`).join(",");
        lines.innerHTML = cart.size === 0 ? '<div class="text-muted">Чек пуст — нажмите на товар слева.</div>'
            : [...cart.entries()].map(([id, x]) => `<div class="d-flex align-items-center gap-2 mb-1">
                <span class="flex-grow-1">${x.name}</span>
                <button type="button" class="btn btn-sm btn-outline-secondary" data-dec="${id}">−</button><b>${x.qty}</b>
                <button type="button" class="btn btn-sm btn-outline-secondary" data-inc="${id}">+</button>
                <span style="width:90px" class="text-end">${(x.qty * x.price).toLocaleString("ru-RU")} руб.</span></div>`).join("");
        total.textContent = [...cart.values()].reduce((a, x) => a + x.qty * x.price, 0).toLocaleString("ru-RU") + " руб.";
        submit.disabled = cart.size === 0;
    }
    pos.addEventListener("click", e => {
        const item = e.target.closest("[data-product]");
        if (item) {
            const id = item.dataset.product, left = Number(item.dataset.left);
            const x = cart.get(id) || { name: item.dataset.name, price: Number(item.dataset.price), qty: 0, left };
            if (x.qty >= left) { alert("На складе больше нет этого товара."); return; }
            x.qty++; cart.set(id, x); render(); return;
        }
        const inc = e.target.closest("[data-inc]"), dec = e.target.closest("[data-dec]");
        if (inc) { const x = cart.get(inc.dataset.inc); if (x.qty < x.left) x.qty++; render(); }
        if (dec) { const x = cart.get(dec.dataset.dec); x.qty--; if (x.qty <= 0) cart.delete(dec.dataset.dec); render(); }
    });
    render();
})();

// Редактор схемы зала: клик по креслу меняет его категорию (по кругу) или отмечает неисправным
(() => {
    const ed = document.querySelector("[data-seat-editor]");
    if (!ed) return;
    const cats = JSON.parse(ed.dataset.cats);   // [{id, name, color}]
    const input = document.getElementById(ed.dataset.input);
    const mode = () => document.querySelector("input[name=editMode]:checked")?.value || "cat";
    const state = new Map();
    // только кресла схемы (у значков легенды нет data-key)
    const seats = () => ed.querySelectorAll(".seat[data-key]");
    seats().forEach(s => state.set(s.dataset.key, { cat: Number(s.dataset.cat), broken: s.dataset.broken === "1" }));
    function paint(s) {
        const st = state.get(s.dataset.key);
        const c = cats.find(x => x.id === st.cat) || cats[0];
        s.style.setProperty("--c", c.color);
        s.classList.toggle("broken", st.broken);
        s.title = `Ряд ${s.dataset.row}, место ${s.dataset.num}: ${c.name}${st.broken ? " (неисправно)" : ""}`;
    }
    function save() { input.value = JSON.stringify([...state.entries()].map(([k, v]) => ({ k, c: v.cat, b: v.broken }))); }
    ed.addEventListener("click", e => {
        const s = e.target.closest(".seat[data-key]");
        if (!s) return;
        const st = state.get(s.dataset.key);
        if (mode() === "broken") st.broken = !st.broken;
        else if (mode() === "row") {
            const idx = (cats.findIndex(x => x.id === st.cat) + 1) % cats.length;
            ed.querySelectorAll(`.seat[data-key][data-row="${s.dataset.row}"]`).forEach(o => { state.get(o.dataset.key).cat = cats[idx].id; paint(o); });
        } else st.cat = cats[(cats.findIndex(x => x.id === st.cat) + 1) % cats.length].id;
        paint(s); save();
    });
    seats().forEach(paint);
    save();
})();

// График смен: клик по ячейке — новая смена, по смене — изменение; шаблоны времени и подсчёт часов
(() => {
    const modalEl = document.getElementById("shiftModal");
    if (!modalEl || !window.bootstrap) return;
    const modal = bootstrap.Modal.getOrCreateInstance(modalEl);
    const $ = id => document.getElementById(id);
    const days = ["пн", "вт", "ср", "чт", "пт", "сб", "вс"];
    function hours() {
        const [a, b] = [$("shStart").value, $("shEnd").value];
        if (!a || !b) { $("shHours").textContent = ""; return; }
        const m = s => { const [h, mm] = s.split(":").map(Number); return h * 60 + mm; };
        let d = m(b) - m(a); if (d <= 0) d += 1440;
        $("shHours").textContent = `Продолжительность: ${(d / 60).toLocaleString("ru-RU", { maximumFractionDigits: 1 })} ч` + (m(b) <= m(a) ? " (через полночь)" : "");
    }
    function open(o) {
        const edit = !!o.shift;
        $("shiftTitle").textContent = edit ? "Изменение смены" : "Новая смена";
        $("shId").value = o.shift || ""; $("shDelId").value = o.shift || "";
        $("shEmp").value = o.emp; $("shDate").value = o.date;
        $("shStart").value = o.start || "09:00"; $("shEnd").value = o.end || "17:00"; $("shNote").value = o.note || "";
        $("shDelete").classList.toggle("d-none", !edit);
        $("shRepeat").classList.toggle("d-none", edit);
        modalEl.querySelectorAll("input[name=repeat]").forEach(c => c.checked = false);
        markDay(); hours(); modal.show();
    }
    document.addEventListener("click", e => {
        const chip = e.target.closest(".schedule .shift-chip[data-shift]");
        if (chip) return open(chip.dataset);
        const add = e.target.closest(".schedule .shift-add");
        if (add) return open(add.dataset);
        const cell = e.target.closest(".schedule .sched-cell");
        if (cell && e.target === cell) cell.querySelector(".shift-add")?.click();
        const preset = e.target.closest("[data-preset]");
        if (preset) { const [a, b] = preset.dataset.preset.split("-"); $("shStart").value = a; $("shEnd").value = b; hours(); }
    });
    // день выбранной даты всегда входит в повтор — отмечаем и блокируем его кнопку
    function markDay() {
        const d = new Date($("shDate").value + "T00:00");
        const idx = isNaN(d) ? -1 : (d.getDay() + 6) % 7;
        modalEl.querySelectorAll("input[name=repeat]").forEach(c => { const me = Number(c.value) === idx; if (c.disabled && !me) c.checked = false; c.disabled = me; if (me) c.checked = true; });
    }
    $("shDate").addEventListener("change", markDay);
    ["shStart", "shEnd"].forEach(id => $(id).addEventListener("input", hours));
    $("shDelete").addEventListener("click", e => { if (!confirm("Удалить эту смену?")) e.preventDefault(); });
})();
