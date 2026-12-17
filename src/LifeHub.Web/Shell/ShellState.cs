namespace LifeHub.Web.Shell;

/// <summary>Per-circuit shell UI state: which overlay is open. Overlays are mutually exclusive.</summary>
public sealed class ShellState
{
    public ShellOverlay Overlay { get; private set; }

    public event Action? Changed;

    public void Open(ShellOverlay overlay)
    {
        Overlay = overlay;
        Changed?.Invoke();
    }

    public void Close()
    {
        if (Overlay == ShellOverlay.None) return;
        Overlay = ShellOverlay.None;
        Changed?.Invoke();
    }

    /// <summary>Raised when something (a quick-add, a toast undo) changed data a visible page shows.</summary>
    public event Action? DataChanged;

    public void NotifyDataChanged() => DataChanged?.Invoke();
}

public enum ShellOverlay
{
    None,
    Palette,
    QuickAdd,
    PlayedThis,
    Notifications,
    Ask,
    /// <summary>The phone's More sheet: every section that has no tab of its own.</summary>
    More,
}
