namespace Wamp.Models;

public enum ThemeMode
{
    Dark,
    Light,
    System
}

public enum FontPreset
{
    Monospace,
    Consolas,
    SegoeUI,
    SystemDefault
}

public enum TitleBarMode
{
    Full,
    Track,
    Minimal
}

public enum FolderPathMode
{
    FolderName,
    FullPath,
    Hidden
}

public enum BackdropStyle
{
    Acrylic,
    Mica,
    MicaAlt
}

public enum RepeatMode
{
    Off,
    All,
    One
}

public enum VisualizerSensitivity
{
    Low,
    Normal,
    High
}

public sealed class AppSettings
{
    public ThemeMode Theme { get; set; } = ThemeMode.Dark;
    public FontPreset Font { get; set; } = FontPreset.Monospace;
    public TitleBarMode TitleBar { get; set; } = TitleBarMode.Full;
    public FolderPathMode FolderPath { get; set; } = FolderPathMode.FolderName;
    public bool TransparencyEnabled { get; set; } = true;
    public BackdropStyle Backdrop { get; set; } = BackdropStyle.Acrylic;

    public string AudioDeviceId { get; set; } = string.Empty;
    public string LibraryFolder { get; set; } = string.Empty;
    public bool ScanSubfolders { get; set; } = true;
    public bool RememberSession { get; set; } = true;
    public string LastTrackPath { get; set; } = string.Empty;

    public double Volume { get; set; } = 0.50;
    public bool IsMuted { get; set; } = false;
    public bool ShuffleEnabled { get; set; } = false;
    public RepeatMode Repeat { get; set; } = RepeatMode.Off;

    public int SpectrumBarCount { get; set; } = 48;
    public bool ShowGhostBars { get; set; } = true;
    public VisualizerSensitivity Sensitivity { get; set; } = VisualizerSensitivity.Normal;

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}
