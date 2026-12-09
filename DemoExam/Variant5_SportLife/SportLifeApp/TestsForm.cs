// Окно тестирования: запускает проверки расчётных функций и работы с базой, показывает результат таблицей.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace SportLifeApp
{
    class TestsForm : Form
    {
        public TestsForm()
        {
            Text = "Тестирование модуля";
            Ui.Style(this);
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(900, 560);
            var grid = Ui.Grid();
            var table = new DataTable();
            table.Columns.Add("№", typeof(int));
            table.Columns.Add("Проверка");
            table.Columns.Add("Ожидается");
            table.Columns.Add("Получено");
            table.Columns.Add("Результат");
            int passed = 0, n = 0;
            foreach (var t in Tests.RunAll())
            {
                n++;
                if (t.Ok) passed++;
                table.Rows.Add(n, t.Name, t.Expected, t.Actual, t.Ok ? "Пройден" : "ОШИБКА");
            }
            grid.DataSource = table;
            grid.CellFormatting += (s, e) =>
            {
                if (grid.Columns[e.ColumnIndex].Name == "Результат")
                    e.CellStyle.ForeColor = (string)e.Value == "Пройден" ? Color.ForestGreen : Color.Red;
            };
            Controls.Add(grid);
            Controls.Add(Ui.Header("Тестирование: пройдено " + passed + " из " + n));
        }
    }
}
