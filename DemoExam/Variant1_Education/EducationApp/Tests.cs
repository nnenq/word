// Набор проверок модуля: граничные значения рейтинга, расчёт стоимости и работа с базой данных.
using System;
using System.Collections.Generic;
using System.Data;

namespace EducationApp
{
    static class Tests
    {
        public static List<TestResult> RunAll()
        {
            var r = new List<TestResult>();
            // 1. Рейтинг по среднему баллу — граничные значения
            r.Add(new TestResult("Рейтинг: средний балл 3.49", 0, Calc.RatingPercent(3.49m)));
            r.Add(new TestResult("Рейтинг: средний балл 3.50", 25, Calc.RatingPercent(3.50m)));
            r.Add(new TestResult("Рейтинг: средний балл 3.99", 25, Calc.RatingPercent(3.99m)));
            r.Add(new TestResult("Рейтинг: средний балл 4.00", 50, Calc.RatingPercent(4.00m)));
            r.Add(new TestResult("Рейтинг: средний балл 4.49", 50, Calc.RatingPercent(4.49m)));
            r.Add(new TestResult("Рейтинг: средний балл 4.50", 100, Calc.RatingPercent(4.50m)));
            r.Add(new TestResult("Рейтинг: средний балл 5.00", 100, Calc.RatingPercent(5m)));
            r.Add(new TestResult("Доступно курсов: 50 % от 4", 2, Calc.AvailableBonusCourses(50, 4)));
            // 2. Стоимость обучения
            var k = new Dictionary<int, decimal> { { 1, 1.0m }, { 2, 1.2m }, { 3, 0.8m } };
            r.Add(new TestResult("Стоимость: лекции 10 ч × 500, без скидки", 5000.00m, Calc.TrainingCost(1, 1, 10, 500, 0, k)));
            r.Add(new TestResult("Стоимость: семинары 10 ч × 500, скидка 30 %", 4200.00m, Calc.TrainingCost(1, 2, 10, 500, 30, k)));
            r.Add(new TestResult("Стоимость: онлайн 20 ч × 300, наценка 10 %", 5280.00m, Calc.TrainingCost(1, 3, 20, 300, -10, k)));
            r.Add(new TestResult("Стоимость: неизвестный тип материала", -1m, Calc.TrainingCost(1, 99, 10, 500, 0, k)));
            r.Add(new TestResult("Стоимость: 0 часов", -1m, Calc.TrainingCost(1, 1, 0, 500, 0, k)));
            r.Add(new TestResult("Стоимость: скидка больше 100 %", -1m, Calc.TrainingCost(1, 1, 10, 500, 150, k)));
            // 3. Работа с базой данных
            try
            {
                DataTable all = Repo.Students(null, null);
                r.Add(new TestResult("БД: в списке 12 студентов", 12, all.Rows.Count));
                object id = Db.Scalar("SELECT StudentId FROM Students WHERE Email = N'ivanov@student.ru'");
                r.Add(new TestResult("БД: рейтинг Иванова (4.80) из базы", 100, Calc.StudentRating(Convert.ToInt32(id))));
                r.Add(new TestResult("БД: рейтинг несуществующего студента", -1, Calc.StudentRating(-5)));
                r.Add(new TestResult("БД: стоимость для несуществующего курса", -1m, Calc.TrainingCost(999, 1, 10, 500, 0)));
                r.Add(new TestResult("БД: долг Сидорова 45000 + 2500 − 20000", 27500.00m, Repo.Balance(3)[2]));
                r.Add(new TestResult("БД: фильтр оплат по типу «За курс»", 1, Repo.Payments(null, 1, null, null, null, null).Rows.Count));
                r.Add(new TestResult("БД: фильтр оплат по сумме ≥ 40000", 3, Repo.Payments(null, null, null, null, 40000m, null).Rows.Count));
                r.Add(new TestResult("БД: история посещений Иванова", 3, Repo.History(1).Rows.Count));
                string dupError = "нет";
                try { Repo.SaveStudent(null, "Тест Дубль Email", 1, 4m, DateTime.Today, "ivanov@student.ru", null, null); }
                catch (Exception ex) { dupError = Db.ErrorText(ex).StartsWith("Такая запись") ? "да" : ex.Message; }
                r.Add(new TestResult("БД: повторный email отклоняется", "да", dupError));
            }
            catch (Exception ex)
            {
                r.Add(new TestResult("БД: подключение и запросы", "без ошибок", Db.ErrorText(ex)));
            }
            return r;
        }
    }
}
