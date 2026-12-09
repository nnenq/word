-- =====================================================================
-- Демоэкзамен, вариант 3. Библиотека образовательного учреждения.
-- СУБД: Microsoft SQL Server 2014 и новее. Запуск: открыть в SSMS и нажать F5 (Выполнить).
-- База пересоздаётся заново, данные импортируются из файлов Data\Книги.csv, Читатели.csv, Выдачи.csv.
-- Схема именования: таблицы tbl_<имя>, столбцы snake_case, ключ <сущность>_id, pk_/fk_/uq_/ck_ — ограничения.
-- =====================================================================
USE master;
GO
IF DB_ID(N'Library') IS NOT NULL
BEGIN
    ALTER DATABASE Library SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE Library;
END
GO
CREATE DATABASE Library;
GO
USE Library;
GO
SET DATEFORMAT ymd;
GO

-- ---------- Таблицы ----------
CREATE TABLE tbl_authors (
    author_id INT IDENTITY(1,1) CONSTRAINT pk_authors PRIMARY KEY,
    full_name NVARCHAR(100) NOT NULL CONSTRAINT uq_authors_full_name UNIQUE
);

CREATE TABLE tbl_genres (
    genre_id INT IDENTITY(1,1) CONSTRAINT pk_genres PRIMARY KEY,
    name     NVARCHAR(60) NOT NULL CONSTRAINT uq_genres_name UNIQUE
);

CREATE TABLE tbl_books (
    book_id      INT IDENTITY(1,1) CONSTRAINT pk_books PRIMARY KEY,
    isbn         NVARCHAR(20) NOT NULL CONSTRAINT uq_books_isbn UNIQUE,
    title        NVARCHAR(200) NOT NULL,
    author_id    INT NOT NULL CONSTRAINT fk_books_authors REFERENCES tbl_authors(author_id),
    genre_id     INT NOT NULL CONSTRAINT fk_books_genres REFERENCES tbl_genres(genre_id),
    publish_year INT NOT NULL CONSTRAINT ck_books_publish_year CHECK (publish_year BETWEEN 1400 AND 2100),
    copies_total INT NOT NULL CONSTRAINT ck_books_copies_total CHECK (copies_total > 0),
    location     NVARCHAR(50) NOT NULL CONSTRAINT df_books_location DEFAULT (N'Абонемент')
);

CREATE TABLE tbl_readers (
    reader_id     INT IDENTITY(1,1) CONSTRAINT pk_readers PRIMARY KEY,
    full_name     NVARCHAR(100) NOT NULL,
    ticket_number NVARCHAR(10) NOT NULL CONSTRAINT uq_readers_ticket_number UNIQUE,
    phone         NVARCHAR(20) NOT NULL,
    email         NVARCHAR(100) NOT NULL,
    is_blocked    BIT NOT NULL CONSTRAINT df_readers_is_blocked DEFAULT (0)
);

-- Выдача: статус хранится только «на руках» / «возвращена», «просрочена» вычисляется по сроку возврата
CREATE TABLE tbl_loans (
    loan_id     INT IDENTITY(1,1) CONSTRAINT pk_loans PRIMARY KEY,
    book_id     INT NOT NULL CONSTRAINT fk_loans_books REFERENCES tbl_books(book_id),
    reader_id   INT NOT NULL CONSTRAINT fk_loans_readers REFERENCES tbl_readers(reader_id),
    issue_date  DATE NOT NULL,
    due_date    DATE NOT NULL,
    return_date DATE NULL,
    status      NVARCHAR(20) NOT NULL CONSTRAINT ck_loans_status CHECK (status IN (N'на руках', N'возвращена')),
    CONSTRAINT ck_loans_dates CHECK (due_date >= issue_date AND (return_date IS NULL OR return_date >= issue_date))
);

-- Онлайн-бронирование: действует 3 дня
CREATE TABLE tbl_reservations (
    reservation_id INT IDENTITY(1,1) CONSTRAINT pk_reservations PRIMARY KEY,
    book_id        INT NOT NULL CONSTRAINT fk_reservations_books REFERENCES tbl_books(book_id),
    reader_id      INT NOT NULL CONSTRAINT fk_reservations_readers REFERENCES tbl_readers(reader_id),
    reserved_at    DATETIME NOT NULL,
    expires_at     DATETIME NOT NULL,
    status         NVARCHAR(20) NOT NULL CONSTRAINT ck_reservations_status CHECK (status IN (N'активна', N'выдана', N'истекла', N'отменена')),
    CONSTRAINT ck_reservations_dates CHECK (expires_at > reserved_at)
);

-- Журнал email-уведомлений читателям (что и кому отправлено)
CREATE TABLE tbl_notifications (
    notification_id INT IDENTITY(1,1) CONSTRAINT pk_notifications PRIMARY KEY,
    reader_id       INT NOT NULL CONSTRAINT fk_notifications_readers REFERENCES tbl_readers(reader_id),
    email           NVARCHAR(100) NOT NULL,
    subject         NVARCHAR(200) NOT NULL,
    body            NVARCHAR(1000) NOT NULL,
    sent_at         DATETIME NOT NULL CONSTRAINT df_notifications_sent_at DEFAULT (GETDATE())
);
GO

-- ---------- Представления ----------
-- Книги со статусом «доступна / выдана»: свободные экземпляры = всего − на руках − активные брони
CREATE VIEW v_books AS
SELECT b.book_id, b.isbn, b.title, a.full_name AS author, g.name AS genre, b.publish_year, b.location, b.copies_total,
       b.copies_total
       - (SELECT COUNT(*) FROM tbl_loans l WHERE l.book_id = b.book_id AND l.status = N'на руках')
       - (SELECT COUNT(*) FROM tbl_reservations r WHERE r.book_id = b.book_id AND r.status = N'активна' AND r.expires_at > GETDATE()) AS copies_free,
       b.author_id, b.genre_id
FROM tbl_books b JOIN tbl_authors a ON a.author_id = b.author_id JOIN tbl_genres g ON g.genre_id = b.genre_id;
GO

-- Задолженности: штраф = 10 руб. × дней просрочки (SQL-запрос расчёта штрафов)
CREATE VIEW v_debts AS
SELECT l.loan_id, r.reader_id, r.full_name, r.ticket_number, b.title, l.issue_date, l.due_date,
       DATEDIFF(DAY, l.due_date, CAST(GETDATE() AS DATE)) AS days_overdue,
       10 * DATEDIFF(DAY, l.due_date, CAST(GETDATE() AS DATE)) AS fine,
       r.is_blocked
FROM tbl_loans l JOIN tbl_readers r ON r.reader_id = l.reader_id JOIN tbl_books b ON b.book_id = l.book_id
WHERE l.status = N'на руках' AND l.due_date < CAST(GETDATE() AS DATE);
GO

-- Блокировка билета: книга не возвращена больше 30 дней после срока. Если таких книг нет — билет разблокируется.
CREATE PROCEDURE sp_update_blocks AS
BEGIN
    SET NOCOUNT ON;
    UPDATE tbl_readers SET is_blocked = CASE WHEN EXISTS (
        SELECT 1 FROM v_debts d WHERE d.reader_id = tbl_readers.reader_id AND d.days_overdue > 30) THEN 1 ELSE 0 END;
END
GO

-- Выдача книги с проверками: билет не заблокирован, есть свободный экземпляр
CREATE PROCEDURE sp_issue_book @book_id INT, @reader_id INT, @days INT AS
BEGIN
    SET NOCOUNT ON;
    EXEC sp_update_blocks;
    IF (SELECT is_blocked FROM tbl_readers WHERE reader_id = @reader_id) = 1
        RAISERROR(N'Билет читателя заблокирован: есть книга, не возвращённая больше 30 дней. Выдача запрещена.', 16, 1);
    ELSE IF NOT EXISTS (SELECT 1 FROM v_books WHERE book_id = @book_id AND copies_free > 0)
         AND NOT EXISTS (SELECT 1 FROM tbl_reservations WHERE book_id = @book_id AND reader_id = @reader_id AND status = N'активна' AND expires_at > GETDATE())
        RAISERROR(N'Свободных экземпляров этой книги нет.', 16, 1);
    ELSE
    BEGIN
        -- если книга была забронирована этим читателем — бронь становится «выдана»
        UPDATE tbl_reservations SET status = N'выдана'
        WHERE book_id = @book_id AND reader_id = @reader_id AND status = N'активна' AND expires_at > GETDATE();
        INSERT INTO tbl_loans (book_id, reader_id, issue_date, due_date, status)
        VALUES (@book_id, @reader_id, CAST(GETDATE() AS DATE), DATEADD(DAY, @days, CAST(GETDATE() AS DATE)), N'на руках');
    END
END
GO

-- ---------- Импорт данных из CSV ----------
-- Промежуточные таблицы повторяют столбцы CSV-файлов. На своём компьютере их можно заполнить командой BULK INSERT:
--   BULK INSERT import_books FROM 'C:\Library\Data\Книги.csv' WITH (FIRSTROW = 2, FIELDTERMINATOR = ',', ROWTERMINATOR = '\n', CODEPAGE = '65001');
-- Ниже те же строки CSV вставлены прямо в скрипт, чтобы он работал без указания пути к файлам.
CREATE TABLE import_books (isbn NVARCHAR(20), title NVARCHAR(200), author NVARCHAR(100), publish_year INT, genre NVARCHAR(60), copies INT);
CREATE TABLE import_readers (full_name NVARCHAR(100), ticket_number NVARCHAR(10), phone NVARCHAR(20), email NVARCHAR(100));
CREATE TABLE import_loans (isbn NVARCHAR(20), ticket_number NVARCHAR(10), issue_date DATE, due_date DATE, status NVARCHAR(20));

INSERT INTO import_books VALUES
(N'978-5-699-12014-7', N'Мастер и Маргарита', N'Михаил Булгаков', 1966, N'Роман', 5),
(N'978-5-17-090630-9', N'Преступление и наказание', N'Фёдор Достоевский', 1866, N'Роман', 7),
(N'978-5-389-06243-4', N'1984', N'Джордж Оруэлл', 1949, N'Антиутопия', 4),
(N'978-5-17-087885-1', N'Война и мир', N'Лев Толстой', 1869, N'Роман-эпопея', 6),
(N'978-5-04-106835-4', N'Три товарища', N'Эрих Мария Ремарк', 1936, N'Роман', 3),
(N'978-5-699-80688-4', N'Атлант расправил плечи', N'Айн Рэнд', 1957, N'Философский роман', 2),
(N'978-5-17-118039-7', N'Маленький принц', N'Антуан де Сент-Экзюпери', 1943, N'Притча', 8),
(N'978-5-04-103640-7', N'Шантарам', N'Грегори Дэвид Робертс', 2003, N'Приключенческий роман', 4),
(N'978-5-17-100227-8', N'Гарри Поттер и философский камень', N'Джоан Роулинг', 1997, N'Фэнтези', 9),
(N'978-5-04-110712-1', N'Тень горы', N'Грегори Дэвид Робертс', 2015, N'Приключенческий роман', 3);

INSERT INTO import_readers VALUES
(N'Иванов Алексей Сергеевич', N'LT-1001', N'+79161234567', N'ivanov.as@example.com'),
(N'Петрова Елена Владимировна', N'LT-1002', N'+79262345678', N'petrova.ev@example.com'),
(N'Сидоров Дмитрий Игоревич', N'LT-1003', N'+79033456789', N'sidorov.di@example.com'),
(N'Кузнецова Ольга Михайловна', N'LT-1004', N'+79174567890', N'kuznetsova.om@example.com'),
(N'Васильев Андрей Петрович', N'LT-1005', N'+79285678901', N'vasilev.ap@example.com'),
(N'Смирнова Анна Дмитриевна', N'LT-1006', N'+79196789012', N'smirnova.ad@example.com'),
(N'Николаев Игорь Валентинович', N'LT-1007', N'+79207890123', N'nikolaev.iv@example.com');

INSERT INTO import_loans VALUES
(N'978-5-699-12014-7', N'LT-1001', '2023-10-01', '2023-10-15', N'возвращена'),
(N'978-5-17-090630-9', N'LT-1002', '2023-10-05', '2023-10-19', N'на руках'),
(N'978-5-389-06243-4', N'LT-1003', '2023-10-10', '2023-10-24', N'на руках'),
(N'978-5-17-087885-1', N'LT-1001', '2023-10-12', '2023-10-26', N'на руках'),
(N'978-5-04-106835-4', N'LT-1004', '2023-10-15', '2023-10-29', N'на руках'),
(N'978-5-699-80688-4', N'LT-1005', '2023-10-03', '2023-10-17', N'возвращена'),
(N'978-5-17-118039-7', N'LT-1006', '2023-10-08', '2023-10-22', N'на руках'),
(N'978-5-04-103640-7', N'LT-1007', '2023-10-18', '2023-11-01', N'на руках'),
(N'978-5-17-100227-8', N'LT-1002', '2023-10-20', '2023-11-03', N'на руках');

-- Разбор импорта в нормализованные таблицы (авторы и жанры — в отдельные справочники)
INSERT INTO tbl_authors (full_name) SELECT DISTINCT author FROM import_books;
INSERT INTO tbl_genres (name) SELECT DISTINCT genre FROM import_books;
INSERT INTO tbl_books (isbn, title, author_id, genre_id, publish_year, copies_total, location)
SELECT i.isbn, i.title, a.author_id, g.genre_id, i.publish_year, i.copies, N'Стеллаж ' + CAST(ROW_NUMBER() OVER (ORDER BY i.isbn) AS NVARCHAR)
FROM import_books i JOIN tbl_authors a ON a.full_name = i.author JOIN tbl_genres g ON g.name = i.genre;
INSERT INTO tbl_readers (full_name, ticket_number, phone, email) SELECT full_name, ticket_number, phone, email FROM import_readers;
INSERT INTO tbl_loans (book_id, reader_id, issue_date, due_date, return_date, status)
SELECT b.book_id, r.reader_id, i.issue_date, i.due_date, CASE WHEN i.status = N'возвращена' THEN i.due_date END, i.status
FROM import_loans i JOIN tbl_books b ON b.isbn = i.isbn JOIN tbl_readers r ON r.ticket_number = i.ticket_number;

DROP TABLE import_books;
DROP TABLE import_readers;
DROP TABLE import_loans;
GO

-- Пересчёт блокировок после импорта
EXEC sp_update_blocks;
GO
