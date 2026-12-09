// Окно «Инвентарь»: оборудование, обслуживание и поломки, история, уведомления менеджеру и отчёты.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace SportLifeApp
{
    class EquipmentForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();

        public EquipmentForm()
        {
            Text = "Учёт инвентаря";
            Ui.Style(this);
            Size = new Size(1250, 600);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var add = Ui.Button("Добавить", 100);
            var service = Ui.Button("Обслуживание", 130, false);
            var broken = Ui.Button("Поломка", 95, false);
            var writeOff = Ui.Button("Списать", 90, false);
            var history = Ui.Button("История", 95, false);
            var repair = Ui.Button("Требуют ремонта", 150, false);
            var stats = Ui.Button("Частота поломок", 150, false);
            var notes = Ui.Button("Уведомления", 120, false);
            var back = Ui.Button("Назад", 80, false);
            bar.Controls.AddRange(new Control[] { add, service, broken, writeOff, history, repair, stats, notes, back });
            Controls.Add(_grid);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Учёт инвентаря"));

            add.Click += delegate { AddEquipment(); };
            service.Click += delegate { Maintenance("Плановое"); };
            broken.Click += delegate { Maintenance("Поломка"); };
            writeOff.Click += delegate
            {
                var id = Ui.Selected(_grid, "equipment_id");
                if (id == null) { Ui.Warn("Выберите оборудование."); return; }
                if (Ui.Ask("Списать «" + Ui.Selected(_grid, "Оборудование") + "»?")) { Repo.WriteOff((int)id); LoadData(); }
            };
            history.Click += delegate
            {
                var id = Ui.Selected(_grid, "equipment_id");
                if (id == null) { Ui.Warn("Выберите оборудование."); return; }
                Report("История обслуживания: " + Ui.Selected(_grid, "Оборудование"), Repo.MaintenanceHistory((int)id));
            };
            repair.Click += delegate { Report("Оборудование, требующее ремонта", Repo.NeedsRepair()); };
            stats.Click += delegate { Report("Статистика по частоте поломок", Repo.BreakdownStats()); };
            notes.Click += delegate { Repo.MaintenanceNotices(); Report("Уведомления менеджеру (за " + Calc.MaintenanceNoticeDays + " дня до ТО)", Repo.ManagerNotifications()); };
            back.Click += delegate { Close(); };
            // цвета: списано — серым, неисправно — красным, ТО скоро — оранжевым
            _grid.RowPrePaint += (s, e) =>
            {
                var row = _grid.Rows[e.RowIndex];
                string status = (string)row.Cells["Статус"].Value;
                int days = Convert.ToInt32(row.Cells["Дней до ТО"].Value);
                row.DefaultCellStyle.ForeColor = status == "Списан" ? Color.Gray : status == "На обслуживании" || days < 0 ? Color.Firebrick
                                               : days <= Calc.MaintenanceNoticeDays ? Color.DarkOrange : Color.Black;
            };
            LoadData();
        }

        private void LoadData() { Ui.Fill(_grid, Repo.Equipment(), "equipment_id"); }

        private void Report(string title, System.Data.DataTable data)
        {
            var f = new Form { Text = title, Size = new Size(900, 420), StartPosition = FormStartPosition.CenterParent };
            Ui.Style(f);
            var g = Ui.Grid();
            Ui.Fill(g, data);
            f.Controls.Add(g);
            f.Controls.Add(Ui.Header(title));
            f.ShowDialog(this);
        }

        private void AddEquipment()
        {
            var f = new FieldForm("Новое оборудование");
            f.AddText("name", "Название", null, true, 100);
            f.AddList("location", "Зал / зона", new[] { "Кардио-зона", "Тренажёрный зал", "Зал единоборств", "Зал йоги" }, null);
            f.AddDate("bought", "Дата покупки", DateTime.Today);
            f.AddDate("next", "Следующее ТО", DateTime.Today.AddMonths(3));
            f.ExtraCheck = form =>
            {
                if ((DateTime)form["bought"] > DateTime.Today) return "Дата покупки не может быть в будущем.";
                if ((DateTime)form["next"] < (DateTime)form["bought"]) return "Дата ТО не может быть раньше даты покупки.";
                return null;
            };
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try { Repo.AddEquipment((string)f["name"], (string)f["location"], (DateTime)f["bought"], (DateTime)f["next"]); LoadData(); return; }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }

        private void Maintenance(string kind)
        {
            var id = Ui.Selected(_grid, "equipment_id");
            if (id == null) { Ui.Warn("Выберите оборудование."); return; }
            if ((string)Ui.Selected(_grid, "Статус") == "Списан") { Ui.Warn("Оборудование списано."); return; }
            var f = new FieldForm(kind == "Поломка" ? "Регистрация поломки" : "Обслуживание / ремонт");
            if (kind != "Поломка") f.AddList("kind", "Вид работ", new[] { "Плановое", "Ремонт" }, null);
            f.AddText("comment", "Комментарий", null, true, 300);
            if (kind != "Поломка") f.AddNumber("next", "Следующее ТО через, дней", 90m, 1, 365, 0);
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    Repo.AddMaintenance((int)id, kind == "Поломка" ? kind : (string)f["kind"], (string)f["comment"], kind == "Поломка" ? 0 : Convert.ToInt32(f["next"]));
                    LoadData();
                    return;
                }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
