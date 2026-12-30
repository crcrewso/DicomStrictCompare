namespace DSC.Plots;

/// <summary>
/// An export's second half (crcrewso, 2026-12-30: result files come before plots, "in case plots fail to save, or crash mid
/// way"). The results are on disk before this is called; the plots are drawn, then the results are written again to name them.
/// </summary>
public static class PlotsLast
{
    /// <summary>What went wrong, or null. Cancelling still names the plots already drawn, then throws as usual.</summary>
    public static string? Run(Action draw, Action nameThem)
    {
        ArgumentNullException.ThrowIfNull(draw);
        ArgumentNullException.ThrowIfNull(nameThem);
        string? problem = null;
        OperationCanceledException? cancelled = null;
        try { draw(); }
        catch (OperationCanceledException ex) { cancelled = ex; }
        catch (Exception ex) { problem = "the results are saved, but the plots stopped: " + ex.GetBaseException().Message; }
        try { nameThem(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = (problem is null ? "" : problem + "; ") + "the results are saved without the plots' names, because the file couldn't be written again: " + ex.Message;
        }
        if (cancelled is not null) throw cancelled;
        return problem;
    }
}
