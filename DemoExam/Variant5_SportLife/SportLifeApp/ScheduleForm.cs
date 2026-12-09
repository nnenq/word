// Окно «Расписание занятий»: календарь, фильтр по типу, цветовая маркировка (зелёный — есть места, красный — укомплектована),
// запись клиента с проверкой абонемента и мест, отмена не позднее чем за 2 часа.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace SportLifeApp
{
    class ScheduleForm : Form
    {
        private readonly MonthCalendar _calendar = new MonthCalendar { MaxSelectionCount = 1, Dock = DockStyle.Left };
        private readonly DataGridView _grid = Ui.Grid();
        private readonly ComboBox _type = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        private readonly ComboBox _client = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        private readonly CheckBox _week = new CheckBox { Text = "на 7 дней", AutoSize = true, Margin = new Padding(8, 6, 0, 0) };

        public ScheduleForm()
        {
            Text = "Расписание занятий";
            Ui.Style(this);
            Size = new Size(1250, 620);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var book = Ui.Button("Записаться", 115);
            var cancel = Ui.Button("Отменить запись", 150, false);
            var add = Ui.Button("Новое занятие", 135, false);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { book, cancel, add, back });
            var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0) };
            filter.Controls.AddRange(new Control[] {
                new Label { Text = "Клиент:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _client,
                new Label { Text = "Тип:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _type, _week,
                new Label { Text = "   ■ есть места", ForeColor = Color.ForestGreen, AutoSize = true, Margin = new Padding(8, 6, 0, 0) },
                new Label { Text = "■ группа укомплектована", ForeColor = Color.Firebrick, AutoSize = true, Margin = new Padding(8, 6, 0, 0) } });
            Controls.Add(_grid);
            Controls.Add(_calendar);
            Controls.Add(filter);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Расписание занятий"));

            _client.DisplayMember = "full_name"; _client.ValueMember = "client_id"; _client.DataSource = Repo.ClientNames();
            _type.Items.AddRange(new object[] { "Все", "Групповое", "Индивидуальное" });
            _type.SelectedIndex = 0;
            // дни, в которые есть занятия, выделяются жирным в календаре
            _calendar.BoldedDates = Repo.WorkoutDates(DateTime.Today.AddDays(-40), DateTime.Today.AddDays(60));
            _calendar.DateSelected += delegate { LoadData(); };
            _type.SelectedIndexChanged += delegate { LoadData(); };
            _week.CheckedChanged += delegate { LoadData(); };
            book.Click += delegate { Do(true); };
            cancel.Click += delegate { Do(false); };
            add.Click += delegate { AddWorkout(); };
            back.Click += delegate { Close(); };
            _grid.RowPrePaint += (s, e) =>
            {
                var row = _grid.Rows[e.RowIndex];
                bool full = (string)row.Cells["Свободно"].Value == "укомплектована";
                row.DefaultCellStyle.BackColor = full ? Color.FromArgb(253, 226, 226) : Color.FromArgb(222, 247, 229);
                row.DefaultCellStyle.ForeColor = full ? Color.Firebrick : Color.DarkGreen;
            };
            LoadData();
        }

        private void LoadData()
        {
            try { Ui.Fill(_grid, Repo.Workouts(_calendar.SelectionStart, _week.Checked ? 7 : 1, _type.SelectedIndex <= 0 ? null : (string)_type.SelectedItem), "workout_id"); }
            catch (Exception ex) { Ui.Error(ex); }
        }

        private void Do(bool book)
        {
            var id = Ui.Selected(_grid, "workout_id");
            if (id == null || _client.SelectedValue == null) { Ui.Warn("Выберите клиента и занятие."); return; }
            try
            {
                if (book) Repo.Book((int)_client.SelectedValue, (int)id);
                else Repo.CancelBooking((int)_client.SelectedValue, (int)id);
                Ui.Info(book ? "Клиент записан. За 1 час до занятия придёт напоминание." : "Запись отменена.");
                LoadData();
            }
            catch (Exception ex) { Ui.Error(ex); }
        }

        private void AddWorkout()
        {
            var f = new FieldForm("Новое занятие");
            f.AddCombo("trainer", "Тренер", Repo.TrainerNames(), "trainer_id", "title", null);
            f.AddText("name", "Название", null, true, 100);
            f.AddList("type", "Тип", new[] { "Групповое", "Индивидуальное" }, null);
            f.AddDateTime("at", "Начало", _calendar.SelectionStart.Date.AddHours(18));
            f.AddNumber("duration", "Длительность, мин", 60m, 15, 240, 0);
            f.AddNumber("max", "Мест", 10m, 1, 50, 0);
            f.ExtraCheck = form =>
            {
                if ((DateTime)form["at"] <= DateTime.Now) return "Занятие можно поставить только на будущее время.";
                if ((string)form["type"] == "Индивидуальное" && Convert.ToInt32(form["max"]) != 1) return "У индивидуального занятия 1 место.";
                return null;
            };
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    Repo.AddWorkout((int)f["trainer"], (string)f["name"], (string)f["type"], (DateTime)f["at"], Convert.ToInt32(f["duration"]), Convert.ToInt32(f["max"]));
                    _calendar.BoldedDates = Repo.WorkoutDates(DateTime.Today.AddDays(-40), DateTime.Today.AddDays(60));
                    LoadData();
                    return;
                }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
