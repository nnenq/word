// Запросы к базе данных ElectroShop.
using System;
using System.Collections.Generic;
using System.Data;
using System.Transactions;

namespace ShopApp
{
    static class Repo
    {
        public static DataTable Customers() { return Db.Query("SELECT id, name + N' (' + email + N')' AS title, address, email FROM customers ORDER BY name"); }
        public static DataTable Categories() { return Db.Query("SELECT id, name FROM categories ORDER BY name"); }

        public static DataTable Products(object categoryId, string search)
        {
            return Db.Query(@"SELECT p.id, p.name AS [Товар], c.name AS [Категория], p.price AS [Цена, руб.], p.stock_quantity AS [На складе], p.description AS [Описание]
FROM products p JOIN categories c ON c.id = p.category_id
WHERE (@c IS NULL OR p.category_id = @c) AND (@q IS NULL OR p.name LIKE N'%' + @q + N'%') ORDER BY p.name", Db.P("@c", categoryId), Db.P("@q", search));
        }

        // ---------- Корзина ----------
        public static DataTable Cart(int customerId)
        {
            return Db.Query(@"SELECT c.id, p.id AS product_id, p.name AS [Товар], p.price AS [Цена, руб.], c.quantity AS [Количество],
       p.price * c.quantity AS [Сумма, руб.], p.stock_quantity AS [На складе]
FROM cart c JOIN products p ON p.id = c.product_id WHERE c.customer_id = @id ORDER BY c.added_at", Db.P("@id", customerId));
        }

        public static int CartCount(int customerId) { return Convert.ToInt32(Db.Scalar("SELECT ISNULL(SUM(quantity), 0) FROM cart WHERE customer_id = @id", Db.P("@id", customerId))); }

        /// <summary>Добавить товар в корзину (если уже есть — увеличить количество). Нельзя больше, чем на складе.</summary>
        public static void AddToCart(int customerId, int productId, int quantity)
        {
            int stock = Convert.ToInt32(Db.Scalar("SELECT stock_quantity FROM products WHERE id = @p", Db.P("@p", productId)));
            object inCart = Db.Scalar("SELECT quantity FROM cart WHERE customer_id = @c AND product_id = @p", Db.P("@c", customerId), Db.P("@p", productId));
            int newQty = (inCart == null ? 0 : Convert.ToInt32(inCart)) + quantity;
            if (newQty > stock) throw new InvalidOperationException("На складе только " + stock + " шт.");
            if (inCart == null)
                Db.Exec("INSERT INTO cart (customer_id, product_id, quantity) VALUES (@c, @p, @q)", Db.P("@c", customerId), Db.P("@p", productId), Db.P("@q", quantity));
            else
                Db.Exec("UPDATE cart SET quantity = @q WHERE customer_id = @c AND product_id = @p", Db.P("@c", customerId), Db.P("@p", productId), Db.P("@q", newQty));
        }

        /// <summary>Кнопки + / −: изменение количества. Если стало 0 — строка удаляется.</summary>
        public static void ChangeQuantity(int cartId, int delta)
        {
            var row = Db.Query("SELECT c.quantity, p.stock_quantity FROM cart c JOIN products p ON p.id = c.product_id WHERE c.id = @id", Db.P("@id", cartId)).Rows[0];
            int q = (int)row[0] + delta;
            if (q > (int)row[1]) throw new InvalidOperationException("На складе только " + row[1] + " шт.");
            if (q <= 0) RemoveFromCart(cartId);
            else Db.Exec("UPDATE cart SET quantity = @q WHERE id = @id", Db.P("@q", q), Db.P("@id", cartId));
        }

        public static void RemoveFromCart(int cartId) { Db.Exec("DELETE FROM cart WHERE id = @id", Db.P("@id", cartId)); }

        public static decimal CartGoodsSum(int customerId)
        {
            var items = new List<Tuple<decimal, int>>();
            foreach (DataRow r in Cart(customerId).Rows) items.Add(Tuple.Create((decimal)r["Цена, руб."], (int)r["Количество"]));
            return Calc.GoodsSum(items);
        }

        public static Dictionary<string, int> ActivePromoCodes()
        {
            var d = new Dictionary<string, int>();
            foreach (DataRow r in Db.Query("SELECT code, discount_percent FROM promo_codes WHERE is_active = 1").Rows)
                d[((string)r[0]).ToUpperInvariant()] = (int)r[1];
            return d;
        }

        /// <summary>
        /// Оформление заказа в одной транзакции: заказ + состав + доставка, списание со склада, очистка корзины, email-уведомление.
        /// Возвращает номер заказа.
        /// </summary>
        public static int PlaceOrder(int customerId, string promoCode, string deliveryType, string address, int distance)
        {
            DataTable cart = Cart(customerId);
            if (cart.Rows.Count == 0) throw new InvalidOperationException("Корзина пуста — оформить заказ нельзя.");
            if (deliveryType != "самовывоз" && string.IsNullOrWhiteSpace(address)) throw new InvalidOperationException("Укажите адрес доставки.");
            foreach (DataRow r in cart.Rows)
                if ((int)r["Количество"] > (int)r["На складе"]) throw new InvalidOperationException("Товара «" + r["Товар"] + "» на складе только " + r["На складе"] + " шт.");

            decimal goods = CartGoodsSum(customerId);
            int percent = Calc.PromoPercent(promoCode, ActivePromoCodes());
            decimal discount = Calc.Discount(goods, percent);
            decimal delivery = Calc.CalculateDelivery(goods - discount, deliveryType, distance);
            if (delivery < 0) throw new InvalidOperationException("Неверный способ доставки или расстояние.");
            decimal total = Calc.Total(goods, discount, delivery);

            // все шаги — одна транзакция: при ошибке ничего не сохранится (ни заказ, ни списание со склада)
            using (var scope = new TransactionScope())
            {
                int orderId = Convert.ToInt32(Db.Scalar(@"INSERT INTO orders (customer_id, promo_code_id, goods_amount, discount_amount, total_amount, status)
VALUES (@c, (SELECT id FROM promo_codes WHERE code = @code AND is_active = 1), @g, @d, @t, N'оформлен'); SELECT SCOPE_IDENTITY();",
                    Db.P("@c", customerId), Db.P("@code", percent > 0 ? promoCode.Trim().ToUpperInvariant() : null), Db.P("@g", goods), Db.P("@d", discount), Db.P("@t", total)));
                Db.Exec(@"INSERT INTO order_items (order_id, product_id, quantity, price)
SELECT @o, c.product_id, c.quantity, p.price FROM cart c JOIN products p ON p.id = c.product_id WHERE c.customer_id = @c;
UPDATE p SET stock_quantity = p.stock_quantity - c.quantity FROM products p JOIN cart c ON c.product_id = p.id WHERE c.customer_id = @c;
DELETE FROM cart WHERE customer_id = @c;", Db.P("@o", orderId), Db.P("@c", customerId));
                Db.Exec("INSERT INTO delivery (order_id, address, delivery_type, distance_km, cost) VALUES (@o, @a, @t, @km, @cost)",
                    Db.P("@o", orderId), Db.P("@a", deliveryType == "самовывоз" ? null : address), Db.P("@t", deliveryType), Db.P("@km", distance), Db.P("@cost", delivery));
                Db.Exec(@"INSERT INTO notifications (customer_id, email, subject, body)
SELECT id, email, N'Заказ № ' + CAST(@o AS NVARCHAR) + N' оформлен', N'Здравствуйте, ' + name + N'! Ваш заказ № ' + CAST(@o AS NVARCHAR) + N' на сумму ' + CAST(@t AS NVARCHAR) + N' руб. оформлен. Способ доставки: ' + @dt + N'.'
FROM customers WHERE id = @c", Db.P("@o", orderId), Db.P("@t", total), Db.P("@dt", deliveryType), Db.P("@c", customerId));
                scope.Complete();
                return orderId;
            }
        }

        // ---------- История заказов ----------
        public static DataTable Orders(int customerId)
        {
            return Db.Query(@"SELECT o.id AS [№ заказа], o.order_date AS [Дата], o.goods_amount AS [Товары, руб.], o.discount_amount AS [Скидка, руб.],
       d.cost AS [Доставка, руб.], o.total_amount AS [Итого, руб.], d.delivery_type AS [Доставка],
       CASE o.status WHEN N'оформлен' THEN N'в обработке' ELSE o.status END AS [Статус]
FROM orders o JOIN delivery d ON d.order_id = o.id WHERE o.customer_id = @id ORDER BY o.order_date DESC", Db.P("@id", customerId));
        }

        public static DataTable OrderItems(int orderId)
        {
            return Db.Query(@"SELECT p.name AS [Товар], i.price AS [Цена, руб.], i.quantity AS [Количество], i.price * i.quantity AS [Сумма, руб.]
FROM order_items i JOIN products p ON p.id = i.product_id WHERE i.order_id = @id", Db.P("@id", orderId));
        }

        public static string OrderStatus(int orderId) { return (string)Db.Scalar("SELECT status FROM orders WHERE id = @id", Db.P("@id", orderId)); }

        /// <summary>Имитация оплаты: оплатить можно только заказ в статусе «оформлен».</summary>
        public static void Pay(int orderId)
        {
            if (Db.Exec("UPDATE orders SET status = N'оплачен' WHERE id = @id AND status = N'оформлен'", Db.P("@id", orderId)) == 0)
                throw new InvalidOperationException("Этот заказ уже оплачен.");
        }

        public static void SetStatus(int orderId, string status)
        {
            Db.Exec("UPDATE orders SET status = @s WHERE id = @id", Db.P("@s", status), Db.P("@id", orderId));
            if (status == "доставлен") Db.Exec("UPDATE delivery SET delivery_date = CAST(GETDATE() AS DATE) WHERE order_id = @id", Db.P("@id", orderId));
        }

        public static DataTable Notifications(int customerId)
        {
            return Db.Query("SELECT sent_at AS [Отправлено], email AS [Email], subject AS [Тема], body AS [Текст письма] FROM notifications WHERE customer_id = @id ORDER BY sent_at DESC", Db.P("@id", customerId));
        }
    }
}
