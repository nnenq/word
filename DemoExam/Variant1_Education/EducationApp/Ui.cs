// Единый стиль интерфейса: шрифт, цвета, кнопки и таблицы одинаковые во всех окнах программы.
using System;
using System.Data;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace EducationApp
{
    static class Ui
    {
        public const string AppTitle = "Образовательное учреждение";
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color Back = Color.FromArgb(246, 248, 252);
        public static readonly Font MainFont = new Font("Segoe UI", 10F);
        public static readonly Font TitleFont = new Font("Segoe UI", 14F, FontStyle.Bold);

        public static void Style(Form f)
        {
            f.Font = MainFont;
            f.BackColor = Back;
        }

        /// <summary>Кнопка в общем стиле. main = true — основная (цветная), false — обычная.</summary>
        public static Button Button(string text, int width, bool main = true)
        {
            var b = new Button { Text = text, Width = width, Height = 34, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 8, 0) };
            b.FlatAppearance.BorderColor = Accent;
            b.BackColor = main ? Accent : Color.White;
            b.ForeColor = main ? Color.White : Accent;
            return b;
        }

        /// <summary>Таблица в общем стиле: только чтение, выделение строки целиком.</summary>
        public static DataGridView Grid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None,
                EnableHeadersVisualStyles = false, ColumnHeadersHeight = 34
            };
            g.ColumnHeadersDefaultCellStyle.BackColor = Accent;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            g.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(220, 230, 250);
            g.DefaultCellStyle.SelectionForeColor = Color.Black;
            g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 249, 252);
            return g;
        }

        /// <summary>Загрузить таблицу в DataGridView и спрятать служебные столбцы (Id).</summary>
        public static void Fill(DataGridView g, DataTable t, params string[] hidden)
        {
            g.DataSource = t;
            foreach (string h in hidden)
                if (g.Columns.Contains(h)) g.Columns[h].Visible = false;
        }

        /// <summary>Значение столбца выбранной строки или null, если ничего не выбрано.</summary>
        public static object Selected(DataGridView g, string column)
        {
            if (g.CurrentRow == null) return null;
            var row = g.CurrentRow.DataBoundItem as DataRowView;
            return row == null ? null : row[column];
        }

        /// <summary>Панель с кнопками сверху окна.</summary>
        public static FlowLayoutPanel Toolbar()
        {
            return new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8, 7, 8, 0), BackColor = Color.White };
        }

        /// <summary>Заголовок окна крупным шрифтом.</summary>
        public static Label Header(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Top, Height = 44, Font = TitleFont, ForeColor = Accent, Padding = new Padding(10, 8, 0, 0) };
        }

        public static void Info(string text) { MessageBox.Show(text, "Готово", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        public static void Warn(string text) { MessageBox.Show(text, "Проверка данных", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        public static void Error(Exception ex) { MessageBox.Show(Db.ErrorText(ex), "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        public static bool Ask(string text) { return MessageBox.Show(text, "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; }

        // ---- Проверки ввода ----
        public static bool IsEmail(string s) { return Regex.IsMatch(s ?? "", @"^[^@\s]+@[^@\s]+\.[^@\s]+$"); }
        public static bool IsPhone(string s) { return Regex.Replace(s ?? "", @"\D", "").Length == 11; }
    }
}
