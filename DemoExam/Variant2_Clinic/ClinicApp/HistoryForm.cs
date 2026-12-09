// Окно «История приёмов пациента»: все визиты и диагнозы, запись на приём и изменение приёма.
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace ClinicApp
{
    class HistoryForm : Form
    {
        private readonly int _patientId;
        private readonly DataGridView _grid = Ui.Grid();
        private readonly Label _discount = new Label { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(10, 8, 0, 0), Font = new Font("Segoe UI", 10F, FontStyle.Bold), ForeColor = Color.ForestGreen };

        public HistoryForm(int patientId, string name)
        {
            _patientId = patientId;
            Text = "История приёмов пациента";
            Ui.Style(this);
            Size = new Size(1100, 520);
            StartPosition = FormStartPosition.CenterParent;
            var bar = Ui.Toolbar();
            var add = Ui.Button("Записать на приём", 160);
            var edit = Ui.Button("Изменить приём", 150, false);
            var back = Ui.Button("Назад", 90, false);
            bar.Controls.AddRange(new Control[] { add, edit, back });
            Controls.Add(_grid);
            Controls.Add(_discount);
            Controls.Add(bar);
            Controls.Add(Ui.Header("История приёмов: " + name));
            add.Click += delegate { EditAppointment(null); };
            edit.Click += delegate { var id = Ui.Selected(_grid, "AppointmentId"); if (id == null) Ui.Warn("Выберите приём."); else EditAppointment((int)id); };
            back.Click += delegate { Close(); };
            LoadData();
        }

        private void LoadData()
        {
            Ui.Fill(_grid, Repo.Appointments(_patientId), "AppointmentId");
            int visits = Repo.VisitsLast12Months(_patientId);
            _discount.Text = "Визитов за последние 12 месяцев: " + visits + " — персональная скидка на приём " + Calc.DiscountPercent(visits) + " %";
        }

        private void EditAppointment(int? id)
        {
            DataRow a = id == null ? null : Repo.Appointment(id.Value);
            var f = new FieldForm(id == null ? "Запись на приём" : "Изменение приёма");
            f.AddCombo("doctor", "Врач", Repo.DoctorNames(), "DoctorId", "Title", a == null ? null : a["DoctorId"]);
            f.AddDateTime("at", "Дата и время", a == null ? DateTime.Today.AddDays(1).AddHours(10) : a["AppointmentAt"]);
            f.AddList("status", "Статус", new[] { "Запланирован", "Состоялся", "Отменён" }, a == null ? null : (string)a["Status"]);
            f.AddText("diagnosis", "Диагноз", a == null ? null : a["Diagnosis"], false, 200);
            f.ExtraCheck = form =>
            {
                if ((string)form["status"] == "Состоялся" && (DateTime)form["at"] > DateTime.Now) return "Приём в будущем не может иметь статус «Состоялся».";
                if ((string)form["status"] == "Состоялся" && ((string)form["diagnosis"]).Length == 0) return "Для состоявшегося приёма укажите диагноз.";
                return null;
            };
            while (f.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    Repo.SaveAppointment(id, _patientId, (int)f["doctor"], (DateTime)f["at"], (string)f["status"], (string)f["diagnosis"]);
                    LoadData();
                    return;
                }
                catch (Exception ex) { Ui.Error(ex); }
            }
        }
    }
}
