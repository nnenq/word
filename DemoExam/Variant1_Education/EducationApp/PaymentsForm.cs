// Окно «История оплат»: фильтры по студенту, типу платежа, периоду и сумме; баланс и задолженность студента.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace EducationApp
{
    class PaymentsForm : Form
    {
        private readonly DataGridView _grid = Ui.Grid();
        private readonly ComboBox _student = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
        private readonly ComboBox _type = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        private readonly CheckBox _usePeriod = new CheckBox { Text = "Период:", AutoSize = true, Margin = new Padding(8, 6, 0, 0) };
        private readonly DateTimePicker _from = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly DateTimePicker _to = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly TextBox _min = new TextBox { Width = 80 };
        private readonly TextBox _max = new TextBox { Width = 80 };
        private readonly Label _balance = new Label { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(10, 8, 0, 0), Font = new Font("Segoe UI", 10F, FontStyle.Bold) };

        public PaymentsForm()
        {
            Text = "История оплат";
            Ui.Style(this);
            Size = new Size(1150, 600);
            StartPosition = FormStartPosition.CenterParent;
            _from.Value = DateTime.Today.AddMonths(-6);

            var bar = Ui.Toolbar();
            var add = Ui.Button("Добавить оплату", 150);
            var reset = Ui.Button("Сбросить фильтры", 160, false);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { add, reset, back });

            var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0) };
            filter.Controls.AddRange(new Control[] {
                new Label { Text = "Студент:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _student,
                new Label { Text = "Тип:", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _type,
                _usePeriod, _from, new Label { Text = "–", AutoSize = true, Margin = new Padding(2, 6, 2, 0) }, _to,
                new Label { Text = "Сумма от", AutoSize = true, Margin = new Padding(8, 6, 4, 0) }, _min,
                new Label { Text = "до", AutoSize = true, Margin = new Padding(4, 6, 4, 0) }, _max });

            Controls.Add(_grid);
            Controls.Add(_balance);
            Controls.Add(filter);
            Controls.Add(bar);
            Controls.Add(Ui.Header("История оплат"));

            // пункт «Все» со значением DBNull — фильтр по этому полю не применяется
            _student.DisplayMember = "FullName"; _student.ValueMember = "StudentId"; _student.DataSource = WithAll(Repo.StudentNames(), "StudentId", "FullName", "Все студенты");
            _type.DisplayMember = "Name"; _type.ValueMember = "PaymentTypeId"; _type.DataSource = WithAll(Repo.PaymentTypes(), "PaymentTypeId", "Name", "Все типы");

            EventHandler reload = delegate { LoadData(); };
            _student.SelectedIndexChanged += reload; _type.SelectedIndexChanged += reload; _usePeriod.CheckedChanged += reload;
            _from.ValueChanged += reload; _to.ValueChanged += reload; _min.TextChanged += reload; _max.TextChanged += reload;
            reset.Click += delegate { _student.SelectedIndex = 0; _type.SelectedIndex = 0; _usePeriod.Checked = false; _min.Text = ""; _max.Text = ""; };
            add.Click += delegate { AddPayment(); };
            back.Click += delegate { Close(); };
            LoadData();
        }

        private static DataTable WithAll(DataTable t, string idColumn, string textColumn, string text)
        {
            var row = t.NewRow(); row[idColumn] = DBNull.Value; row[textColumn] = text; t.Rows.InsertAt(row, 0);
            return t;
        }

        private static decimal? Money(TextBox box)
        {
            decimal v;
            box.BackColor = Color.White;
            if (box.Text.Trim().Length == 0) return null;
            if (decimal.TryParse(box.Text.Replace('.', ','), out v) || decimal.TryParse(box.Text, out v)) return v;
            box.BackColor = Color.FromArgb(255, 235, 235);   // неверное число подсвечиваем и не применяем
            return null;
        }

        private void LoadData()
        {
            try
            {
                DateTime? from = _usePeriod.Checked ? _from.Value.Date : (DateTime?)null;
                DateTime? to = _usePeriod.Checked ? _to.Value.Date : (DateTime?)null;
                var t = Repo.Payments(_student.SelectedValue, _type.SelectedValue, from, to, Money(_min), Money(_max));
                Ui.Fill(_grid, t, "PaymentId");
                decimal sum = 0;
                foreach (DataRow r in t.Rows) sum += (decimal)r["Сумма, руб."];
                string text = "Найдено платежей: " + t.Rows.Count + " на сумму " + sum.ToString("N2") + " руб.";
                if (_student.SelectedValue != DBNull.Value && _student.SelectedValue != null)
                {
                    decimal[] b = Repo.Balance((int)_student.SelectedValue);
                    text += "     Начислено: " + b[0].ToString("N2") + " · Оплачено: " + b[1].ToString("N2") + " · Задолженность: " + b[2].ToString("N2") + " руб.";
                    _balance.ForeColor = b[2] > 0 ? Color.Red : Color.ForestGreen;
                }
                else _balance.ForeColor = Color.Black;
                _balance.Text = text;
            }
            catch (Exception ex) { Ui.Error(ex); }
        }

        private void AddPayment()
        {
            var f = new FieldForm("Добавить оплату");
            f.AddCombo("student", "Студент", Repo.StudentNames(), "StudentId", "FullName", _student.SelectedValue);
            f.AddCombo("type", "Тип платежа", Repo.PaymentTypes(), "PaymentTypeId", "Name", null);
            var partners = Repo.Partners();
            var none = partners.NewRow(); none["PartnerId"] = 0; none["Title"] = "— сам студент —"; partners.Rows.InsertAt(none, 0);
            f.AddCombo("partner", "Плательщик", partners, "PartnerId", "Title", 0);
            f.AddNumber("amount", "Сумма, руб.", 1000m, 1, 1000000, 2);
            f.AddDate("date", "Дата оплаты", DateTime.Today);
            f.AddText("note", "Наименование платежа", null, false, 200);
            f.ExtraCheck = form => ((DateTime)form["date"]) > DateTime.Today ? "Дата оплаты не может быть в будущем." : null;
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    object partner = Convert.ToInt32(f["partner"]) == 0 ? null : f["partner"];
                    Repo.AddPayment((int)f["student"], (int)f["type"], partner, (decimal)f["amount"], (DateTime)f["date"], (string)f["note"]);
                    LoadData();
                    return;
                }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
