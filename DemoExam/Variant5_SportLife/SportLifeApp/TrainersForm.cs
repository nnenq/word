// Окно «Тренеры»: список, добавление и редактирование (специализация из списка, график работы в формате JSON).
using System;
using System.Data;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SportLifeApp
{
    class TrainersForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();

        public TrainersForm()
        {
            Text = "Тренеры";
            Ui.Style(this);
            Size = new Size(1100, 480);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var add = Ui.Button("Добавить", 100);
            var edit = Ui.Button("Редактировать", 130, false);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { add, edit, back });
            Controls.Add(_grid);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Тренеры"));
            add.Click += delegate { Edit(null); };
            edit.Click += delegate { var id = Ui.Selected(_grid, "trainer_id"); if (id == null) Ui.Warn("Выберите тренера."); else Edit((int)id); };
            back.Click += delegate { Close(); };
            LoadData();
        }

        private void LoadData() { Ui.Fill(_grid, Repo.Trainers(), "trainer_id"); }

        private void Edit(int? id)
        {
            DataRow t = id == null ? null : Repo.Trainer(id.Value);
            var f = new FieldForm(id == null ? "Новый тренер" : "Редактирование тренера");
            f.AddText("name", "ФИО", t == null ? null : t["full_name"], true);
            f.AddPhone("phone", "Телефон", t == null ? null : t["phone"], true);
            f.AddList("spec", "Специализация", new[] { "Йога", "Силовые", "Кардио", "Бокс" }, t == null ? null : (string)t["specialization"]);
            f.AddText("schedule", "График (JSON)", t == null ? "{\"Пн\":\"09:00-18:00\"}" : t["work_schedule"], true, 1000);
            // простая проверка JSON вида {"День":"ЧЧ:ММ-ЧЧ:ММ", ...}
            f.ExtraCheck = form => Regex.IsMatch((string)form["schedule"], "^\\{\\s*\"[А-Яа-я]{2}\"\\s*:\\s*\"\\d{2}:\\d{2}-\\d{2}:\\d{2}\"(\\s*,\\s*\"[А-Яа-я]{2}\"\\s*:\\s*\"\\d{2}:\\d{2}-\\d{2}:\\d{2}\")*\\s*\\}$")
                ? null : "График в формате JSON: {\"Пн\":\"09:00-18:00\",\"Ср\":\"10:00-16:00\"}";
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try { Repo.SaveTrainer(id, (string)f["name"], (string)f["phone"], (string)f["spec"], (string)f["schedule"]); LoadData(); return; }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
