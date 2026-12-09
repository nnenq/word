-- =====================================================================
-- Демоэкзамен, вариант 2. Поликлиника.
-- СУБД: Microsoft SQL Server 2014 и новее. Запуск: открыть в SSMS и нажать F5 (Выполнить).
-- База пересоздаётся заново со всеми тестовыми данными.
-- Схема именования: таблицы во множественном числе, ключ <Таблица>Id, FK_<Таблица>_<Ссылка>, UQ_..., CK_...
-- =====================================================================
USE master;
GO
IF DB_ID(N'Clinic') IS NOT NULL
BEGIN
    ALTER DATABASE Clinic SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE Clinic;
END
GO
CREATE DATABASE Clinic;
GO
USE Clinic;
GO
SET DATEFORMAT ymd;
GO

-- ---------- Пациенты, врачи, приёмы ----------
CREATE TABLE Specialties (
    SpecialtyId INT IDENTITY(1,1) CONSTRAINT PK_Specialties PRIMARY KEY,
    Name        NVARCHAR(60) NOT NULL CONSTRAINT UQ_Specialties_Name UNIQUE
);

CREATE TABLE Doctors (
    DoctorId    INT IDENTITY(1,1) CONSTRAINT PK_Doctors PRIMARY KEY,
    FullName    NVARCHAR(100) NOT NULL,
    SpecialtyId INT NOT NULL CONSTRAINT FK_Doctors_Specialties REFERENCES Specialties(SpecialtyId),
    Cabinet     NVARCHAR(10) NOT NULL,
    Phone       NVARCHAR(20) NULL,
    VisitPrice  DECIMAL(10,2) NOT NULL CONSTRAINT CK_Doctors_VisitPrice CHECK (VisitPrice >= 0)
);

CREATE TABLE Patients (
    PatientId    INT IDENTITY(1,1) CONSTRAINT PK_Patients PRIMARY KEY,
    FullName     NVARCHAR(100) NOT NULL,
    BirthDate    DATE NOT NULL CONSTRAINT CK_Patients_BirthDate CHECK (BirthDate > '1900-01-01'),
    Gender       NCHAR(1) NOT NULL CONSTRAINT CK_Patients_Gender CHECK (Gender IN (N'М', N'Ж')),
    PolicyNumber NVARCHAR(19) NOT NULL CONSTRAINT UQ_Patients_PolicyNumber UNIQUE,
    Address      NVARCHAR(200) NOT NULL,
    Phone        NVARCHAR(20) NOT NULL,
    Email        NVARCHAR(100) NULL
);

-- Приём пациента у врача: дата, статус, диагноз, цена и скидка постоянного пациента
CREATE TABLE Appointments (
    AppointmentId   INT IDENTITY(1,1) CONSTRAINT PK_Appointments PRIMARY KEY,
    PatientId       INT NOT NULL CONSTRAINT FK_Appointments_Patients REFERENCES Patients(PatientId),
    DoctorId        INT NOT NULL CONSTRAINT FK_Appointments_Doctors REFERENCES Doctors(DoctorId),
    AppointmentAt   DATETIME NOT NULL,
    Status          NVARCHAR(20) NOT NULL CONSTRAINT CK_Appointments_Status CHECK (Status IN (N'Запланирован', N'Состоялся', N'Отменён')),
    Diagnosis       NVARCHAR(200) NULL,
    Price           DECIMAL(10,2) NOT NULL CONSTRAINT CK_Appointments_Price CHECK (Price >= 0),
    DiscountPercent INT NOT NULL CONSTRAINT CK_Appointments_Discount CHECK (DiscountPercent BETWEEN 0 AND 100),
    Total AS CAST(Price * (100 - DiscountPercent) / 100 AS DECIMAL(10,2))
);

-- ---------- Медикаменты и партнёры-поставщики ----------
CREATE TABLE Partners (
    PartnerId INT IDENTITY(1,1) CONSTRAINT PK_Partners PRIMARY KEY,
    Name      NVARCHAR(150) NOT NULL CONSTRAINT UQ_Partners_Name UNIQUE,
    Kind      NVARCHAR(30) NOT NULL CONSTRAINT CK_Partners_Kind CHECK (Kind IN (N'Фармкомпания', N'Дистрибьютор')),
    Phone     NVARCHAR(20) NULL
);

-- Тип препарата и процент потерь (брак при транспортировке и хранении)
CREATE TABLE MedicineTypes (
    MedicineTypeId INT IDENTITY(1,1) CONSTRAINT PK_MedicineTypes PRIMARY KEY,
    Name           NVARCHAR(60) NOT NULL CONSTRAINT UQ_MedicineTypes_Name UNIQUE,
    DefectRate     DECIMAL(5,4) NOT NULL CONSTRAINT CK_MedicineTypes_DefectRate CHECK (DefectRate BETWEEN 0 AND 1)
);

-- Тип лечения и его коэффициент
CREATE TABLE TreatmentTypes (
    TreatmentTypeId INT IDENTITY(1,1) CONSTRAINT PK_TreatmentTypes PRIMARY KEY,
    Name            NVARCHAR(60) NOT NULL CONSTRAINT UQ_TreatmentTypes_Name UNIQUE,
    Coefficient     DECIMAL(5,2) NOT NULL CONSTRAINT CK_TreatmentTypes_Coefficient CHECK (Coefficient > 0)
);

CREATE TABLE Medicines (
    MedicineId     INT IDENTITY(1,1) CONSTRAINT PK_Medicines PRIMARY KEY,
    Name           NVARCHAR(100) NOT NULL CONSTRAINT UQ_Medicines_Name UNIQUE,
    MedicineTypeId INT NOT NULL CONSTRAINT FK_Medicines_MedicineTypes REFERENCES MedicineTypes(MedicineTypeId),
    Unit           NVARCHAR(10) NOT NULL
);

-- Поставки лекарств от партнёров
CREATE TABLE Supplies (
    SupplyId   INT IDENTITY(1,1) CONSTRAINT PK_Supplies PRIMARY KEY,
    PartnerId  INT NOT NULL CONSTRAINT FK_Supplies_Partners REFERENCES Partners(PartnerId),
    MedicineId INT NOT NULL CONSTRAINT FK_Supplies_Medicines REFERENCES Medicines(MedicineId),
    Quantity   INT NOT NULL CONSTRAINT CK_Supplies_Quantity CHECK (Quantity > 0),
    SupplyDate DATE NOT NULL
);

-- Выдача лекарств пациентам
CREATE TABLE MedicineIssues (
    IssueId    INT IDENTITY(1,1) CONSTRAINT PK_MedicineIssues PRIMARY KEY,
    MedicineId INT NOT NULL CONSTRAINT FK_MedicineIssues_Medicines REFERENCES Medicines(MedicineId),
    PatientId  INT NOT NULL CONSTRAINT FK_MedicineIssues_Patients REFERENCES Patients(PatientId),
    Quantity   INT NOT NULL CONSTRAINT CK_MedicineIssues_Quantity CHECK (Quantity > 0),
    IssueDate  DATE NOT NULL
);
GO

-- ---------- Тестовые данные ----------
INSERT INTO Specialties (Name) VALUES (N'Терапевт'), (N'Хирург'), (N'Кардиолог'), (N'Невролог'), (N'Офтальмолог');

INSERT INTO Doctors (FullName, SpecialtyId, Cabinet, Phone, VisitPrice) VALUES
(N'Белова Наталья Сергеевна', 1, N'101', N'+7 (495) 100-00-01', 1500),
(N'Громов Виктор Павлович',   2, N'205', N'+7 (495) 100-00-02', 2500),
(N'Ершова Ольга Ивановна',    3, N'210', N'+7 (495) 100-00-03', 2200),
(N'Жуков Артём Андреевич',    4, N'305', N'+7 (495) 100-00-04', 2000),
(N'Захарова Ирина Олеговна',  5, N'112', N'+7 (495) 100-00-05', 1800);

INSERT INTO Patients (FullName, BirthDate, Gender, PolicyNumber, Address, Phone, Email) VALUES
(N'Иванов Алексей Сергеевич',    '1985-04-12', N'М', N'7700 1111 2222 3301', N'г. Москва, ул. Ленина, 10, кв. 5',   N'+7 (916) 123-45-67', N'ivanov@mail.ru'),
(N'Петрова Елена Владимировна',  '1990-08-23', N'Ж', N'7700 1111 2222 3302', N'г. Москва, ул. Мира, 3, кв. 12',     N'+7 (926) 234-56-78', N'petrova@mail.ru'),
(N'Сидоров Дмитрий Игоревич',    '1978-01-30', N'М', N'7700 1111 2222 3303', N'г. Москва, пр. Победы, 45',         N'+7 (903) 345-67-89', NULL),
(N'Кузнецова Ольга Михайловна',  '1965-11-05', N'Ж', N'7700 1111 2222 3304', N'г. Москва, ул. Садовая, 7, кв. 80',  N'+7 (917) 456-78-90', N'kuznetsova@mail.ru'),
(N'Васильев Андрей Петрович',    '2001-06-17', N'М', N'7700 1111 2222 3305', N'г. Москва, ул. Новая, 1',           N'+7 (928) 567-89-01', N'vasilev@mail.ru'),
(N'Смирнова Анна Дмитриевна',    '1995-02-14', N'Ж', N'7700 1111 2222 3306', N'г. Москва, ул. Лесная, 22, кв. 9',   N'+7 (919) 678-90-12', NULL),
(N'Николаев Игорь Валентинович', '1958-09-09', N'М', N'7700 1111 2222 3307', N'г. Москва, ул. Школьная, 4',        N'+7 (920) 789-01-23', N'nikolaev@mail.ru'),
(N'Морозова Елена Викторовна',   '2010-12-01', N'Ж', N'7700 1111 2222 3308', N'г. Москва, ул. Полевая, 15, кв. 3',  N'+7 (921) 890-12-34', NULL);

-- Приёмы. Количество визитов за последние 12 месяцев (для скидки):
-- Иванов 2 (0 %), Петрова 4 (5 %), Сидоров 7 (5 %), Кузнецова 8 (10 %), Васильев 15 (10 %), Смирнова 16 (15 %), Николаев 3 + 3 старых визита (0 %), Морозова 0
;WITH n AS (SELECT TOP (16) ROW_NUMBER() OVER (ORDER BY object_id) AS i FROM sys.all_objects),
     plan_ AS (SELECT * FROM (VALUES (1, 2), (2, 4), (3, 7), (4, 8), (5, 15), (6, 16), (7, 3)) v(PatientId, Visits))
INSERT INTO Appointments (PatientId, DoctorId, AppointmentAt, Status, Diagnosis, Price, DiscountPercent)
SELECT p.PatientId, 1 + (n.i + p.PatientId) % 5,
       DATEADD(HOUR, 10, CAST(CAST(DATEADD(DAY, -15 * n.i, GETDATE()) AS DATE) AS DATETIME)),
       N'Состоялся',
       CASE (n.i + p.PatientId) % 5 WHEN 0 THEN N'ОРВИ' WHEN 1 THEN N'Растяжение связок' WHEN 2 THEN N'Гипертония 1 ст.' WHEN 3 THEN N'Мигрень' ELSE N'Конъюнктивит' END,
       d.VisitPrice, 0
FROM plan_ p JOIN n ON n.i <= p.Visits JOIN Doctors d ON d.DoctorId = 1 + (n.i + p.PatientId) % 5;

-- Старые визиты Николаева (больше года назад — в скидку не входят) и будущие записи
INSERT INTO Appointments (PatientId, DoctorId, AppointmentAt, Status, Diagnosis, Price, DiscountPercent) VALUES
(7, 3, DATEADD(DAY, -400, GETDATE()), N'Состоялся', N'Аритмия', 2200, 0),
(7, 3, DATEADD(DAY, -420, GETDATE()), N'Состоялся', N'Аритмия', 2200, 0),
(7, 3, DATEADD(DAY, -500, GETDATE()), N'Состоялся', N'Аритмия', 2200, 0),
(2, 1, DATEADD(DAY, 3, GETDATE()), N'Запланирован', NULL, 1500, 5),
(4, 3, DATEADD(DAY, 5, GETDATE()), N'Запланирован', NULL, 2200, 10),
(1, 2, DATEADD(DAY, -20, GETDATE()), N'Отменён', NULL, 2500, 0);

INSERT INTO Partners (Name, Kind, Phone) VALUES
(N'АО «Фармстандарт»', N'Фармкомпания', N'+7 (495) 200-10-10'),
(N'ООО «Протек»', N'Дистрибьютор', N'+7 (495) 200-20-20'),
(N'ООО «Катрен»', N'Дистрибьютор', N'+7 (495) 200-30-30');

INSERT INTO MedicineTypes (Name, DefectRate) VALUES
(N'Антибиотик', 0.0300), (N'Физраствор', 0.0500), (N'Обезболивающее', 0.0200), (N'Витамины', 0.0100);

INSERT INTO TreatmentTypes (Name, Coefficient) VALUES
(N'Антибактериальная терапия', 1.00), (N'Инфузионная терапия (капельница)', 1.10), (N'Обезболивание', 1.05), (N'Поддерживающая терапия', 0.90);

INSERT INTO Medicines (Name, MedicineTypeId, Unit) VALUES
(N'Цефтриаксон 1 г', 1, N'фл.'), (N'Амоксициллин 500 мг', 1, N'уп.'), (N'Натрия хлорид 0,9 % 200 мл', 2, N'фл.'),
(N'Кеторолак 30 мг/мл', 3, N'амп.'), (N'Витамин B12', 4, N'амп.');

INSERT INTO Supplies (PartnerId, MedicineId, Quantity, SupplyDate) VALUES
(1, 1, 200, '2026-09-05'), (2, 3, 500, '2026-09-12'), (3, 4, 300, '2026-10-01'),
(2, 2, 150, '2026-10-15'), (1, 5, 100, '2026-11-02'), (3, 3, 400, '2026-11-20'), (1, 1, 120, '2026-12-01');

INSERT INTO MedicineIssues (MedicineId, PatientId, Quantity, IssueDate) VALUES
(1, 1, 10, '2026-09-20'), (3, 4, 20, '2026-10-05'), (4, 2, 5, '2026-11-03'), (2, 3, 2, '2026-11-25');
GO
