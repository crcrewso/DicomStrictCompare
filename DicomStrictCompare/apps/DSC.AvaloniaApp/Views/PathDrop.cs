using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using DSC.Shared;

namespace DSC.AvaloniaApp.Views;

public enum DropTakes { Nothing, Folder, File }

/// <summary>
/// Lets a location box take a folder, or a dose file, dropped on it: <c>views:PathDrop.Takes="Folder"</c>. It fills the box as
/// typing would, and starts nothing. While something it can take is over it, the box has the class "dropping".
/// </summary>
public static class PathDrop
{
    public static readonly AttachedProperty<DropTakes> TakesProperty = AvaloniaProperty.RegisterAttached<TextBox, DropTakes>("Takes", typeof(PathDrop));
    public static DropTakes GetTakes(TextBox box) => box.GetValue(TakesProperty);
    public static void SetTakes(TextBox box, DropTakes takes) => box.SetValue(TakesProperty, takes);

    static PathDrop() => TakesProperty.Changed.AddClassHandler<TextBox>((box, _) =>
    {
        DragDrop.SetAllowDrop(box, true);
        box.AddHandler(DragDrop.DragEnterEvent, OnOver);
        box.AddHandler(DragDrop.DragOverEvent, OnOver);
        box.AddHandler(DragDrop.DragLeaveEvent, (_, _) => Mark(box, false));
        box.AddHandler(DragDrop.DropEvent, OnDrop);
    });

    private static void Mark(TextBox box, bool on) => box.Classes.Set("dropping", on);

    private static void OnOver(object? sender, DragEventArgs e)
    {
        bool takes = e.DataTransfer.Contains(DataFormat.File);
        // Copy, never Move: nothing dropped here leaves where it was.
        e.DragEffects = takes ? e.DragEffects & (DragDropEffects.Copy | DragDropEffects.Link) : DragDropEffects.None;
        Mark((TextBox)sender!, takes);
        e.Handled = true;
    }

    private static async void OnDrop(object? sender, DragEventArgs e)
    {
        var box = (TextBox)sender!;
        Mark(box, false);
        e.Handled = true;
        // Read now: what was dropped is gone once this returns.
        string[] dropped = (e.DataTransfer.TryGetFiles() ?? Array.Empty<IStorageItem>()).Select(f => f.TryGetLocalPath()).OfType<string>().ToArray();
        bool file = GetTakes(box) == DropTakes.File;
        if (await Task.Run(() => file ? DroppedPath.File(dropped) : DroppedPath.Folder(dropped)) is not { } path) return;
        box.SetCurrentValue(TextBox.TextProperty, path);
        box.CaretIndex = path.Length;
    }
}
