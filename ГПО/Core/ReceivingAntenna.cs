using System;
using System.Numerics;
using MathApp.Models;

namespace MathApp.Core
{
    public static class ReceivingAntenna
    {
        public static Complex[] Process(MathTool tool, Complex[] input, double dt, Complex[] inputSpectrum, out Complex[] spectrum)
        {
            var h = AntennaCharacteristic.Load(tool.AntennaCharacteristicPath);
            h.Validate(0.5 / dt);
            spectrum = AntennaSignal.Spectrum(input, inputSpectrum);
            int n = spectrum.Length;
            double df = 1.0 / (dt * n);
            // Formula restored from the commented receiving section of the source.
            double s = 300000000.0 * Math.Sqrt(AntennaSignal.Resistance(tool) / (240 * Math.PI));
            for (int i = 0; i < n; i++)
            {
                if (i == 0 || (n % 2 == 0 && i == n / 2)) { spectrum[i] = Complex.Zero; continue; }
                double f = (i <= n / 2 ? i : i - n) * df;
                double omega = 2 * Math.PI * Math.Abs(f);
                spectrum[i] *= (s / omega) * h.GetFunc(i, n, df);
            }
            return AntennaSignal.TimeSignal(spectrum, input);
        }
    }
}
