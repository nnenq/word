// Расчётные функции: скидка постоянного пациента и количество лекарства на курс лечения.
using System;
using System.Collections.Generic;

namespace ClinicApp
{
    static class Calc
    {
        /// <summary>Скидка по числу визитов за последние 12 месяцев: до 3 — 0 %, 4–7 — 5 %, 8–15 — 10 %, больше 15 — 15 %.</summary>
        public static int DiscountPercent(int visitsLast12Months)
        {
            if (visitsLast12Months <= 3) return 0;
            if (visitsLast12Months <= 7) return 5;
            if (visitsLast12Months <= 15) return 10;
            return 15;
        }

        /// <summary>Скидка пациента прямо из базы данных (считаются состоявшиеся приёмы за 12 месяцев).</summary>
        public static int PatientDiscount(int patientId)
        {
            return DiscountPercent(Repo.VisitsLast12Months(patientId));
        }

        /// <summary>
        /// Количество лекарства на курс лечения с учётом брака:
        /// на одного пациента = param1 × param2 × коэффициент лечения; всего = на одного × пациентов × (1 + процент брака).
        /// Неизвестный тип лечения или препарата, неверные параметры — результат −1.
        /// </summary>
        public static int MedicineAmount(int productTypeId, int materialTypeId, int quantity, double param1, double param2,
                                         IDictionary<int, double> treatmentCoefficients, IDictionary<int, double> defectRates)
        {
            double treatmentCoefficient, defectRate;
            if (!treatmentCoefficients.TryGetValue(productTypeId, out treatmentCoefficient)) return -1;
            if (!defectRates.TryGetValue(materialTypeId, out defectRate)) return -1;
            if (quantity <= 0 || param1 <= 0 || param2 <= 0) return -1;
            double materialPerUnit = param1 * param2 * treatmentCoefficient;
            double total = materialPerUnit * quantity * (1 + defectRate);
            return (int)total;
        }

        /// <summary>То же, но коэффициенты и проценты брака берутся из базы данных.</summary>
        public static int MedicineAmount(int productTypeId, int materialTypeId, int quantity, double param1, double param2)
        {
            return MedicineAmount(productTypeId, materialTypeId, quantity, param1, param2, Repo.TreatmentCoefficients(), Repo.DefectRates());
        }
    }
}
