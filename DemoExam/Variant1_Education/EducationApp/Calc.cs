// Расчётные функции: рейтинг студента (доступ к бонусным курсам) и стоимость обучения.
using System;
using System.Collections.Generic;

namespace EducationApp
{
    static class Calc
    {
        /// <summary>
        /// Процент доступа к бонусным курсам по среднему баллу:
        /// &lt; 3.5 — 0 %; 3.5–4.0 — 25 %; 4.0–4.5 — 50 %; 4.5–5.0 — 100 %.
        /// </summary>
        public static int RatingPercent(decimal averageScore)
        {
            if (averageScore < 3.5m) return 0;
            if (averageScore < 4.0m) return 25;
            if (averageScore < 4.5m) return 50;
            return 100;
        }

        /// <summary>Сколько бонусных курсов доступно при данном проценте доступа.</summary>
        public static int AvailableBonusCourses(int percent, int totalBonusCourses)
        {
            return totalBonusCourses * percent / 100;
        }

        /// <summary>Рейтинг студента прямо из базы данных: средний балл → процент доступа.</summary>
        public static int StudentRating(int studentId)
        {
            object avg = Db.Scalar("SELECT AverageScore FROM Students WHERE StudentId = @id", Db.P("@id", studentId));
            return avg == null ? -1 : RatingPercent(Convert.ToDecimal(avg));
        }

        /// <summary>
        /// Стоимость обучения: часы × цена за единицу × коэффициент типа материала × (1 − скидка партнёра / 100).
        /// discountPercent может быть отрицательным — это наценка. Неверные данные — результат −1.
        /// </summary>
        public static decimal TrainingCost(int courseId, int materialTypeId, int hours, decimal unitPrice, decimal discountPercent,
                                           IDictionary<int, decimal> materialCoefficients)
        {
            if (courseId <= 0 || hours <= 0 || unitPrice < 0 || discountPercent > 100 || discountPercent < -100) return -1;
            decimal coefficient;
            if (!materialCoefficients.TryGetValue(materialTypeId, out coefficient)) return -1;
            decimal cost = hours * unitPrice * coefficient * (1 - discountPercent / 100m);
            return Math.Round(cost, 2);
        }

        /// <summary>То же, но коэффициенты типов материала и проверка курса берутся из базы данных.</summary>
        public static decimal TrainingCost(int courseId, int materialTypeId, int hours, decimal unitPrice, decimal discountPercent)
        {
            if (Db.Scalar("SELECT COUNT(*) FROM Courses WHERE CourseId = @id", Db.P("@id", courseId)).Equals(0)) return -1;
            return TrainingCost(courseId, materialTypeId, hours, unitPrice, discountPercent, Repo.MaterialCoefficients());
        }
    }
}
