// Набор проверок модуля: доставка, корзина, промокоды, оформление и оплата заказа в базе данных.
using System;
using System.Collections.Generic;
using System.Transactions;

namespace ShopApp
{
    static class Tests
    {
        public static List<TestResult> RunAll()
        {
            var r = new List<TestResult>();
            r.Add(new TestResult("Доставка: самовывоз", 0m, Calc.CalculateDelivery(10000, "самовывоз", 0)));
            r.Add(new TestResult("Доставка: курьер в городе", 300m, Calc.CalculateDelivery(10000, "курьер", 0)));
            r.Add(new TestResult("Доставка: курьер, 12 км за городом", 900m, Calc.CalculateDelivery(10000, "курьер", 12)));
            r.Add(new TestResult("Доставка: почта, заказ 10 000", 700m, Calc.CalculateDelivery(10000, "почта", 0)));
            r.Add(new TestResult("Доставка: неизвестный способ", -1m, Calc.CalculateDelivery(10000, "дрон", 0)));
            r.Add(new TestResult("Доставка: отрицательное расстояние", -1m, Calc.CalculateDelivery(10000, "курьер", -3)));
            var items = new List<Tuple<decimal, int>> { Tuple.Create(55000m, 1), Tuple.Create(2999m, 2) };
            r.Add(new TestResult("Корзина: 55000 × 1 + 2999 × 2", 60998m, Calc.GoodsSum(items)));
            var codes = new Dictionary<string, int> { { "SALE10", 10 } };
            r.Add(new TestResult("Промокод SALE10 → 10 %", 10, Calc.PromoPercent("SALE10", codes)));
            r.Add(new TestResult("Промокод sale10 (строчными) → 10 %", 10, Calc.PromoPercent(" sale10 ", codes)));
            r.Add(new TestResult("Неверный промокод → 0 %", 0, Calc.PromoPercent("FREE100", codes)));
            r.Add(new TestResult("Скидка 10 % от 60998", 6099.8m, Calc.Discount(60998, 10)));
            r.Add(new TestResult("Итого: 60998 − 6099.8 + 300", 55198.2m, Calc.Total(60998, 6099.8m, 300)));
            // проверки с базой — в транзакции, которая откатывается: данные магазина не меняются
            using (new TransactionScope())
            try
            {
                r.Add(new TestResult("БД: корзина Иванова — 2 позиции на 60998", "2/60998", Repo.Cart(1).Rows.Count + "/" + Repo.CartGoodsSum(1).ToString("0.##")));
                r.Add(new TestResult("БД: выключенный промокод OLD5 не действует", 0, Calc.PromoPercent("OLD5", Repo.ActivePromoCodes())));
                string empty = "нет";
                try { Repo.PlaceOrder(3, null, "самовывоз", null, 0); } catch (InvalidOperationException ex) { empty = ex.Message.StartsWith("Корзина пуста") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: пустую корзину оформить нельзя", "да", empty));
                string noAddress = "нет";
                try { Repo.PlaceOrder(1, null, "курьер", " ", 0); } catch (InvalidOperationException ex) { noAddress = ex.Message.Contains("адрес") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: курьер без адреса — запрет", "да", noAddress));
                string tooMany = "нет";
                try { Repo.AddToCart(1, 7, 99); } catch (InvalidOperationException ex) { tooMany = ex.Message.StartsWith("На складе") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: нельзя положить больше, чем на складе", "да", tooMany));
                int order = Repo.PlaceOrder(1, "sale10", "курьер", "ул. Ленина, 10", 0);
                r.Add(new TestResult("БД: заказ с SALE10 и курьером — итого", 55198.2m, Convert.ToDecimal(Db.Scalar("SELECT total_amount FROM orders WHERE id = @id", Db.P("@id", order)))));
                r.Add(new TestResult("БД: корзина очищена после заказа", 0, Repo.Cart(1).Rows.Count));
                r.Add(new TestResult("БД: товар списан со склада (ноутбуков 10 → 9)", 9, Convert.ToInt32(Db.Scalar("SELECT stock_quantity FROM products WHERE id = 1"))));
                r.Add(new TestResult("БД: клиенту отправлено email-уведомление", 1, Repo.Notifications(1).Rows.Count));
                Repo.Pay(order);
                r.Add(new TestResult("БД: после оплаты статус «оплачен»", "оплачен", Repo.OrderStatus(order)));
                string twice = "нет";
                try { Repo.Pay(order); } catch (InvalidOperationException) { twice = "да"; }
                r.Add(new TestResult("БД: повторная оплата запрещена", "да", twice));
            }
            catch (Exception ex)
            {
                r.Add(new TestResult("БД: подключение и запросы", "без ошибок", Db.ErrorText(ex)));
            }
            return r;
        }
    }
}
