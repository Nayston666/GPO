using System;
using System.Numerics;
using MathApp.Models;

namespace MathApp.Core
{
    public static class TransmittingAntenna
    {
        public static Complex[] Process(MathTool tool, Complex[] input, double dt, Complex[] inputSpectrum, out Complex[] spectrum)
        {
            var h = AntennaCharacteristic.Load(tool.AntennaCharacteristicPath);
            h.Validate(0.5 / dt);
            spectrum = AntennaSignal.Spectrum(input, inputSpectrum);
            double k = Math.Sqrt((120 * Math.PI) / (2 * AntennaSignal.Resistance(tool) * Math.PI));
            double df = 1.0 / (dt * spectrum.Length);
            for (int i = 0; i < spectrum.Length; i++)
                spectrum[i] *= h.GetFunc(i, spectrum.Length, df) * k;
            return AntennaSignal.TimeSignal(spectrum, input);
        }
    }
}
