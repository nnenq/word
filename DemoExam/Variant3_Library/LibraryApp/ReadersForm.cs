// Окно «Читатели»: список со статусом билета и штрафами, добавление и редактирование.
using System;
using System.Data;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace LibraryApp
{
    class ReadersForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();

        public ReadersForm()
        {
            Text = "Читатели";
            Ui.Style(this);
            Size = new Size(1100, 500);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var add = Ui.Button("Добавить", 100);
            var edit = Ui.Button("Редактировать", 130, false);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { add, edit, back });
            Controls.Add(_grid);
            Controls.Add(bar);
            Controls.Add(Ui.Header("Читатели"));
            add.Click += delegate { Edit(null); };
            edit.Click += delegate { var id = Ui.Selected(_grid, "reader_id"); if (id == null) Ui.Warn("Выберите читателя."); else Edit((int)id); };
            back.Click += delegate { Close(); };
            _grid.CellFormatting += (s, e) =>
            {
                if (_grid.Columns[e.ColumnIndex].Name == "Статус билета")
                    e.CellStyle.ForeColor = (string)e.Value == "активен" ? Color.ForestGreen : Color.Red;
            };
            LoadData();
        }

        private void LoadData() { Ui.Fill(_grid, Repo.Readers(), "reader_id"); }

        private void Edit(int? id)
        {
            DataRow r = id == null ? null : Repo.Reader(id.Value);
            var f = new FieldForm(id == null ? "Добавление читателя" : "Редактирование читателя");
            f.AddText("name", "ФИО", r == null ? null : r["full_name"], true);
            f.AddText("ticket", "Номер билета (LT-0000)", r == null ? null : r["ticket_number"], true, 10);
            f.AddText("phone", "Телефон (+7XXXXXXXXXX)", r == null ? null : r["phone"], true, 20);
            f.AddEmail("email", "Email", r == null ? null : r["email"], true);
            f.ExtraCheck = form =>
            {
                if (!Regex.IsMatch((string)form["ticket"], @"^LT-\d{4}$")) return "Номер билета в формате LT-1234.";
                if (!Regex.IsMatch((string)form["phone"], @"^\+7\d{10}$")) return "Телефон в международном формате: +7 и 10 цифр.";
                return null;
            };
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try { Repo.SaveReader(id, (string)f["name"], (string)f["ticket"], (string)f["phone"], (string)f["email"]); LoadData(); return; }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
