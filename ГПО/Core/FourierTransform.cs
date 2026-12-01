using System;
using System.Numerics;

namespace MathApp.Core
{
    // Radix-2 FFT: same DFT convention as the supplied recursive implementation.
    public static class FourierTransform
    {
        public static bool IsPowerOfTwo(int n) => n > 0 && (n & (n - 1)) == 0;

        public static int NextPowerOfTwo(int n)
        {
            if (n <= 0 || n > (1 << 29)) throw new ArgumentOutOfRangeException(nameof(n));
            int p = 1;
            while (p < n) p <<= 1;
            return p;
        }

        public static void FFT(Complex[] data) => Transform(data, false);
        public static void IFFT(Complex[] data) => Transform(data, true);

        private static void Transform(Complex[] x, bool inverse)
        {
            if (x == null) throw new ArgumentNullException(nameof(x));
            int n = x.Length;
            if (!IsPowerOfTwo(n)) throw new ArgumentException("Размер FFT должен быть степенью двойки.");
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { Complex t = x[i]; x[i] = x[j]; x[j] = t; }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double angle = (inverse ? 2 : -2) * Math.PI / len;
                Complex root = new Complex(Math.Cos(angle), Math.Sin(angle));
                for (int i = 0; i < n; i += len)
                {
                    Complex w = Complex.One;
                    for (int j = 0; j < len / 2; j++)
                    {
                        Complex a = x[i + j], b = x[i + j + len / 2] * w;
                        x[i + j] = a + b;
                        x[i + j + len / 2] = a - b;
                        w *= root;
                        // Bound numerical drift in very long transforms.
                        if ((j & 255) == 255)
                            w = new Complex(Math.Cos(angle * (j + 1)), Math.Sin(angle * (j + 1)));
                    }
                }
                if (len == n) break;
            }
            if (inverse)
                for (int i = 0; i < n; i++) x[i] /= n;
        }
    }
}
