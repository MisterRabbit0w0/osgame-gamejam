using System.Text.Json.Serialization;

namespace Shopkeeper.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WindowDisplayMode
{
    Windowed,
    Fullscreen
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TextSpeedPreset
{
    Slow,
    Normal,
    Fast,
    Instant
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AutoSpeedPreset
{
    Slow,
    Normal,
    Fast
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DialogueFontSizePreset
{
    Normal,
    Large
}

public sealed record WindowSizePreset(int Width, int Height)
{
    public string Label => $"{Width}×{Height}";
}

public sealed class GameSettings
{
    public static readonly IReadOnlyList<WindowSizePreset> SupportedWindowSizes =
    [
        new WindowSizePreset(960, 540),
        new WindowSizePreset(1280, 720),
        new WindowSizePreset(1600, 900),
        new WindowSizePreset(1920, 1080)
    ];

    public WindowDisplayMode DisplayMode { get; set; } = WindowDisplayMode.Windowed;
    public int WindowWidth { get; set; } = 1280;
    public int WindowHeight { get; set; } = 720;

    public int MasterVolume { get; set; } = 100;
    public int BgmVolume { get; set; } = 80;
    public int SfxVolume { get; set; } = 80;

    public TextSpeedPreset TextSpeed { get; set; } = TextSpeedPreset.Normal;
    public AutoSpeedPreset AutoSpeed { get; set; } = AutoSpeedPreset.Normal;
    public DialogueFontSizePreset DialogueFontSize { get; set; } = DialogueFontSizePreset.Normal;
    public bool AutoSaveDaily { get; set; } = true;

    public static GameSettings CreateDefault() => new();

    public GameSettings Clone() => new()
    {
        DisplayMode = DisplayMode,
        WindowWidth = WindowWidth,
        WindowHeight = WindowHeight,
        MasterVolume = MasterVolume,
        BgmVolume = BgmVolume,
        SfxVolume = SfxVolume,
        TextSpeed = TextSpeed,
        AutoSpeed = AutoSpeed,
        DialogueFontSize = DialogueFontSize,
        AutoSaveDaily = AutoSaveDaily
    };

    public GameSettings Normalize()
    {
        if (!Enum.IsDefined(DisplayMode))
        {
            DisplayMode = WindowDisplayMode.Windowed;
        }

        if (!SupportedWindowSizes.Any(s => s.Width == WindowWidth && s.Height == WindowHeight))
        {
            WindowWidth = 1280;
            WindowHeight = 720;
        }

        MasterVolume = Math.Clamp(MasterVolume, 0, 100);
        BgmVolume = Math.Clamp(BgmVolume, 0, 100);
        SfxVolume = Math.Clamp(SfxVolume, 0, 100);

        if (!Enum.IsDefined(TextSpeed))
        {
            TextSpeed = TextSpeedPreset.Normal;
        }

        if (!Enum.IsDefined(AutoSpeed))
        {
            AutoSpeed = AutoSpeedPreset.Normal;
        }

        if (!Enum.IsDefined(DialogueFontSize))
        {
            DialogueFontSize = DialogueFontSizePreset.Normal;
        }

        return this;
    }

    public bool IsInstantText() => TextSpeed == TextSpeedPreset.Instant;

    public float GetCharsPerSecond() => TextSpeed switch
    {
        TextSpeedPreset.Slow => 30f,
        TextSpeedPreset.Fast => 96f,
        TextSpeedPreset.Instant => float.PositiveInfinity,
        _ => 52f
    };

    public float GetAutoHoldMultiplier() => AutoSpeed switch
    {
        AutoSpeedPreset.Slow => 1.45f,
        AutoSpeedPreset.Fast => 0.60f,
        _ => 1.0f
    };

    public int GetDialogueFontSizePx() => DialogueFontSize switch
    {
        DialogueFontSizePreset.Large => 23,
        _ => 20
    };

    public int GetDialogueLineSpacingPx() => DialogueFontSize switch
    {
        DialogueFontSizePreset.Large => 6,
        _ => 7
    };
}
