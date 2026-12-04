using Shopkeeper.Core.Models;
using Shopkeeper.Core.Systems;
using Xunit;

namespace Shopkeeper.Core.Tests;

public sealed class GameSettingsTests
{
    [Fact]
    public void CreateDefault_HasExpectedBaselineValues()
    {
        var defaults = GameSettings.CreateDefault();

        Assert.Equal(WindowDisplayMode.Windowed, defaults.DisplayMode);
        Assert.Equal(1280, defaults.WindowWidth);
        Assert.Equal(720, defaults.WindowHeight);
        Assert.Equal(100, defaults.MasterVolume);
        Assert.Equal(80, defaults.BgmVolume);
        Assert.Equal(80, defaults.SfxVolume);
        Assert.Equal(TextSpeedPreset.Normal, defaults.TextSpeed);
        Assert.Equal(DialogueFontSizePreset.Normal, defaults.DialogueFontSize);
        Assert.True(defaults.AutoSaveDaily);
        Assert.False(defaults.IsInstantText());
        Assert.Equal(52f, defaults.GetCharsPerSecond());
        Assert.Equal(20, defaults.GetDialogueFontSizePx());
    }

    [Fact]
    public void Normalize_ClampsOutOfRangeValuesAndInvalidEnums()
    {
        var dirty = new GameSettings
        {
            DisplayMode = (WindowDisplayMode)999,
            WindowWidth = 777,
            WindowHeight = 555,
            MasterVolume = 150,
            BgmVolume = -25,
            SfxVolume = 42,
            TextSpeed = (TextSpeedPreset)77,
            DialogueFontSize = (DialogueFontSizePreset)42,
            AutoSaveDaily = false
        };

        dirty.Normalize();

        Assert.Equal(WindowDisplayMode.Windowed, dirty.DisplayMode);
        Assert.Equal(1280, dirty.WindowWidth);
        Assert.Equal(720, dirty.WindowHeight);
        Assert.Equal(100, dirty.MasterVolume);
        Assert.Equal(0, dirty.BgmVolume);
        Assert.Equal(42, dirty.SfxVolume);
        Assert.Equal(TextSpeedPreset.Normal, dirty.TextSpeed);
        Assert.Equal(DialogueFontSizePreset.Normal, dirty.DialogueFontSize);
        Assert.False(dirty.AutoSaveDaily);
    }

    [Fact]
    public void SettingsManager_RoundTripsJsonAndFilePersistence()
    {
        var custom = new GameSettings
        {
            DisplayMode = WindowDisplayMode.Fullscreen,
            WindowWidth = 1600,
            WindowHeight = 900,
            MasterVolume = 65,
            BgmVolume = 40,
            SfxVolume = 90,
            TextSpeed = TextSpeedPreset.Instant,
            DialogueFontSize = DialogueFontSizePreset.Large,
            AutoSaveDaily = false
        };

        var tempDir = Path.Combine(Path.GetTempPath(), $"shopkeeper_settings_test_{Guid.NewGuid():N}");
        var filePath = Path.Combine(tempDir, "settings.json");

        try
        {
            SettingsManager.SaveToFile(custom, filePath);
            var loaded = SettingsManager.LoadFromFile(filePath);

            Assert.Equal(WindowDisplayMode.Fullscreen, loaded.DisplayMode);
            Assert.Equal(1600, loaded.WindowWidth);
            Assert.Equal(900, loaded.WindowHeight);
            Assert.Equal(65, loaded.MasterVolume);
            Assert.Equal(40, loaded.BgmVolume);
            Assert.Equal(90, loaded.SfxVolume);
            Assert.Equal(TextSpeedPreset.Instant, loaded.TextSpeed);
            Assert.Equal(DialogueFontSizePreset.Large, loaded.DialogueFontSize);
            Assert.False(loaded.AutoSaveDaily);
            Assert.True(loaded.IsInstantText());
            Assert.True(loaded.GetDialogueFontSizePx() > 20);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void SettingsManager_FallsBackToDefaultsOnCorruptOrMissingFile()
    {
        var missing = SettingsManager.LoadFromFile(Path.Combine(Path.GetTempPath(), $"nonexistent_{Guid.NewGuid():N}.json"));
        Assert.Equal(100, missing.MasterVolume);
        Assert.Equal(1280, missing.WindowWidth);

        var corrupt = SettingsManager.Deserialize("{not valid json!!!");
        Assert.Equal(100, corrupt.MasterVolume);
        Assert.Equal(TextSpeedPreset.Normal, corrupt.TextSpeed);
    }

    [Fact]
    public void SettingsManager_IgnoresLegacyAutoSpeedFieldInOldSettingsJson()
    {
        const string legacyJson = """
        {
          "DisplayMode": "Fullscreen",
          "WindowWidth": 1600,
          "WindowHeight": 900,
          "MasterVolume": 70,
          "BgmVolume": 55,
          "SfxVolume": 85,
          "TextSpeed": "Fast",
          "AutoSpeed": "Fast",
          "DialogueFontSize": "Large",
          "AutoSaveDaily": false
        }
        """;

        var loaded = SettingsManager.Deserialize(legacyJson);

        Assert.Equal(WindowDisplayMode.Fullscreen, loaded.DisplayMode);
        Assert.Equal(1600, loaded.WindowWidth);
        Assert.Equal(900, loaded.WindowHeight);
        Assert.Equal(70, loaded.MasterVolume);
        Assert.Equal(55, loaded.BgmVolume);
        Assert.Equal(85, loaded.SfxVolume);
        Assert.Equal(TextSpeedPreset.Fast, loaded.TextSpeed);
        Assert.Equal(DialogueFontSizePreset.Large, loaded.DialogueFontSize);
        Assert.False(loaded.AutoSaveDaily);

        var reserialized = SettingsManager.Serialize(loaded);
        Assert.DoesNotContain("AutoSpeed", reserialized, StringComparison.Ordinal);
    }

    [Fact]
    public void SpeedPresets_AreOrderedMonotonically()
    {
        var slow = new GameSettings { TextSpeed = TextSpeedPreset.Slow };
        var normal = new GameSettings { TextSpeed = TextSpeedPreset.Normal };
        var fast = new GameSettings { TextSpeed = TextSpeedPreset.Fast };

        Assert.True(slow.GetCharsPerSecond() < normal.GetCharsPerSecond());
        Assert.True(normal.GetCharsPerSecond() < fast.GetCharsPerSecond());
    }
}
