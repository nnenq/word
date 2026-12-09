// Запросы к базе данных Clinic.
using System;
using System.Collections.Generic;
using System.Data;

namespace ClinicApp
{
    static class Repo
    {
        public static DataTable Doctors()
        {
            return Db.Query(@"SELECT d.DoctorId, d.FullName AS [ФИО], s.Name AS [Специальность], d.Cabinet AS [Кабинет],
       d.Phone AS [Телефон], d.VisitPrice AS [Цена приёма, руб.],
       (SELECT COUNT(*) FROM Appointments a WHERE a.DoctorId = d.DoctorId AND a.Status = N'Состоялся') AS [Приёмов]
FROM Doctors d JOIN Specialties s ON s.SpecialtyId = d.SpecialtyId ORDER BY d.FullName");
        }

        public static DataTable DoctorNames() { return Db.Query("SELECT d.DoctorId, d.FullName + N' — ' + s.Name AS Title, d.VisitPrice FROM Doctors d JOIN Specialties s ON s.SpecialtyId = d.SpecialtyId ORDER BY d.FullName"); }

        public static int VisitsLast12Months(int patientId)
        {
            return Convert.ToInt32(Db.Scalar(@"SELECT COUNT(*) FROM Appointments
WHERE PatientId = @id AND Status = N'Состоялся' AND AppointmentAt >= DATEADD(MONTH, -12, GETDATE()) AND AppointmentAt <= GETDATE()", Db.P("@id", patientId)));
        }

        /// <summary>Список пациентов: визиты за 12 месяцев и скидка (считается функцией Calc.DiscountPercent).</summary>
        public static DataTable Patients(string search)
        {
            var t = Db.Query(@"
SELECT p.PatientId, p.FullName AS [ФИО], p.BirthDate AS [Дата рождения], p.Gender AS [Пол], p.PolicyNumber AS [Полис],
       p.Phone AS [Телефон], p.Email,
       (SELECT COUNT(*) FROM Appointments a WHERE a.PatientId = p.PatientId AND a.Status = N'Состоялся'
          AND a.AppointmentAt >= DATEADD(MONTH, -12, GETDATE()) AND a.AppointmentAt <= GETDATE()) AS [Визитов за 12 мес.],
       CAST(0 AS INT) AS [Скидка, %]
FROM Patients p
WHERE @q IS NULL OR p.FullName LIKE N'%' + @q + N'%' OR p.PolicyNumber LIKE N'%' + @q + N'%'
ORDER BY p.FullName", Db.P("@q", search));
            foreach (DataRow r in t.Rows) r["Скидка, %"] = Calc.DiscountPercent((int)r["Визитов за 12 мес."]);
            return t;
        }

        public static DataRow Patient(int id)
        {
            var t = Db.Query("SELECT * FROM Patients WHERE PatientId = @id", Db.P("@id", id));
            return t.Rows.Count == 0 ? null : t.Rows[0];
        }

        public static void SavePatient(int? id, string fullName, DateTime birthDate, string gender, string policy, string address, string phone, string email)
        {
            var ps = new[] { Db.P("@n", fullName), Db.P("@b", birthDate), Db.P("@g", gender), Db.P("@pol", policy), Db.P("@a", address),
                             Db.P("@ph", phone), Db.P("@e", email), Db.P("@id", id) };
            if (id == null)
                Db.Exec("INSERT INTO Patients (FullName, BirthDate, Gender, PolicyNumber, Address, Phone, Email) VALUES (@n, @b, @g, @pol, @a, @ph, @e)", ps);
            else
                Db.Exec("UPDATE Patients SET FullName = @n, BirthDate = @b, Gender = @g, PolicyNumber = @pol, Address = @a, Phone = @ph, Email = @e WHERE PatientId = @id", ps);
        }

        /// <summary>История приёмов и диагнозов пациента.</summary>
        public static DataTable Appointments(int patientId)
        {
            return Db.Query(@"
SELECT a.AppointmentId, a.AppointmentAt AS [Дата и время], d.FullName AS [Врач], s.Name AS [Специальность], a.Status AS [Статус],
       ISNULL(a.Diagnosis, N'—') AS [Диагноз], a.Price AS [Цена], a.DiscountPercent AS [Скидка, %], a.Total AS [К оплате]
FROM Appointments a JOIN Doctors d ON d.DoctorId = a.DoctorId JOIN Specialties s ON s.SpecialtyId = d.SpecialtyId
WHERE a.PatientId = @id ORDER BY a.AppointmentAt DESC", Db.P("@id", patientId));
        }

        public static DataRow Appointment(int id) { return Db.Query("SELECT * FROM Appointments WHERE AppointmentId = @id", Db.P("@id", id)).Rows[0]; }

        /// <summary>Добавление или изменение приёма. Цена — из карточки врача, скидка — по числу визитов пациента.</summary>
        public static void SaveAppointment(int? id, int patientId, int doctorId, DateTime at, string status, string diagnosis)
        {
            decimal price = Convert.ToDecimal(Db.Scalar("SELECT VisitPrice FROM Doctors WHERE DoctorId = @d", Db.P("@d", doctorId)));
            int discount = Calc.PatientDiscount(patientId);
            var ps = new[] { Db.P("@p", patientId), Db.P("@d", doctorId), Db.P("@at", at), Db.P("@s", status), Db.P("@dg", diagnosis),
                             Db.P("@pr", price), Db.P("@disc", discount), Db.P("@id", id) };
            if (id == null)
                Db.Exec(@"INSERT INTO Appointments (PatientId, DoctorId, AppointmentAt, Status, Diagnosis, Price, DiscountPercent)
VALUES (@p, @d, @at, @s, @dg, @pr, @disc)", ps);
            else
                Db.Exec("UPDATE Appointments SET DoctorId = @d, AppointmentAt = @at, Status = @s, Diagnosis = @dg, Price = @pr, DiscountPercent = @disc WHERE AppointmentId = @id", ps);
        }

        // ---------- Медикаменты ----------
        public static DataTable PartnerNames() { return Db.Query("SELECT PartnerId, Name FROM Partners ORDER BY Name"); }
        public static DataTable MedicineNames() { return Db.Query("SELECT MedicineId, Name FROM Medicines ORDER BY Name"); }
        public static DataTable TreatmentTypes() { return Db.Query("SELECT TreatmentTypeId, Name + N' (×' + CAST(Coefficient AS NVARCHAR) + N')' AS Title FROM TreatmentTypes ORDER BY TreatmentTypeId"); }
        public static DataTable MedicineTypes() { return Db.Query("SELECT MedicineTypeId, Name + N' (брак ' + CAST(CAST(DefectRate * 100 AS DECIMAL(5,1)) AS NVARCHAR) + N' %)' AS Title FROM MedicineTypes ORDER BY MedicineTypeId"); }

        /// <summary>История поставок лекарств от партнёров (фильтр по партнёру и препарату).</summary>
        public static DataTable Supplies(object partnerId, object medicineId)
        {
            return Db.Query(@"
SELECT s.SupplyId, m.Name AS [Препарат], s.Quantity AS [Количество], m.Unit AS [Ед.], s.SupplyDate AS [Дата поставки],
       p.Name AS [Партнёр], p.Kind AS [Тип партнёра]
FROM Supplies s JOIN Medicines m ON m.MedicineId = s.MedicineId JOIN Partners p ON p.PartnerId = s.PartnerId
WHERE (@p IS NULL OR s.PartnerId = @p) AND (@m IS NULL OR s.MedicineId = @m)
ORDER BY s.SupplyDate DESC", Db.P("@p", partnerId), Db.P("@m", medicineId));
        }

        /// <summary>Остатки: поступило − выдано по каждому препарату.</summary>
        public static DataTable Stock()
        {
            return Db.Query(@"
SELECT m.Name AS [Препарат], t.Name AS [Тип],
       ISNULL((SELECT SUM(Quantity) FROM Supplies s WHERE s.MedicineId = m.MedicineId), 0) AS [Поступило],
       ISNULL((SELECT SUM(Quantity) FROM MedicineIssues i WHERE i.MedicineId = m.MedicineId), 0) AS [Выдано],
       ISNULL((SELECT SUM(Quantity) FROM Supplies s WHERE s.MedicineId = m.MedicineId), 0)
     - ISNULL((SELECT SUM(Quantity) FROM MedicineIssues i WHERE i.MedicineId = m.MedicineId), 0) AS [Остаток]
FROM Medicines m JOIN MedicineTypes t ON t.MedicineTypeId = m.MedicineTypeId ORDER BY m.Name");
        }

        public static void AddSupply(int partnerId, int medicineId, int quantity, DateTime date)
        {
            Db.Exec("INSERT INTO Supplies (PartnerId, MedicineId, Quantity, SupplyDate) VALUES (@p, @m, @q, @d)",
                Db.P("@p", partnerId), Db.P("@m", medicineId), Db.P("@q", quantity), Db.P("@d", date));
        }

        public static Dictionary<int, double> TreatmentCoefficients()
        {
            var d = new Dictionary<int, double>();
            foreach (DataRow r in Db.Query("SELECT TreatmentTypeId, Coefficient FROM TreatmentTypes").Rows)
                d[(int)r[0]] = Convert.ToDouble(r[1]);
            return d;
        }

        public static Dictionary<int, double> DefectRates()
        {
            var d = new Dictionary<int, double>();
            foreach (DataRow r in Db.Query("SELECT MedicineTypeId, DefectRate FROM MedicineTypes").Rows)
                d[(int)r[0]] = Convert.ToDouble(r[1]);
            return d;
        }
    }
}
