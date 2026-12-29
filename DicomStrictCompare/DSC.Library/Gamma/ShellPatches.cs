using System;
using System.Collections.Generic;
using System.Linq;

namespace DSC.Library.Gamma
{
    /// <summary>
    /// A shell's points in small groups of neighbours, each led by its most central point. When the dose at that point is
    /// farther from the target than the dose can change across the group, none of the group can matter.
    /// </summary>
    internal static class ShellPatches
    {
        internal const int Points = 48;   // a group's size, about

        /// <summary>The order that puts each group together, its central point first, and each group's (count, radius in mm).</summary>
        internal static (int[] Order, List<(int Count, double Radius)> Groups) Of(double[][] shell)
        {
            int n = shell[0].Length, dims = shell.Length, side = Math.Max(1, (int)Math.Round(Math.Sqrt(n / (6.0 * Points))));
            var groups = new Dictionary<int, List<int>>();
            for (int p = 0; p < n; p++)
            {
                // The face of a cube round the shell the point is on, and the square of that face.
                int face = 0;
                for (int d = 1; d < dims; d++) if (Math.Abs(shell[d][p]) > Math.Abs(shell[face][p])) face = d;
                double most = Math.Abs(shell[face][p]);
                int key = 2 * face + (shell[face][p] < 0 ? 1 : 0);
                for (int d = 0; d < dims; d++)
                    if (d != face) key = key * side + (most == 0 ? 0 : Math.Min(side - 1, (int)((Math.Atan(shell[d][p] / most) / (Math.PI / 2) + 0.5) * side)));
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<int>();
                list.Add(p);
            }
            var order = new List<int>(n);
            var table = new List<(int, double)>();
            foreach (var list in groups.OrderBy(g => g.Key).Select(g => g.Value))
            {
                double Apart(int a, int b) { double s = 0; for (int d = 0; d < dims; d++) { double x = shell[d][a] - shell[d][b]; s += x * x; } return s; }
                int centre = list.MinBy(a => list.Max(b => Apart(a, b)));
                table.Add((list.Count, Math.Sqrt(list.Max(b => Apart(centre, b)))));
                order.Add(centre);
                order.AddRange(list.Where(p => p != centre));
            }
            return (order.ToArray(), table);
        }
    }
}
