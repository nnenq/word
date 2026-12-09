// Окно «Личный кабинет клиента»: статус с иконкой, прогресс до следующего уровня, история посещений, результаты, напоминания.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace SportLifeApp
{
    class CabinetForm : Form
    {
        private readonly int _clientId;
        private readonly DataGridView _visits = Ui.Grid();
        private readonly DataGridView _results = Ui.Grid();
        private readonly DataGridView _notes = Ui.Grid();

        public CabinetForm(int clientId)
        {
            _clientId = clientId;
            DataRow c = Repo.Client(clientId);
            int visits = Repo.Visits30(clientId);
            string status = Calc.Status(visits);
            Text = "Личный кабинет клиента";
            Ui.Style(this);
            Size = new Size(1050, 700);
            StartPosition = FormStartPosition.CenterParent;

            var top = new Panel { Dock = DockStyle.Top, Height = 120, BackColor = Color.White, Padding = new Padding(12) };
            top.Controls.Add(new Label { Text = Calc.Icon(status) + " " + status, Location = new Point(14, 10), AutoSize = true, Font = new Font("Segoe UI Emoji", 20F, FontStyle.Bold), ForeColor = Ui.Accent });
            top.Controls.Add(new Label { Text = "Посещений за последние 30 дней: " + visits, Location = new Point(16, 58), AutoSize = true });
            var bar = new ProgressBar { Location = new Point(16, 84), Size = new Size(360, 22), Value = Calc.ProgressPercent(visits) };
            top.Controls.Add(bar);
            top.Controls.Add(new Label { Text = Calc.ProgressText(visits), Location = new Point(390, 84), AutoSize = true, Font = new Font("Segoe UI Emoji", 10F) });

            var tabs = new TabControl { Dock = DockStyle.Fill };
            var t1 = new TabPage("История посещений"); t1.Controls.Add(_visits);
            var t2 = new TabPage("Результаты и прогресс"); t2.Controls.Add(_results);
            var t3 = new TabPage("Напоминания"); t3.Controls.Add(_notes);
            tabs.TabPages.AddRange(new[] { t1, t2, t3 });

            var tools = Ui.Toolbar();
            var addResult = Ui.Button("Добавить результат", 170);
            var back = Ui.Button("Назад", 90, false);
            tools.Controls.AddRange(new Control[] { addResult, back });

            Controls.Add(tabs);
            Controls.Add(tools);
            Controls.Add(top);
            Controls.Add(Ui.Header("Личный кабинет: " + c["full_name"]));
            addResult.Click += delegate { AddResult(); };
            back.Click += delegate { Close(); };
            _visits.CellFormatting += (s, e) =>
            {
                if (_visits.Columns[e.ColumnIndex].Name == "Статус")
                    e.CellStyle.ForeColor = (string)e.Value == "Посещено" ? Color.ForestGreen : (string)e.Value == "Отменено" ? Color.Gray : Ui.Accent;
            };
            LoadData();
        }

        private void LoadData()
        {
            Ui.Fill(_visits, Repo.VisitHistory(_clientId), "visit_id");
            Ui.Fill(_results, Repo.Results(_clientId));
            Ui.Fill(_notes, Repo.ClientNotifications(_clientId));
        }

        private void AddResult()
        {
            var f = new FieldForm("Результат тренировок");
            f.AddDate("date", "Дата замера", DateTime.Today);
            f.AddNumber("weight", "Вес, кг", 70m, 20, 300, 1);
            f.AddText("text", "Достижение / оценка", null, true, 200);
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try { Repo.AddResult(_clientId, (DateTime)f["date"], (decimal)f["weight"], (string)f["text"]); LoadData(); return; }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
