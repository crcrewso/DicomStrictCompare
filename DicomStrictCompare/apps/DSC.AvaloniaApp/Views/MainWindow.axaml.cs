using System.ComponentModel;
using System.Text.Json;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Interactivity;
using DSC.Shared;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;
using ScottPlot;

namespace DSC.AvaloniaApp.Views;

public partial class MainWindow : Window
{
    private GraphViewModel? _graph;

    public MainWindow()
    {
        InitializeComponent();
        // The results' text columns sort by the text shown, numbers as numbers (crcrewso, 2026-12-02); the number columns
        // already sort by their numbers.
        var byText = new Dictionary<string, Func<ResultRow, string?>>
        {
            ["Key"] = r => r.Key, ["Criterion"] = r => r.Criterion.Label, ["Ambiguous"] = r => r.WorstOf,
            ["Global ref. dose"] = r => r.MaximumUsed, ["Edge check"] = r => r.EdgeCheck, ["Checks"] = r => r.ChecksDisplay,
            ["Error"] = r => r.Failure,
        };
        foreach (var column in ResultsGrid.Columns)
            if (column.Header is TextBlock { Text: { } header } && byText.TryGetValue(header, out var text))
                column.CustomSortComparer = new NaturalComparer<ResultRow>(text);
        Title = AppVersion.Title();
        ScanPairsGrid.LoadingRow += (_, e) => FlagBands.Paint(e.Row, e.Row.DataContext is ScanPairRow r ? r.Flags : Array.Empty<RowFlag>());
        ScanSetPairsGrid.LoadingRow += (_, e) => FlagBands.Paint(e.Row, e.Row.DataContext is ScanSetRow r ? r.Flags : Array.Empty<RowFlag>());
        GridCopy.Attach(this, ScanRowMenu);
        foreach (var grid in new[] { ResultsGrid, ScanPairsGrid, ScanSetPairsGrid }) BlanksLast.Attach(grid);
        DataContextChanged += (_, _) => AttachGraph();
        DataContextChanged += (_, _) => AttachResults();
        DataContextChanged += (_, _) => AttachViewer();
        DataContextChanged += (_, _) => AttachLayout();
        MainViewModel? Vm() => _layoutVm ?? DataContext as MainViewModel;
        _choosers = new[]
        {
            new ColumnChooser(ResultsGrid, ResultColumnsButton, ColumnLayout.Results, Vm,
                nameof(MainViewModel.ResultsColumnOrder), m => m.ResultsColumnOrder, (m, v) => m.ResultsColumnOrder = v,
                nameof(MainViewModel.ResultsHiddenColumns), m => m.ResultsHiddenColumns, (m, v) => m.ResultsHiddenColumns = v),
            new ColumnChooser(ScanPairsGrid, ScanColumnsButton, ColumnLayout.ScanPairs, Vm,
                nameof(MainViewModel.ScanPairsColumnOrder), m => m.ScanPairsColumnOrder, (m, v) => m.ScanPairsColumnOrder = v,
                nameof(MainViewModel.ScanPairsHiddenColumns), m => m.ScanPairsHiddenColumns, (m, v) => m.ScanPairsHiddenColumns = v),
            new ColumnChooser(ScanSetPairsGrid, ScanSetColumnsButton, ColumnLayout.ScanSetPairs, Vm,
                nameof(MainViewModel.ScanSetPairsColumnOrder), m => m.ScanSetPairsColumnOrder, (m, v) => m.ScanSetPairsColumnOrder = v,
                nameof(MainViewModel.ScanSetPairsHiddenColumns), m => m.ScanSetPairsHiddenColumns, (m, v) => m.ScanSetPairsHiddenColumns = v),
        };
        DataContextChanged += (_, _) => { foreach (var c in _choosers) c.Apply(); };
        foreach (var box in new[] { ScanLayoutBox, ScanSetLayoutBox })
        {
            box.ItemsSource = new[] { ScansLayout.Above, ScansLayout.Left, ScansLayout.Right, ScansLayout.Below };   // as crcrewso listed them
            box.SelectionChanged += (_, _) => { if (_layoutVm is { } m && box.SelectedItem is ScansLayout l) m.ScansLayout = l; };
        }
        ScalingChanged += (_, _) => ReattachViewer();
        // The viewer's browser keeps its data in the user's own folder. Its default, beside the program, failed under a
        // folder its user can't write (e6e7576, RL5: the process ended), and an AppImage is read-only (FX5).
        ViewerWeb.EnvironmentRequested += (_, e) => UseUserDataFolder(e);
        // If the browser still can't start, the window stays open and the 3D viewer says why, on a line of its own
        // that a pair's summary doesn't overwrite (FX7: a Windows run showed a blank tab and only the summary).
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            if (!IsWebViewFailure(e.Exception)) return;
            e.Handled = true;
            SetBrowserProblem($"The viewer's browser couldn't start here ({StartFailure(e.Exception)}).", ProblemRank.Failure);
        };
        ViewerWeb.NavigationCompleted += (_, e) =>
        {
            if (e.IsSuccess) { _pageShown = true; _watchdog.Stop(); SetBrowserProblem(null, ProblemRank.None); }
            else SetBrowserProblem("The viewer's browser couldn't load the maps page.", ProblemRank.Failure);
        };
        // A browser that never starts may raise nothing at all, so a page still missing 20 s after it was asked for, with
        // the 3D viewer showing, is reported too.
        _watchdog.Tick += (_, _) =>
        {
            _watchdog.Stop();
            if (!_pageShown && ViewerShowing && ViewerWeb.Source is not null)
                SetBrowserProblem("The viewer's browser hasn't shown the maps after 20 s.", ProblemRank.Watchdog);
        };
        Workflows.SelectionChanged += (_, _) => StartWatchdog();
        // A scans table writes an empty selection back as its tab is hidden, so coming back emptied the figure (found with
        // RL18 at ccbb316). The last chosen row of each is kept as it's chosen, and put back when the tab is shown.
        Workflows.SelectionChanged += (_, e) => { if (ReferenceEquals(e.Source, Workflows)) RestoreHeldRows(); };
        Tabs.SelectionChanged += (_, _) => StartWatchdog();
        // Scans vs scans: the wheel zooms the position axis only, about the cursor, and each plot's height follows the
        // data in view; a double click shows the whole scan (crcrewso, 2026-11-30). ScottPlot's own handling is off.
        ScanSetPlot.UserInputProcessor.Disable();
        // Doses vs scans the same (UX15 P5: one behaviour for both scans figures).
        ScanPlot.UserInputProcessor.Disable();
        // F1 anywhere opens the user guide (RD13); caught on the way down, before a control can take it.
        AddHandler(KeyDownEvent, async (_, e) => { if (e.Key == Avalonia.Input.Key.F1) { e.Handled = true; await OpenHelp(); } },
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // Ctrl or Shift click chooses several pairs, drawn together; a hidden tab's empty selection is ignored, as for one row.
        ScanPairsGrid.SelectionChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.Source, ScanPairsGrid) || _scans is not { } scans || Workflows.SelectedItem != ScansTab) return;
            var chosen = ScanPairsGrid.SelectedItems.OfType<ScanPairRow>().ToArray();
            if (chosen.Length > 0) _heldScanRows = chosen;
            scans.Choose(chosen);
        };
        // A figure that grows past, or shrinks under, the legend's minimum height is drawn again with or without it (FX11).
        // The 3D viewer has its own doses, Max and tolerance: the criteria and matching step aside while it shows (UX15 S1).
        var criteriaWidth = WorkArea.ColumnDefinitions[0].Width;
        Tabs.SelectionChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.Source, Tabs)) return;
            bool viewer = ReferenceEquals(Tabs.SelectedItem, ViewerTab);
            if (viewer && CriteriaArea.IsVisible) criteriaWidth = WorkArea.ColumnDefinitions[0].Width;
            CriteriaArea.IsVisible = CriteriaSplit.IsVisible = MatchRow.IsVisible = !viewer;
            WorkArea.ColumnDefinitions[0].Width = viewer ? new GridLength(0) : criteriaWidth;
        };
        // The filters act on Pairs only, so they rest while Unpaired shows (UX15 S2).
        KeepRoom(ScansScroll, ScanSplit);
        KeepRoom(ScanSetsScroll, ScanSetSplit);
        ScanTables.SelectionChanged += (_, e) => { if (ReferenceEquals(e.Source, ScanTables)) ScanFilters.IsEnabled = ScanTables.SelectedIndex == 0; };
        ScanSetTables.SelectionChanged += (_, e) => { if (ReferenceEquals(e.Source, ScanSetTables)) ScanSetFilters.IsEnabled = ScanSetTables.SelectedIndex == 0; };
        // The profile metrics (Profile metrics… beside the scans exports): the figures' boxes follow at once.
        Action redraw = () => Avalonia.Threading.Dispatcher.UIThread.Post(() => { DrawScan(); DrawScanSet(); });
        DSC.Library.Profiles.ProfileMetricChoice.Changed += redraw;
        Closed += (_, _) => DSC.Library.Profiles.ProfileMetricChoice.Changed -= redraw;
        // UX25: the legend shown or hidden, from the Settings tab or any figure's right-click menu; every figure follows.
        Action redrawAll = () => Avalonia.Threading.Dispatcher.UIThread.Post(() => { DrawScan(); DrawScanSet(); Draw(_graph?.Curves); });
        DSC.Plots.ProfilePlot.LegendShownChanged += redrawAll;
        Closed += (_, _) => DSC.Plots.ProfilePlot.LegendShownChanged -= redrawAll;
        foreach (var figure in new[] { ScanPlot, ScanSetPlot, GraphPlot })
        {
            figure.Menu?.AddSeparator();
            figure.Menu?.Add("Show or hide the legend", _ =>
            {
                if (DataContext is MainViewModel vm) vm.ProfileLegend = !vm.ProfileLegend;
                else DSC.Plots.ProfilePlot.LegendShown = !DSC.Plots.ProfilePlot.LegendShown;
            });
        }
        ScanPlot.SizeChanged += (_, e) => { if (Look(e.NewSize.Height) != Look(e.PreviousSize.Height)) DrawScan(); };
        ScanSetPlot.SizeChanged += (_, e) => { if (Look(e.NewSize.Height) != Look(e.PreviousSize.Height)) DrawScanSet(); };
        foreach (var figure in new[] { ScanPlot, ScanSetPlot })
            figure.SizeChanged += (_, e) => { if (e.WidthChanged) { FitTitles(figure); figure.Refresh(); } };
        // On the way down (tunnel), before the plot control's own handling marks the events handled.
        ScanSetPlot.AddHandler(PointerWheelChangedEvent, OnScanSetWheel, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        ScanPlot.AddHandler(PointerWheelChangedEvent, OnScanWheel, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        ScanPlot.AddHandler(DoubleTappedEvent, (_, e) =>
        {
            if (_scanDrawn.Count == 0) return;
            DSC.Plots.ProfilePlot.ResetZoom(ScanPlot.Multiplot, _scanDrawn);
            ScanPlot.Refresh();
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        ScanSetPlot.AddHandler(DoubleTappedEvent, (_, e) =>
        {
            if (_scanSets?.SelectedResult is not { } result) return;
            DSC.Plots.ProfilePlot.ResetZoom(ScanSetPlot.Multiplot, result);
            ScanSetPlot.Refresh();
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private void OnScanWheel(object? sender, Avalonia.Input.PointerWheelEventArgs e)
    {
        if (_scanDrawn.Count == 0) return;
        var at = e.GetPosition(ScanPlot);
        var pixel = new ScottPlot.Pixel((float)(at.X * ScanPlot.DisplayScale), (float)(at.Y * ScanPlot.DisplayScale));
        var plot = ScanPlot.Multiplot.GetPlotAtPixel(pixel) ?? ScanPlot.Multiplot.GetPlot(0);
        DSC.Plots.ProfilePlot.ZoomX(ScanPlot.Multiplot, _scanDrawn, plot.GetCoordinates(pixel).X, e.Delta.Y > 0 ? 0.8 : 1.25);
        ScanPlot.Refresh();
        e.Handled = true;
    }

    private void OnScanSetWheel(object? sender, Avalonia.Input.PointerWheelEventArgs e)
    {
        if (_scanSets?.SelectedResult is not { } result) return;
        var at = e.GetPosition(ScanSetPlot);
        var pixel = new ScottPlot.Pixel((float)(at.X * ScanSetPlot.DisplayScale), (float)(at.Y * ScanSetPlot.DisplayScale));
        var plot = ScanSetPlot.Multiplot.GetPlotAtPixel(pixel) ?? ScanSetPlot.Multiplot.GetPlot(0);
        DSC.Plots.ProfilePlot.ZoomX(ScanSetPlot.Multiplot, result, plot.GetCoordinates(pixel).X, e.Delta.Y > 0 ? 0.8 : 1.25);
        ScanSetPlot.Refresh();
        e.Handled = true;
    }

    private MainViewModel? _resultsVm;

    /// <summary>The Results table shows the view model's rows through a filter (Only flagged rows), refreshed when it changes.</summary>
    private void AttachResults()
    {
        if (_resultsVm is not null) _resultsVm.ResultsFilterChanged -= OnResultsFilterChanged;
        _resultsVm = DataContext as MainViewModel;
        if (_resultsVm is null) { ResultsGrid.ItemsSource = null; return; }
        var vm = _resultsVm;
        ResultsGrid.ItemsSource = new DataGridCollectionView(vm.Rows) { Filter = o => o is ResultRow r && vm.Keeps(r) };
        vm.ResultsFilterChanged += OnResultsFilterChanged;
    }

    private void OnResultsFilterChanged(object? sender, EventArgs e)
    {
        if (ResultsGrid.ItemsSource is DataGridCollectionView view) view.Refresh();
    }

    private void OnResultRowLoading(object? sender, DataGridRowEventArgs e) =>
        FlagBands.Paint(e.Row, e.Row.DataContext is ResultRow r ? r.Flags : Array.Empty<RowFlag>());

    /// <summary>
    /// A row's own right-click items: a result row's "View difference" (its pair in the 3D viewer), a scan's
    /// "Fix this scan's header".
    /// </summary>
    private IEnumerable<MenuItem> ScanRowMenu(object? item)
    {
        if (item is ResultRow result && DataContext is MainViewModel vm)
        {
            var view = new MenuItem { Header = new TextBlock { Text = "View difference" } };
            view.Click += (_, _) => { if (vm.ViewDifference(result)) ShowViewer(); };
            yield return view;
        }
        if (item is ScanSetRow setRow && _scanSets is not null)
        {
            var fixA = new MenuItem { Header = new TextBlock { Text = "Fix the reference scan's header…" } };
            fixA.Click += (_, _) => { if (_scanSets.FixHeaderACommand.CanExecute(setRow)) _scanSets.FixHeaderACommand.Execute(setRow); };
            var fixB = new MenuItem { Header = new TextBlock { Text = "Fix the evaluated scan's header…" } };
            fixB.Click += (_, _) => { if (_scanSets.FixHeaderBCommand.CanExecute(setRow)) _scanSets.FixHeaderBCommand.Execute(setRow); };
            yield return IgnoreItem(setRow.Ignored, ScanSetPairsGrid, setRow, _scanSets.ToggleIgnoredCommand);
            yield return fixA;
            yield return fixB;
            // Remove fix from the menu too (crcrewso, 2026-12-21), for a scan that has one.
            if (setRow.Pair.A.HeaderFix is { } a)
            {
                var removeA = new MenuItem { Header = new TextBlock { Text = RemoveFixText(a, "the reference scan") } };
                removeA.Click += (_, _) => { if (_scanSets.RemoveHeaderFixACommand.CanExecute(setRow)) _scanSets.RemoveHeaderFixACommand.Execute(setRow); };
                yield return removeA;
            }
            if (setRow.Pair.B.HeaderFix is { } b)
            {
                var removeB = new MenuItem { Header = new TextBlock { Text = RemoveFixText(b, "the evaluated scan") } };
                removeB.Click += (_, _) => { if (_scanSets.RemoveHeaderFixBCommand.CanExecute(setRow)) _scanSets.RemoveHeaderFixBCommand.Execute(setRow); };
                yield return removeB;
            }
        }
        if (item is not ScanPairRow row || _scans is null) yield break;
        yield return IgnoreItem(row.Ignored, ScanPairsGrid, row, _scans.ToggleIgnoredCommand);
        var fix = new MenuItem { Header = new TextBlock { Text = "Fix this scan's header…" } };
        fix.Click += (_, _) => { if (_scans.FixHeaderCommand.CanExecute(row)) _scans.FixHeaderCommand.Execute(row); };
        yield return fix;
        if (row.Pair.Scan.HeaderFix is { } own)
        {
            var remove = new MenuItem { Header = new TextBlock { Text = RemoveFixText(own, "this scan") } };
            remove.Click += (_, _) => { if (_scans.RemoveHeaderFixCommand.CanExecute(row)) _scans.RemoveHeaderFixCommand.Execute(row); };
            yield return remove;
        }
    }

    /// <summary>"Ignore this pair" (UX26), or on an ignored one the way back.</summary>
    private static MenuItem IgnoreItem(bool ignored, DataGrid grid, object row, CommunityToolkit.Mvvm.Input.IAsyncRelayCommand toggle)
    {
        var item = new MenuItem { Header = new TextBlock { Text = ignored ? "Stop ignoring this pair" : "Ignore this pair" } };
        ToolTip.SetTip(item, HelpText.IgnorePair);
        item.Click += async (_, _) =>
        {
            if (!toggle.CanExecute(row)) return;
            int at = OnScreen().IndexOf(row);
            await toggle.ExecuteAsync(row);
            // The table is filled again, which scrolls it to the top: go to the pair that took this one's place, as sorted on screen.
            var now = OnScreen();
            if (at < 0 || now.Count == 0) return;
            grid.SelectedItem = now[Math.Min(at, now.Count - 1)];
            grid.ScrollIntoView(now[Math.Min(at + 8, now.Count - 1)], null);
            grid.ScrollIntoView(grid.SelectedItem, null);
        };
        return item;

        // Sorted again first: rows added to a sorted table one by one leave ties in any order.
        List<object> OnScreen()
        {
            grid.CollectionView.Refresh();
            return grid.CollectionView.Cast<object>().ToList();
        }
    }

    /// <summary>"Remove this scan's header fix", or the file's when that's the fix the scan has: it touches every scan in the file.</summary>
    private static string RemoveFixText(DSC.Library.Profiles.ScanHeaderFix fix, string where) =>
        fix.Scan is null ? $"Remove the file-wide header fix on {where} (every scan in its file)" : $"Remove the header fix on {where}";

    /// <summary>The profile metrics' pop-up, from either scans tab: ticks apply at once.</summary>
    private async void OnProfileMetrics(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) await new ProfileMetricsWindow(vm) { Icon = Icon }.ShowDialog(this);
    }

    /// <summary>The beam-parameter pop-up (DM2); OK keeps the choice and picks matching by beam parameters.</summary>
    private async void OnBeamParametersClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var editor = new BeamMatchEditor(vm.BeamMatchSettings);
        if (!await new BeamMatchWindow(editor) { Icon = Icon }.ShowDialog<bool>(this)) return;
        vm.BeamMatch = editor.ToSettings().Format();
        vm.MatchStrategy = DSC.Library.Matching.DoseMatchStrategy.BeamParameters;
    }

    private async Task<HeaderFixOutcome> ShowHeaderFixAsync(HeaderFixViewModel form) =>
        await new HeaderFixWindow { DataContext = form }.ShowDialog<HeaderFixOutcome>(this);

    /// <summary>The window that asks which plots a Doses vs doses export draws; null when cancelled.</summary>
    public async Task<DosePlots?> AskPlotsAsync(ExportPlotsViewModel form) =>
        await new ExportPlotsWindow(form) { Icon = Icon }.ShowDialog<DosePlots?>(this);

    /// <summary>
    /// The one platform service the view model needs. Avalonia reaches native pickers through the
    /// TopLevel's StorageProvider, which is why this lives in the view and is handed down as a delegate.
    /// </summary>
    public async Task<string?> PickFolderAsync(string title, string? startFolder)
    {
        // The start folder is handed over as a storage folder, which is how Avalonia's abstraction
        // stays portable to platforms where a path is not a thing a picker can be told.
        IStorageFolder? start = startFolder is null ? null : await StorageProvider.TryGetFolderFromPathAsync(startFolder);
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = start,
        });
        return folders.Count == 1 ? folders[0].TryGetLocalPath() : null;
    }

    /// <summary>Switches to the Graphs tab; used by a scripted run that wants a curve on screen.</summary>
    public void ShowGraphs()
    {
        Workflows.SelectedItem = DosesTab;
        Tabs.SelectedItem = GraphsTab;   // by name: an index went stale when the Plans tab was added
    }

    /// <summary>Switches to the Doses vs scans tab; used when the command line names a scans folder.</summary>
    public void ShowScans() => Workflows.SelectedItem = ScansTab;

    private ViewerViewModel? _viewerVm;
    private readonly Avalonia.Threading.DispatcherTimer _watchdog = new() { Interval = TimeSpan.FromSeconds(20) };
    private bool _pageShown;
    private string? _pendingProblem;

    /// <summary>The 3D viewer's browser line (FX7), or null to clear it; held until the view model is attached.</summary>
    /// <summary>How specific a browser problem is: a more specific reason is never replaced by a vaguer one (RL12 at
    /// 35e1fb1: the data folder's reason was lost to the start failure, then to the 20 s watchdog).</summary>
    private enum ProblemRank { None, Watchdog, Failure, DataFolder }
    private ProblemRank _problemRank;

    private void SetBrowserProblem(string? text, ProblemRank rank)
    {
        if (text is null) _problemRank = ProblemRank.None;
        else if (rank < _problemRank) return;
        else
        {
            _problemRank = rank;
            Program.Log.Write("3D viewer: " + text);
            text += " Open in browser still shows the maps.";
        }
        if (_viewerVm is { } vm) vm.BrowserProblem = text;
        else _pendingProblem = text;
    }

    /// <summary>WebView2's start failure in words: "oldValue has incorrect type for this property" is what a denied data
    /// folder can surface as (RL5 and RL12), so that one is named for what it is.</summary>
    private static string StartFailure(Exception ex) =>
        ex.Message.Contains("oldValue has incorrect type", StringComparison.Ordinal) ? "it couldn't create its window" : ex.Message;

    /// <summary>Starts the 20 s wait for the first page, when there is one to show and the 3D viewer is showing.</summary>
    private void StartWatchdog()
    {
        if (_pageShown || ViewerWeb.Source is null || !ViewerShowing) return;
        _watchdog.Stop();
        _watchdog.Start();
    }

    /// <summary>
    /// The viewer goes to each new pair from here, not through a binding: on Windows a second pair left the first one
    /// showing (crcrewso, 2026-11-30). A loaded page is told to replace itself, whatever the web view does with Source.
    /// </summary>
    private void AttachViewer()
    {
        if (_viewerVm is not null) _viewerVm.PropertyChanged -= OnViewerVmChanged;
        _viewerVm = (DataContext as MainViewModel)?.Viewer;
        if (_viewerVm is null) return;
        _viewerVm.PropertyChanged += OnViewerVmChanged;
        if (_pendingProblem is not null) { _viewerVm.BrowserProblem = _pendingProblem; _pendingProblem = null; }
        if (_viewerVm.Url is { } url) { ViewerWeb.Source = url; StartWatchdog(); }
    }

    /// <summary>
    /// Moved to a monitor of other scaling, WebView2 kept drawing the page at the first monitor's scale until the
    /// Viewer tab was left and re-entered (2026-11-30, 150% to 100%). That re-creates the web view, so this
    /// does the same: out of the layout and back on a later pass, at the current pair's address.
    /// </summary>
    /// <summary>The viewer's browser data under %LOCALAPPDATA%\DicomStrictCompare (~/.local/share on Linux), never beside the program.</summary>
    private void UseUserDataFolder(Avalonia.Controls.WebViewEnvironmentRequestedEventArgs e)
    {
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "DicomStrictCompare", "viewer");
        // The browser needs to write its data, and fails without a word when it can't (RL10), so try first. A folder
        // that can't be written falls back to the temp folder, never to WebView2's default beside the program (RL12:
        // with no folder set, a writable install folder got <exe>.WebView2 again).
        if (WriteProblem(data) is { } problem)
        {
            string temp = Path.Combine(Path.GetTempPath(), "DicomStrictCompare-viewer");
            if (WriteProblem(temp) is null) data = temp;
            else SetBrowserProblem($"The viewer's browser can't write its data folder, {data} ({problem}), nor {temp}.", ProblemRank.DataFolder);
        }
        switch (e)
        {
            case Avalonia.Platform.WindowsWebView2EnvironmentRequestedEventArgs windows:
                windows.UserDataFolder = data;
                break;
            case Avalonia.Platform.GtkWebViewEnvironmentRequestedEventArgs gtk:
                gtk.BaseDataDirectory = data;
                gtk.BaseCacheDirectory = Path.Combine(data, "cache");
                break;
        }
    }

    /// <summary>Null when a folder can be made and written to, else why not.</summary>
    private static string? WriteProblem(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string probe = Path.Combine(folder, ".dsc-write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex is UnauthorizedAccessException ? "access denied" : ex.Message;
        }
    }

    /// <summary>An exception from the web view starting up, which shouldn't take the whole program with it.</summary>
    private static bool IsWebViewFailure(Exception ex) =>
        ex.StackTrace is { } trace && (trace.Contains("NativeWebView", StringComparison.Ordinal) || trace.Contains("WebViewAdapter", StringComparison.Ordinal));

    private void ReattachViewer()
    {
        if (ViewerWeb.Parent is not Panel panel) return;
        int at = panel.Children.IndexOf(ViewerWeb);
        panel.Children.RemoveAt(at);
        if (_viewerVm?.Url is { } url) ViewerWeb.Source = url;
        // On a later pass: put back in the same pass, the web view kept the old scale on Windows (2026-11-30).
        Avalonia.Threading.Dispatcher.UIThread.Post(() => panel.Children.Insert(at, ViewerWeb),
            Avalonia.Threading.DispatcherPriority.Background);
    }

    private async void OnViewerVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ViewerViewModel.Url) || _viewerVm?.Url is not { } url) return;
        if (ViewerWeb.Source is null) { ViewerWeb.Source = url; StartWatchdog(); return; }
        try { await ViewerWeb.InvokeScript($"location.replace({JsonSerializer.Serialize(url.AbsoluteUri)})"); }
        catch (Exception) { ViewerWeb.Source = url; }
    }

    /// <summary>Switches to the 3D viewer, a Doses vs doses sub-tab since 2026-12-01 (UX1).</summary>
    public void ShowViewer()
    {
        Workflows.SelectedItem = DosesTab;
        Tabs.SelectedItem = ViewerTab;
    }

    /// <summary>The 3D viewer is on screen: Doses vs doses, and its 3D viewer sub-tab.</summary>
    private bool ViewerShowing => Workflows.SelectedItem == DosesTab && Tabs.SelectedItem == ViewerTab;

    // The difference viewer's two Browse buttons, and the system browser.
    private async void OnBrowseViewerReference(object? sender, RoutedEventArgs e) => await BrowseDoseAsync(true);
    private async void OnBrowseViewerEvaluated(object? sender, RoutedEventArgs e) => await BrowseDoseAsync(false);

    private async Task BrowseDoseAsync(bool source)
    {
        if (DataContext is not MainViewModel { Viewer: var viewer, Folders: var remembered }) return;
        string chooser = source ? "Viewer.Reference" : "Viewer.Evaluated";
        var (current, other) = source ? (viewer.SourcePath, viewer.TargetPath) : (viewer.TargetPath, viewer.SourcePath);
        // Off the window's thread, as the other tabs look: a server that's gone froze the window for 21 s (FX52).
        IStorageFolder? start = await remembered.StartAsync(chooser, current, other) is { } dir ? await StorageProvider.TryGetFolderFromPathAsync(dir) : null;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = source ? "Reference RT Dose" : "Evaluated RT Dose",
            AllowMultiple = false,
            SuggestedStartLocation = start,
            FileTypeFilter = new[] { new FilePickerFileType("DICOM") { Patterns = new[] { "*.dcm", "*.DCM" } }, FilePickerFileTypes.All },
        });
        if (files.Count != 1 || files[0].TryGetLocalPath() is not { } path) return;
        if (Path.GetDirectoryName(path) is { } place) remembered.Used(chooser, place);
        if (source) viewer.SourcePath = path; else viewer.TargetPath = path;
    }

    /// <summary>The user guide in the browser, at the part for the tab shown (RD13). F1 anywhere, or Settings' Help button.</summary>
    private async void OnHelp(object? sender, RoutedEventArgs e) => await OpenHelp();

    /// <summary>About's Copy: the version, build and whole commit, as --version prints them (PK16).</summary>
    private async void OnCopyAbout(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } clipboard) await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, DSC.Library.BuildInfo.VersionText());
    }

    /// <summary>The folder of log files, in the system's file manager (FX43).</summary>
    private async void OnOpenLogs(object? sender, RoutedEventArgs e)
    {
        if (Program.Log.Folder is { } folder) await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder));
    }

    private async Task OpenHelp()
    {
        string? tab = (Workflows.SelectedItem as TabItem)?.Header as string;
        string? inner = (Tabs.SelectedItem as TabItem)?.Header as string;
        try { await Launcher.LaunchUriAsync(DSC.Shared.Help.HelpServer.Shared.UrlFor(DSC.Shared.Help.HelpServer.SectionFor(tab, inner))); }
        catch (Exception ex) when (ex is System.Net.HttpListenerException or InvalidOperationException) { }
    }

    private async void OnOpenViewerInBrowser(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel { Viewer.Url: { } url }) await Launcher.LaunchUriAsync(url);
    }

    // The view model exposes the curve as data; drawing it is the view's job, and ScottPlot's
    // AvaPlot is a control, so the hand-over happens here rather than through a binding.
    private void AttachGraph()
    {
        if (_graph is not null) _graph.PropertyChanged -= OnGraphChanged;
        _graph = (DataContext as MainViewModel)?.Graph;
        if (_graph is not null) _graph.PropertyChanged += OnGraphChanged;
        Draw(_graph?.Curves);

        if (_scans is not null) _scans.PropertyChanged -= OnScansChanged;
        _scans = (DataContext as MainViewModel)?.Scans;
        if (_scans is not null)
        {
            _scans.PropertyChanged += OnScansChanged;
            _scans.EditHeaderFix = ShowHeaderFixAsync;
        }
        DrawScan();

        if (_scanSets is not null) _scanSets.PropertyChanged -= OnScanSetsChanged;
        _scanSets = (DataContext as MainViewModel)?.ScanSets;
        if (_scanSets is not null)
        {
            _scanSets.PropertyChanged += OnScanSetsChanged;
            _scanSets.EditHeaderFix = ShowHeaderFixAsync;
        }
        DrawScanSet();
    }

    private ScanComparisonViewModel? _scans;
    private ScanSetViewModel? _scanSets;

    private MainViewModel? _layoutVm;
    /// <summary>The table above or below: the figure is wide and short, so its two plots go side by side.</summary>
    private bool TableAbove => _layoutVm?.ScansLayout is ScansLayout.Above or ScansLayout.Below;

    /// <summary>The scans tabs' Table choice: both tabs follow it as it changes (UX6), from either tab (UX17).</summary>
    private void AttachLayout()
    {
        if (_layoutVm is not null) _layoutVm.PropertyChanged -= OnLayoutChanged;
        _layoutVm = DataContext as MainViewModel;
        if (_layoutVm is null) return;
        _layoutVm.PropertyChanged += OnLayoutChanged;
        ApplyScansLayout();
    }

    private const double ShortWindow = 700;

    /// <summary>A window too small for the standard view shows the compact one until it is larger again.</summary>
    protected override void OnPropertyChanged(Avalonia.AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Posted, since a new density lays the window out again and this may come during a layout.
        if (change.Property == ClientSizeProperty) Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (WindowState == WindowState.Minimized || ClientSize.Width <= 0) return;
            if (IsVisible && DataContext is MainViewModel shown)
                shown.Window = WindowState == WindowState.Normal ? new(ClientSize.Width, ClientSize.Height) : shown.Window with { Maximized = true };
            (DataContext as MainViewModel)?.FitTo(ClientSize.Width, ClientSize.Height);
            // The text under the Graphs figure and the 3D viewer took their room in a short window; the rest of each line is in its hover text.
            GraphStatus.MaxLines = GraphNote.MaxLines = ViewerStatus.MaxLines = ClientSize.Height < ShortWindow ? 1 : 0;
        });
    }

    /// <summary>Opens at the size it was left at, or as much of it as this screen has room for.</summary>
    public void StartAt(LastWindow last)
    {
        var (width, height) = Screens.Primary is { } screen
            ? last.Within(screen.WorkingArea.Width / screen.Scaling, screen.WorkingArea.Height / screen.Scaling) : (last.Width, last.Height);
        (Width, Height) = (Math.Max(MinWidth, width), Math.Max(MinHeight, height));
        if (last.Maximized) WindowState = WindowState.Maximized;
        Opened += async (_, _) =>
        {
            KeepOnScreen();
            await Task.Delay(300);   // some systems place the window, and give it its frame, after it opens
            KeepOnScreen();
        };
    }

    private bool _awaitsRestore;

    /// <summary>
    /// Once open, when the frame's size and the place the system chose are known: moves and shrinks the window until all
    /// of it is on its screen (FX46). One opened maximized is seen to when it's first restored.
    /// </summary>
    private void KeepOnScreen()
    {
        if (WindowState != WindowState.Normal)
        {
            if (_awaitsRestore) return;
            _awaitsRestore = true;
            void Restored(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property != WindowStateProperty || WindowState != WindowState.Normal) return;
                PropertyChanged -= Restored;
                Avalonia.Threading.Dispatcher.UIThread.Post(KeepOnScreen, Avalonia.Threading.DispatcherPriority.Background);
            }
            PropertyChanged += Restored;
            return;
        }
        if ((Screens.ScreenFromWindow(this) ?? Screens.Primary) is not { } screen) return;
        var frame = FrameSize ?? ClientSize;
        var (area, scale) = (screen.WorkingArea, screen.Scaling);
        var (x, width) = LastWindow.Inside(Position.X, (int)Math.Ceiling(frame.Width * scale), area.X, area.Width);
        var (y, height) = LastWindow.Inside(Position.Y, (int)Math.Ceiling(frame.Height * scale), area.Y, area.Height);
        double cutWidth = frame.Width - width / scale, cutHeight = frame.Height - height / scale;
        if (cutWidth > 0) Width = Math.Max(MinWidth, ClientSize.Width - cutWidth);
        if (cutHeight > 0) Height = Math.Max(MinHeight, ClientSize.Height - cutHeight);
        if (Position != new Avalonia.PixelPoint(x, y)) Position = new Avalonia.PixelPoint(x, y);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel) (DataContext as MainViewModel)?.Remember();
    }

    private void OnLayoutChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ScansLayout)) ApplyScansLayout();
        if (e.PropertyName == nameof(MainViewModel.ShowsCompact)) RefitAutoColumns();
        foreach (var c in _choosers) if (c.Follows(e.PropertyName)) c.Apply();
    }

    /// <summary>
    /// An Auto column stays as wide as its widest content so far, so the compact view kept the standard one's widths.
    /// Set anew, it fits what it shows now. A column the user dragged has a width of its own and keeps it.
    /// </summary>
    private void RefitAutoColumns()
    {
        foreach (var grid in new[] { ResultsGrid, ScanPairsGrid, ScanSetPairsGrid })
            foreach (var column in grid.Columns.Where(c => c.Width.IsAuto).ToArray())
            {
                column.Width = new DataGridLength(20);
                column.Width = DataGridLength.Auto;
            }
    }

    /// <summary>The Results, Doses vs scans and Scans vs scans tables' column choosers.</summary>
    private readonly ColumnChooser[] _choosers;

    /// <summary>
    /// The table above, left of, right of or below the figure (crcrewso, 2026-12-01, UX6; then 2026-12-21: "above, left,
    /// right, below"). Above or below, the curves and points sit side by side, so a row shows more.
    /// </summary>
    private void ApplyScansLayout()
    {
        var layout = _layoutVm?.ScansLayout ?? ScansLayout.Left;
        foreach (var box in new[] { ScanLayoutBox, ScanSetLayoutBox }) box.SelectedItem = layout;
        foreach (var grid in new[] { ScanSplit, ScanSetSplit }) Arrange(grid, layout);
        DrawScan();
        DrawScanSet();

        static void Arrange(Grid grid, ScansLayout layout)
        {
            var (table, sash, plot) = (grid.Children[0], (GridSplitter)grid.Children[1], grid.Children[2]);
            bool above = layout is ScansLayout.Above or ScansLayout.Below;      // stacked in rows
            bool tableFirst = layout is ScansLayout.Above or ScansLayout.Left;  // the table in the first row or column
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            // The table gets the larger share: at 833 layout units it showed only two rows at 4:5 (RL18).
            double tableShare = 5, plotShare = above ? 4 : 6;
            var (first, last) = tableFirst ? (tableShare, plotShare) : (plotShare, tableShare);
            if (above) grid.RowDefinitions.AddRange(new[] { new RowDefinition(first, GridUnitType.Star), new RowDefinition(8, GridUnitType.Pixel), new RowDefinition(last, GridUnitType.Star) });
            else grid.ColumnDefinitions.AddRange(new[] { new ColumnDefinition(first, GridUnitType.Star), new ColumnDefinition(8, GridUnitType.Pixel), new ColumnDefinition(last, GridUnitType.Star) });
            int tableAt = tableFirst ? 0 : 2, plotAt = tableFirst ? 2 : 0;
            foreach (var (child, at) in new[] { (table, tableAt), ((Control)sash, 1), (plot, plotAt) })
            {
                Grid.SetRow(child, above ? at : 0);
                Grid.SetColumn(child, above ? 0 : at);
            }
            sash.ResizeDirection = above ? GridResizeDirection.Rows : GridResizeDirection.Columns;
            sash.Width = above ? double.NaN : 8;
            sash.Height = above ? 8 : double.NaN;
            sash.Margin = above ? new Avalonia.Thickness(4, 0) : new Avalonia.Thickness(0, 4);
        }
    }

    /// <summary>
    /// A scans tab fills the window, but never leaves its table less than TableRoom, about five rows, nor its figure
    /// less than FigureRoom beside it, whose lower plot was a flat line (UX43): a shorter window
    /// scrolls the tab instead (crane, 2026-12-29: at 900 x 600 the table had no height). Stacked, the two need StackedRoom, which the opening size holds (UX45).
    /// </summary>
    private static void KeepRoom(ScrollViewer scroll, Grid split)
    {
        var tab = (Grid)scroll.Content!;
        tab.LayoutUpdated += (_, _) =>
        {
            if (scroll.Viewport.Height <= 0) return;
            double room = split.RowDefinitions.Count > 1 ? Room(tab, "StackedRoom") : Math.Max(Room(tab, "TableRoom"), Room(tab, "FigureRoom"));
            // The other rows' heights depend on the width alone, so setting the height can't change them.
            double others = tab.RowDefinitions.Where(r => r.Height.IsAuto).Sum(r => r.ActualHeight) + tab.RowSpacing * (tab.RowDefinitions.Count - 1);
            double height = Math.Max(scroll.Viewport.Height - tab.Margin.Top - tab.Margin.Bottom, others + room);
            if (!(Math.Abs(tab.Height - height) < 0.5)) tab.Height = height;
        };
    }

    private static double Room(Control tab, string name) => tab.TryFindResource(name, out object? found) && found is double d ? d : 240;

    private ScanPairRow? _heldScanRow;
    private IReadOnlyList<ScanPairRow> _heldScanRows = Array.Empty<ScanPairRow>();
    private ScanSetRow? _heldScanSetRow;

    /// <summary>A scans tab shown again gets its last chosen row back, once its table has settled, if the row is still listed.</summary>
    private void RestoreHeldRows()
    {
        if (_heldScanRow is null && _heldScanSetRow is null) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (Workflows.SelectedItem == ScansTab && _scans is { } scans && _heldScanRow is { } row
                && scans.SelectedRow is null && scans.Rows.Contains(row))
            {
                // Taken first: choosing the current row reports a one-row choice, which would replace the held one
                // (RL28 at ecc2061: only the last row came back).
                var held = _heldScanRows.Where(r => scans.Rows.Contains(r)).ToArray();
                scans.SelectedRow = row;   // its change redraws the figure
                foreach (var other in held.Where(r => !ReferenceEquals(r, row)))
                    ScanPairsGrid.SelectedItems.Add(other);   // the rest of a Ctrl-click choice
                if (held.Length > 1)
                {
                    _heldScanRows = held;
                    scans.Choose(held);
                }
            }
            if (Workflows.SelectedItem == ScanSetsTab && _scanSets is { } sets && _heldScanSetRow is { } setRow
                && sets.SelectedRow is null && sets.Rows.Contains(setRow))
                sets.SelectedRow = setRow;
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void OnScanSetsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ScanSetViewModel.SelectedRow) && _scanSets?.SelectedRow is { } row) _heldScanSetRow = row;
        if (e.PropertyName is nameof(ScanSetViewModel.SelectedResult) or nameof(ScanSetViewModel.HasResult)) DrawScanSet();
    }

    /// <summary>Scans vs scans: the chosen pair's figure, set A as the measured side and B as the calculated one.</summary>
    private void DrawScanSet()
    {
        if (_scanSets?.SelectedResult is { } result && _scanSets.SelectedLabels is { } labels)
            DSC.Plots.ProfilePlot.Fill(ScanSetPlot.Multiplot, result, labels, TableAbove, RoomForLegend(ScanSetPlot.Bounds.Height), IsShort(ScanSetPlot.Bounds.Height));
        else
            DSC.Plots.ProfilePlot.Empty(ScanSetPlot.Multiplot, _scanSets?.EmptyFigure ?? "Run, then choose a pair", TableAbove);
        FitTitles(ScanSetPlot);
        ScanSetPlot.Refresh();
    }

    private void OnGraphChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GraphViewModel.Curves) or nameof(GraphViewModel.Sections)) Draw(_graph?.Curves);
    }

    private void OnScansChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ScanComparisonViewModel.SelectedRow) && _scans?.SelectedRow is { } row) _heldScanRow = row;
        if (e.PropertyName is nameof(ScanComparisonViewModel.SelectedResult) or nameof(ScanComparisonViewModel.HasResult)
            or nameof(ScanComparisonViewModel.ChosenPairs)) DrawScan();
    }

    private static bool RoomForLegend(double height) => DSC.Plots.ProfilePlot.RoomForLegend(height);
    private bool IsShort(double height) => DSC.Plots.ProfilePlot.IsShort(height, TableAbove);
    private (bool Legend, bool Short) Look(double height) => (RoomForLegend(height), IsShort(height));

    /// <summary>
    /// Doses vs scans: the chosen pair's figure, drawn by the same code that saves it (DSC.Plots.ProfilePlot), into this
    /// control's multiplot, curves above and each tested point below.
    /// </summary>
    private void DrawScan()
    {
        _scanDrawn = Array.Empty<DSC.Library.Profiles.ProfileComparisonResult>();
        if (_scans is { ChosenCount: > 1, ChosenPairs: { Count: > 0 } several })
        {
            DSC.Plots.ProfilePlot.FillMany(ScanPlot.Multiplot, several, TableAbove, RoomForLegend(ScanPlot.Bounds.Height), IsShort(ScanPlot.Bounds.Height));
            _scanDrawn = several.Select(p => p.Result).ToArray();
        }
        else if (_scans?.SelectedResult is { } result && _scans.SelectedLabels is { } labels)
        {
            DSC.Plots.ProfilePlot.Fill(ScanPlot.Multiplot, result, labels, TableAbove, RoomForLegend(ScanPlot.Bounds.Height), IsShort(ScanPlot.Bounds.Height));
            _scanDrawn = new[] { result };
        }
        else
            DSC.Plots.ProfilePlot.Empty(ScanPlot.Multiplot, _scans?.EmptyFigure ?? "Run, then choose a pair", TableAbove);
        FitTitles(ScanPlot);
        ScanPlot.Refresh();
    }

    private void FitTitles(ScottPlot.Avalonia.AvaPlot figure) => DSC.Plots.ProfilePlot.FitTitles(figure.Multiplot, figure.Bounds.Width, TableAbove);

    /// <summary>The comparisons the Doses vs scans figure shows, for its zoom.</summary>
    private IReadOnlyList<DSC.Library.Profiles.ProfileComparisonResult> _scanDrawn = Array.Empty<DSC.Library.Profiles.ProfileComparisonResult>();

    /// <summary>
    /// One curve, or one per depth: each drawn as source solid and target dashed in the same colour,
    /// so "All depths" reads as four pairs rather than eight lines.
    /// </summary>
    private void Draw(IReadOnlyList<ProfileCurve>? curves)
    {
        var main = DataContext as MainViewModel;
        (GraphPlot.MinWidth, GraphPlot.MinHeight) = _graph?.Sections?.Smallest ?? (0, 0);
        if (_graph?.Sections is { } sections)
        {
            sections.Fill(GraphPlot.Multiplot, main?.ReferenceAlias, main?.EvaluatedAlias, small: true);
            GraphPlot.Refresh();
            return;
        }
        var plot = SectionFigure.One(GraphPlot.Multiplot);
        if (curves is null || curves.Count == 0)
        {
            plot.Title("No curve: run a comparison and choose a beam");
            plot.XLabel("");
            plot.YLabel("");
            plot.Legend.IsVisible = false;
        }
        else CurvePlot.Fill(plot, curves, main?.ReferenceAlias, main?.EvaluatedAlias);
        GraphPlot.Refresh();
    }
}
