// Окно «Задолженности»: книги не возвращены в срок, штраф 10 руб. в день, блокировка билета после 30 дней.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace LibraryApp
{
    class DebtsForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();
        private readonly Label _total = new Label { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(10, 8, 0, 0), Font = new Font("Segoe UI", 10F, FontStyle.Bold), ForeColor = Color.Red };

        public DebtsForm()
        {
            Text = "Задолженности читателей";
            Ui.Style(this);
            Size = new Size(1100, 520);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var ret = Ui.Button("Отметить возврат", 160);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { ret, back });
            Controls.Add(_grid);
            Controls.Add(_total);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Задолженности: штраф " + Calc.FinePerDay + " руб. за день, блокировка после " + Calc.BlockAfterDays + " дней"));
            ret.Click += delegate
            {
                var id = Ui.Selected(_grid, "loan_id");
                if (id == null) { Ui.Warn("Выберите задолженность в таблице."); return; }
                if (!Ui.Ask("Отметить, что книга «" + Ui.Selected(_grid, "Книга") + "» возвращена? Штраф будет снят.")) return;
                try { Repo.ReturnBook((int)id); LoadData(); }
                catch (Exception ex) { Ui.Error(ex); }
            };
            back.Click += delegate { Close(); };
            _grid.CellFormatting += (s, e) =>
            {
                if (_grid.Columns[e.ColumnIndex].Name == "Блокировка" && (string)e.Value != "") e.CellStyle.ForeColor = Color.Red;
            };
            LoadData();
        }

        private void LoadData()
        {
            try
            {
                var t = Repo.Debts();
                Ui.Fill(_grid, t, "loan_id");
                int sum = 0;
                foreach (DataRow r in t.Rows) sum += (int)r["Штраф, руб."];
                _total.Text = "Задолженностей: " + t.Rows.Count + ", штрафов на сумму " + sum.ToString("N0") + " руб.";
            }
            catch (Exception ex) { Ui.Error(ex); }
        }
    }
}
