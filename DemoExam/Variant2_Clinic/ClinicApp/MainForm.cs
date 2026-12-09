// Главное окно «Список пациентов»: поиск, скидка постоянного пациента и переходы ко всем модулям системы.
using System;
using System.Data;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ClinicApp
{
    class MainForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();
        private readonly TextBox _search = new TextBox { Width = 240 };

        public MainForm()
        {
            Text = "Список пациентов — " + Ui.AppTitle;
            Ui.Style(this);
            Size = new Size(1250, 680);
            StartPosition = FormStartPosition.CenterScreen;

            var bar = Ui.Toolbar();
            var add = Ui.Button("Добавить", 100);
            var edit = Ui.Button("Редактировать", 130, false);
            var history = Ui.Button("История приёмов", 150, false);
            var doctors = Ui.Button("Врачи", 80, false);
            var supplies = Ui.Button("Поставки лекарств", 160, false);
            var calc = Ui.Button("Расчёт лекарств", 140, false);
            var tests = Ui.Button("Тестирование", 120, false);
            bar.Controls.AddRange(new Control[] { add, edit, history, doctors, supplies, calc, tests });

            var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0) };
            filter.Controls.Add(new Label { Text = "Поиск по ФИО или полису:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            filter.Controls.Add(_search);

            Controls.Add(_grid);
            Controls.Add(filter);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Список пациентов"));

            _search.TextChanged += delegate { LoadPatients(); };
            add.Click += delegate { EditPatient(null); };
            edit.Click += delegate { var id = Ui.Selected(_grid, "PatientId"); if (id == null) Ui.Warn("Выберите пациента в списке."); else EditPatient((int)id); };
            _grid.CellDoubleClick += delegate { var id = Ui.Selected(_grid, "PatientId"); if (id != null) EditPatient((int)id); };
            history.Click += delegate
            {
                var id = Ui.Selected(_grid, "PatientId");
                if (id == null) { Ui.Warn("Выберите пациента в списке."); return; }
                new HistoryForm((int)id, (string)Ui.Selected(_grid, "ФИО")).ShowDialog(this);
                LoadPatients();   // после новых приёмов могла измениться скидка
            };
            doctors.Click += delegate
            {
                var f = new Form { Text = "Список врачей", Size = new Size(950, 420), StartPosition = FormStartPosition.CenterParent };
                Ui.Style(f);
                var g = Ui.Grid();
                Ui.Fill(g, Repo.Doctors(), "DoctorId");
                f.Controls.Add(g);
                f.Controls.Add(Ui.Header("Список врачей"));
                f.ShowDialog(this);
            };
            supplies.Click += delegate { new SuppliesForm().ShowDialog(this); };
            calc.Click += delegate { new MedicineCalcForm().ShowDialog(this); };
            tests.Click += delegate { new TestsForm().ShowDialog(this); };
            _grid.CellFormatting += (s, e) =>
            {
                if (_grid.Columns[e.ColumnIndex].Name == "Скидка, %" && e.Value is int && (int)e.Value > 0)
                    e.CellStyle.ForeColor = Color.ForestGreen;
            };
            LoadPatients();
        }

        private void LoadPatients()
        {
            try { Ui.Fill(_grid, Repo.Patients(_search.Text), "PatientId"); }
            catch (Exception ex) { Ui.Error(ex); }
        }

        private void EditPatient(int? id)
        {
            DataRow p = id == null ? null : Repo.Patient(id.Value);
            var f = new FieldForm(id == null ? "Добавление пациента" : "Редактирование пациента");
            f.AddText("name", "ФИО", p == null ? null : p["FullName"], true);
            f.AddMaskedDate("birth", "Дата рождения", p == null ? null : p["BirthDate"], true);
            f.AddList("gender", "Пол", new[] { "М", "Ж" }, p == null ? null : (string)p["Gender"]);
            f.AddMasked("policy", "Номер полиса", p == null ? null : p["PolicyNumber"], "0000 0000 0000 0000", true);
            f.AddText("address", "Адрес", p == null ? null : p["Address"], true, 200);
            f.AddPhone("phone", "Телефон", p == null ? null : p["Phone"], true);
            f.AddEmail("email", "Email", p == null ? null : p["Email"], false);
            f.ExtraCheck = form =>
            {
                if (!Regex.IsMatch((string)form["name"], @"^[А-Яа-яЁё\- ]{5,}$")) return "ФИО: только русские буквы, пробел и дефис.";
                DateTime birth = form.DateOf("birth").Value;
                if (birth < DateTime.Today.AddYears(-120)) return "Проверьте дату рождения: пациенту больше 120 лет.";
                return null;
            };
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    Repo.SavePatient(id, (string)f["name"], f.DateOf("birth").Value, (string)f["gender"], (string)f["policy"],
                                     (string)f["address"], (string)f["phone"], (string)f["email"]);
                    LoadPatients();   // список обновляется без перезапуска
                    return;
                }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
