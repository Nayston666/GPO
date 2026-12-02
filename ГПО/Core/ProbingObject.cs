using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;

namespace MathApp.Core
{
    /// <summary>
    /// Nonlinear scattering model adapted from Scattering.ScatteringObject (ProbingModel).
    /// The original real-input result is preserved on the original sampling grid.
    /// </summary>
    public sealed class ProbingObject
    {
        public const double ReferenceSamplingRate = 16e9;
        public const double Tau = 0.57e-9;
        public const double A2 = 3.72e-5;
        private readonly Complex[] hn;

        public ProbingObject(string path = null)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                using (var stream = typeof(ProbingObject).Assembly.GetManifestResourceStream("MathApp.Data.ProbingHnn.txt"))
                {
                    if (stream == null) throw new InvalidOperationException("Не найдена встроенная характеристика Hn. Пересоберите проект.");
                    using (var reader = new StreamReader(stream)) hn = LoadHn(reader);
                }
            }
            else
            {
                using (var reader = File.OpenText(path)) hn = LoadHn(reader);
            }
        }

        private static Complex[] LoadHn(TextReader reader)
        {
            var values = new List<Complex>();
            int lineNumber = 0;
            string raw;
            while ((raw = reader.ReadLine()) != null)
            {
                lineNumber++;
                string row = raw.Trim();
                if (row.Length == 0 || row.StartsWith("#")) continue;
                string[] columns = row.Split(new[] { '\t', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
                double re, im;
                if (columns.Length != 2 || !TryNumber(columns[0], out re) || !TryNumber(columns[1], out im))
                    throw new FormatException("Hn: строка " + lineNumber + ": ожидаются два конечных числа Re и Im.");
                values.Add(new Complex(re, im));
                if (values.Count > 1048577) throw new FormatException("Слишком большая таблица Hn.");
            }
            if (values.Count < 2 || !FourierTransform.IsPowerOfTwo(2 * (values.Count - 1)))
                throw new FormatException("Hn должна содержать N/2+1 строк, где N — степень двойки (для исходной модели 4097 строк).");
            return values.ToArray();
        }

        private static bool TryNumber(string text, out double value)
        {
            return double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        public static void ValidateTimeStep(double dt)
        {
            if (dt <= 0 || double.IsNaN(dt) || double.IsInfinity(dt) ||
                double.IsInfinity(1.0 / dt) || 1.0 / dt > ReferenceSamplingRate * (1 + 1e-12))
                throw new InvalidOperationException("Для характеристики Hn допустима положительная Fs не выше 16 ГГц (полоса Hn до 8 ГГц).");
        }

        // Hn in the supplied file covers 0..8 GHz with N/2+1 uniformly spaced bins.
        // For a different simulation grid interpolate real and imaginary parts.
        private Complex ResponseAt(double frequency)
        {
            double index = Math.Min(hn.Length - 1, Math.Abs(frequency) / (ReferenceSamplingRate * 0.5) * (hn.Length - 1));
            int i = (int)Math.Floor(index);
            Complex value = i == hn.Length - 1 ? hn[i] : hn[i] + (hn[i + 1] - hn[i]) * (index - i);
            return frequency < 0 ? Complex.Conjugate(value) : value;
        }

        public Complex[] Process(Complex[] input, double dt, out double influence, out double maxAbs)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.Length < 2) throw new ArgumentException("Для объекта зондирования нужно не менее двух отсчётов.");
            ValidateTimeStep(dt);
            foreach (var v in input)
                if (!AntennaSignal.IsFinite(v)) throw new ArgumentException("Вход объекта содержит неконечные значения.");

            bool realInput = !AntennaSignal.HasImaginary(input);
            var x = AntennaSignal.Spectrum(input, null);
            int n = x.Length;
            double df = 1.0 / dt / n;
            var filtered = new Complex[n];
            var scattered = new Complex[n];
            for (int k = 0; k < n; k++)
            {
                double f = (k <= n / 2 ? k : k - n) * df;
                Complex ha = Complex.One / new Complex(1.0, 2 * Math.PI * f * Tau);
                Complex h = ResponseAt(f);
                // The one-sided IFFT in the source takes only the real part.
                // DC and the unpaired Nyquist bin therefore have real coefficients.
                if (k == 0 || k == n / 2)
                {
                    ha = new Complex(ha.Real, 0);
                    h = new Complex(h.Real, 0);
                }
                filtered[k] = x[k] * ha;
                scattered[k] = x[k] * h;
            }
            FourierTransform.IFFT(filtered);
            maxAbs = 0.0;
            foreach (var v in filtered)
            {
                if (!AntennaSignal.IsFinite(v)) throw new InvalidOperationException("Неконечный результат Ha.");
                // Extension for genuinely complex inputs: use complex magnitude.
                maxAbs = Math.Max(maxAbs, realInput ? Math.Abs(v.Real) : v.Magnitude);
            }
            influence = A2 * maxAbs * maxAbs;
            if (double.IsNaN(influence) || double.IsInfinity(influence)) throw new InvalidOperationException("Переполнение функционала A[e].");

            FourierTransform.IFFT(scattered);
            Array.Resize(ref scattered, input.Length);
            for (int k = 0; k < scattered.Length; k++)
            {
                // A proven real input has a real output; do not strip Im otherwise.
                scattered[k] = realInput ? new Complex(scattered[k].Real * influence, 0) : scattered[k] * influence;
                if (!AntennaSignal.IsFinite(scattered[k])) throw new InvalidOperationException("Неконечный отклик объекта зондирования.");
            }
            return scattered;
        }
    }
}
