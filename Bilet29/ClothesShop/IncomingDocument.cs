using System;
using System.Collections.Generic;
using System.Linq;

namespace ClothesShop
{
    // Модуль расчета: строки приходной накладной и итоговая сумма
    public class DocumentLine
    {
        public string Product { get; private set; }
        public int Quantity { get; private set; }
        public decimal Price { get; private set; }
        public decimal Sum { get { return Quantity * Price; } }

        public DocumentLine(string product, int quantity, decimal price)
        {
            if (string.IsNullOrWhiteSpace(product)) throw new ArgumentException("Укажите товар");
            if (quantity <= 0) throw new ArgumentException("Количество должно быть больше нуля");
            if (price <= 0) throw new ArgumentException("Цена должна быть больше нуля");
            Product = product.Trim();
            Quantity = quantity;
            Price = price;
        }
    }

    public class IncomingDocument
    {
        private readonly List<DocumentLine> lines = new List<DocumentLine>();
        public IList<DocumentLine> Lines { get { return lines; } }
        public decimal Total { get { return lines.Sum(x => x.Sum); } }

        public void Add(string product, int quantity, decimal price)
        {
            lines.Add(new DocumentLine(product, quantity, price));
        }

        public void RemoveAt(int index)
        {
            lines.RemoveAt(index);
        }
    }
}
