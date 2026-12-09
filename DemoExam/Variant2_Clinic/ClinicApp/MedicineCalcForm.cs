// Окно «Расчёт лекарств на курс лечения»: тип лечения, тип препарата, число пациентов, дозировка и длительность.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClinicApp
{
    class MedicineCalcForm : Form
    {
        private readonly ComboBox _treatment = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        private readonly ComboBox _medicine = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        private readonly NumericUpDown _patients = new NumericUpDown { Minimum = 1, Maximum = 10000, Value = 1, Width = 300 };
        private readonly NumericUpDown _dose = new NumericUpDown { Minimum = 0.1m, Maximum = 100000, Value = 200, DecimalPlaces = 1, Width = 300 };
        private readonly NumericUpDown _days = new NumericUpDown { Minimum = 1, Maximum = 365, Value = 5, Width = 300 };
        private readonly Label _result = new Label { AutoSize = true, Font = new Font("Segoe UI", 13F, FontStyle.Bold) };

        public MedicineCalcForm()
        {
            Text = "Расчёт лекарств на курс лечения";
            Ui.Style(this);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            ClientSize = new Size(530, 380);
            Controls.Add(new Label { Text = "Расчёт лекарств на курс лечения", Location = new Point(12, 12), AutoSize = true, Font = Ui.TitleFont, ForeColor = Ui.Accent });
            _treatment.DisplayMember = "Title"; _treatment.ValueMember = "TreatmentTypeId"; _treatment.DataSource = Repo.TreatmentTypes();
            _medicine.DisplayMember = "Title"; _medicine.ValueMember = "MedicineTypeId"; _medicine.DataSource = Repo.MedicineTypes();
            int y = 60;
            foreach (var pair in new[] { Tuple.Create("Тип лечения", (Control)_treatment), Tuple.Create("Тип препарата", (Control)_medicine),
                                         Tuple.Create("Количество пациентов", (Control)_patients), Tuple.Create("Дозировка (param1)", (Control)_dose),
                                         Tuple.Create("Длительность, дней (param2)", (Control)_days) })
            {
                Controls.Add(new Label { Text = pair.Item1, Location = new Point(15, y + 4), AutoSize = true });
                pair.Item2.Location = new Point(215, y);
                Controls.Add(pair.Item2);
                y += 40;
            }
            var calc = Ui.Button("Рассчитать", 130);
            calc.Location = new Point(215, y + 5);
            var back = Ui.Button("Назад", 90, false);
            back.Location = new Point(355, y + 5);
            _result.Location = new Point(15, y + 55);
            Controls.AddRange(new Control[] { calc, back, _result });
            back.Click += delegate { Close(); };
            calc.Click += delegate
            {
                try
                {
                    int amount = Calc.MedicineAmount((int)_treatment.SelectedValue, (int)_medicine.SelectedValue, (int)_patients.Value,
                                                     (double)_dose.Value, (double)_days.Value);
                    _result.ForeColor = amount < 0 ? Color.Red : Ui.Accent;
                    _result.Text = amount < 0 ? "Неверные входные данные" : "Потребуется с учётом брака: " + amount;
                }
                catch (Exception ex) { Ui.Error(ex); }
            };
        }
    }
}
