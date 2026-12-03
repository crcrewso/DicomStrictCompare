using System.Collections;
using DSC.Library.Profiles;

namespace DSC.Shared;

/// <summary>
/// Orders rows by the text a column shows, numbers within it as numbers (<see cref="NaturalOrder"/>): "06x05cmJaw" before
/// "06x10cmJaw", "worst of 2" before "worst of 10" (crcrewso, 2026-12-02: "comparison lists should be sortable by the
/// display string"). For a window's column comparer; the window reverses it for a descending sort.
/// </summary>
public sealed class NaturalComparer<T> : IComparer
{
    private readonly Func<T, string?> _text;

    public NaturalComparer(Func<T, string?> text) => _text = text ?? throw new ArgumentNullException(nameof(text));

    public int Compare(object? x, object? y) =>
        NaturalOrder.Comparer.Compare(x is T a ? _text(a) ?? "" : "", y is T b ? _text(b) ?? "" : "");
}
