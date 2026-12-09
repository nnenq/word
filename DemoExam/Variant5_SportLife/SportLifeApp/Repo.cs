// Запросы к базе данных SportLife.
using System;
using System.Data;
using System.IO;
using System.Text;

namespace SportLifeApp
{
    static class Repo
    {
        // ---------- Ежедневные задачи ----------
        /// <summary>Раз в день: обновить статусы клиентов, создать уведомления менеджеру об обслуживании и напоминания клиентам.</summary>
        public static void DailyJobs()
        {
            object last = Db.Scalar("SELECT setting_value FROM app_settings WHERE setting_key = N'last_status_update'");
            if (last == null || (string)last != DateTime.Today.ToString("yyyy-MM-dd")) Db.Exec("EXEC sp_update_client_statuses");
            MaintenanceNotices();
            Reminders();
        }

        /// <summary>Уведомления менеджеру за 3 дня до планового обслуживания (одно уведомление на дату обслуживания).</summary>
        public static int MaintenanceNotices()
        {
            return Db.Exec(@"INSERT INTO notifications (recipient, equipment_id, message)
SELECT N'Менеджер', e.equipment_id, N'Плановое обслуживание «' + e.name + N'» (' + e.location + N') — ' + CONVERT(NVARCHAR(10), e.next_maintenance, 104)
FROM equipment e
WHERE e.status <> N'Списан' AND e.next_maintenance BETWEEN CAST(GETDATE() AS DATE) AND DATEADD(DAY, 3, CAST(GETDATE() AS DATE))
  AND NOT EXISTS (SELECT 1 FROM notifications n WHERE n.equipment_id = e.equipment_id AND n.message LIKE N'%' + CONVERT(NVARCHAR(10), e.next_maintenance, 104))");
        }

        /// <summary>Push-напоминания (имитация) клиентам за 1 час до занятия.</summary>
        public static int Reminders()
        {
            return Db.Exec(@"INSERT INTO notifications (recipient, client_id, workout_id, message)
SELECT c.full_name, v.client_id, v.workout_id, N'Через час занятие «' + w.name + N'» в ' + CONVERT(NVARCHAR(5), w.schedule, 108)
FROM visits v JOIN workouts w ON w.workout_id = v.workout_id JOIN clients c ON c.client_id = v.client_id
WHERE v.status = N'Запланировано' AND w.schedule > GETDATE() AND w.schedule <= DATEADD(MINUTE, 60, GETDATE())
  AND NOT EXISTS (SELECT 1 FROM notifications n WHERE n.client_id = v.client_id AND n.workout_id = v.workout_id)");
        }

        // ---------- Клиенты ----------
        public static DataTable ClientNames() { return Db.Query("SELECT client_id, full_name FROM clients ORDER BY full_name"); }

        public static int Visits30(int clientId)
        {
            return Convert.ToInt32(Db.Scalar(@"SELECT COUNT(*) FROM visits WHERE client_id = @id AND status = N'Посещено'
AND date >= DATEADD(DAY, -30, GETDATE()) AND date <= GETDATE()", Db.P("@id", clientId)));
        }

        /// <summary>Админ-панель: клиенты со статусом, посещениями за 30 дней и абонементом. Фильтр по статусу и ФИО.</summary>
        public static DataTable Clients(string status, string search)
        {
            var t = Db.Query(@"
SELECT c.client_id, c.full_name AS [ФИО], c.phone AS [Телефон], c.email AS [Email], c.status AS [Статус], CAST(N'' AS NVARCHAR(5)) AS [ ],
       (SELECT COUNT(*) FROM visits v WHERE v.client_id = c.client_id AND v.status = N'Посещено'
          AND v.date >= DATEADD(DAY, -30, GETDATE()) AND v.date <= GETDATE()) AS [Посещений за 30 дней],
       (SELECT MAX(end_date) FROM subscriptions s WHERE s.client_id = c.client_id AND s.is_active = 1) AS [Абонемент до]
FROM clients c
WHERE (@s IS NULL OR c.status = @s) AND (@q IS NULL OR c.full_name LIKE N'%' + @q + N'%' OR c.phone LIKE N'%' + @q + N'%')
ORDER BY c.full_name", Db.P("@s", status), Db.P("@q", search));
            foreach (DataRow r in t.Rows) r[" "] = Calc.Icon((string)r["Статус"]);
            return t;
        }

        public static DataRow Client(int id) { return Db.Query("SELECT * FROM clients WHERE client_id = @id", Db.P("@id", id)).Rows[0]; }

        public static void SaveClient(int? id, string name, string phone, string email, DateTime birth, string gender)
        {
            var ps = new[] { Db.P("@n", name), Db.P("@p", phone), Db.P("@e", email), Db.P("@b", birth), Db.P("@g", gender), Db.P("@id", id) };
            if (id == null) Db.Exec("INSERT INTO clients (full_name, phone, email, birth_date, gender) VALUES (@n, @p, @e, @b, @g)", ps);
            else Db.Exec("UPDATE clients SET full_name = @n, phone = @p, email = @e, birth_date = @b, gender = @g WHERE client_id = @id", ps);
        }

        /// <summary>Экспорт отчёта в CSV: ФИО, телефон, статус, количество посещений (кодировка UTF-8, разделитель «;» — открывается в Excel).</summary>
        public static void ExportCsv(DataTable clients, string path)
        {
            var sb = new StringBuilder("ФИО;Телефон;Статус;Посещений за 30 дней\r\n");
            foreach (DataRow r in clients.Rows)
                sb.Append(r["ФИО"]).Append(';').Append(r["Телефон"]).Append(';').Append(r["Статус"]).Append(';').Append(r["Посещений за 30 дней"]).Append("\r\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        public static DataTable VisitHistory(int clientId)
        {
            return Db.Query(@"SELECT v.visit_id, w.schedule AS [Дата и время], w.name AS [Занятие], w.type AS [Тип], t.full_name AS [Тренер], v.status AS [Статус]
FROM visits v JOIN workouts w ON w.workout_id = v.workout_id JOIN trainers t ON t.trainer_id = w.trainer_id
WHERE v.client_id = @id ORDER BY w.schedule DESC", Db.P("@id", clientId));
        }

        public static DataTable Results(int clientId)
        {
            return Db.Query("SELECT record_date AS [Дата], weight_kg AS [Вес, кг], achievement AS [Достижение / оценка] FROM client_results WHERE client_id = @id ORDER BY record_date DESC", Db.P("@id", clientId));
        }

        public static void AddResult(int clientId, DateTime date, decimal weight, string achievement)
        {
            Db.Exec("INSERT INTO client_results (client_id, record_date, weight_kg, achievement) VALUES (@c, @d, @w, @a)",
                Db.P("@c", clientId), Db.P("@d", date), Db.P("@w", weight), Db.P("@a", achievement));
        }

        public static DataTable ClientNotifications(int clientId)
        {
            return Db.Query("SELECT created_at AS [Когда], message AS [Напоминание] FROM notifications WHERE client_id = @id ORDER BY created_at DESC", Db.P("@id", clientId));
        }

        // ---------- Тренеры ----------
        public static DataTable Trainers()
        {
            return Db.Query(@"SELECT t.trainer_id, t.full_name AS [ФИО], t.specialization AS [Специализация], t.phone AS [Телефон], t.work_schedule AS [График работы],
       (SELECT COUNT(*) FROM workouts w WHERE w.trainer_id = t.trainer_id AND w.schedule > GETDATE()) AS [Занятий впереди]
FROM trainers t ORDER BY t.full_name");
        }

        public static DataTable TrainerNames() { return Db.Query("SELECT trainer_id, full_name + N' — ' + specialization AS title FROM trainers ORDER BY full_name"); }

        public static DataRow Trainer(int id) { return Db.Query("SELECT * FROM trainers WHERE trainer_id = @id", Db.P("@id", id)).Rows[0]; }

        public static void SaveTrainer(int? id, string name, string phone, string specialization, string schedule)
        {
            var ps = new[] { Db.P("@n", name), Db.P("@p", phone), Db.P("@s", specialization), Db.P("@w", schedule), Db.P("@id", id) };
            if (id == null) Db.Exec("INSERT INTO trainers (full_name, phone, specialization, work_schedule) VALUES (@n, @p, @s, @w)", ps);
            else Db.Exec("UPDATE trainers SET full_name = @n, phone = @p, specialization = @s, work_schedule = @w WHERE trainer_id = @id", ps);
        }

        // ---------- Расписание ----------
        /// <summary>Занятия за день (или со дня day на days дней вперёд) с фильтром по типу.</summary>
        public static DataTable Workouts(DateTime day, int days, string type)
        {
            return Db.Query(@"SELECT w.workout_id, w.schedule AS [Начало], w.name AS [Занятие], w.type AS [Тип], t.full_name AS [Тренер],
       w.duration AS [Мин.], w.current_participants AS [Записано], w.max_participants AS [Мест],
       CASE WHEN w.current_participants < w.max_participants THEN N'есть места' ELSE N'укомплектована' END AS [Свободно]
FROM workouts w JOIN trainers t ON t.trainer_id = w.trainer_id
WHERE w.schedule >= @from AND w.schedule < @to AND (@type IS NULL OR w.type = @type)
ORDER BY w.schedule", Db.P("@from", day.Date), Db.P("@to", day.Date.AddDays(days)), Db.P("@type", type));
        }

        public static DateTime[] WorkoutDates(DateTime from, DateTime to)
        {
            var t = Db.Query("SELECT DISTINCT CAST(schedule AS DATE) FROM workouts WHERE schedule >= @f AND schedule < @t", Db.P("@f", from), Db.P("@t", to));
            var a = new DateTime[t.Rows.Count];
            for (int i = 0; i < a.Length; i++) a[i] = (DateTime)t.Rows[i][0];
            return a;
        }

        public static void AddWorkout(int trainerId, string name, string type, DateTime at, int duration, int max)
        {
            Db.Exec("INSERT INTO workouts (trainer_id, name, type, schedule, duration, max_participants) VALUES (@t, @n, @ty, @at, @d, @m)",
                Db.P("@t", trainerId), Db.P("@n", name), Db.P("@ty", type), Db.P("@at", at), Db.P("@d", duration), Db.P("@m", max));
        }

        /// <summary>Запись на занятие с проверками: активный абонемент, свободные места, занятие ещё не началось.</summary>
        public static void Book(int clientId, int workoutId)
        {
            DataRow w = Db.Query("SELECT schedule, current_participants, max_participants FROM workouts WHERE workout_id = @id", Db.P("@id", workoutId)).Rows[0];
            if ((DateTime)w["schedule"] <= DateTime.Now) throw new InvalidOperationException("Занятие уже началось или прошло.");
            bool subscription = false;
            foreach (DataRow s in Db.Query("SELECT start_date, end_date, is_active FROM subscriptions WHERE client_id = @c", Db.P("@c", clientId)).Rows)
                subscription |= Calc.SubscriptionActive((DateTime)s["start_date"], (DateTime)s["end_date"], (bool)s["is_active"], DateTime.Today);
            if (!subscription) throw new InvalidOperationException("У клиента нет активного абонемента — запись невозможна.");
            object old = Db.Scalar("SELECT status FROM visits WHERE client_id = @c AND workout_id = @w", Db.P("@c", clientId), Db.P("@w", workoutId));
            if (old != null && (string)old != "Отменено") throw new InvalidOperationException("Клиент уже записан на это занятие.");
            if (!Calc.HasFreePlaces((int)w["current_participants"], (int)w["max_participants"])) throw new InvalidOperationException("Группа укомплектована — свободных мест нет.");
            // current_participants пересчитает триггер trg_visits_participants
            if (old == null)
                Db.Exec("INSERT INTO visits (client_id, workout_id, date, status) VALUES (@c, @w, @d, N'Запланировано')", Db.P("@c", clientId), Db.P("@w", workoutId), Db.P("@d", w["schedule"]));
            else
                Db.Exec("UPDATE visits SET status = N'Запланировано' WHERE client_id = @c AND workout_id = @w", Db.P("@c", clientId), Db.P("@w", workoutId));
        }

        /// <summary>Отмена записи — не позднее чем за 2 часа до начала.</summary>
        public static void CancelBooking(int clientId, int workoutId)
        {
            object start = Db.Scalar("SELECT w.schedule FROM visits v JOIN workouts w ON w.workout_id = v.workout_id WHERE v.client_id = @c AND v.workout_id = @w AND v.status = N'Запланировано'",
                Db.P("@c", clientId), Db.P("@w", workoutId));
            if (start == null) throw new InvalidOperationException("Клиент не записан на это занятие.");
            if (!Calc.CanCancel((DateTime)start, DateTime.Now)) throw new InvalidOperationException("Отменить запись можно не позднее чем за " + Calc.CancelHoursBefore + " часа до начала.");
            Db.Exec("UPDATE visits SET status = N'Отменено' WHERE client_id = @c AND workout_id = @w", Db.P("@c", clientId), Db.P("@w", workoutId));
        }

        public static int Participants(int workoutId) { return Convert.ToInt32(Db.Scalar("SELECT current_participants FROM workouts WHERE workout_id = @id", Db.P("@id", workoutId))); }

        // ---------- Инвентарь ----------
        public static DataTable Equipment()
        {
            return Db.Query(@"SELECT equipment_id, name AS [Оборудование], location AS [Зона], status AS [Статус], purchase_date AS [Куплено],
       last_maintenance AS [Последнее ТО], next_maintenance AS [Следующее ТО],
       DATEDIFF(DAY, CAST(GETDATE() AS DATE), next_maintenance) AS [Дней до ТО]
FROM equipment ORDER BY CASE status WHEN N'Списан' THEN 1 ELSE 0 END, next_maintenance");
        }

        public static void AddEquipment(string name, string location, DateTime purchased, DateTime next)
        {
            Db.Exec("INSERT INTO equipment (name, location, purchase_date, next_maintenance, status) VALUES (@n, @l, @p, @x, N'Исправен')",
                Db.P("@n", name), Db.P("@l", location), Db.P("@p", purchased), Db.P("@x", next));
        }

        /// <summary>Записать обслуживание. Плановое/ремонт — оборудование снова «Исправен», следующее ТО через N дней; поломка — «На обслуживании».</summary>
        public static void AddMaintenance(int equipmentId, string kind, string comment, int nextInDays)
        {
            Db.Exec("INSERT INTO maintenance_history (equipment_id, maintenance_date, kind, comment) VALUES (@e, CAST(GETDATE() AS DATE), @k, @c)",
                Db.P("@e", equipmentId), Db.P("@k", kind), Db.P("@c", comment));
            if (kind == "Поломка")
                Db.Exec("UPDATE equipment SET status = N'На обслуживании' WHERE equipment_id = @e", Db.P("@e", equipmentId));
            else
                Db.Exec(@"UPDATE equipment SET status = N'Исправен', last_maintenance = CAST(GETDATE() AS DATE),
next_maintenance = DATEADD(DAY, @d, CAST(GETDATE() AS DATE)) WHERE equipment_id = @e", Db.P("@e", equipmentId), Db.P("@d", nextInDays));
        }

        public static void WriteOff(int equipmentId) { Db.Exec("UPDATE equipment SET status = N'Списан' WHERE equipment_id = @e", Db.P("@e", equipmentId)); }

        public static DataTable MaintenanceHistory(int equipmentId)
        {
            return Db.Query("SELECT maintenance_date AS [Дата], kind AS [Вид], comment AS [Комментарий] FROM maintenance_history WHERE equipment_id = @e ORDER BY maintenance_date DESC", Db.P("@e", equipmentId));
        }

        /// <summary>Отчёт: оборудование, требующее ремонта или просроченного ТО.</summary>
        public static DataTable NeedsRepair()
        {
            return Db.Query(@"SELECT name AS [Оборудование], location AS [Зона], status AS [Статус], next_maintenance AS [Следующее ТО],
       CASE WHEN status = N'На обслуживании' THEN N'неисправно, ждёт ремонта' ELSE N'ТО просрочено' END AS [Причина]
FROM equipment WHERE status = N'На обслуживании' OR (status = N'Исправен' AND next_maintenance < CAST(GETDATE() AS DATE)) ORDER BY next_maintenance");
        }

        /// <summary>Отчёт: частота поломок по оборудованию.</summary>
        public static DataTable BreakdownStats()
        {
            return Db.Query(@"SELECT e.name AS [Оборудование], e.location AS [Зона], COUNT(m.maintenance_id) AS [Поломок],
       MAX(m.maintenance_date) AS [Последняя поломка]
FROM equipment e LEFT JOIN maintenance_history m ON m.equipment_id = e.equipment_id AND m.kind = N'Поломка'
GROUP BY e.equipment_id, e.name, e.location ORDER BY COUNT(m.maintenance_id) DESC, e.name");
        }

        public static DataTable ManagerNotifications()
        {
            return Db.Query("SELECT created_at AS [Когда], message AS [Уведомление] FROM notifications WHERE recipient = N'Менеджер' ORDER BY created_at DESC");
        }
    }
}
