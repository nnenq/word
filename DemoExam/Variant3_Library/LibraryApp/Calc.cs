// Расчётные функции: штраф за просрочку, блокировка билета, срок брони, проверка ISBN.
using System;
using System.Text.RegularExpressions;

namespace LibraryApp
{
    static class Calc
    {
        public const int FinePerDay = 10;          // руб. за день просрочки
        public const int BlockAfterDays = 30;      // блокировка билета, если книга не возвращена дольше
        public const int ReservationDays = 3;      // срок действия брони

        /// <summary>Дней просрочки на дату today (0, если срок ещё не прошёл или книга возвращена вовремя).</summary>
        public static int DaysOverdue(DateTime dueDate, DateTime today)
        {
            int days = (today.Date - dueDate.Date).Days;
            return days > 0 ? days : 0;
        }

        /// <summary>Штраф = 10 руб. × количество дней просрочки.</summary>
        public static int Fine(int daysOverdue)
        {
            return daysOverdue > 0 ? FinePerDay * daysOverdue : 0;
        }

        /// <summary>Нужно ли заблокировать читательский билет (книга не возвращена больше 30 дней).</summary>
        public static bool MustBlock(int daysOverdue)
        {
            return daysOverdue > BlockAfterDays;
        }

        /// <summary>До какого момента действует бронь.</summary>
        public static DateTime ReservationExpires(DateTime reservedAt)
        {
            return reservedAt.AddDays(ReservationDays);
        }

        /// <summary>ISBN: 10 или 13 цифр (последний символ ISBN-10 может быть X), дефисы допускаются.</summary>
        public static bool IsValidIsbn(string isbn)
        {
            string digits = (isbn ?? "").Replace("-", "").Replace(" ", "");
            return Regex.IsMatch(digits, @"^(97[89]\d{10}|\d{9}[\dXx])$");
        }
    }
}
