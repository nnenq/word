// Главное окно — админ-панель «Клиенты»: фильтр по статусу, экспорт в CSV и переходы ко всем модулям.
// При запуске выполняются ежедневные задачи: обновление статусов, уведомления об обслуживании и напоминания.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace SportLifeApp
{
    class MainForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();
        private readonly ComboBox _status = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        private readonly TextBox _search = new TextBox { Width = 200 };
        private readonly Timer _timer = new Timer { Interval = 60000 };

        public MainForm()
        {
            Text = "Админ-панель — " + Ui.AppTitle;
            Ui.Style(this);
            Size = new Size(1250, 660);
            StartPosition = FormStartPosition.CenterScreen;

            var bar = Ui.Toolbar();
            var add = Ui.Button("Добавить", 100);
            var edit = Ui.Button("Редактировать", 130, false);
            var cabinet = Ui.Button("Личный кабинет", 140, false);
            var trainers = Ui.Button("Тренеры", 95, false);
            var schedule = Ui.Button("Расписание", 115, false);
            var equipment = Ui.Button("Инвентарь", 110, false);
            var export = Ui.Button("Экспорт CSV", 120, false);
            var tests = Ui.Button("Тестирование", 120, false);
            bar.Controls.AddRange(new Control[] { add, edit, cabinet, trainers, schedule, equipment, export, tests });

            var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0) };
            filter.Controls.AddRange(new Control[] {
                new Label { Text = "Статус:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _status,
                new Label { Text = "Поиск (ФИО, телефон):", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _search });
            Controls.Add(_grid);
            Controls.Add(filter);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Клиенты фитнес-центра"));

            _status.Items.AddRange(new object[] { "Все", "🌱 Новичок", "🔥 Активный", "🏆 Профи" });
            _status.SelectedIndex = 0;
            _status.SelectedIndexChanged += delegate { LoadClients(); };
            _search.TextChanged += delegate { LoadClients(); };
            add.Click += delegate { EditClient(null); };
            edit.Click += delegate { var id = Ui.Selected(_grid, "client_id"); if (id == null) Ui.Warn("Выберите клиента."); else EditClient((int)id); };
            cabinet.Click += delegate { var id = Ui.Selected(_grid, "client_id"); if (id == null) Ui.Warn("Выберите клиента."); else { new CabinetForm((int)id).ShowDialog(this); LoadClients(); } };
            _grid.CellDoubleClick += delegate { var id = Ui.Selected(_grid, "client_id"); if (id != null) { new CabinetForm((int)id).ShowDialog(this); LoadClients(); } };
            trainers.Click += delegate { new TrainersForm().ShowDialog(this); };
            schedule.Click += delegate { new ScheduleForm().ShowDialog(this); LoadClients(); };
            equipment.Click += delegate { new EquipmentForm().ShowDialog(this); };
            export.Click += delegate { Export(); };
            tests.Click += delegate { new TestsForm().ShowDialog(this); LoadClients(); };

            // ежедневные задачи при запуске и проверка напоминаний раз в минуту
            try { Repo.DailyJobs(); } catch (Exception ex) { Ui.Error(ex); }
            _timer.Tick += delegate { try { Repo.Reminders(); } catch { } };
            _timer.Start();
            LoadClients();
        }

        private string StatusFilter { get { return _status.SelectedIndex <= 0 ? null : ((string)_status.SelectedItem).Substring(((string)_status.SelectedItem).IndexOf(' ') + 1); } }

        private void LoadClients()
        {
            try { Ui.Fill(_grid, Repo.Clients(StatusFilter, _search.Text), "client_id"); }
            catch (Exception ex) { Ui.Error(ex); }
        }

        private void Export()
        {
            using (var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "clients_" + DateTime.Today.ToString("yyyy-MM-dd") + ".csv" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try { Repo.ExportCsv((DataTable)_grid.DataSource, dlg.FileName); Ui.Info("Отчёт сохранён: " + dlg.FileName); }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }

        private void EditClient(int? id)
        {
            DataRow c = id == null ? null : Repo.Client(id.Value);
            var f = new FieldForm(id == null ? "Новый клиент" : "Редактирование клиента");
            f.AddText("name", "ФИО", c == null ? null : c["full_name"], true);
            f.AddPhone("phone", "Телефон", c == null ? null : c["phone"], true);
            f.AddEmail("email", "Email", c == null ? null : c["email"], true);
            f.AddMaskedDate("birth", "Дата рождения", c == null ? null : c["birth_date"], true);
            f.AddList("gender", "Пол", new[] { "М", "Ж" }, c == null ? null : (string)c["gender"]);
            f.ExtraCheck = form => form.DateOf("birth").Value > DateTime.Today.AddYears(-12) ? "Клиенту должно быть не меньше 12 лет." : null;
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    Repo.SaveClient(id, (string)f["name"], (string)f["phone"], (string)f["email"], f.DateOf("birth").Value, (string)f["gender"]);
                    LoadClients();
                    return;
                }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
