-- =====================================================================
-- Демоэкзамен, вариант 4. Онлайн-магазин электроники.
-- СУБД: Microsoft SQL Server 2014 и новее. Запуск: открыть в SSMS и нажать F5 (Выполнить).
-- База пересоздаётся заново со всеми тестовыми данными.
-- Схема именования (как в задании): таблицы и столбцы snake_case, первичный ключ id, внешние ключи <таблица>_id,
-- ограничения pk_ / fk_ / uq_ / ck_.
-- =====================================================================
USE master;
GO
IF DB_ID(N'ElectroShop') IS NOT NULL
BEGIN
    ALTER DATABASE ElectroShop SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE ElectroShop;
END
GO
CREATE DATABASE ElectroShop;
GO
USE ElectroShop;
GO
SET DATEFORMAT ymd;
GO

CREATE TABLE categories (
    id   INT IDENTITY(1,1) CONSTRAINT pk_categories PRIMARY KEY,
    name NVARCHAR(60) NOT NULL CONSTRAINT uq_categories_name UNIQUE
);

CREATE TABLE products (
    id             INT IDENTITY(1,1) CONSTRAINT pk_products PRIMARY KEY,
    name           NVARCHAR(150) NOT NULL CONSTRAINT uq_products_name UNIQUE,
    price          DECIMAL(10,2) NOT NULL CONSTRAINT ck_products_price CHECK (price > 0),
    category_id    INT NOT NULL CONSTRAINT fk_products_categories REFERENCES categories(id),
    stock_quantity INT NOT NULL CONSTRAINT ck_products_stock CHECK (stock_quantity >= 0),
    description    NVARCHAR(500) NULL
);

CREATE TABLE customers (
    id      INT IDENTITY(1,1) CONSTRAINT pk_customers PRIMARY KEY,
    name    NVARCHAR(100) NOT NULL,
    email   NVARCHAR(100) NOT NULL CONSTRAINT uq_customers_email UNIQUE,
    phone   NVARCHAR(20) NOT NULL,
    address NVARCHAR(200) NULL
);

-- Корзина: один товар у клиента — одна строка (количество меняется кнопками + / −)
CREATE TABLE cart (
    id          INT IDENTITY(1,1) CONSTRAINT pk_cart PRIMARY KEY,
    customer_id INT NOT NULL CONSTRAINT fk_cart_customers REFERENCES customers(id),
    product_id  INT NOT NULL CONSTRAINT fk_cart_products REFERENCES products(id),
    quantity    INT NOT NULL CONSTRAINT ck_cart_quantity CHECK (quantity > 0),
    added_at    DATETIME NOT NULL CONSTRAINT df_cart_added_at DEFAULT (GETDATE()),
    CONSTRAINT uq_cart_customer_product UNIQUE (customer_id, product_id)
);

CREATE TABLE promo_codes (
    id               INT IDENTITY(1,1) CONSTRAINT pk_promo_codes PRIMARY KEY,
    code             NVARCHAR(20) NOT NULL CONSTRAINT uq_promo_codes_code UNIQUE,
    discount_percent INT NOT NULL CONSTRAINT ck_promo_codes_discount CHECK (discount_percent BETWEEN 1 AND 90),
    is_active        BIT NOT NULL CONSTRAINT df_promo_codes_active DEFAULT (1)
);

-- Заказ. Статусы: оформлен (в обработке) → оплачен → в пути → доставлен
CREATE TABLE orders (
    id              INT IDENTITY(1,1) CONSTRAINT pk_orders PRIMARY KEY,
    customer_id     INT NOT NULL CONSTRAINT fk_orders_customers REFERENCES customers(id),
    order_date      DATETIME NOT NULL CONSTRAINT df_orders_order_date DEFAULT (GETDATE()),
    promo_code_id   INT NULL CONSTRAINT fk_orders_promo_codes REFERENCES promo_codes(id),
    goods_amount    DECIMAL(12,2) NOT NULL CONSTRAINT ck_orders_goods CHECK (goods_amount >= 0),
    discount_amount DECIMAL(12,2) NOT NULL CONSTRAINT ck_orders_discount CHECK (discount_amount >= 0),
    total_amount    DECIMAL(12,2) NOT NULL CONSTRAINT ck_orders_total CHECK (total_amount >= 0),
    status          NVARCHAR(20) NOT NULL CONSTRAINT ck_orders_status CHECK (status IN (N'оформлен', N'оплачен', N'в пути', N'доставлен'))
);

-- Состав заказа (цена фиксируется на момент покупки)
CREATE TABLE order_items (
    id         INT IDENTITY(1,1) CONSTRAINT pk_order_items PRIMARY KEY,
    order_id   INT NOT NULL CONSTRAINT fk_order_items_orders REFERENCES orders(id),
    product_id INT NOT NULL CONSTRAINT fk_order_items_products REFERENCES products(id),
    quantity   INT NOT NULL CONSTRAINT ck_order_items_quantity CHECK (quantity > 0),
    price      DECIMAL(10,2) NOT NULL CONSTRAINT ck_order_items_price CHECK (price > 0)
);

CREATE TABLE delivery (
    id            INT IDENTITY(1,1) CONSTRAINT pk_delivery PRIMARY KEY,
    order_id      INT NOT NULL CONSTRAINT fk_delivery_orders REFERENCES orders(id) CONSTRAINT uq_delivery_order UNIQUE,
    address       NVARCHAR(200) NULL,
    delivery_type NVARCHAR(20) NOT NULL CONSTRAINT ck_delivery_type CHECK (delivery_type IN (N'курьер', N'почта', N'самовывоз')),
    distance_km   INT NOT NULL CONSTRAINT df_delivery_distance DEFAULT (0) CONSTRAINT ck_delivery_distance CHECK (distance_km >= 0),
    cost          DECIMAL(10,2) NOT NULL CONSTRAINT ck_delivery_cost CHECK (cost >= 0),
    delivery_date DATE NULL,
    CONSTRAINT ck_delivery_address CHECK (delivery_type = N'самовывоз' OR LEN(address) > 0)
);

-- Журнал email-уведомлений клиентам
CREATE TABLE notifications (
    id          INT IDENTITY(1,1) CONSTRAINT pk_notifications PRIMARY KEY,
    customer_id INT NOT NULL CONSTRAINT fk_notifications_customers REFERENCES customers(id),
    email       NVARCHAR(100) NOT NULL,
    subject     NVARCHAR(200) NOT NULL,
    body        NVARCHAR(1000) NOT NULL,
    sent_at     DATETIME NOT NULL CONSTRAINT df_notifications_sent_at DEFAULT (GETDATE())
);
GO

-- ---------- Тестовые данные (в том числе примеры из задания) ----------
INSERT INTO categories (name) VALUES (N'Ноутбуки'), (N'Периферия'), (N'Смартфоны'), (N'Аудио');

INSERT INTO products (name, price, category_id, stock_quantity, description) VALUES
(N'Ноутбук HP', 55000, 1, 10, N'15.6", Core i5, 16 ГБ, SSD 512 ГБ'),
(N'Клавиатура gembird', 2999, 2, 50, N'Проводная, USB'),
(N'Ноутбук Lenovo IdeaPad', 62000, 1, 6, N'14", Ryzen 5, 16 ГБ'),
(N'Мышь Logitech M185', 1290, 2, 80, N'Беспроводная'),
(N'Смартфон Samsung Galaxy A55', 38990, 3, 15, N'8/256 ГБ'),
(N'Наушники JBL Tune 520BT', 4490, 4, 25, N'Bluetooth, 57 ч работы'),
(N'Монитор AOC 24"', 12990, 2, 3, N'IPS, 75 Гц');

INSERT INTO customers (name, email, phone, address) VALUES
(N'Иванов А.', N'ivanov@mail.com', N'+79161234567', N'ул. Ленина, 10'),
(N'Петрова Е.', N'petrova@mail.com', N'+79262345678', N'пр. Мира, 25, кв. 4'),
(N'Сидоров Д.', N'sidorov@mail.com', N'+79033456789', NULL);

INSERT INTO promo_codes (code, discount_percent, is_active) VALUES (N'SALE10', 10, 1), (N'WINTER15', 15, 1), (N'OLD5', 5, 0);

INSERT INTO cart (customer_id, product_id, quantity) VALUES (1, 1, 1), (1, 2, 2), (2, 6, 1);

-- Пара готовых заказов для истории
INSERT INTO orders (customer_id, order_date, promo_code_id, goods_amount, discount_amount, total_amount, status) VALUES
(1, '2026-11-20T12:30:00', NULL, 5579, 0, 5579, N'доставлен'),
(2, '2026-12-01T18:05:00', 1, 38990, 3899, 35591, N'в пути');
INSERT INTO order_items (order_id, product_id, quantity, price) VALUES (1, 4, 2, 1290), (1, 2, 1, 2999), (2, 5, 1, 38990);
INSERT INTO delivery (order_id, address, delivery_type, distance_km, cost, delivery_date) VALUES
(1, NULL, N'самовывоз', 0, 0, '2026-11-21'),
(2, N'пр. Мира, 25, кв. 4', N'курьер', 4, 500, NULL);
GO
