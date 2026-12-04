using System.Collections.Generic;
using System.Linq;

namespace DSC.Library.Comparing
{
    /// <summary>
    /// A dose comparison engine (formerly <c>IMathematics</c>). <see cref="HandWrittenComparer"/> is the reference;
    /// the others must reproduce its counts. Front ends hold only this type, built by <see cref="DoseComparers.Create"/>.
    /// </summary>
    public abstract class DoseComparer
    {
        /// <summary>What ran, for the record kept with every result: kind, threads, device, precision.</summary>
        public virtual string Description => GetType().Name;



        /// <summary>
        /// Local comparison: compares the two dose arrays point by point, with the dose-difference criterion taken
        /// as a fraction of the reference dose at each point.
        /// </summary>
        /// <param name="source">Reference dose array</param>
        /// <param name="target">Dose Array being verified</param>
        /// <param name="dta">distance to agreement parameters</param>
        /// <returns> The total failed voxels and total number of voxels compared</returns>
        public abstract SingleComparison CompareLocal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta);

        /// <summary>
        /// Global comparison: as CompareLocal, but the dose-difference criterion is a fraction of the global reference dose.
        /// </summary>
        public abstract SingleComparison CompareGlobal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta);

        /// <summary>
        /// As <see cref="CompareLocal(in DoseMatrixOptimal, in DoseMatrixOptimal, Dta)"/>, observing a
        /// cancellation token while it runs. A whole-grid comparison takes seconds, so a batch that only
        /// checks between pairs cannot stop promptly (crcrewso, 2026-11-08: "Cancel should also work faster").
        /// The default honours the token only on entry, so an implementation that does not override it is
        /// still correct, just slow to stop.
        /// </summary>
        public virtual SingleComparison CompareLocal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta, System.Threading.CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            return CompareLocal(source, target, dta);
        }

        /// <summary>
        /// As <see cref="CompareLocal(in DoseMatrixOptimal, in DoseMatrixOptimal, Dta, System.Threading.CancellationToken)"/>,
        /// with the threshold and tolerance taken as fractions of <paramref name="referenceMaximum"/> rather than
        /// the source's volume maximum (<see cref="ReferenceMaximum"/>).
        /// </summary>
        public abstract SingleComparison CompareLocal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta, double referenceMaximum, System.Threading.CancellationToken cancellation);

        /// <summary>As the relative comparison, with a chosen reference maximum (<see cref="ReferenceMaximum"/>).</summary>
        public abstract SingleComparison CompareGlobal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta, double referenceMaximum, System.Threading.CancellationToken cancellation);

        /// <summary>As <see cref="CompareGlobal(in DoseMatrixOptimal, in DoseMatrixOptimal, Dta)"/>, observing a cancellation token.</summary>
        public virtual SingleComparison CompareGlobal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta, System.Threading.CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            return CompareGlobal(source, target, dta);
        }

        /// <summary>
        /// Every criterion on one loaded pair, in order. The default runs them one at a time; the GPU comparers
        /// override it to upload the pair once for all of them (the union of what each criterion reads).
        /// </summary>
        public virtual IReadOnlyList<SingleComparison> CompareAll(DoseMatrixOptimal source, DoseMatrixOptimal target,
            IReadOnlyList<ComparisonRun> runs, System.Threading.CancellationToken cancellation = default) =>
            runs.Select(r => r.Global
                ? CompareGlobal(source, target, r.Dta, r.ReferenceMaximum, cancellation)
                : CompareLocal(source, target, r.Dta, r.ReferenceMaximum, cancellation)).ToArray();

        // Batches of pairs (BatchComparer) and threads within one pair (MultiThreadComparer) both exist; the
        // 2026-11-15 measurements were made with benchmarks/DSC.Gpu.
    }

    /// <summary>One criterion for <see cref="DoseComparer.CompareAll"/>: its rules, global or local, and the maximum its fractions are of.</summary>
    public readonly record struct ComparisonRun(Dta Dta, bool Global, double ReferenceMaximum);
}
