// Окно «Расчёт стоимости обучения»: курс, тип материала, часы, цена за час и скидка/наценка партнёра.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace EducationApp
{
    class CostForm : Form
    {
        private readonly ComboBox _course = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        private readonly ComboBox _material = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        private readonly NumericUpDown _hours = new NumericUpDown { Minimum = 1, Maximum = 1000, Value = 36, Width = 300 };
        private readonly NumericUpDown _price = new NumericUpDown { Minimum = 0, Maximum = 100000, Value = 500, DecimalPlaces = 2, Width = 300 };
        private readonly ComboBox _partner = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        private readonly NumericUpDown _discount = new NumericUpDown { Minimum = -100, Maximum = 100, DecimalPlaces = 2, Width = 300 };
        private readonly Label _result = new Label { AutoSize = true, Font = new Font("Segoe UI", 13F, FontStyle.Bold) };

        public CostForm()
        {
            Text = "Расчёт стоимости обучения";
            Ui.Style(this);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            ClientSize = new Size(520, 420);
            Controls.Add(new Label { Text = "Расчёт стоимости обучения", Location = new Point(12, 12), AutoSize = true, Font = Ui.TitleFont, ForeColor = Ui.Accent });

            _course.DisplayMember = "Name"; _course.ValueMember = "CourseId"; _course.DataSource = Repo.Courses();
            _material.DisplayMember = "Title"; _material.ValueMember = "MaterialTypeId"; _material.DataSource = Repo.MaterialTypes();
            var partners = Repo.Partners();
            var none = partners.NewRow(); none["PartnerId"] = 0; none["Title"] = "— без партнёра —"; none["DiscountPercent"] = 0; partners.Rows.InsertAt(none, 0);
            _partner.DisplayMember = "Title"; _partner.ValueMember = "PartnerId"; _partner.DataSource = partners;

            int y = 60;
            foreach (var pair in new[] { Tuple.Create("Курс", (Control)_course), Tuple.Create("Тип материала", (Control)_material),
                                         Tuple.Create("Количество часов", (Control)_hours), Tuple.Create("Цена за час, руб.", (Control)_price),
                                         Tuple.Create("Партнёр", (Control)_partner), Tuple.Create("Скидка (−наценка), %", (Control)_discount) })
            {
                Controls.Add(new Label { Text = pair.Item1, Location = new Point(15, y + 4), AutoSize = true });
                pair.Item2.Location = new Point(200, y);
                Controls.Add(pair.Item2);
                y += 40;
            }
            var calc = Ui.Button("Рассчитать", 130);
            calc.Location = new Point(200, y + 5);
            var back = Ui.Button("Назад", 90, false);
            back.Location = new Point(340, y + 5);
            back.Click += delegate { Close(); };
            _result.Location = new Point(15, y + 55);
            Controls.AddRange(new Control[] { calc, back, _result });

            // при выборе партнёра подставляем его скидку
            _partner.SelectedIndexChanged += delegate
            {
                var row = _partner.SelectedItem as DataRowView;
                if (row != null) _discount.Value = Convert.ToDecimal(row["DiscountPercent"]);
            };
            calc.Click += delegate { Calculate(); };
        }

        private void Calculate()
        {
            try
            {
                decimal cost = Calc.TrainingCost((int)_course.SelectedValue, (int)_material.SelectedValue, (int)_hours.Value, _price.Value, _discount.Value);
                _result.ForeColor = cost < 0 ? Color.Red : Ui.Accent;
                _result.Text = cost < 0 ? "Неверные входные данные" : "Стоимость обучения: " + cost.ToString("N2") + " руб.";
            }
            catch (Exception ex) { Ui.Error(ex); }
        }
    }
}
