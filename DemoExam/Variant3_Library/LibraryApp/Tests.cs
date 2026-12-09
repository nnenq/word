// Набор проверок модуля: штрафы и блокировка (граничные значения), ISBN, выдача, возврат и бронирование в базе данных.
using System;
using System.Collections.Generic;
using System.Transactions;

namespace LibraryApp
{
    static class Tests
    {
        public static List<TestResult> RunAll()
        {
            var r = new List<TestResult>();
            var due = new DateTime(2026, 12, 1);
            r.Add(new TestResult("Просрочка: вернули в срок", 0, Calc.DaysOverdue(due, due)));
            r.Add(new TestResult("Просрочка: на 1 день", 1, Calc.DaysOverdue(due, due.AddDays(1))));
            r.Add(new TestResult("Штраф: 0 дней", 0, Calc.Fine(0)));
            r.Add(new TestResult("Штраф: 1 день", 10, Calc.Fine(1)));
            r.Add(new TestResult("Штраф: 15 дней", 150, Calc.Fine(15)));
            r.Add(new TestResult("Блокировка: 30 дней — ещё нет", false, Calc.MustBlock(30)));
            r.Add(new TestResult("Блокировка: 31 день — да", true, Calc.MustBlock(31)));
            r.Add(new TestResult("Бронь действует 3 дня", "2026-12-04 10:00", Calc.ReservationExpires(new DateTime(2026, 12, 1, 10, 0, 0)).ToString("yyyy-MM-dd HH:mm")));
            r.Add(new TestResult("ISBN 978-5-699-12014-7 верный", true, Calc.IsValidIsbn("978-5-699-12014-7")));
            r.Add(new TestResult("ISBN 12345 неверный", false, Calc.IsValidIsbn("12345")));
            // проверки с базой идут внутри транзакции без Complete(): после теста все изменения откатываются
            using (new TransactionScope())
            try
            {
                r.Add(new TestResult("БД: импортировано 10 книг", 10, Repo.Books(null, null, null, null).Rows.Count));
                r.Add(new TestResult("БД: импортировано 7 читателей", 7, Repo.Readers().Rows.Count));
                r.Add(new TestResult("БД: 7 задолженностей (книги на руках с 2023 года)", 7, Repo.Debts().Rows.Count));
                r.Add(new TestResult("БД: SQL-штраф совпадает с функцией Fine", Calc.Fine(Calc.DaysOverdue(new DateTime(2023, 10, 19), DateTime.Today)),
                    Convert.ToInt32(Db.Scalar("SELECT fine FROM v_debts WHERE ticket_number = N'LT-1002' AND due_date = '2023-10-19'"))));
                r.Add(new TestResult("БД: поиск по автору «Робертс»", 2, Repo.Books("Робертс", null, null, null).Rows.Count));
                r.Add(new TestResult("БД: повторный ISBN найден", true, Repo.IsbnExists("9785699120147", null)));
                int blocked = Convert.ToInt32(Db.Scalar("SELECT reader_id FROM tbl_readers WHERE ticket_number = N'LT-1002'"));
                int free = Convert.ToInt32(Db.Scalar("SELECT reader_id FROM tbl_readers WHERE ticket_number = N'LT-1005'"));
                int book = Convert.ToInt32(Db.Scalar("SELECT book_id FROM tbl_books WHERE isbn = N'978-5-17-118039-7'"));
                string refused = "нет";
                try { Repo.IssueBook(book, blocked, 14); } catch (Exception ex) { refused = Db.ErrorText(ex).Contains("заблокирован") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: заблокированному читателю выдача запрещена", "да", refused));
                int before = Convert.ToInt32(Db.Scalar("SELECT copies_free FROM v_books WHERE book_id = @b", Db.P("@b", book)));
                Repo.IssueBook(book, free, 14);
                r.Add(new TestResult("БД: выдача уменьшает свободные экземпляры", before - 1, Convert.ToInt32(Db.Scalar("SELECT copies_free FROM v_books WHERE book_id = @b", Db.P("@b", book)))));
                Repo.Reserve(book, free);
                r.Add(new TestResult("БД: бронь занимает экземпляр", before - 2, Convert.ToInt32(Db.Scalar("SELECT copies_free FROM v_books WHERE book_id = @b", Db.P("@b", book)))));
                r.Add(new TestResult("БД: при брони отправлено email-уведомление", 1, Repo.Notifications(free).Rows.Count));
                Db.Exec("UPDATE tbl_reservations SET reserved_at = DATEADD(DAY, -4, reserved_at), expires_at = DATEADD(DAY, -4, expires_at) WHERE reader_id = @r", Db.P("@r", free));
                Repo.Expire();
                r.Add(new TestResult("БД: через 3 дня бронь истекает, книга снова свободна", before - 1, Convert.ToInt32(Db.Scalar("SELECT copies_free FROM v_books WHERE book_id = @b", Db.P("@b", book)))));
                int loan = Convert.ToInt32(Db.Scalar("SELECT loan_id FROM v_debts WHERE ticket_number = N'LT-1006'"));
                Repo.ReturnBook(loan);
                r.Add(new TestResult("БД: возврат снимает штраф и разблокирует билет", "0/0",
                    Db.Scalar("SELECT COUNT(*) FROM v_debts WHERE ticket_number = N'LT-1006'") + "/" + Convert.ToInt32(Db.Scalar("SELECT is_blocked FROM tbl_readers WHERE ticket_number = N'LT-1006'"))));
            }
            catch (Exception ex)
            {
                r.Add(new TestResult("БД: подключение и запросы", "без ошибок", Db.ErrorText(ex)));
            }
            return r;
        }
    }
}
