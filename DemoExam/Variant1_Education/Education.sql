-- =====================================================================
-- Демоэкзамен, вариант 1. Образовательное учреждение.
-- СУБД: Microsoft SQL Server 2014 и новее. Запуск: открыть в SSMS и нажать F5 (Выполнить).
-- База пересоздаётся заново со всеми тестовыми данными.
-- Схема именования: таблицы — во множественном числе (Students), первичный ключ — <Таблица>Id,
-- внешние ключи — FK_<Таблица>_<Ссылка>, уникальные — UQ_..., проверки — CK_...
-- =====================================================================
USE master;
GO
IF DB_ID(N'Education') IS NOT NULL
BEGIN
    ALTER DATABASE Education SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE Education;
END
GO
CREATE DATABASE Education;
GO
USE Education;
GO
SET DATEFORMAT ymd;
GO

-- ---------- Справочники ----------
CREATE TABLE Groups (
    GroupId   INT IDENTITY(1,1) CONSTRAINT PK_Groups PRIMARY KEY,
    Name      NVARCHAR(20) NOT NULL CONSTRAINT UQ_Groups_Name UNIQUE
);

CREATE TABLE Teachers (
    TeacherId      INT IDENTITY(1,1) CONSTRAINT PK_Teachers PRIMARY KEY,
    FullName       NVARCHAR(100) NOT NULL,
    Specialization NVARCHAR(100) NOT NULL,
    Email          NVARCHAR(100) NOT NULL CONSTRAINT UQ_Teachers_Email UNIQUE,
    Phone          NVARCHAR(20)  NULL
);

-- Партнёры: организации со стипендиями, грантами и договорами (скидка на обучение)
CREATE TABLE Partners (
    PartnerId       INT IDENTITY(1,1) CONSTRAINT PK_Partners PRIMARY KEY,
    Name            NVARCHAR(150) NOT NULL CONSTRAINT UQ_Partners_Name UNIQUE,
    Kind            NVARCHAR(30)  NOT NULL CONSTRAINT CK_Partners_Kind CHECK (Kind IN (N'Стипендия', N'Грант', N'Договор')),
    DiscountPercent DECIMAL(5,2)  NOT NULL CONSTRAINT CK_Partners_Discount CHECK (DiscountPercent BETWEEN 0 AND 100)
);

CREATE TABLE Students (
    StudentId      INT IDENTITY(1,1) CONSTRAINT PK_Students PRIMARY KEY,
    FullName       NVARCHAR(100) NOT NULL,
    GroupId        INT NOT NULL CONSTRAINT FK_Students_Groups REFERENCES Groups(GroupId),
    AverageScore   DECIMAL(3,2) NOT NULL CONSTRAINT CK_Students_AverageScore CHECK (AverageScore BETWEEN 2 AND 5),
    EnrollmentDate DATE NOT NULL,
    Email          NVARCHAR(100) NOT NULL CONSTRAINT UQ_Students_Email UNIQUE,
    Phone          NVARCHAR(20)  NULL,
    PartnerId      INT NULL CONSTRAINT FK_Students_Partners REFERENCES Partners(PartnerId)
);

-- Курсы. IsBonus = 1 — бонусный курс (доступ зависит от рейтинга студента)
CREATE TABLE Courses (
    CourseId  INT IDENTITY(1,1) CONSTRAINT PK_Courses PRIMARY KEY,
    Name      NVARCHAR(100) NOT NULL CONSTRAINT UQ_Courses_Name UNIQUE,
    TeacherId INT NOT NULL CONSTRAINT FK_Courses_Teachers REFERENCES Teachers(TeacherId),
    Hours     INT NOT NULL CONSTRAINT CK_Courses_Hours CHECK (Hours > 0),
    IsBonus   BIT NOT NULL CONSTRAINT DF_Courses_IsBonus DEFAULT 0
);

-- Расписание: занятие курса у группы
CREATE TABLE Lessons (
    LessonId   INT IDENTITY(1,1) CONSTRAINT PK_Lessons PRIMARY KEY,
    CourseId   INT NOT NULL CONSTRAINT FK_Lessons_Courses REFERENCES Courses(CourseId),
    GroupId    INT NOT NULL CONSTRAINT FK_Lessons_Groups REFERENCES Groups(GroupId),
    LessonDate DATETIME NOT NULL,
    Room       NVARCHAR(10) NOT NULL
);

-- Посещаемость и оценки студента на занятии
CREATE TABLE Attendance (
    AttendanceId INT IDENTITY(1,1) CONSTRAINT PK_Attendance PRIMARY KEY,
    LessonId     INT NOT NULL CONSTRAINT FK_Attendance_Lessons REFERENCES Lessons(LessonId),
    StudentId    INT NOT NULL CONSTRAINT FK_Attendance_Students REFERENCES Students(StudentId),
    IsPresent    BIT NOT NULL,
    Grade        TINYINT NULL CONSTRAINT CK_Attendance_Grade CHECK (Grade BETWEEN 2 AND 5),
    CONSTRAINT UQ_Attendance_Lesson_Student UNIQUE (LessonId, StudentId)
);

-- ---------- Оплата обучения ----------
CREATE TABLE PaymentTypes (
    PaymentTypeId INT IDENTITY(1,1) CONSTRAINT PK_PaymentTypes PRIMARY KEY,
    Name          NVARCHAR(50) NOT NULL CONSTRAINT UQ_PaymentTypes_Name UNIQUE
);

-- Начисления (сколько студент должен заплатить)
CREATE TABLE Charges (
    ChargeId      INT IDENTITY(1,1) CONSTRAINT PK_Charges PRIMARY KEY,
    StudentId     INT NOT NULL CONSTRAINT FK_Charges_Students REFERENCES Students(StudentId),
    PaymentTypeId INT NOT NULL CONSTRAINT FK_Charges_PaymentTypes REFERENCES PaymentTypes(PaymentTypeId),
    Amount        DECIMAL(10,2) NOT NULL CONSTRAINT CK_Charges_Amount CHECK (Amount > 0),
    DueDate       DATE NOT NULL
);

-- Оплаты (сколько студент заплатил). PartnerId — если платил партнёр (стипендия, грант)
CREATE TABLE Payments (
    PaymentId     INT IDENTITY(1,1) CONSTRAINT PK_Payments PRIMARY KEY,
    StudentId     INT NOT NULL CONSTRAINT FK_Payments_Students REFERENCES Students(StudentId),
    PaymentTypeId INT NOT NULL CONSTRAINT FK_Payments_PaymentTypes REFERENCES PaymentTypes(PaymentTypeId),
    PartnerId     INT NULL CONSTRAINT FK_Payments_Partners REFERENCES Partners(PartnerId),
    Amount        DECIMAL(10,2) NOT NULL CONSTRAINT CK_Payments_Amount CHECK (Amount > 0),
    PaidAt        DATE NOT NULL,
    Note          NVARCHAR(200) NULL
);

-- Типы учебного материала и их коэффициент стоимости (для расчёта стоимости обучения)
CREATE TABLE MaterialTypes (
    MaterialTypeId INT IDENTITY(1,1) CONSTRAINT PK_MaterialTypes PRIMARY KEY,
    Name           NVARCHAR(50) NOT NULL CONSTRAINT UQ_MaterialTypes_Name UNIQUE,
    Coefficient    DECIMAL(4,2) NOT NULL CONSTRAINT CK_MaterialTypes_Coefficient CHECK (Coefficient > 0)
);
GO

-- ---------- Тестовые данные ----------
INSERT INTO Groups (Name) VALUES (N'ИС-21'), (N'ИС-22'), (N'ПР-23');

INSERT INTO Teachers (FullName, Specialization, Email, Phone) VALUES
(N'Соколова Марина Викторовна', N'Программирование', N'sokolova@edu.ru', N'+7 (916) 100-20-01'),
(N'Кравцов Андрей Петрович', N'Базы данных', N'kravtsov@edu.ru', N'+7 (916) 100-20-02'),
(N'Лебедева Ирина Олеговна', N'Математика', N'lebedeva@edu.ru', N'+7 (916) 100-20-03'),
(N'Орлов Сергей Николаевич', N'Сети и администрирование', N'orlov@edu.ru', N'+7 (916) 100-20-04');

INSERT INTO Partners (Name, Kind, DiscountPercent) VALUES
(N'Фонд «Будущее IT»', N'Грант', 30),
(N'ООО «СофтЛайн»', N'Договор', 15),
(N'Городская стипендия', N'Стипендия', 50);

INSERT INTO Students (FullName, GroupId, AverageScore, EnrollmentDate, Email, Phone, PartnerId) VALUES
(N'Иванов Алексей Сергеевич',    1, 4.80, '2024-09-01', N'ivanov@student.ru',   N'+7 (916) 123-45-67', 3),
(N'Петрова Мария Андреевна',     1, 4.50, '2024-09-01', N'petrova@student.ru',  N'+7 (926) 234-56-78', NULL),
(N'Сидоров Дмитрий Игоревич',    1, 3.20, '2024-09-01', N'sidorov@student.ru',  N'+7 (903) 345-67-89', NULL),
(N'Кузнецова Ольга Михайловна',  1, 4.10, '2024-09-01', N'kuznetsova@student.ru', N'+7 (917) 456-78-90', 2),
(N'Васильев Андрей Петрович',    2, 3.50, '2023-09-01', N'vasilev@student.ru',  N'+7 (928) 567-89-01', NULL),
(N'Смирнова Анна Дмитриевна',    2, 3.90, '2023-09-01', N'smirnova@student.ru', N'+7 (919) 678-90-12', NULL),
(N'Николаев Игорь Валентинович', 2, 4.00, '2023-09-01', N'nikolaev@student.ru', N'+7 (920) 789-01-23', 1),
(N'Морозова Елена Викторовна',   2, 4.49, '2023-09-01', N'morozova@student.ru', N'+7 (921) 890-12-34', NULL),
(N'Волков Павел Андреевич',      3, 2.90, '2025-09-01', N'volkov@student.ru',   N'+7 (922) 901-23-45', NULL),
(N'Зайцева Дарья Олеговна',      3, 5.00, '2025-09-01', N'zaitseva@student.ru', N'+7 (923) 012-34-56', 3),
(N'Павлов Кирилл Романович',     3, 3.75, '2025-09-01', N'pavlov@student.ru',   N'+7 (924) 111-22-33', NULL),
(N'Федорова Алина Сергеевна',    3, 4.25, '2025-09-01', N'fedorova@student.ru', N'+7 (925) 222-33-44', NULL);

-- 6 курсов, из них 4 бонусных
INSERT INTO Courses (Name, TeacherId, Hours, IsBonus) VALUES
(N'Основы программирования на C#', 1, 72, 0),
(N'Проектирование баз данных',    2, 64, 0),
(N'Разработка игр на Unity',      1, 36, 1),
(N'Анализ данных на Python',      3, 40, 1),
(N'Администрирование Linux',      4, 32, 1),
(N'Мобильная разработка',         1, 48, 1);

INSERT INTO Lessons (CourseId, GroupId, LessonDate, Room) VALUES
(1, 1, '2026-11-02T09:00:00', N'301'), (2, 1, '2026-11-03T10:40:00', N'205'),
(1, 1, '2026-11-09T09:00:00', N'301'), (2, 2, '2026-11-04T09:00:00', N'205'),
(1, 2, '2026-11-05T12:20:00', N'301'), (2, 3, '2026-11-06T09:00:00', N'205'),
(1, 3, '2026-11-10T10:40:00', N'301'), (3, 1, '2026-12-14T14:00:00', N'110'),
(4, 2, '2026-12-15T14:00:00', N'112'), (5, 3, '2026-12-16T14:00:00', N'114');

INSERT INTO Attendance (LessonId, StudentId, IsPresent, Grade) VALUES
(1, 1, 1, 5), (1, 2, 1, 5), (1, 3, 0, NULL), (1, 4, 1, 4),
(2, 1, 1, 5), (2, 2, 1, 4), (2, 3, 1, 3), (2, 4, 1, 4),
(3, 1, 1, 4), (3, 2, 0, NULL), (3, 3, 1, 3), (3, 4, 1, 5),
(4, 5, 1, 3), (4, 6, 1, 4), (4, 7, 1, 4), (4, 8, 0, NULL),
(5, 5, 1, 4), (5, 6, 0, NULL), (5, 7, 1, 4), (5, 8, 1, 5),
(6, 9, 0, NULL), (6, 10, 1, 5), (6, 11, 1, 4), (6, 12, 1, 4),
(7, 9, 1, 3), (7, 10, 1, 5), (7, 11, 1, 4), (7, 12, 1, 5);

INSERT INTO PaymentTypes (Name) VALUES (N'За курс'), (N'За экзамен'), (N'За семестр');

INSERT INTO MaterialTypes (Name, Coefficient) VALUES (N'Лекции', 1.00), (N'Семинары', 1.20), (N'Онлайн-курсы', 0.80);

INSERT INTO Charges (StudentId, PaymentTypeId, Amount, DueDate) VALUES
(1, 3, 45000, '2026-09-15'), (2, 3, 45000, '2026-09-15'), (3, 3, 45000, '2026-09-15'),
(4, 3, 45000, '2026-09-15'), (5, 3, 45000, '2026-09-15'), (6, 3, 45000, '2026-09-15'),
(7, 3, 45000, '2026-09-15'), (8, 3, 45000, '2026-09-15'), (2, 1, 12000, '2026-10-01'),
(3, 2, 2500, '2026-12-20'), (6, 2, 2500, '2026-12-20');

INSERT INTO Payments (StudentId, PaymentTypeId, PartnerId, Amount, PaidAt, Note) VALUES
(1, 3, NULL, 22500, '2026-09-10', N'Оплата семестра (50 %)'),
(1, 3, 3,    22500, '2026-09-12', N'Городская стипендия'),
(2, 3, NULL, 45000, '2026-09-05', NULL),
(2, 1, NULL, 12000, '2026-10-01', N'Курс «Разработка игр»'),
(3, 3, NULL, 20000, '2026-09-14', N'Частичная оплата'),
(4, 3, 2,    6750,  '2026-09-01', N'Договор с ООО «СофтЛайн»'),
(4, 3, NULL, 38250, '2026-09-03', NULL),
(5, 3, NULL, 45000, '2026-09-11', NULL),
(6, 3, NULL, 30000, '2026-09-20', NULL),
(7, 3, 1,    13500, '2026-09-02', N'Грант «Будущее IT»'),
(7, 3, NULL, 31500, '2026-09-02', NULL),
(8, 3, NULL, 45000, '2026-09-15', NULL);
GO
