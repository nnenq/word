// Набор проверок модуля: статусы и прогресс (граничные значения), правила записи/отмены, триггер, инвентарь.
using System;
using System.Collections.Generic;
using System.Transactions;

namespace SportLifeApp
{
    static class Tests
    {
        public static List<TestResult> RunAll()
        {
            var r = new List<TestResult>();
            r.Add(new TestResult("Статус: 0 посещений", "Новичок", Calc.Status(0)));
            r.Add(new TestResult("Статус: 4 посещения", "Новичок", Calc.Status(4)));
            r.Add(new TestResult("Статус: 5 посещений", "Активный", Calc.Status(5)));
            r.Add(new TestResult("Статус: 9 посещений", "Активный", Calc.Status(9)));
            r.Add(new TestResult("Статус: 10 посещений", "Профи", Calc.Status(10)));
            r.Add(new TestResult("Прогресс: 3 посещения", "До 🔥 Активный осталось 2 посещения", Calc.ProgressText(3)));
            r.Add(new TestResult("Прогресс: 9 посещений", "До 🏆 Профи осталось 1 посещение", Calc.ProgressText(9)));
            r.Add(new TestResult("Прогресс: 12 посещений", 0, Calc.VisitsToNextLevel(12)));
            var start = new DateTime(2026, 12, 10, 18, 0, 0);
            r.Add(new TestResult("Отмена за 2 ч 00 мин — можно", true, Calc.CanCancel(start, start.AddHours(-2))));
            r.Add(new TestResult("Отмена за 1 ч 59 мин — нельзя", false, Calc.CanCancel(start, start.AddMinutes(-119))));
            r.Add(new TestResult("Напоминание за 50 минут", true, Calc.NeedReminder(start, start.AddMinutes(-50))));
            r.Add(new TestResult("Напоминание за 3 часа — рано", false, Calc.NeedReminder(start, start.AddHours(-3))));
            r.Add(new TestResult("Абонемент закончился вчера", false, Calc.SubscriptionActive(start.AddDays(-30), start.AddDays(-1), true, start)));
            r.Add(new TestResult("ТО через 3 дня — уведомить", true, Calc.MaintenanceSoon(start.AddDays(3), start)));
            r.Add(new TestResult("ТО через 4 дня — рано", false, Calc.MaintenanceSoon(start.AddDays(4), start)));
            // проверки с базой — в транзакции, которая откатывается
            using (new TransactionScope())
            try
            {
                Repo.DailyJobs();
                r.Add(new TestResult("БД: Иванов — 12 посещений, «Профи»", "12/Профи", Repo.Visits30(1) + "/" + Repo.Client(1)["status"]));
                r.Add(new TestResult("БД: Николаев — старые посещения не считаются", "0/Новичок", Repo.Visits30(7) + "/" + Repo.Client(7)["status"]));
                r.Add(new TestResult("БД: фильтр «Активный» в админ-панели", 2, Repo.Clients("Активный", null).Rows.Count));
                int box = Convert.ToInt32(Db.Scalar("SELECT workout_id FROM workouts WHERE name = N'Бокс: техника удара'"));
                r.Add(new TestResult("БД: триггер — на бокс записано 2", 2, Repo.Participants(box)));
                Repo.Book(4, box);
                r.Add(new TestResult("БД: запись → триггер увеличил до 3", 3, Repo.Participants(box)));
                string full = "нет";
                try { Repo.Book(6, box); } catch (InvalidOperationException ex) { full = ex.Message.StartsWith("Группа укомплектована") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: в укомплектованную группу записать нельзя", "да", full));
                string noSub = "нет";
                int yoga = Convert.ToInt32(Db.Scalar("SELECT TOP 1 workout_id FROM workouts WHERE name = N'Хатха-йога' AND schedule > DATEADD(DAY, 1, GETDATE()) ORDER BY schedule"));
                try { Repo.Book(7, yoga); } catch (InvalidOperationException ex) { noSub = ex.Message.Contains("абонемент") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: без активного абонемента записать нельзя", "да", noSub));
                Repo.CancelBooking(4, box);
                r.Add(new TestResult("БД: отмена записи → триггер уменьшил до 2", 2, Repo.Participants(box)));
                string dates = "нет";
                try { Db.Exec("INSERT INTO subscriptions (client_id, type, start_date, end_date, price) VALUES (1, N'Месячный', '2026-12-10', '2026-12-01', 4500)"); }
                catch (Exception ex) { dates = Db.ErrorText(ex).StartsWith("Данные не прошли") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: end_date раньше start_date — запрет", "да", dates));
                r.Add(new TestResult("БД: уведомления менеджеру (ТО через 0–3 дня)", 2, Repo.ManagerNotifications().Rows.Count));
                r.Add(new TestResult("БД: повторный запуск не дублирует уведомления", 0, Repo.MaintenanceNotices()));
                r.Add(new TestResult("БД: требуют ремонта (неисправен + просрочено ТО)", 2, Repo.NeedsRepair().Rows.Count));
                r.Add(new TestResult("БД: больше всего поломок у кроссовера Precor", "Кроссовер Precor/3", Repo.BreakdownStats().Rows[0]["Оборудование"] + "/" + Repo.BreakdownStats().Rows[0]["Поломок"]));
                // ошибка внутри триггера откатывает всю транзакцию, поэтому эта проверка — последняя
                string overflow = "нет";
                try { Db.Exec("UPDATE visits SET status = N'Запланировано' WHERE workout_id = @w; INSERT INTO visits (client_id, workout_id, date, status) SELECT TOP 2 client_id, @w, GETDATE(), N'Запланировано' FROM clients WHERE client_id NOT IN (SELECT client_id FROM visits WHERE workout_id = @w)", Db.P("@w", box)); }
                catch (Exception ex) { overflow = Db.ErrorText(ex).StartsWith("Данные не прошли") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: превышение мест отклоняет ограничение + триггер", "да", overflow));
            }
            catch (Exception ex)
            {
                r.Add(new TestResult("БД: подключение и запросы", "без ошибок", Db.ErrorText(ex)));
            }
            return r;
        }
    }
}
