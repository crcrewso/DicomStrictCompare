using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using DSC.Library.Matching;

namespace DSC.Library.Comparing
{
    /// <summary>
    /// A batch's reference grids, each read once however many evaluated doses it's paired with (FX36). A grid goes back to
    /// the pool when the last of its pairs is done. Nothing changes a reference once it's read, so its pairs may be
    /// compared at the same time. Thread-safe.
    /// </summary>
    internal sealed class SharedReferences
    {
        private sealed class Entry
        {
            public int Left;
            public DoseMatrixOptimal? Grid;
            public Exception? Error;
        }

        private readonly Dictionary<string, Entry> _byPath;
        private readonly GridPool? _pool;

        public SharedReferences(IEnumerable<MatchedDosePair> pairs, GridPool? pool)
        {
            _pool = pool;
            _byPath = pairs.GroupBy(PathOf, StringComparer.Ordinal).ToDictionary(g => g.Key, g => new Entry { Left = g.Count() }, StringComparer.Ordinal);
        }

        private static string PathOf(MatchedDosePair pair) => pair.Source.Dose.SourcePath;

        /// <summary>The pair's reference: read by the first pair that asks, while any other that wants it waits. One that can't be read fails each of its pairs alike.</summary>
        public DoseMatrixOptimal Get(MatchedDosePair pair, Func<string, DoseMatrixOptimal> load)
        {
            var entry = _byPath[PathOf(pair)];
            lock (entry)
            {
                if (entry.Error is { } error) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
                try { return entry.Grid ??= load(PathOf(pair)); }
                catch (Exception ex) { entry.Error = ex; throw; }
            }
        }

        /// <summary>The pair is finished with its reference, read or not. Once for every pair.</summary>
        public void Done(MatchedDosePair pair)
        {
            var entry = _byPath[PathOf(pair)];
            double[]? values;
            lock (entry)
            {
                if (--entry.Left > 0) return;
                (values, entry.Grid) = (entry.Grid?.DoseValues, null);
            }
            _pool?.Return(values);
        }
    }
}
