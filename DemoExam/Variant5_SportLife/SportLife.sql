-- =====================================================================
-- Демоэкзамен, вариант 5. Фитнес-центр «SportLife».
-- СУБД: Microsoft SQL Server 2014 и новее. Запуск: открыть в SSMS и нажать F5 (Выполнить).
-- База пересоздаётся заново. Даты занятий и посещений заданы от текущей даты — данные «живые» в любой день.
-- Схема именования (как в задании): таблицы и столбцы snake_case, ключ <сущность>_id, ограничения pk_ / fk_ / uq_ / ck_.
-- =====================================================================
USE master;
GO
IF DB_ID(N'SportLife') IS NOT NULL
BEGIN
    ALTER DATABASE SportLife SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE SportLife;
END
GO
CREATE DATABASE SportLife;
GO
USE SportLife;
GO
SET DATEFORMAT ymd;
GO

-- ---------- Клиенты, тренеры, абонементы ----------
CREATE TABLE clients (
    client_id         INT IDENTITY(1,1) CONSTRAINT pk_clients PRIMARY KEY,
    full_name         NVARCHAR(100) NOT NULL,
    phone             NVARCHAR(20) NOT NULL CONSTRAINT uq_clients_phone UNIQUE,
    email             NVARCHAR(100) NOT NULL CONSTRAINT uq_clients_email UNIQUE,
    birth_date        DATE NOT NULL,
    gender            NCHAR(1) NOT NULL CONSTRAINT ck_clients_gender CHECK (gender IN (N'М', N'Ж')),
    registration_date DATE NOT NULL CONSTRAINT df_clients_registration DEFAULT (CAST(GETDATE() AS DATE)),
    -- статус рейтинга обновляется раз в день процедурой sp_update_client_statuses
    status            NVARCHAR(20) NOT NULL CONSTRAINT df_clients_status DEFAULT (N'Новичок')
                      CONSTRAINT ck_clients_status CHECK (status IN (N'Новичок', N'Активный', N'Профи')),
    CONSTRAINT ck_clients_dates CHECK (birth_date < registration_date)
);

CREATE TABLE trainers (
    trainer_id     INT IDENTITY(1,1) CONSTRAINT pk_trainers PRIMARY KEY,
    full_name      NVARCHAR(100) NOT NULL,
    phone          NVARCHAR(20) NOT NULL,
    specialization NVARCHAR(20) NOT NULL CONSTRAINT ck_trainers_specialization CHECK (specialization IN (N'Йога', N'Силовые', N'Кардио', N'Бокс')),
    work_schedule  NVARCHAR(1000) NOT NULL   -- JSON с днями и временем работы, например {"Пн":"09:00-18:00"}
);

CREATE TABLE subscriptions (
    subscription_id INT IDENTITY(1,1) CONSTRAINT pk_subscriptions PRIMARY KEY,
    client_id       INT NOT NULL CONSTRAINT fk_subscriptions_clients REFERENCES clients(client_id),
    type            NVARCHAR(20) NOT NULL CONSTRAINT ck_subscriptions_type CHECK (type IN (N'Разовый', N'Месячный', N'Годовой')),
    start_date      DATE NOT NULL,
    end_date        DATE NOT NULL,
    price           DECIMAL(10,2) NOT NULL CONSTRAINT ck_subscriptions_price CHECK (price >= 0),
    is_active       BIT NOT NULL CONSTRAINT df_subscriptions_active DEFAULT (1),
    CONSTRAINT ck_subscriptions_dates CHECK (end_date >= start_date)   -- окончание не раньше начала
);

-- ---------- Занятия и посещения ----------
CREATE TABLE workouts (
    workout_id           INT IDENTITY(1,1) CONSTRAINT pk_workouts PRIMARY KEY,
    trainer_id           INT NOT NULL CONSTRAINT fk_workouts_trainers REFERENCES trainers(trainer_id),
    name                 NVARCHAR(100) NOT NULL,
    type                 NVARCHAR(20) NOT NULL CONSTRAINT ck_workouts_type CHECK (type IN (N'Групповое', N'Индивидуальное')),
    schedule             DATETIME NOT NULL,
    duration             INT NOT NULL CONSTRAINT ck_workouts_duration CHECK (duration BETWEEN 15 AND 240),
    max_participants     INT NOT NULL CONSTRAINT ck_workouts_max CHECK (max_participants > 0),
    current_participants INT NOT NULL CONSTRAINT df_workouts_current DEFAULT (0),
    CONSTRAINT ck_workouts_current CHECK (current_participants BETWEEN 0 AND max_participants)
);

CREATE TABLE visits (
    visit_id   INT IDENTITY(1,1) CONSTRAINT pk_visits PRIMARY KEY,
    client_id  INT NOT NULL CONSTRAINT fk_visits_clients REFERENCES clients(client_id),
    workout_id INT NOT NULL CONSTRAINT fk_visits_workouts REFERENCES workouts(workout_id),
    date       DATETIME NOT NULL,
    status     NVARCHAR(20) NOT NULL CONSTRAINT ck_visits_status CHECK (status IN (N'Запланировано', N'Посещено', N'Отменено')),
    CONSTRAINT uq_visits_client_workout UNIQUE (client_id, workout_id)
);

-- Результаты клиента: замеры и достижения (прогресс тренировок, оценка физического состояния)
CREATE TABLE client_results (
    result_id   INT IDENTITY(1,1) CONSTRAINT pk_client_results PRIMARY KEY,
    client_id   INT NOT NULL CONSTRAINT fk_client_results_clients REFERENCES clients(client_id),
    record_date DATE NOT NULL,
    weight_kg   DECIMAL(5,1) NULL CONSTRAINT ck_client_results_weight CHECK (weight_kg BETWEEN 20 AND 300),
    achievement NVARCHAR(200) NOT NULL
);

-- ---------- Инвентарь ----------
CREATE TABLE equipment (
    equipment_id     INT IDENTITY(1,1) CONSTRAINT pk_equipment PRIMARY KEY,
    name             NVARCHAR(100) NOT NULL,
    location         NVARCHAR(50) NOT NULL,
    purchase_date    DATE NOT NULL,
    last_maintenance DATE NULL,
    next_maintenance DATE NOT NULL,
    status           NVARCHAR(20) NOT NULL CONSTRAINT ck_equipment_status CHECK (status IN (N'Исправен', N'На обслуживании', N'Списан')),
    CONSTRAINT ck_equipment_dates CHECK (last_maintenance IS NULL OR (last_maintenance >= purchase_date AND next_maintenance >= last_maintenance))
);

-- История обслуживания: даты и комментарии
CREATE TABLE maintenance_history (
    maintenance_id   INT IDENTITY(1,1) CONSTRAINT pk_maintenance_history PRIMARY KEY,
    equipment_id     INT NOT NULL CONSTRAINT fk_maintenance_history_equipment REFERENCES equipment(equipment_id),
    maintenance_date DATE NOT NULL,
    kind             NVARCHAR(20) NOT NULL CONSTRAINT ck_maintenance_kind CHECK (kind IN (N'Плановое', N'Поломка', N'Ремонт')),
    comment          NVARCHAR(300) NOT NULL
);

-- Уведомления: напоминания клиентам за 1 час до занятия и менеджеру о плановом обслуживании
CREATE TABLE notifications (
    notification_id INT IDENTITY(1,1) CONSTRAINT pk_notifications PRIMARY KEY,
    recipient       NVARCHAR(100) NOT NULL,
    client_id       INT NULL CONSTRAINT fk_notifications_clients REFERENCES clients(client_id),
    workout_id      INT NULL CONSTRAINT fk_notifications_workouts REFERENCES workouts(workout_id),
    equipment_id    INT NULL CONSTRAINT fk_notifications_equipment REFERENCES equipment(equipment_id),
    message         NVARCHAR(400) NOT NULL,
    created_at      DATETIME NOT NULL CONSTRAINT df_notifications_created DEFAULT (GETDATE())
);

-- Служебные настройки (дата последнего ежедневного обновления статусов)
CREATE TABLE app_settings (
    setting_key   NVARCHAR(50) CONSTRAINT pk_app_settings PRIMARY KEY,
    setting_value NVARCHAR(100) NOT NULL
);
GO

-- ---------- Триггер: current_participants = число записей на занятие (кроме отменённых) ----------
-- Если мест не хватает, проверка ck_workouts_current не даст сохранить запись.
CREATE TRIGGER trg_visits_participants ON visits AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    UPDATE w SET current_participants = (SELECT COUNT(*) FROM visits v WHERE v.workout_id = w.workout_id AND v.status <> N'Отменено')
    FROM workouts w
    WHERE w.workout_id IN (SELECT workout_id FROM inserted UNION SELECT workout_id FROM deleted);
END
GO

-- ---------- Ежедневное обновление статусов (по посещениям за последние 30 дней) ----------
-- 1–4 посещения — «Новичок», 5–9 — «Активный», 10 и больше — «Профи».
-- На SQL Server Express нет агента заданий, поэтому процедуру раз в день вызывает программа при запуске.
-- На полной версии SQL Server можно создать задание агента с командой: EXEC SportLife.dbo.sp_update_client_statuses
CREATE PROCEDURE sp_update_client_statuses AS
BEGIN
    SET NOCOUNT ON;
    UPDATE c SET status = CASE WHEN x.cnt >= 10 THEN N'Профи' WHEN x.cnt >= 5 THEN N'Активный' ELSE N'Новичок' END
    FROM clients c
    CROSS APPLY (SELECT COUNT(*) AS cnt FROM visits v
                 WHERE v.client_id = c.client_id AND v.status = N'Посещено' AND v.date >= DATEADD(DAY, -30, GETDATE()) AND v.date <= GETDATE()) x;
    IF EXISTS (SELECT 1 FROM app_settings WHERE setting_key = N'last_status_update')
        UPDATE app_settings SET setting_value = CONVERT(NVARCHAR(10), GETDATE(), 120) WHERE setting_key = N'last_status_update';
    ELSE
        INSERT INTO app_settings VALUES (N'last_status_update', CONVERT(NVARCHAR(10), GETDATE(), 120));
END
GO

-- ---------- Тестовые данные ----------
INSERT INTO trainers (full_name, phone, specialization, work_schedule) VALUES
(N'Орлова Мария Игоревна', N'+7 (916) 500-00-01', N'Йога',    N'{"Пн":"08:00-14:00","Ср":"08:00-14:00","Пт":"08:00-14:00"}'),
(N'Титов Сергей Олегович', N'+7 (916) 500-00-02', N'Силовые', N'{"Пн":"14:00-22:00","Вт":"14:00-22:00","Чт":"14:00-22:00"}'),
(N'Белов Артём Николаевич', N'+7 (916) 500-00-03', N'Кардио', N'{"Вт":"08:00-16:00","Чт":"08:00-16:00","Сб":"10:00-16:00"}'),
(N'Кравец Дмитрий Юрьевич', N'+7 (916) 500-00-04', N'Бокс',   N'{"Ср":"16:00-22:00","Пт":"16:00-22:00","Вс":"10:00-14:00"}');

INSERT INTO clients (full_name, phone, email, birth_date, gender, registration_date) VALUES
(N'Иванов Алексей Сергеевич',    N'+7 (916) 123-45-67', N'ivanov@sportlife.ru',   '1990-04-12', N'М', '2025-01-10'),
(N'Петрова Елена Владимировна',  N'+7 (926) 234-56-78', N'petrova@sportlife.ru',  '1995-08-23', N'Ж', '2025-03-15'),
(N'Сидоров Дмитрий Игоревич',    N'+7 (903) 345-67-89', N'sidorov@sportlife.ru',  '1988-01-30', N'М', '2025-05-01'),
(N'Кузнецова Ольга Михайловна',  N'+7 (917) 456-78-90', N'kuznetsova@sportlife.ru', '1992-11-05', N'Ж', '2025-06-20'),
(N'Васильев Андрей Петрович',    N'+7 (928) 567-89-01', N'vasilev@sportlife.ru',  '2001-06-17', N'М', '2025-09-01'),
(N'Смирнова Анна Дмитриевна',    N'+7 (919) 678-90-12', N'smirnova@sportlife.ru', '1998-02-14', N'Ж', '2025-10-12'),
(N'Николаев Игорь Валентинович', N'+7 (920) 789-01-23', N'nikolaev@sportlife.ru', '1985-09-09', N'М', '2026-01-05'),
(N'Морозова Дарья Олеговна',     N'+7 (921) 890-12-34', N'morozova@sportlife.ru', '2003-12-01', N'Ж', '2026-11-25');

-- Абонементы: у Николаева абонемент закончился, у Морозовой — выключен
INSERT INTO subscriptions (client_id, type, start_date, end_date, price, is_active) VALUES
(1, N'Годовой',  DATEADD(MONTH, -6, CAST(GETDATE() AS DATE)), DATEADD(MONTH, 6, CAST(GETDATE() AS DATE)), 36000, 1),
(2, N'Месячный', DATEADD(DAY, -10, CAST(GETDATE() AS DATE)),  DATEADD(DAY, 20, CAST(GETDATE() AS DATE)),   4500, 1),
(3, N'Месячный', DATEADD(DAY, -20, CAST(GETDATE() AS DATE)),  DATEADD(DAY, 10, CAST(GETDATE() AS DATE)),   4500, 1),
(4, N'Годовой',  DATEADD(MONTH, -2, CAST(GETDATE() AS DATE)), DATEADD(MONTH, 10, CAST(GETDATE() AS DATE)), 36000, 1),
(5, N'Месячный', DATEADD(DAY, -5, CAST(GETDATE() AS DATE)),   DATEADD(DAY, 25, CAST(GETDATE() AS DATE)),   4500, 1),
(6, N'Годовой',  DATEADD(MONTH, -1, CAST(GETDATE() AS DATE)), DATEADD(MONTH, 11, CAST(GETDATE() AS DATE)), 36000, 1),
(7, N'Месячный', DATEADD(DAY, -40, CAST(GETDATE() AS DATE)),  DATEADD(DAY, -10, CAST(GETDATE() AS DATE)),  4500, 1),
(8, N'Разовый',  CAST(GETDATE() AS DATE), CAST(GETDATE() AS DATE), 600, 0);

-- Занятия: за последние 36 дней и на 13 дней вперёд — утром йога (12 мест), вечером силовые (10 мест)
;WITH d AS (SELECT TOP (50) ROW_NUMBER() OVER (ORDER BY object_id) - 37 AS shift FROM sys.all_objects)
INSERT INTO workouts (trainer_id, name, type, schedule, duration, max_participants)
SELECT 1, N'Хатха-йога', N'Групповое', DATEADD(HOUR, 9, CAST(CAST(DATEADD(DAY, shift, GETDATE()) AS DATE) AS DATETIME)), 60, 12 FROM d
UNION ALL
SELECT 2, N'Функциональный тренинг', N'Групповое', DATEADD(HOUR, 19, CAST(CAST(DATEADD(DAY, shift, GETDATE()) AS DATE) AS DATETIME)), 90, 10 FROM d;

-- Индивидуальные занятия на будущее (1 место) и маленькая группа по боксу (3 места)
INSERT INTO workouts (trainer_id, name, type, schedule, duration, max_participants) VALUES
(3, N'Персональная кардио-тренировка', N'Индивидуальное', DATEADD(HOUR, 11, CAST(CAST(DATEADD(DAY, 1, GETDATE()) AS DATE) AS DATETIME)), 60, 1),
(4, N'Бокс: техника удара', N'Групповое', DATEADD(HOUR, 18, CAST(CAST(DATEADD(DAY, 2, GETDATE()) AS DATE) AS DATETIME)), 60, 3),
(4, N'Бокс: спарринг', N'Групповое', DATEADD(HOUR, 18, CAST(CAST(DATEADD(DAY, 4, GETDATE()) AS DATE) AS DATETIME)), 60, 3);

-- Посещения за 30 дней (для рейтинга): Иванов 12 (Профи), Петрова 9 (Активный), Сидоров 5 (Активный),
-- Кузнецова 4 (Новичок), Васильев 10 (Профи), Смирнова 1 (Новичок), Николаев 0
;WITH plan_ AS (SELECT * FROM (VALUES (1, 12), (2, 9), (3, 5), (4, 4), (5, 10), (6, 1)) v(client_id, cnt)),
      past AS (SELECT workout_id, schedule, ROW_NUMBER() OVER (ORDER BY schedule DESC) AS rn
               FROM workouts WHERE name = N'Хатха-йога' AND schedule < DATEADD(DAY, -1, GETDATE()))
INSERT INTO visits (client_id, workout_id, date, status)
SELECT p.client_id, w.workout_id, w.schedule, N'Посещено'
FROM plan_ p JOIN past w ON w.rn <= p.cnt;

-- Старые посещения Николаева (больше 30 дней назад — в рейтинг не входят)
INSERT INTO visits (client_id, workout_id, date, status)
SELECT TOP (6) 7, workout_id, schedule, N'Посещено' FROM workouts
WHERE name = N'Функциональный тренинг' AND schedule < DATEADD(DAY, -31, GETDATE()) ORDER BY schedule;

-- Записи на будущее: индивидуальное занятие занято (красный), на бокс записаны 2 из 3
INSERT INTO visits (client_id, workout_id, date, status)
SELECT 1, workout_id, schedule, N'Запланировано' FROM workouts WHERE name = N'Персональная кардио-тренировка';
INSERT INTO visits (client_id, workout_id, date, status)
SELECT c.client_id, w.workout_id, w.schedule, N'Запланировано' FROM workouts w CROSS JOIN (VALUES (2), (5)) c(client_id)
WHERE w.name = N'Бокс: техника удара';

INSERT INTO client_results (client_id, record_date, weight_kg, achievement) VALUES
(1, DATEADD(DAY, -60, CAST(GETDATE() AS DATE)), 84.5, N'Вводный замер: присед 60 кг'),
(1, DATEADD(DAY, -5, CAST(GETDATE() AS DATE)),  81.0, N'Присед 80 кг, −3.5 кг за 2 месяца'),
(2, DATEADD(DAY, -20, CAST(GETDATE() AS DATE)), 61.2, N'Шпагат: +10 см'),
(5, DATEADD(DAY, -3, CAST(GETDATE() AS DATE)),  76.0, N'Подтягивания: 15 раз');

INSERT INTO equipment (name, location, purchase_date, last_maintenance, next_maintenance, status) VALUES
(N'Беговая дорожка Life Fitness', N'Кардио-зона', '2023-02-10', DATEADD(DAY, -88, CAST(GETDATE() AS DATE)), DATEADD(DAY, 2, CAST(GETDATE() AS DATE)), N'Исправен'),
(N'Беговая дорожка Matrix T50',   N'Кардио-зона', '2023-02-10', DATEADD(DAY, -30, CAST(GETDATE() AS DATE)), DATEADD(DAY, 60, CAST(GETDATE() AS DATE)), N'Исправен'),
(N'Велотренажёр Technogym',       N'Кардио-зона', '2024-05-20', DATEADD(DAY, -95, CAST(GETDATE() AS DATE)), DATEADD(DAY, -5, CAST(GETDATE() AS DATE)), N'Исправен'),
(N'Силовая рама Hammer Strength', N'Тренажёрный зал', '2022-09-01', DATEADD(DAY, -10, CAST(GETDATE() AS DATE)), DATEADD(DAY, 80, CAST(GETDATE() AS DATE)), N'Исправен'),
(N'Кроссовер Precor',             N'Тренажёрный зал', '2022-09-01', DATEADD(DAY, -3, CAST(GETDATE() AS DATE)), DATEADD(DAY, 3, CAST(GETDATE() AS DATE)), N'На обслуживании'),
(N'Боксёрский мешок 40 кг',       N'Зал единоборств', '2024-01-15', NULL, DATEADD(DAY, 30, CAST(GETDATE() AS DATE)), N'Исправен'),
(N'Эллипсоид Kettler',            N'Кардио-зона', '2019-03-01', '2024-06-01', '2024-09-01', N'Списан');

INSERT INTO maintenance_history (equipment_id, maintenance_date, kind, comment) VALUES
(1, DATEADD(DAY, -88, CAST(GETDATE() AS DATE)), N'Плановое', N'Смазка полотна, проверка двигателя'),
(1, DATEADD(DAY, -200, CAST(GETDATE() AS DATE)), N'Поломка', N'Не включается — заменён блок питания'),
(1, DATEADD(DAY, -320, CAST(GETDATE() AS DATE)), N'Поломка', N'Проскальзывает полотно — натяжение'),
(3, DATEADD(DAY, -95, CAST(GETDATE() AS DATE)), N'Плановое', N'Проверка педалей и ремня'),
(5, DATEADD(DAY, -3, CAST(GETDATE() AS DATE)), N'Поломка', N'Порван трос — ждём запчасть'),
(5, DATEADD(DAY, -150, CAST(GETDATE() AS DATE)), N'Поломка', N'Заклинил блок'),
(5, DATEADD(DAY, -260, CAST(GETDATE() AS DATE)), N'Поломка', N'Износ троса'),
(4, DATEADD(DAY, -10, CAST(GETDATE() AS DATE)), N'Плановое', N'Подтяжка креплений'),
(7, '2024-06-01', N'Поломка', N'Трещина рамы — списан');
GO

-- Статусы клиентов по текущим данным
EXEC sp_update_client_statuses;
GO
