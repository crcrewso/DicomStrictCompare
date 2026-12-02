namespace DSC.Library.Comparing
{
    /// <summary>
    /// How a comparison runs: the Max setting, the comparer, how many
    /// pairs run at once (null: chosen from memory, see <see cref="BatchComparer.PairsAtOnce"/>), whether
    /// targets are read only where they're used, and the read queue (Readers null: each worker reads its own pair).
    /// </summary>
    public sealed record RunSettings(
        MaximumKind Maximum = MaximumKind.GlobalMax,
        ComparerSettings? Comparer = null,
        int? PairsAtOnce = null,
        bool PartialTargetReads = false,
        int? Readers = null,
        int? PairsHeld = null)
    {
        public static readonly RunSettings Default = new();
        public ComparerSettings ComparerOrDefault => Comparer ?? new ComparerSettings();

        /// <summary>The read queue these settings ask for, or null; pairs held defaults to 2.</summary>
        public BatchComparer.ReadQueue? Queue => Readers is > 0 ? new(Readers.Value, PairsHeld is > 0 ? PairsHeld.Value : 2) : null;
    }
}
