using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClothesShop
{
    // Модуль интерфейса: использует модуль расчета IncomingDocument (интеграция)
    public class MainForm : Form
    {
        private readonly IncomingDocument document = new IncomingDocument();
        private readonly TextBox product = new TextBox { Width = 200 };
        private readonly NumericUpDown quantity = new NumericUpDown { Minimum = 1, Maximum = 10000, Width = 80 };
        private readonly NumericUpDown price = new NumericUpDown { Minimum = 1, Maximum = 1000000, DecimalPlaces = 2, Width = 100 };
        private readonly DataGridView grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
        private readonly Label total = new Label { Dock = DockStyle.Bottom, Height = 34, TextAlign = ContentAlignment.MiddleRight,
            Font = new Font("Segoe UI", 12, FontStyle.Bold) };

        public MainForm()
        {
            Text = "Магазин одежды - приходная накладная";
            Size = new Size(720, 460);

            var panel = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            var add = new Button { Text = "Добавить", AutoSize = true };
            var remove = new Button { Text = "Удалить строку", AutoSize = true };
            add.Click += AddClick;
            remove.Click += RemoveClick;
            var save = new Button { Text = "Сохранить в БД", AutoSize = true };
            save.Click += SaveClick;
            panel.Controls.AddRange(new Control[] { Caption("Товар"), product, Caption("Кол-во"), quantity, Caption("Цена"), price, add, remove, save });

            grid.Columns.Add("product", "Товар");
            grid.Columns.Add("quantity", "Количество");
            grid.Columns.Add("price", "Цена");
            grid.Columns.Add("sum", "Сумма");

            Controls.Add(grid);
            Controls.Add(panel);
            Controls.Add(total);
            ShowData();
        }

        private static Label Caption(string text)
        {
            return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 8, 0, 0) };
        }

        private void AddClick(object sender, EventArgs e)
        {
            try
            {
                document.Add(product.Text, (int)quantity.Value, price.Value);
                product.Clear();
                ShowData();
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(ex.Message, "Ошибка");
            }
        }

        private void RemoveClick(object sender, EventArgs e)
        {
            if (grid.CurrentRow == null) return;
            document.RemoveAt(grid.CurrentRow.Index);
            ShowData();
        }

        private void SaveClick(object sender, EventArgs e)
        {
            try
            {
                Database.Create();
                int id = Database.Save(document);
                MessageBox.Show("Накладная №" + id + " сохранена в базе ClothesShop", "Готово");
                document.Lines.Clear();
                ShowData();
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(ex.Message, "Ошибка");
            }
            catch (System.Data.SqlClient.SqlException ex)
            {
                MessageBox.Show("Ошибка базы данных: " + ex.Message, "Ошибка");
            }
        }

        // Автоматический пересчет после каждого изменения документа
        private void ShowData()
        {
            grid.Rows.Clear();
            foreach (var line in document.Lines)
                grid.Rows.Add(line.Product, line.Quantity, line.Price.ToString("N2"), line.Sum.ToString("N2"));
            total.Text = "Итого по документу: " + document.Total.ToString("N2") + " руб.  ";
        }
    }
}
