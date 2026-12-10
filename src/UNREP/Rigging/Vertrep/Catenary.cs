// Catenary excerpt from Foucault's VERTREP 0.5.5 rope kit. See LICENSE.
using System;

namespace UnrepRigging.Vertrep
{
    internal static class TransferMath
    {
        /// <summary>
        /// A catenary from (0, 0) to (span, rise) whose lowest point is depth below the start:
        /// y(x) = a (cosh((x - x0) / a) - 1) - depth. Solves for a and x0. With depth 0 it leaves the start
        /// level. False when the inputs don't allow one (no span, or the end below the asked low point).
        /// </summary>
        public static bool CatenaryFit(double span, double rise, double depth, out double a, out double x0)
        {
            a = 0; x0 = 0;
            depth = Math.Max(0, depth);
            if (!(span > 1e-9) || rise + depth < -1e-12) return false;
            double up = Math.Max(0, rise + depth);
            if (depth < 1e-12 && up < 1e-12) return false;                    // a straight level line
            // span = a (acosh(1 + depth / a) + acosh(1 + up / a)), which grows with a.
            double lo = 1e-9 * span, hi = span;
            for (int i = 0; i < 80 && Width(hi, depth, up) < span; i++) hi *= 2;
            for (int i = 0; i < 80; i++)
            {
                double mid = (lo + hi) / 2;
                if (Width(mid, depth, up) < span) lo = mid; else hi = mid;
            }
            a = (lo + hi) / 2;
            x0 = a * Acosh(1 + depth / a);
            return a > 0 && !double.IsNaN(a) && !double.IsInfinity(a);
        }

        /// <summary>Height of that catenary at x (0 at the start).</summary>
        public static double CatenaryY(double x, double a, double x0, double depth) => a * (Math.Cosh((x - x0) / a) - 1) - Math.Max(0, depth);

        private static double Acosh(double v) => v <= 1 ? 0 : Math.Log(v + Math.Sqrt(v * v - 1));
        private static double Width(double a, double depth, double up) => a * (Acosh(1 + depth / a) + Acosh(1 + up / a));
    }

}
