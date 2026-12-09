// Главное окно «Каталог товаров»: выбор клиента, фильтр по категории, добавление в корзину, переходы к корзине и заказам.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace ShopApp
{
    class MainForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();
        private readonly ComboBox _customer = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
        private readonly ComboBox _category = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
        private readonly TextBox _search = new TextBox { Width = 180 };
        private readonly NumericUpDown _qty = new NumericUpDown { Minimum = 1, Maximum = 100, Value = 1, Width = 60 };
        private readonly Button _cart = Ui.Button("Корзина", 130, false);

        public MainForm()
        {
            Text = "Каталог товаров — " + Ui.AppTitle;
            Ui.Style(this);
            Size = new Size(1200, 650);
            StartPosition = FormStartPosition.CenterScreen;

            var bar = Ui.Toolbar();
            var add = Ui.Button("В корзину", 110);
            var orders = Ui.Button("Мои заказы", 115, false);
            var tests = Ui.Button("Тестирование", 120, false);
            bar.Controls.AddRange(new Control[] { new Label { Text = "Количество:", AutoSize = true, Margin = new Padding(0, 8, 4, 0) }, _qty, add, _cart, orders, tests });

            var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0) };
            filter.Controls.AddRange(new Control[] {
                new Label { Text = "Клиент:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _customer,
                new Label { Text = "Категория:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _category,
                new Label { Text = "Поиск:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _search });
            Controls.Add(_grid);
            Controls.Add(filter);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Каталог товаров"));

            _customer.DisplayMember = "title"; _customer.ValueMember = "id"; _customer.DataSource = Repo.Customers();
            // первым пунктом — «Все категории» со значением DBNull, тогда фильтр не применяется
            var cats = Repo.Categories(); var all = cats.NewRow(); all["id"] = DBNull.Value; all["name"] = "Все категории"; cats.Rows.InsertAt(all, 0);
            _category.DisplayMember = "name"; _category.ValueMember = "id"; _category.DataSource = cats;

            _category.SelectedIndexChanged += delegate { LoadProducts(); };
            _search.TextChanged += delegate { LoadProducts(); };
            _customer.SelectedIndexChanged += delegate { UpdateCartButton(); };
            add.Click += delegate { AddToCart(); };
            _grid.CellDoubleClick += delegate { AddToCart(); };
            _cart.Click += delegate
            {
                if (CustomerId == null) return;
                new CartForm(CustomerId.Value, CustomerAddress()).ShowDialog(this);
                LoadProducts();
                UpdateCartButton();
            };
            orders.Click += delegate { if (CustomerId != null) new OrdersForm(CustomerId.Value).ShowDialog(this); };
            tests.Click += delegate { new TestsForm().ShowDialog(this); };
            LoadProducts();
            UpdateCartButton();
        }

        private int? CustomerId { get { return _customer.SelectedValue is int ? (int?)_customer.SelectedValue : null; } }

        private string CustomerAddress()
        {
            var row = _customer.SelectedItem as DataRowView;
            return row == null || row["address"] == DBNull.Value ? "" : (string)row["address"];
        }

        private void LoadProducts()
        {
            try { Ui.Fill(_grid, Repo.Products(_category.SelectedValue, _search.Text), "id"); }
            catch (Exception ex) { Ui.Error(ex); }
        }

        private void UpdateCartButton() { if (CustomerId != null) _cart.Text = "Корзина (" + Repo.CartCount(CustomerId.Value) + ")"; }

        private void AddToCart()
        {
            var id = Ui.Selected(_grid, "id");
            if (id == null || CustomerId == null) { Ui.Warn("Выберите клиента и товар."); return; }
            try
            {
                Repo.AddToCart(CustomerId.Value, (int)id, (int)_qty.Value);
                UpdateCartButton();
            }
            catch (Exception ex) { Ui.Error(ex); }
        }
    }
}
