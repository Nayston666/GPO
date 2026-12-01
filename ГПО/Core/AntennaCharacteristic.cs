using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using MathApp.Models;

namespace MathApp.Core
{
    public sealed class AntennaCharacteristic
    {
        private readonly double[] frequency;
        private readonly Complex[] response;
        private AntennaCharacteristic(double[] frequency, Complex[] response)
        { this.frequency = frequency; this.response = response; }

        // Explicit provisional format: f_Hz;Re;Im, positive frequencies including DC.
        // A missing file means an explicitly labelled ideal test response H=1.
        public static AntennaCharacteristic Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return new AntennaCharacteristic(null, null);
            var f = new List<double>(); var h = new List<Complex>();
            int line = 0;
            foreach (string raw in File.ReadLines(path))
            {
                line++;
                string row = raw.Trim();
                if (row.Length == 0 || row.StartsWith("#")) continue;
                string[] p = row.Split(new[] { ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 3 && p[0].Equals("f_Hz", StringComparison.OrdinalIgnoreCase)) continue;
                double a, b, c;
                if (p.Length != 3 || !TryNumber(p[0], out a) || !TryNumber(p[1], out b) || !TryNumber(p[2], out c) ||
                    a < 0 || (f.Count > 0 && a <= f[f.Count - 1]))
                    throw new FormatException("Характеристика: неверная строка " + line + ". Формат: f_Hz;Re;Im (частоты возрастают).");
                f.Add(a); h.Add(new Complex(b, c));
            }
            if (f.Count < 2 || f[0] != 0) throw new FormatException("Характеристика должна начинаться с 0 Гц и содержать не менее двух строк.");
            return new AntennaCharacteristic(f.ToArray(), h.ToArray());
        }

        private static bool TryNumber(string s, out double v)
        {
            return (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ||
                    double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out v)) &&
                    !double.IsNaN(v) && !double.IsInfinity(v);
        }

        public void Validate(double nyquist)
        {
            if (frequency != null && frequency[frequency.Length - 1] < nyquist * (1 - 1e-12))
                throw new InvalidOperationException("Характеристика антенны не покрывает диапазон до Fs/2 = " + nyquist.ToString("G6") + " Гц.");
        }

        public Complex GetFunc(int i, int n, double df)
        {
            if (response == null) return Complex.One;
            int pos = i <= n / 2 ? i : n - i;
            double f = pos * df;
            int j = Array.BinarySearch(frequency, f);
            Complex value;
            if (j >= 0) value = response[j];
            else
            {
                j = ~j;
                if (j == frequency.Length) value = response[j - 1]; // only roundoff after Validate
                else if (j == 0) value = response[0];
                else
                {
                    double t = (f - frequency[j - 1]) / (frequency[j] - frequency[j - 1]);
                    value = response[j - 1] * (1 - t) + response[j] * t;
                }
            }
            // Same conjugate symmetry, real DC and Nyquist as GetFunc in the source.
            if (i == 0 || (n % 2 == 0 && i == n / 2)) return new Complex(value.Real, 0);
            return i > n / 2 ? Complex.Conjugate(value) : value;
        }
    }

    internal static class AntennaSignal
    {
        public static Complex[] Spectrum(Complex[] input, Complex[] cachedSpectrum)
        {
            if (cachedSpectrum != null) return (Complex[])cachedSpectrum.Clone();
            var spectrum = new Complex[FourierTransform.NextPowerOfTwo(input.Length)];
            Array.Copy(input, spectrum, input.Length);
            FourierTransform.FFT(spectrum);
            // A real time sequence has an exactly Hermitian spectrum mathematically.
            // Remove only numerical roundoff in this proven real-input case.
            bool realInput = true;
            foreach (var v in input) if (v.Imaginary != 0) { realInput = false; break; }
            if (realInput)
            {
                int n = spectrum.Length;
                spectrum[0] = new Complex(spectrum[0].Real, 0);
                if (n > 1) spectrum[n / 2] = new Complex(spectrum[n / 2].Real, 0);
                for (int i = 1; i < n / 2; i++) spectrum[n - i] = Complex.Conjugate(spectrum[i]);
            }
            return spectrum;
        }
        public static Complex[] TimeSignal(Complex[] spectrum, Complex[] input)
        {
            var result = (Complex[])spectrum.Clone();
            FourierTransform.IFFT(result);
            Array.Resize(ref result, input.Length);
            // Only a provably Hermitian spectrum permits removal of IFFT roundoff.
            // In particular, never infer that a cached spectrum is real from cropped samples.
            int n = spectrum.Length;
            bool realOutput = spectrum[0].Imaginary == 0 && (n == 1 || spectrum[n / 2].Imaginary == 0);
            for (int i = 1; realOutput && i < n / 2; i++)
                realOutput = spectrum[n - i] == Complex.Conjugate(spectrum[i]);
            if (realOutput)
                for (int i = 0; i < result.Length; i++) result[i] = new Complex(result[i].Real, 0);
            return result;
        }
        public static double Resistance(MathTool tool)
        {
            double r = tool.AntennaResistance;
            if (r <= 0 || double.IsNaN(r) || double.IsInfinity(r)) throw new InvalidOperationException("Сопротивление антенны должно быть положительным.");
            return r;
        }
        public static bool IsFinite(Complex x) => !double.IsNaN(x.Real) && !double.IsInfinity(x.Real) && !double.IsNaN(x.Imaginary) && !double.IsInfinity(x.Imaginary);
        public static bool HasImaginary(IReadOnlyList<Complex> x)
        {
            for (int i = 0; i < x.Count; i++) if (x[i].Imaginary != 0) return true;
            return false;
        }
        public static string Display(Complex z)
        {
            if (z.Imaginary == 0) return z.Real.ToString("F2");
            return z.Real.ToString("G4") + (z.Imaginary < 0 ? " - " : " + ") + Math.Abs(z.Imaginary).ToString("G4") + "j";
        }
    }
}
