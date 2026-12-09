// Запросы к базе данных Library.
using System;
using System.Data;

namespace LibraryApp
{
    static class Repo
    {
        public static DataTable Authors() { return Db.Query("SELECT author_id, full_name FROM tbl_authors ORDER BY full_name"); }
        public static DataTable Genres() { return Db.Query("SELECT genre_id, name FROM tbl_genres ORDER BY name"); }
        public static DataTable ReaderNames() { return Db.Query("SELECT reader_id, full_name + N' (' + ticket_number + CASE WHEN is_blocked = 1 THEN N', заблокирован' ELSE N'' END + N')' AS title FROM tbl_readers ORDER BY full_name"); }

        /// <summary>Поиск книг: текст (название, автор, ISBN), жанр, автор, статус «доступна»/«выдана» (null — любой).</summary>
        public static DataTable Books(string text, object genreId, object authorId, string status)
        {
            Expire();
            return Db.Query(@"
SELECT book_id, isbn AS [ISBN], title AS [Название], author AS [Автор], genre AS [Жанр], publish_year AS [Год],
       location AS [Где стоит], copies_total AS [Всего], copies_free AS [Свободно],
       CASE WHEN copies_free > 0 THEN N'доступна' ELSE N'выдана' END AS [Статус]
FROM v_books
WHERE (@q IS NULL OR title LIKE N'%' + @q + N'%' OR author LIKE N'%' + @q + N'%' OR isbn LIKE N'%' + @q + N'%')
  AND (@g IS NULL OR genre_id = @g) AND (@a IS NULL OR author_id = @a)
  AND (@s IS NULL OR (@s = N'доступна' AND copies_free > 0) OR (@s = N'выдана' AND copies_free <= 0))
ORDER BY title", Db.P("@q", text), Db.P("@g", genreId), Db.P("@a", authorId), Db.P("@s", status));
        }

        public static DataTable AvailableBooks() { Expire(); return Db.Query("SELECT book_id, title + N' — ' + author + N' (свободно ' + CAST(copies_free AS NVARCHAR) + N')' AS title FROM v_books WHERE copies_free > 0 ORDER BY title"); }

        public static DataRow Book(int id) { return Db.Query("SELECT * FROM tbl_books WHERE book_id = @id", Db.P("@id", id)).Rows[0]; }

        public static bool IsbnExists(string isbn, int? exceptBookId)
        {
            return Convert.ToInt32(Db.Scalar("SELECT COUNT(*) FROM tbl_books WHERE REPLACE(isbn, '-', '') = REPLACE(@i, '-', '') AND book_id <> ISNULL(@id, 0)",
                Db.P("@i", isbn), Db.P("@id", exceptBookId))) > 0;
        }

        public static void SaveBook(int? id, string isbn, string title, int authorId, int genreId, int year, int copies, string location)
        {
            var ps = new[] { Db.P("@i", isbn), Db.P("@t", title), Db.P("@a", authorId), Db.P("@g", genreId), Db.P("@y", year), Db.P("@c", copies), Db.P("@l", location), Db.P("@id", id) };
            if (id == null)
                Db.Exec("INSERT INTO tbl_books (isbn, title, author_id, genre_id, publish_year, copies_total, location) VALUES (@i, @t, @a, @g, @y, @c, ISNULL(@l, N'Абонемент'))", ps);
            else
                Db.Exec("UPDATE tbl_books SET isbn = @i, title = @t, author_id = @a, genre_id = @g, publish_year = @y, copies_total = @c, location = ISNULL(@l, N'Абонемент') WHERE book_id = @id", ps);
        }

        public static void AddAuthor(string name) { Db.Exec("INSERT INTO tbl_authors (full_name) VALUES (@n)", Db.P("@n", name)); }

        /// <summary>Задолженности со штрафами (запрос к представлению v_debts). Перед этим обновляются блокировки.</summary>
        public static DataTable Debts()
        {
            Db.Exec("EXEC sp_update_blocks");
            return Db.Query(@"SELECT loan_id, full_name AS [ФИО читателя], ticket_number AS [Билет], title AS [Книга], due_date AS [Срок возврата],
       days_overdue AS [Дней просрочки], fine AS [Штраф, руб.], CASE WHEN is_blocked = 1 THEN N'заблокирован' ELSE N'' END AS [Блокировка]
FROM v_debts ORDER BY days_overdue DESC");
        }

        /// <summary>Отметить возврат книги: штраф снимается, блокировка пересчитывается.</summary>
        public static void ReturnBook(int loanId)
        {
            Db.Exec("UPDATE tbl_loans SET status = N'возвращена', return_date = CAST(GETDATE() AS DATE) WHERE loan_id = @id AND status = N'на руках'", Db.P("@id", loanId));
            Db.Exec("EXEC sp_update_blocks");
        }

        /// <summary>Выдача через процедуру sp_issue_book (проверяет блокировку и наличие экземпляров).</summary>
        public static void IssueBook(int bookId, int readerId, int days)
        {
            Db.Exec("EXEC sp_issue_book @b, @r, @d", Db.P("@b", bookId), Db.P("@r", readerId), Db.P("@d", days));
        }

        public static DataTable Readers()
        {
            Db.Exec("EXEC sp_update_blocks");
            return Db.Query(@"SELECT r.reader_id, r.full_name AS [ФИО], r.ticket_number AS [Билет], r.phone AS [Телефон], r.email AS [Email],
       (SELECT COUNT(*) FROM tbl_loans l WHERE l.reader_id = r.reader_id AND l.status = N'на руках') AS [Книг на руках],
       ISNULL((SELECT SUM(fine) FROM v_debts d WHERE d.reader_id = r.reader_id), 0) AS [Штраф, руб.],
       CASE WHEN r.is_blocked = 1 THEN N'заблокирован' ELSE N'активен' END AS [Статус билета]
FROM tbl_readers r ORDER BY r.full_name");
        }

        public static DataRow Reader(int id) { return Db.Query("SELECT * FROM tbl_readers WHERE reader_id = @id", Db.P("@id", id)).Rows[0]; }

        public static void SaveReader(int? id, string name, string ticket, string phone, string email)
        {
            var ps = new[] { Db.P("@n", name), Db.P("@t", ticket), Db.P("@p", phone), Db.P("@e", email), Db.P("@id", id) };
            if (id == null) Db.Exec("INSERT INTO tbl_readers (full_name, ticket_number, phone, email) VALUES (@n, @t, @p, @e)", ps);
            else Db.Exec("UPDATE tbl_readers SET full_name = @n, ticket_number = @t, phone = @p, email = @e WHERE reader_id = @id", ps);
        }

        // ---------- Бронирование ----------
        /// <summary>Брони старше 3 дней возвращают книгу в общий доступ.</summary>
        public static void Expire()
        {
            Db.Exec("UPDATE tbl_reservations SET status = N'истекла' WHERE status = N'активна' AND expires_at <= GETDATE()");
        }

        /// <summary>Забронировать книгу (только «доступную») и отправить читателю email-уведомление.</summary>
        public static string Reserve(int bookId, int readerId)
        {
            Expire();
            DataRow reader = Reader(readerId);
            if ((bool)reader["is_blocked"]) throw new InvalidOperationException("Билет читателя заблокирован — бронирование запрещено.");
            object free = Db.Scalar("SELECT copies_free FROM v_books WHERE book_id = @b", Db.P("@b", bookId));
            if (free == null || Convert.ToInt32(free) <= 0) throw new InvalidOperationException("Книга сейчас недоступна — забронировать можно только доступную книгу.");
            if (Convert.ToInt32(Db.Scalar("SELECT COUNT(*) FROM tbl_reservations WHERE book_id = @b AND reader_id = @r AND status = N'активна'", Db.P("@b", bookId), Db.P("@r", readerId))) > 0)
                throw new InvalidOperationException("Читатель уже забронировал эту книгу.");
            DateTime now = DateTime.Now;
            DateTime expires = Calc.ReservationExpires(now);
            Db.Exec("INSERT INTO tbl_reservations (book_id, reader_id, reserved_at, expires_at, status) VALUES (@b, @r, @at, @ex, N'активна')",
                Db.P("@b", bookId), Db.P("@r", readerId), Db.P("@at", now), Db.P("@ex", expires));
            string title = (string)Db.Scalar("SELECT title FROM tbl_books WHERE book_id = @b", Db.P("@b", bookId));
            string body = "Здравствуйте, " + reader["full_name"] + "! Книга «" + title + "» забронирована и готова к выдаче. Заберите её до " + expires.ToString("dd.MM.yyyy HH:mm") + ".";
            Db.Exec("INSERT INTO tbl_notifications (reader_id, email, subject, body) VALUES (@r, @e, N'Книга готова к выдаче', @t)",
                Db.P("@r", readerId), Db.P("@e", reader["email"]), Db.P("@t", body));
            return (string)reader["email"];
        }

        public static void CancelReservation(int id) { Db.Exec("UPDATE tbl_reservations SET status = N'отменена' WHERE reservation_id = @id AND status = N'активна'", Db.P("@id", id)); }

        /// <summary>История бронирований читателя.</summary>
        public static DataTable Reservations(int readerId)
        {
            Expire();
            return Db.Query(@"SELECT r.reservation_id, b.title AS [Книга], r.reserved_at AS [Забронирована], r.expires_at AS [Действует до], r.status AS [Статус]
FROM tbl_reservations r JOIN tbl_books b ON b.book_id = r.book_id WHERE r.reader_id = @id ORDER BY r.reserved_at DESC", Db.P("@id", readerId));
        }

        public static DataTable Notifications(int readerId)
        {
            return Db.Query("SELECT sent_at AS [Отправлено], email AS [Email], subject AS [Тема], body AS [Текст письма] FROM tbl_notifications WHERE reader_id = @id ORDER BY sent_at DESC", Db.P("@id", readerId));
        }
    }
}
