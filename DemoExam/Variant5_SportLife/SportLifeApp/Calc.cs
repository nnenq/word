// Расчётные функции: статус клиента по посещениям, прогресс до следующего уровня, правила записи и обслуживания.
using System;

namespace SportLifeApp
{
    static class Calc
    {
        public const int ActiveFrom = 5;            // 5–9 посещений — «Активный»
        public const int ProFrom = 10;              // 10+ — «Профи»
        public const int CancelHoursBefore = 2;     // отмена записи не позднее чем за 2 часа
        public const int ReminderMinutes = 60;      // напоминание за 1 час до занятия
        public const int MaintenanceNoticeDays = 3; // уведомление менеджеру за 3 дня до обслуживания

        /// <summary>Статус по посещениям за 30 дней: до 4 — «Новичок», 5–9 — «Активный», 10 и больше — «Профи».</summary>
        public static string Status(int visits30)
        {
            if (visits30 >= ProFrom) return "Профи";
            if (visits30 >= ActiveFrom) return "Активный";
            return "Новичок";
        }

        public static string Icon(string status)
        {
            switch (status)
            {
                case "Профи": return "🏆";
                case "Активный": return "🔥";
                default: return "🌱";
            }
        }

        /// <summary>Сколько посещений осталось до следующего уровня (0 — уже «Профи»).</summary>
        public static int VisitsToNextLevel(int visits30)
        {
            if (visits30 >= ProFrom) return 0;
            return (visits30 >= ActiveFrom ? ProFrom : ActiveFrom) - visits30;
        }

        /// <summary>Текст для прогресс-бара: «До 🔥 осталось 2 посещения».</summary>
        public static string ProgressText(int visits30)
        {
            int left = VisitsToNextLevel(visits30);
            if (left == 0) return "Максимальный уровень 🏆 Профи";
            string next = visits30 >= ActiveFrom ? "Профи" : "Активный";
            return "До " + Icon(next) + " " + next + " осталось " + left + " " + Visits(left);
        }

        /// <summary>Заполнение прогресс-бара внутри текущего уровня, 0–100 %.</summary>
        public static int ProgressPercent(int visits30)
        {
            if (visits30 >= ProFrom) return 100;
            if (visits30 >= ActiveFrom) return (visits30 - ActiveFrom) * 100 / (ProFrom - ActiveFrom);
            return visits30 * 100 / ActiveFrom;
        }

        private static string Visits(int n)
        {
            int m = n % 100;
            if (m >= 11 && m <= 14) return "посещений";
            switch (n % 10) { case 1: return "посещение"; case 2: case 3: case 4: return "посещения"; default: return "посещений"; }
        }

        /// <summary>Абонемент действует: включён и сегодняшняя дата внутри периода.</summary>
        public static bool SubscriptionActive(DateTime start, DateTime end, bool isActive, DateTime today)
        {
            return isActive && today.Date >= start.Date && today.Date <= end.Date;
        }

        public static bool HasFreePlaces(int current, int max) { return current < max; }

        /// <summary>Отменить запись можно не позднее чем за 2 часа до начала.</summary>
        public static bool CanCancel(DateTime workoutStart, DateTime now) { return now <= workoutStart.AddHours(-CancelHoursBefore); }

        /// <summary>Нужно ли напомнить клиенту (до занятия меньше часа, но оно ещё не началось).</summary>
        public static bool NeedReminder(DateTime workoutStart, DateTime now) { return now < workoutStart && workoutStart <= now.AddMinutes(ReminderMinutes); }

        /// <summary>Плановое обслуживание через 0–3 дня — пора уведомить менеджера.</summary>
        public static bool MaintenanceSoon(DateTime nextMaintenance, DateTime today)
        {
            int days = (nextMaintenance.Date - today.Date).Days;
            return days >= 0 && days <= MaintenanceNoticeDays;
        }
    }
}
