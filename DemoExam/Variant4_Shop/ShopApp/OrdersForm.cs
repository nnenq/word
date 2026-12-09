// Окно «Мои заказы»: история заказов клиента со статусами, состав заказа, оплата (имитация), уведомления.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace ShopApp
{
    class OrdersForm : Form
    {
        private readonly int _customerId;
        private readonly DataGridView _grid = Ui.Grid();
        private readonly DataGridView _items = Ui.Grid();

        public OrdersForm(int customerId)
        {
            _customerId = customerId;
            Text = "История заказов";
            Ui.Style(this);
            Size = new Size(1150, 620);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var pay = Ui.Button("Оплатить", 110);
            var status = Ui.Button("Изменить статус", 150, false);
            var mail = Ui.Button("Уведомления", 125, false);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { pay, status, mail, back });
            _items.Dock = DockStyle.Bottom;
            _items.Height = 170;
            Controls.Add(_grid);
            Controls.Add(new Label { Text = "Состав выбранного заказа", Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(10, 8, 0, 0), Font = new Font("Segoe UI", 10F, FontStyle.Bold) });
            Controls.Add(_items);
            Controls.Add(bar);
            Controls.Add(Ui.Header("История заказов"));

            _grid.SelectionChanged += delegate { var id = Ui.Selected(_grid, "№ заказа"); if (id != null) Ui.Fill(_items, Repo.OrderItems((int)id)); };
            pay.Click += delegate { Pay(); };
            status.Click += delegate { ChangeStatus(); };
            mail.Click += delegate
            {
                var f = new Form { Text = "Email-уведомления", Size = new Size(950, 400), StartPosition = FormStartPosition.CenterParent };
                Ui.Style(f);
                var g = Ui.Grid();
                Ui.Fill(g, Repo.Notifications(_customerId));
                f.Controls.Add(g);
                f.Controls.Add(Ui.Header("Email-уведомления клиенту"));
                f.ShowDialog(this);
            };
            back.Click += delegate { Close(); };
            _grid.CellFormatting += (s, e) =>
            {
                if (_grid.Columns[e.ColumnIndex].Name == "Статус")
                    e.CellStyle.ForeColor = (string)e.Value == "доставлен" ? Color.ForestGreen : (string)e.Value == "в обработке" ? Color.DarkOrange : Ui.Accent;
            };
            LoadData();
        }

        private void LoadData() { Ui.Fill(_grid, Repo.Orders(_customerId)); }

        // имитация платёжной системы: кнопка «Оплатить» → страница успешной оплаты
        private void Pay()
        {
            var id = Ui.Selected(_grid, "№ заказа");
            if (id == null) { Ui.Warn("Выберите заказ."); return; }
            try
            {
                Repo.Pay((int)id);
                var f = new Form { Text = "Оплата", Size = new Size(460, 260), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false };
                Ui.Style(f);
                f.Controls.Add(new Label { Text = "✔ Оплата прошла успешно", Location = new Point(20, 25), AutoSize = true, Font = Ui.TitleFont, ForeColor = Color.ForestGreen });
                f.Controls.Add(new Label { Text = "Заказ № " + id + "\nСумма: " + Convert.ToDecimal(Ui.Selected(_grid, "Итого, руб.")).ToString("N2") + " руб.\nСтатус заказа: оплачен", Location = new Point(22, 75), AutoSize = true });
                var ok = Ui.Button("Готово", 110);
                ok.Location = new Point(310, 165);
                ok.Click += delegate { f.Close(); };
                f.Controls.Add(ok);
                f.ShowDialog(this);
                LoadData();
            }
            catch (Exception ex) { Ui.Error(ex); }
        }

        private void ChangeStatus()
        {
            var id = Ui.Selected(_grid, "№ заказа");
            if (id == null) { Ui.Warn("Выберите заказ."); return; }
            var f = new FieldForm("Статус заказа № " + id);
            f.AddList("status", "Статус", new[] { "оформлен", "оплачен", "в пути", "доставлен" }, Repo.OrderStatus((int)id));
            if (f.ShowDialog(this) != DialogResult.OK) return;
            try { Repo.SetStatus((int)id, (string)f["status"]); LoadData(); }
            catch (Exception ex) { Ui.Error(ex); }
        }
    }
}
