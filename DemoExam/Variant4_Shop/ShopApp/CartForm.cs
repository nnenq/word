// Окно «Корзина»: товары, кнопки + / − / Удалить, промокод, блок «Итого» с доставкой; переход к оформлению.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace ShopApp
{
    class CartForm : Form
    {
        private readonly int _customerId;
        private readonly string _address;
        private readonly DataGridView _grid = Ui.Grid();
        private readonly TextBox _promo = new TextBox { Width = 140, CharacterCasing = CharacterCasing.Upper };
        private readonly Label _promoInfo = new Label { AutoSize = true, Margin = new Padding(8, 6, 0, 0) };
        private readonly ComboBox _delivery = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        private readonly Label _totals = new Label { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 11F), Padding = new Padding(12, 8, 0, 0) };
        private int _percent;

        public CartForm(int customerId, string address)
        {
            _customerId = customerId;
            _address = address;
            Text = "Корзина";
            Ui.Style(this);
            Size = new Size(1000, 640);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var plus = Ui.Button("+", 44);
            var minus = Ui.Button("−", 44);
            var remove = Ui.Button("Удалить", 100, false);
            var checkout = Ui.Button("Оформить заказ", 150);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { plus, minus, remove, checkout, back });

            var promoBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0) };
            var apply = Ui.Button("Применить", 110, false);
            apply.Height = 28;
            promoBar.Controls.AddRange(new Control[] { new Label { Text = "Промокод:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _promo, apply, _promoInfo,
                new Label { Text = "   Доставка:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _delivery });
            var totalsPanel = new Panel { Dock = DockStyle.Bottom, Height = 140, BackColor = Color.White };
            totalsPanel.Controls.Add(_totals);

            Controls.Add(_grid);
            Controls.Add(totalsPanel);
            Controls.Add(promoBar);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Корзина"));

            _delivery.Items.AddRange(new object[] { "самовывоз", "курьер", "почта" });
            _delivery.SelectedIndex = 0;
            _delivery.SelectedIndexChanged += delegate { ShowTotals(); };
            plus.Click += delegate { Change(1); };
            minus.Click += delegate { Change(-1); };
            remove.Click += delegate { var id = Ui.Selected(_grid, "id"); if (id != null) { Repo.RemoveFromCart((int)id); LoadData(); } };
            apply.Click += delegate { ApplyPromo(); };
            checkout.Click += delegate
            {
                if (_grid.Rows.Count == 0) { Ui.Warn("Корзина пуста — сначала добавьте товары."); return; }
                if (new CheckoutForm(_customerId, _address, _promo.Text, (string)_delivery.SelectedItem).ShowDialog(this) == DialogResult.OK) Close();
            };
            back.Click += delegate { Close(); };
            LoadData();
        }

        private void Change(int delta)
        {
            var id = Ui.Selected(_grid, "id");
            if (id == null) { Ui.Warn("Выберите товар в корзине."); return; }
            int row = _grid.CurrentRow.Index;
            try { Repo.ChangeQuantity((int)id, delta); }
            catch (Exception ex) { Ui.Error(ex); }
            LoadData();
            if (row < _grid.Rows.Count) _grid.CurrentCell = _grid.Rows[row].Cells[2];   // остаёмся на той же строке
        }

        private void ApplyPromo()
        {
            _percent = Calc.PromoPercent(_promo.Text, Repo.ActivePromoCodes());
            bool empty = _promo.Text.Trim().Length == 0;
            _promoInfo.ForeColor = _percent > 0 ? Color.ForestGreen : Color.Red;
            _promoInfo.Text = empty ? "" : _percent > 0 ? "скидка " + _percent + " %" : "промокод не найден";
            ShowTotals();
        }

        private void LoadData()
        {
            Ui.Fill(_grid, Repo.Cart(_customerId), "id", "product_id", "На складе");
            ShowTotals();
        }

        private void ShowTotals()
        {
            decimal goods = Repo.CartGoodsSum(_customerId);
            decimal discount = Calc.Discount(goods, _percent);
            decimal delivery = Calc.CalculateDelivery(goods - discount, (string)_delivery.SelectedItem, 0);
            _totals.Text = "Итого\n" +
                           "Сумма товаров:  " + goods.ToString("N2") + " руб.\n" +
                           "Скидка:  −" + discount.ToString("N2") + " руб.\n" +
                           "Доставка (" + _delivery.SelectedItem + "):  " + delivery.ToString("N2") + " руб." + ((string)_delivery.SelectedItem == "курьер" ? " (по городу)" : "") + "\n" +
                           "К оплате:  " + Calc.Total(goods, discount, delivery).ToString("N2") + " руб.";
        }
    }
}
