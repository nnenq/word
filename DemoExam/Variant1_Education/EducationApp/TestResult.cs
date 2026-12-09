// Результат одной проверки (используется окном «Тестирование»).
using System;

namespace EducationApp
{
    /// <summary>Результат одной проверки.</summary>
    class TestResult
    {
        public string Name, Expected, Actual;
        public bool Ok { get { return Expected == Actual; } }
        public TestResult(string name, object expected, object actual)
        {
            Name = name;
            Expected = Text(expected);
            Actual = Text(actual);
        }

        // числа сравниваем без лишних нулей: 5000.0 и 5000.00 — одно и то же
        private static string Text(object v)
        {
            if (v is decimal) return ((decimal)v).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            if (v is double) return ((double)v).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
