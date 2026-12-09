// Окно «Список преподавателей»: просмотр, добавление и редактирование.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace EducationApp
{
    class TeachersForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();

        public TeachersForm()
        {
            Text = "Список преподавателей";
            Ui.Style(this);
            Size = new Size(950, 500);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var add = Ui.Button("Добавить", 100);
            var edit = Ui.Button("Редактировать", 130, false);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { add, edit, back });
            Controls.Add(_grid);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Список преподавателей"));
            add.Click += delegate { Edit(null); };
            edit.Click += delegate { var id = Ui.Selected(_grid, "TeacherId"); if (id == null) Ui.Warn("Выберите преподавателя."); else Edit((int)id); };
            back.Click += delegate { Close(); };
            LoadData();
        }

        private void LoadData() { Ui.Fill(_grid, Repo.Teachers(), "TeacherId"); }

        private void Edit(int? id)
        {
            DataRow t = null;
            if (id != null) t = Db.Query("SELECT * FROM Teachers WHERE TeacherId = @id", Db.P("@id", id)).Rows[0];
            var f = new FieldForm(id == null ? "Добавить преподавателя" : "Редактировать преподавателя");
            f.AddText("name", "ФИО", t == null ? null : t["FullName"], true);
            f.AddText("spec", "Специализация", t == null ? null : t["Specialization"], true);
            f.AddEmail("email", "Email", t == null ? null : t["Email"], true);
            f.AddPhone("phone", "Телефон", t == null ? null : t["Phone"], false);
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try { Repo.SaveTeacher(id, (string)f["name"], (string)f["spec"], (string)f["email"], (string)f["phone"]); LoadData(); return; }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
