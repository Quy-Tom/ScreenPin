namespace ScreenPin.Models;

public sealed class AppSettings
{
    public int SettingsVersion { get; set; } = 1;

    // Performance

    public RendererMode RendererMode { get; set; }
        = RendererMode.Auto;

    public int TargetFps { get; set; } = 15;

    // Application

    public bool StartWithWindows { get; set; } = false;

    public bool StartMinimized { get; set; } = false;

    // Hotkeys

    public string StaticPinHotkey { get; set; }
        = "Ctrl+Shift+P";

    public string LivePinHotkey { get; set; }
        = "Ctrl+Shift+L";

    public string UnlockHotkey { get; set; }
        = "Ctrl+Shift+U";

    public string ToggleVisibilityHotkey { get; set; }
        = "Ctrl+Shift+H";

    public string CloseAllHotkey { get; set; }
        = "Ctrl+Shift+X";
}