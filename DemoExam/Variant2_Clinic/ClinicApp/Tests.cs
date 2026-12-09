// Набор проверок модуля: скидка (граничные значения), расчёт лекарств и работа с базой данных.
using System;
using System.Collections.Generic;
using System.Data;

namespace ClinicApp
{
    static class Tests
    {
        public static List<TestResult> RunAll()
        {
            var r = new List<TestResult>();
            // 1. Скидка по числу визитов — граничные значения
            r.Add(new TestResult("Скидка: 0 визитов", 0, Calc.DiscountPercent(0)));
            r.Add(new TestResult("Скидка: 3 визита", 0, Calc.DiscountPercent(3)));
            r.Add(new TestResult("Скидка: 4 визита", 5, Calc.DiscountPercent(4)));
            r.Add(new TestResult("Скидка: 7 визитов", 5, Calc.DiscountPercent(7)));
            r.Add(new TestResult("Скидка: 8 визитов", 10, Calc.DiscountPercent(8)));
            r.Add(new TestResult("Скидка: 15 визитов", 10, Calc.DiscountPercent(15)));
            r.Add(new TestResult("Скидка: 16 визитов", 15, Calc.DiscountPercent(16)));
            // 2. Количество лекарства: param1 × param2 × коэффициент × пациенты × (1 + брак)
            var k = new Dictionary<int, double> { { 1, 1.0 }, { 2, 1.1 } };
            var defect = new Dictionary<int, double> { { 1, 0.03 }, { 2, 0.05 } };
            r.Add(new TestResult("Лекарство: 200 мл × 5 дней × 1.1 × 3 пац. × 1.05", 3465, Calc.MedicineAmount(2, 2, 3, 200, 5, k, defect)));
            r.Add(new TestResult("Лекарство: 2 × 7 × 1.0 × 10 пац. × 1.03 (дробное отбрасывается)", 144, Calc.MedicineAmount(1, 1, 10, 2, 7, k, defect)));
            r.Add(new TestResult("Лекарство: неизвестный тип лечения", -1, Calc.MedicineAmount(9, 1, 1, 1, 1, k, defect)));
            r.Add(new TestResult("Лекарство: неизвестный тип препарата", -1, Calc.MedicineAmount(1, 9, 1, 1, 1, k, defect)));
            r.Add(new TestResult("Лекарство: 0 пациентов", -1, Calc.MedicineAmount(1, 1, 0, 1, 1, k, defect)));
            r.Add(new TestResult("Лекарство: отрицательная дозировка", -1, Calc.MedicineAmount(1, 1, 1, -5, 1, k, defect)));
            // 3. База данных
            try
            {
                r.Add(new TestResult("БД: 8 пациентов в списке", 8, Repo.Patients(null).Rows.Count));
                r.Add(new TestResult("БД: Смирнова — 16 визитов → 15 %", 15, Calc.PatientDiscount(6)));
                r.Add(new TestResult("БД: Сидоров — 7 визитов → 5 %", 5, Calc.PatientDiscount(3)));
                r.Add(new TestResult("БД: Николаев — старые визиты не считаются (3 → 0 %)", 0, Calc.PatientDiscount(7)));
                r.Add(new TestResult("БД: лекарство по коэффициентам из базы (капельница, физраствор)", 3465, Calc.MedicineAmount(2, 2, 3, 200, 5)));
                r.Add(new TestResult("БД: поставки партнёра «Протек»", 2, Repo.Supplies(2, null).Rows.Count));
                r.Add(new TestResult("БД: история приёмов Иванова (2 + отменённый)", 3, Repo.Appointments(1).Rows.Count));
                string dup = "нет";
                try { Repo.SavePatient(null, "Тест Дубль Полиса", new DateTime(1990, 1, 1), "М", "7700 1111 2222 3301", "адрес", "+7 (900) 000-00-00", null); }
                catch (Exception ex) { dup = Db.ErrorText(ex).StartsWith("Такая запись") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: повторный номер полиса отклоняется", "да", dup));
                string gender = "нет";
                try { Db.Exec("UPDATE Patients SET Gender = N'X' WHERE PatientId = 1"); }
                catch (Exception ex) { gender = Db.ErrorText(ex).StartsWith("Данные не прошли") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: неверный пол отклоняется ограничением CHECK", "да", gender));
            }
            catch (Exception ex)
            {
                r.Add(new TestResult("БД: подключение и запросы", "без ошибок", Db.ErrorText(ex)));
            }
            return r;
        }
    }
}
