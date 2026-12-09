namespace Cuedeck;

/// <summary>
/// One line of the shortcuts: what it does, and the keys (or mouse) for it, written as the menus write them.
/// </summary>
sealed record Shortcut(string Action, string Keys);

/// <summary>
/// A heading of the shortcuts, with its lines: where they work.
/// </summary>
sealed record ShortcutSection(string Title, IReadOnlyList<Shortcut> Rows);

/// <summary>
/// Every keyboard shortcut, in words, for the shortcuts overlay (<see cref="UI.ShortcutsDialog"/>): the menus' keys,
/// those the app's key handler and each view answer, and the mouse's in the 3D Visualizer and the timeline.
/// </summary>
static class KeyboardShortcuts
{
    public static IReadOnlyList<ShortcutSection> Sections { get; } =
    [
        new(
            "Shows",
            [
                new("New show", $"{GlfwUiInput.CtrlName}+N"),
                new("Open a show", $"{GlfwUiInput.CtrlName}+O"),
                new("Save the show / save it as", $"{GlfwUiInput.CtrlName}+S / {GlfwUiInput.CtrlName}+Shift+S"),
                new("Add a universe / remove one", $"{GlfwUiInput.CtrlName}+Shift+N / {GlfwUiInput.CtrlName}+Shift+R"),
                new("Exit", OperatingSystem.IsMacOS() ? "Cmd+Q" : "Alt+F4"),
            ]
        ),
        new(
            "Console",
            [
                new("Go the next cue (Cue Mode)", "Space"),
                new("Tap the tempo", "T"),
            ]
        ),
        new(
            "3D Visualizer",
            [
                new("Undo / redo a move, the pointer over it", $"{GlfwUiInput.CtrlName}+Z / {GlfwUiInput.CtrlName}+Y (or {GlfwUiInput.CtrlName}+Shift+Z)"),
                new("Orbit; drag a fixture or set piece", "Drag"),
                new("Slide the camera", "Shift + drag, or middle drag"),
                new("Zoom", "Mouse wheel"),
            ]
        ),
        new(
            "DJ Edit Mode's timeline",
            [
                new("Play / pause the song", "Space"),
                new("Undo / redo", $"{GlfwUiInput.CtrlName}+Z / {GlfwUiInput.CtrlName}+Y (or {GlfwUiInput.CtrlName}+Shift+Z)"),
                new("Cut, copy, paste", $"{GlfwUiInput.CtrlName}+X, {GlfwUiInput.CtrlName}+C, {GlfwUiInput.CtrlName}+V"),
                new("Delete what's selected", "Del"),
                new("Select all / none", $"{GlfwUiInput.CtrlName}+A / {GlfwUiInput.CtrlName}+D (or Esc)"),
                new("Zoom / scroll the waveform", "Mouse wheel / Shift + wheel"),
                new("Pan the view", "Middle drag"),
            ]
        ),
        new("DJ Edit Mode's positions", [new("Copy / paste the selected fixtures' points", $"{GlfwUiInput.CtrlName}+C / {GlfwUiInput.CtrlName}+V")]),
        new(
            "DJ Perform Mode",
            [new($"Hold {string.Join(", ", Show.LiveFlash.Names).ToLowerInvariant()}", string.Join(" / ", UI.DjPerform.DjPerformView.FlashKeys))]
        ),
        new(
            "Menus and the rest",
            [
                new("Open a menu", "Alt + its underlined letter, or F10"),
                new("Next control / the one before", "Tab / Shift+Tab"),
                new("Close a dialog", "Esc"),
                new("These shortcuts", "?"),
            ]
        ),
    ];
}
