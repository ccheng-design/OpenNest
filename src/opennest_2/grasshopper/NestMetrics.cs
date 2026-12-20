using System;
using System.Collections.Generic;

namespace opennest_2
{
    internal static class NestMetrics
    {
        internal static string Duration(TimeSpan elapsed)
        {
            if (elapsed.TotalSeconds < 1) return Math.Round(elapsed.TotalMilliseconds) + " ms";
            if (elapsed.TotalSeconds < 60) return elapsed.TotalSeconds.ToString("0.00") + " s";
            return (int)elapsed.TotalMinutes + "m " + elapsed.Seconds.ToString("00") + "s";
        }

        // Ring zero is the exterior. Hole winding is independent of the exterior.
        internal static double NetArea<T>(List<T> rings, Func<T,double> area)
        {
            double sum = 0;
            for (int i = 0; i < rings.Count; ++i)
            {
                double value = Math.Abs(area(rings[i]));
                if (!(value > 0) || double.IsInfinity(value)) return double.NaN;
                sum += i == 0 ? value : -value;
            }
            return sum > 0 ? sum : double.NaN;
        }

        internal static double[] Utilization(double[] stock, List<List<int>> sheetIds,
            Func<int,double> partArea)
        {
            var totals = new double[stock.Length];
            for (int i = 0; i < sheetIds.Count; ++i)
            {
                double? area = null;
                foreach (int sheet in sheetIds[i])
                {
                    if (sheet < 0) continue;
                    if (sheet >= totals.Length)
                        throw new InvalidOperationException("No output sheet for Sheet Id " + sheet);
                    if (!area.HasValue) area = partArea(i);
                    totals[sheet] += area.Value;
                }
            }
            for (int i=0; i<stock.Length; ++i)
                totals[i] = stock[i] > 0 ? 100.0 * totals[i] / stock[i] : double.NaN;
            return totals;
        }
    }
}
