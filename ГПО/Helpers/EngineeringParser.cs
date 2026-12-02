using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MathApp.Helpers
{
    public static class EngineeringParser
    {
        /// <summary>
        /// Поддерживает:
        ///
        /// Обычные числа:
        /// 2
        /// 0.5
        /// 1e-3
        ///
        /// Инженерные суффиксы:
        /// 500m
        /// 100u
        /// 20n
        /// 2k
        ///
        /// Число + единица:
        /// 2 Hz
        /// 5 V
        /// 0.5 s
        ///
        /// Префикс + единица:
        /// 500 ms
        /// 500ms
        /// 100 us
        /// 100 µs
        /// 20 ns
        /// 2 kHz
        /// 5 mV
        ///
        /// Внутри значение возвращается в базовых единицах SI.
        /// </summary>
        public static bool TryParse(string input, out double value)
        {
            return TryParse(input, out value, null);
        }

        // null: произвольная известная единица; "": безразмерная величина.
        // В обоих случаях допустимы числа без единиц и отдельные SI-префиксы.
        public static bool TryParse(string input, out double value, string expectedUnit)
        {
            value = 0.0;
            if (string.IsNullOrWhiteSpace(input)) return false;

            string text = input.Trim().Replace(',', '.').Replace('μ', 'u').Replace('µ', 'u');
            var match = Regex.Match(text,
                @"^\s*(?<number>[+-]?(?:(?:\d+(?:\.\d*)?)|(?:\.\d+))(?:[eE][+-]?\d+)?)\s*(?<suffix>[A-Za-z°²/Ω]*(?:\s+[A-Za-z°²/Ω]+)?)\s*$",
                RegexOptions.CultureInvariant);
            if (!match.Success || !double.TryParse(match.Groups["number"].Value,
                NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                return false;

            string suffix = Regex.Replace(match.Groups["suffix"].Value, @"\s+", "");
            double multiplier = 1.0;
            if (suffix.Length != 0)
            {
                // В поле расстояния "m" означает метры. В безразмерном поле
                // и в старом API одиночный "m" по-прежнему означает milli.
                if (expectedUnit != null && UnitMatches(suffix, expectedUnit)) { }
                else if (TryPrefix(suffix, out multiplier)) { }
                else if (IsAllowedUnit(suffix, expectedUnit)) { multiplier = 1.0; }
                else if (suffix.Length > 1 && TryPrefix(suffix.Substring(0, 1), out multiplier) &&
                         IsAllowedUnit(suffix.Substring(1), expectedUnit))
                {
                    if (suffix.Substring(1) == "m²") multiplier *= multiplier;
                }
                else return false;
            }

            double result = number * multiplier;
            if (double.IsNaN(result) || double.IsInfinity(result)) return false;
            value = result;
            return true;
        }

        private static bool TryPrefix(string prefix, out double multiplier)
        {
            switch (prefix)
            {
                case "a": multiplier = 1e-18; return true;
                case "f": multiplier = 1e-15; return true;
                case "p": multiplier = 1e-12; return true;
                case "n": multiplier = 1e-9; return true;
                case "u": multiplier = 1e-6; return true;
                case "m": multiplier = 1e-3; return true;
                case "k": multiplier = 1e3; return true;
                case "M": multiplier = 1e6; return true;
                case "G": multiplier = 1e9; return true;
                case "T": multiplier = 1e12; return true;
                default: multiplier = 1.0; return false;
            }
        }

        private static readonly string[] KnownUnits =
        {
            "s", "Hz", "V", "m", "m²", "°", "dB", "dB/m", "Ω",
            "A", "W", "F", "H", "J", "C", "rad", "Pa", "K"
        };

        private static bool UnitMatches(string unit, string expected)
        {
            if (expected == "Hz" || expected == "dB" || expected == "dB/m")
                return string.Equals(unit, expected, StringComparison.OrdinalIgnoreCase);
            if (expected == "Ω" && string.Equals(unit, "Ohm", StringComparison.OrdinalIgnoreCase)) return true;
            if (expected == "°" && string.Equals(unit, "deg", StringComparison.OrdinalIgnoreCase)) return true;
            return string.Equals(unit, expected, StringComparison.Ordinal);
        }

        private static bool IsAllowedUnit(string unit, string expected)
        {
            if (expected != null) return expected.Length != 0 && UnitMatches(unit, expected);
            foreach (string known in KnownUnits)
                if (UnitMatches(unit, known)) return true;
            return false;
        }

        /// <summary>
        /// Форматирует значение в инженерном виде.
        /// Для секунд выводит s / ms / us / ns / ps / fs / as.
        /// </summary>
        public static string ToEngineeringString(
            double value,
            string unit = "")
        {
            if (value == 0.0)
            {
                if (string.IsNullOrEmpty(unit))
                    return "0";

                return "0 " + unit;
            }

            double abs = Math.Abs(value);

            // Для площади префикс относится к длине в квадрате.
            // Выводим значение в базовых м², чтобы исключить неоднозначность.
            if (unit == "m²")
                return value.ToString("G17", CultureInfo.InvariantCulture) + " m²";

            // Для времени делаем привычный вывод.
            if (string.Equals(
                unit,
                "s",
                StringComparison.OrdinalIgnoreCase))
            {
                if (abs >= 1.0)
                    return $"{value:F6} s";

                if (abs >= 1e-3)
                    return $"{value * 1e3:F3} ms";

                if (abs >= 1e-6)
                    return $"{value * 1e6:F3} us";

                if (abs >= 1e-9)
                    return $"{value * 1e9:F3} ns";

                if (abs >= 1e-12)
                    return $"{value * 1e12:F3} ps";

                if (abs >= 1e-15)
                    return $"{value * 1e15:F3} fs";

                return $"{value * 1e18:F3} as";
            }

            // Остальные величины.
            if (abs >= 1e9)
                return $"{value / 1e9:F3} G{unit}";

            if (abs >= 1e6)
                return $"{value / 1e6:F3} M{unit}";

            if (abs >= 1e3)
                return $"{value / 1e3:F3} k{unit}";

            if (abs >= 1.0)
            {
                if (string.IsNullOrEmpty(unit))
                    return $"{value:F6}";

                return $"{value:F6} {unit}";
            }

            if (abs >= 1e-3)
                return $"{value * 1e3:F3} m{unit}";

            if (abs >= 1e-6)
                return $"{value * 1e6:F3} u{unit}";

            if (abs >= 1e-9)
                return $"{value * 1e9:F3} n{unit}";

            if (abs >= 1e-12)
                return $"{value * 1e12:F3} p{unit}";

            if (string.IsNullOrEmpty(unit))
            {
                return value.ToString(
                    "E3",
                    CultureInfo.InvariantCulture);
            }

            return value.ToString(
                       "E3",
                       CultureInfo.InvariantCulture) +
                   " " +
                   unit;
        }
    }
}
