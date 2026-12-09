// Главное окно «Список студентов»: поиск, фильтр по группе, рейтинг и переходы ко всем модулям системы.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace EducationApp
{
    class MainForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();
        private readonly ComboBox _group = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        private readonly TextBox _search = new TextBox { Width = 200 };

        public MainForm()
        {
            Text = "Список студентов — " + Ui.AppTitle;
            Ui.Style(this);
            Size = new Size(1250, 680);
            StartPosition = FormStartPosition.CenterScreen;

            var bar = Ui.Toolbar();
            var add = Ui.Button("Добавить", 100);
            var edit = Ui.Button("Редактировать", 130, false);
            var history = Ui.Button("Посещения и оценки", 170, false);
            var teachers = Ui.Button("Преподаватели", 130, false);
            var payments = Ui.Button("Оплаты", 90, false);
            var cost = Ui.Button("Расчёт стоимости", 150, false);
            var tests = Ui.Button("Тестирование", 120, false);
            bar.Controls.AddRange(new Control[] { add, edit, history, teachers, payments, cost, tests });

            var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0) };
            filter.Controls.Add(new Label { Text = "Группа:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            filter.Controls.Add(_group);
            filter.Controls.Add(new Label { Text = "   Поиск по ФИО:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            filter.Controls.Add(_search);

            Controls.Add(_grid);
            Controls.Add(filter);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Список студентов"));

            // в список групп первым пунктом добавляем «Все группы» со значением DBNull — тогда фильтр не применяется
            var groups = Repo.Groups();
            var all = groups.NewRow(); all["GroupId"] = DBNull.Value; all["Name"] = "Все группы";
            groups.Rows.InsertAt(all, 0);
            _group.DisplayMember = "Name"; _group.ValueMember = "GroupId"; _group.DataSource = groups;

            _group.SelectedIndexChanged += delegate { LoadStudents(); };
            _search.TextChanged += delegate { LoadStudents(); };
            add.Click += delegate { EditStudent(null); };
            edit.Click += delegate { var id = Ui.Selected(_grid, "StudentId"); if (id == null) Ui.Warn("Выберите студента в списке."); else EditStudent((int)id); };
            _grid.CellDoubleClick += delegate { var id = Ui.Selected(_grid, "StudentId"); if (id != null) EditStudent((int)id); };
            history.Click += delegate { ShowHistory(); };
            teachers.Click += delegate { new TeachersForm().ShowDialog(this); };
            payments.Click += delegate { new PaymentsForm().ShowDialog(this); LoadStudents(); };
            cost.Click += delegate { new CostForm().ShowDialog(this); };
            tests.Click += delegate { new TestsForm().ShowDialog(this); };
            _grid.CellFormatting += GridFormatting;
            LoadStudents();
        }

        private void LoadStudents()
        {
            try { Ui.Fill(_grid, Repo.Students(_group.SelectedValue, _search.Text), "StudentId"); }
            catch (Exception ex) { Ui.Error(ex); }
        }

        // цвет рейтинга: 0 % — красный, 100 % — зелёный; долг — красным
        private void GridFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            string col = _grid.Columns[e.ColumnIndex].Name;
            if (col == "Рейтинг, %" && e.Value is int)
                e.CellStyle.ForeColor = (int)e.Value == 0 ? Color.Red : (int)e.Value == 100 ? Color.ForestGreen : Color.DarkOrange;
            if (col == "Долг, руб." && e.Value is decimal && (decimal)e.Value > 0)
                e.CellStyle.ForeColor = Color.Red;
        }

        private void EditStudent(int? id)
        {
            DataRow s = id == null ? null : Repo.Student(id.Value);
            var f = new FieldForm(id == null ? "Добавить студента" : "Редактировать студента");
            f.AddText("name", "ФИО", s == null ? null : s["FullName"], true);
            f.AddCombo("group", "Группа", Repo.Groups(), "GroupId", "Name", s == null ? null : s["GroupId"]);
            f.AddNumber("avg", "Средний балл", s == null ? 4m : s["AverageScore"], 2, 5, 2);
            f.AddDate("date", "Дата поступления", s == null ? null : s["EnrollmentDate"]);
            f.AddEmail("email", "Email", s == null ? null : s["Email"], true);
            f.AddPhone("phone", "Телефон", s == null ? null : s["Phone"], false);
            var partners = Repo.Partners();
            var none = partners.NewRow(); none["PartnerId"] = 0; none["Title"] = "— нет —"; partners.Rows.InsertAt(none, 0);
            f.AddCombo("partner", "Партнёрская программа", partners, "PartnerId", "Title", s == null || s["PartnerId"] == DBNull.Value ? 0 : s["PartnerId"]);
            f.ExtraCheck = form => ((DateTime)form["date"]) > DateTime.Today ? "Дата поступления не может быть в будущем." : null;
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    object partner = Convert.ToInt32(f["partner"]) == 0 ? null : f["partner"];
                    Repo.SaveStudent(id, (string)f["name"], f["group"], (decimal)f["avg"], (DateTime)f["date"], (string)f["email"], (string)f["phone"], partner);
                    LoadStudents();   // список обновляется сразу после сохранения
                    return;
                }
                catch (Exception ex) { Ui.Error(ex); }   // при ошибке окно открывается снова с введёнными данными
            }
        }

        private void ShowHistory()
        {
            var id = Ui.Selected(_grid, "StudentId");
            if (id == null) { Ui.Warn("Выберите студента в списке."); return; }
            var f = new Form { Text = "История посещений и оценок", Size = new Size(900, 480), StartPosition = FormStartPosition.CenterParent };
            Ui.Style(f);
            var g = Ui.Grid();
            Ui.Fill(g, Repo.History((int)id));
            f.Controls.Add(g);
            f.Controls.Add(Ui.Header("История посещений и оценок: " + Ui.Selected(_grid, "ФИО")));
            f.ShowDialog(this);
        }
    }
}
