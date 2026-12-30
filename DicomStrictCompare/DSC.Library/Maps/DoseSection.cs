using System;
using System.Collections.Generic;
using DSC.Library.Profiles;

namespace DSC.Library.Maps
{
    /// <summary>
    /// A flat picture's worth of points in patient coordinates, to read a dose on: a plane through a point, or a cylinder
    /// about the patient's long axis, unwrapped (crcrewso, 2026-12-30, for arcs, which have no single depth dose). U runs
    /// across the picture, V up it, both ascending.
    /// </summary>
    public sealed class DoseSection
    {
        /// <summary>
        /// The cylinder's radius and length, those of the Sun Nuclear ArcCHECK's diodes: 104 mm (a 266 mm phantom with the
        /// diodes 29 mm deep) by 210 mm. Its data sheet's array diameter gives 105 mm: see design/arc-plots.md.
        /// </summary>
        public const double CylinderRadiusMm = 104, CylinderLengthMm = 210;

        public required string Name { get; init; }
        public required string ULabel { get; init; }
        public required string VLabel { get; init; }
        public required double[] U { get; init; }
        public required double[] V { get; init; }

        /// <summary>Millimetres per unit of U: 1 on a plane, an arc's length per degree on a cylinder.</summary>
        public double UScale { get; init; } = 1;
        public required Func<double, double, Position3> At { get; init; }

        /// <summary>The dose at each point, [row, column] with row 0 at the top (the largest V); NaN outside the grid.</summary>
        public double[,] Sample(DoseMatrixOptimal grid, double scale = 1)
        {
            if (grid is null) throw new ArgumentNullException(nameof(grid));
            var values = new double[V.Length, U.Length];
            for (int r = 0; r < V.Length; r++)
                for (int c = 0; c < U.Length; c++)
                {
                    var p = At(U[c], V[V.Length - 1 - r]);
                    values[r, c] = scale * DifferenceMap.Sample(grid, p.X, p.Y, p.Z);
                }
            return values;
        }

        /// <summary>
        /// The cylinder, cut opposite the anterior and unrolled. The angle is the gantry's at couch 0, head first supine:
        /// 0 is anterior and 90 the patient's left.
        /// </summary>
        public static DoseSection Cylinder(Position3 centre, double radius = CylinderRadiusMm, double length = CylinderLengthMm, double stepMm = 1)
        {
            if (!(radius > 0) || !(length > 0) || !(stepMm > 0)) throw new ArgumentOutOfRangeException(nameof(radius), "the cylinder's radius, length and step must be positive");
            double perDegree = Math.PI * radius / 180;
            return new DoseSection
            {
                Name = FormattableString.Invariant($"Unwrapped cylinder, {radius:0.#} mm radius"),
                ULabel = "Angle around the patient (°): 0 anterior, 90 left, ±180 posterior, -90 right",
                VLabel = "Toward the head (mm)",
                U = Steps(-180, 180, stepMm / perDegree), V = Steps(-length / 2, length / 2, stepMm), UScale = perDegree,
                At = (u, v) =>
                {
                    double a = u * Math.PI / 180;
                    return new Position3(centre.X + radius * Math.Sin(a), centre.Y - radius * Math.Cos(a), centre.Z + v);
                }
            };
        }

        /// <summary>
        /// The transverse, coronal and sagittal planes through a point, and the two along the patient at 45° between the
        /// coronal and the sagittal (crcrewso, 2026-12-30), each as large as the grid.
        /// </summary>
        public static IReadOnlyList<DoseSection> Planes(Position3 centre, DoseMatrixOptimal grid, double stepMm = 1)
        {
            if (grid is null) throw new ArgumentNullException(nameof(grid));
            double h = Math.Sqrt(0.5);
            double[] x = Steps(grid.X0 - centre.X, grid.XMax - centre.X, stepMm), z = Steps(grid.Z0 - centre.Z, grid.ZMax - centre.Z, stepMm);
            // Anterior is up on the transverse, so its V is against the patient's y.
            double[] up = Steps(centre.Y - grid.YMax, centre.Y - grid.Y0, stepMm);
            return new[]
            {
                new DoseSection
                {
                    Name = "Transverse", ULabel = "Toward the left (mm)", VLabel = "Toward the anterior (mm)", U = x, V = up,
                    At = (u, v) => new Position3(centre.X + u, centre.Y - v, centre.Z)
                },
                Along("Coronal", "Toward the left (mm)", 1, 0),
                Along("Sagittal", "Toward the posterior (mm)", 0, 1),
                Along("45° oblique", "Toward the left anterior (mm)", h, -h),
                Along("135° oblique", "Toward the left posterior (mm)", h, h),
            };

            // The patient's long axis up, and (dx, dy) across, as far as the grid goes that way.
            DoseSection Along(string name, string label, double dx, double dy)
            {
                double from = double.NegativeInfinity, to = double.PositiveInfinity;
                void Within(double d, double low, double high)
                {
                    if (d == 0) return;
                    from = Math.Max(from, Math.Min(low / d, high / d));
                    to = Math.Min(to, Math.Max(low / d, high / d));
                }
                Within(dx, grid.X0 - centre.X, grid.XMax - centre.X);
                Within(dy, grid.Y0 - centre.Y, grid.YMax - centre.Y);
                return new DoseSection
                {
                    Name = name, ULabel = label, VLabel = "Toward the head (mm)", U = Steps(from, to, stepMm), V = z,
                    At = (u, v) => new Position3(centre.X + u * dx, centre.Y + u * dy, centre.Z + v)
                };
            }
        }

        /// <summary>Points from one end to the other, evenly spaced and no further apart than <paramref name="step"/>; one point where there is no room.</summary>
        private static double[] Steps(double from, double to, double step)
        {
            int n = to > from ? (int)Math.Ceiling((to - from) / step - 1e-9) : 0;
            var points = new double[n + 1];
            for (int i = 0; i <= n; i++) points[i] = n == 0 ? from : from + (to - from) * i / n;
            return points;
        }
    }
}
