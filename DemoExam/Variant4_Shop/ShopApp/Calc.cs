// Расчётные функции: итог корзины со скидкой по промокоду и стоимость доставки.
using System;
using System.Collections.Generic;

namespace ShopApp
{
    static class Calc
    {
        public const decimal CourierBase = 300;        // курьер в пределах города
        public const decimal CourierPerKm = 50;        // + за каждый км за городом
        public const decimal PostBase = 200;           // почта
        public const decimal PostPercent = 5;          // + 5 % от суммы заказа

        /// <summary>
        /// calculate_delivery(order_sum, delivery_type, distance) — стоимость доставки:
        /// самовывоз — 0; курьер — 300 руб. в городе (distance = 0) и +50 руб./км за городом; почта — 200 руб. + 5 % суммы заказа.
        /// Неизвестный способ или отрицательные значения — −1.
        /// </summary>
        public static decimal CalculateDelivery(decimal orderSum, string deliveryType, int distance)
        {
            if (orderSum < 0 || distance < 0) return -1;
            switch (deliveryType)
            {
                case "самовывоз": return 0;
                case "курьер": return CourierBase + CourierPerKm * distance;
                case "почта": return Math.Round(PostBase + orderSum * PostPercent / 100, 2);
                default: return -1;
            }
        }

        /// <summary>Сумма товаров: цена × количество по всем строкам корзины.</summary>
        public static decimal GoodsSum(IEnumerable<Tuple<decimal, int>> items)
        {
            decimal sum = 0;
            foreach (var i in items) sum += i.Item1 * i.Item2;
            return sum;
        }

        /// <summary>Скидка в рублях по проценту промокода.</summary>
        public static decimal Discount(decimal goodsSum, int discountPercent)
        {
            if (discountPercent <= 0) return 0;
            return Math.Round(goodsSum * discountPercent / 100, 2);
        }

        /// <summary>Итого к оплате: товары − скидка + доставка.</summary>
        public static decimal Total(decimal goodsSum, decimal discount, decimal delivery)
        {
            return goodsSum - discount + (delivery > 0 ? delivery : 0);
        }

        /// <summary>Процент промокода: 0 — если кода нет или он выключен. Регистр букв не важен.</summary>
        public static int PromoPercent(string code, IDictionary<string, int> activeCodes)
        {
            int percent;
            if (string.IsNullOrWhiteSpace(code)) return 0;
            return activeCodes.TryGetValue(code.Trim().ToUpperInvariant(), out percent) ? percent : 0;
        }
    }
}
