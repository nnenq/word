// Запросы к базе данных Education.
using System;
using System.Collections.Generic;
using System.Data;

namespace EducationApp
{
    static class Repo
    {
        public static DataTable Groups() { return Db.Query("SELECT GroupId, Name FROM Groups ORDER BY Name"); }
        public static DataTable Partners() { return Db.Query("SELECT PartnerId, Name + N' (' + Kind + N', −' + CAST(CAST(DiscountPercent AS INT) AS NVARCHAR) + N' %)' AS Title, DiscountPercent FROM Partners ORDER BY Name"); }
        public static DataTable PaymentTypes() { return Db.Query("SELECT PaymentTypeId, Name FROM PaymentTypes ORDER BY PaymentTypeId"); }
        public static DataTable MaterialTypes() { return Db.Query("SELECT MaterialTypeId, Name + N' (×' + CAST(Coefficient AS NVARCHAR) + N')' AS Title FROM MaterialTypes ORDER BY MaterialTypeId"); }
        public static DataTable Courses() { return Db.Query("SELECT CourseId, Name, Hours FROM Courses ORDER BY Name"); }
        public static DataTable StudentNames() { return Db.Query("SELECT StudentId, FullName FROM Students ORDER BY FullName"); }

        public static int BonusCoursesCount() { return Convert.ToInt32(Db.Scalar("SELECT COUNT(*) FROM Courses WHERE IsBonus = 1")); }

        public static Dictionary<int, decimal> MaterialCoefficients()
        {
            var d = new Dictionary<int, decimal>();
            foreach (DataRow r in Db.Query("SELECT MaterialTypeId, Coefficient FROM MaterialTypes").Rows)
                d[(int)r["MaterialTypeId"]] = (decimal)r["Coefficient"];
            return d;
        }

        /// <summary>Список студентов с группой, средним баллом, рейтингом и долгом. Фильтр по группе и ФИО.</summary>
        public static DataTable Students(object groupId, string search)
        {
            var t = Db.Query(@"
SELECT s.StudentId, s.FullName AS [ФИО], g.Name AS [Группа], s.AverageScore AS [Средний балл],
       CAST(0 AS INT) AS [Рейтинг, %], CAST(N'' AS NVARCHAR(30)) AS [Бонусные курсы],
       s.EnrollmentDate AS [Дата поступления], s.Email, s.Phone AS [Телефон],
       ISNULL((SELECT SUM(Amount) FROM Charges c WHERE c.StudentId = s.StudentId), 0)
     - ISNULL((SELECT SUM(Amount) FROM Payments p WHERE p.StudentId = s.StudentId), 0) AS [Долг, руб.]
FROM Students s JOIN Groups g ON g.GroupId = s.GroupId
WHERE (@g IS NULL OR s.GroupId = @g) AND (@q IS NULL OR s.FullName LIKE N'%' + @q + N'%')
ORDER BY s.FullName", Db.P("@g", groupId), Db.P("@q", search));
            // рейтинг считается функцией Calc.RatingPercent по среднему баллу
            int bonus = BonusCoursesCount();
            foreach (DataRow r in t.Rows)
            {
                int percent = Calc.RatingPercent((decimal)r["Средний балл"]);
                r["Рейтинг, %"] = percent;
                r["Бонусные курсы"] = Calc.AvailableBonusCourses(percent, bonus) + " из " + bonus;
            }
            return t;
        }

        public static DataRow Student(int id)
        {
            var t = Db.Query("SELECT * FROM Students WHERE StudentId = @id", Db.P("@id", id));
            return t.Rows.Count == 0 ? null : t.Rows[0];
        }

        public static int SaveStudent(int? id, string fullName, object groupId, decimal avg, DateTime enrolled, string email, string phone, object partnerId)
        {
            if (id == null)
                return Convert.ToInt32(Db.Scalar(@"INSERT INTO Students (FullName, GroupId, AverageScore, EnrollmentDate, Email, Phone, PartnerId)
VALUES (@n, @g, @a, @d, @e, @p, @pr); SELECT SCOPE_IDENTITY();",
                    Db.P("@n", fullName), Db.P("@g", groupId), Db.P("@a", avg), Db.P("@d", enrolled), Db.P("@e", email), Db.P("@p", phone), Db.P("@pr", partnerId)));
            Db.Exec(@"UPDATE Students SET FullName = @n, GroupId = @g, AverageScore = @a, EnrollmentDate = @d, Email = @e, Phone = @p, PartnerId = @pr
WHERE StudentId = @id", Db.P("@n", fullName), Db.P("@g", groupId), Db.P("@a", avg), Db.P("@d", enrolled), Db.P("@e", email),
                Db.P("@p", phone), Db.P("@pr", partnerId), Db.P("@id", id));
            return id.Value;
        }

        /// <summary>История посещений и оценок студента.</summary>
        public static DataTable History(int studentId)
        {
            return Db.Query(@"
SELECT l.LessonDate AS [Дата], c.Name AS [Курс], t.FullName AS [Преподаватель], l.Room AS [Аудитория],
       CASE WHEN a.IsPresent = 1 THEN N'был' ELSE N'не был' END AS [Посещение], a.Grade AS [Оценка]
FROM Attendance a JOIN Lessons l ON l.LessonId = a.LessonId JOIN Courses c ON c.CourseId = l.CourseId
JOIN Teachers t ON t.TeacherId = c.TeacherId
WHERE a.StudentId = @id ORDER BY l.LessonDate DESC", Db.P("@id", studentId));
        }

        public static DataTable Teachers()
        {
            return Db.Query(@"SELECT t.TeacherId, t.FullName AS [ФИО], t.Specialization AS [Специализация], t.Email, t.Phone AS [Телефон],
       (SELECT COUNT(*) FROM Courses c WHERE c.TeacherId = t.TeacherId) AS [Курсов]
FROM Teachers t ORDER BY t.FullName");
        }

        public static void SaveTeacher(int? id, string fullName, string specialization, string email, string phone)
        {
            if (id == null)
                Db.Exec("INSERT INTO Teachers (FullName, Specialization, Email, Phone) VALUES (@n, @s, @e, @p)",
                    Db.P("@n", fullName), Db.P("@s", specialization), Db.P("@e", email), Db.P("@p", phone));
            else
                Db.Exec("UPDATE Teachers SET FullName = @n, Specialization = @s, Email = @e, Phone = @p WHERE TeacherId = @id",
                    Db.P("@n", fullName), Db.P("@s", specialization), Db.P("@e", email), Db.P("@p", phone), Db.P("@id", id));
        }

        /// <summary>История оплат с фильтрами (любой фильтр может быть пустым = null).</summary>
        public static DataTable Payments(object studentId, object typeId, DateTime? from, DateTime? to, decimal? minSum, decimal? maxSum)
        {
            return Db.Query(@"
SELECT p.PaymentId, p.PaidAt AS [Дата оплаты], s.FullName AS [Студент], pt.Name AS [Тип платежа],
       ISNULL(p.Note, pt.Name) AS [Наименование], p.Amount AS [Сумма, руб.], ISNULL(pr.Name, N'—') AS [Партнёр]
FROM Payments p JOIN Students s ON s.StudentId = p.StudentId JOIN PaymentTypes pt ON pt.PaymentTypeId = p.PaymentTypeId
LEFT JOIN Partners pr ON pr.PartnerId = p.PartnerId
WHERE (@s IS NULL OR p.StudentId = @s) AND (@t IS NULL OR p.PaymentTypeId = @t)
  AND (@from IS NULL OR p.PaidAt >= @from) AND (@to IS NULL OR p.PaidAt <= @to)
  AND (@min IS NULL OR p.Amount >= @min) AND (@max IS NULL OR p.Amount <= @max)
ORDER BY p.PaidAt DESC, p.PaymentId DESC",
                Db.P("@s", studentId), Db.P("@t", typeId), Db.P("@from", from), Db.P("@to", to), Db.P("@min", minSum), Db.P("@max", maxSum));
        }

        /// <summary>Начислено, оплачено и задолженность студента.</summary>
        public static decimal[] Balance(int studentId)
        {
            decimal charged = Convert.ToDecimal(Db.Scalar("SELECT ISNULL(SUM(Amount), 0) FROM Charges WHERE StudentId = @id", Db.P("@id", studentId)));
            decimal paid = Convert.ToDecimal(Db.Scalar("SELECT ISNULL(SUM(Amount), 0) FROM Payments WHERE StudentId = @id", Db.P("@id", studentId)));
            return new[] { charged, paid, charged - paid };
        }

        public static void AddPayment(int studentId, int typeId, object partnerId, decimal amount, DateTime paidAt, string note)
        {
            Db.Exec("INSERT INTO Payments (StudentId, PaymentTypeId, PartnerId, Amount, PaidAt, Note) VALUES (@s, @t, @pr, @a, @d, @n)",
                Db.P("@s", studentId), Db.P("@t", typeId), Db.P("@pr", partnerId), Db.P("@a", amount), Db.P("@d", paidAt), Db.P("@n", note));
        }
    }
}
