using DockTray.Core.Diagnostics;
using DockTray.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DockTray.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("docktray-tests").FullName;

    private string SettingsPath => Path.Combine(_directory, "sub", "settings.json");

    [Fact]
    public void Ustawienia_przetrwaja_restart()
    {
        var store = Open();
        Assert.True(store.IsFirstRun);

        store.Update(s => s with { Pinned = ["sklep/api", "minio"], ShowStopped = false, Language = "en" });

        var reopened = Open();
        Assert.False(reopened.IsFirstRun);
        Assert.Equal(["sklep/api", "minio"], reopened.Current.Pinned);
        Assert.False(reopened.Current.ShowStopped);
        Assert.Equal("en", reopened.Current.Language);
        Assert.False(File.Exists(SettingsPath + ".tmp"));
    }

    [Fact]
    public void Brakujace_i_bledne_pola_dostaja_wartosci_domyslne()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, """{ "autostart": false, "stopTimeoutSeconds": 99999, "language": "xx", "pinned": null, "nieznane": 1 }""");

        var settings = Open().Current;

        Assert.False(settings.Autostart);
        Assert.True(settings.NotifyOnCrash);
        Assert.Equal(AppSettings.MaxStopTimeout, settings.StopTimeoutSeconds);
        Assert.Null(settings.Language);
        Assert.Empty(settings.Pinned);
        Assert.Equal(AppSettings.DefaultHotkey, settings.Hotkey);
    }

    [Fact]
    public void Uszkodzony_plik_zostaje_jako_kopia()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, "{ to nie json");

        Assert.Equal(AppSettings.DefaultStopTimeout, Open().Current.StopTimeoutSeconds);
        Assert.Equal("{ to nie json", File.ReadAllText(SettingsPath + ".bak"));
    }

    [Theory]
    [InlineData("Win+Shift+D", "Win+Shift+D", 'D')]
    [InlineData("shift + ctrl + f5", "Ctrl+Shift+F5", 0x74)]
    [InlineData("Alt+7", "Alt+7", '7')]
    public void Odczytuje_skrot(string text, string expected, int virtualKey)
    {
        var gesture = HotkeyGesture.Parse(text);

        Assert.Equal(expected, gesture?.ToString());
        Assert.Equal(virtualKey, gesture?.VirtualKey);
    }

    [Theory]
    [InlineData("D")]
    [InlineData("Shift+D")]
    [InlineData("Win+Shift")]
    [InlineData("Win+D+E")]
    [InlineData("Win+F25")]
    [InlineData("Win+F0")]
    [InlineData("")]
    [InlineData(null)]
    public void Odrzuca_bledny_skrot(string? text) => Assert.Null(HotkeyGesture.Parse(text));

    [Fact]
    public void Log_rotuje_pliki()
    {
        var logger = new FileLogger(_directory, LogLevel.Information, maxFileSize: 200, maxFiles: 3);

        for (var i = 0; i < 50; i++)
        {
            logger.LogInformation("Wpis numer {Number}", i);
        }

        logger.LogDebug("pomijany");

        Assert.Equal(3, Directory.GetFiles(_directory, "docktray*.log").Length);
        Assert.Contains("Wpis numer 49", File.ReadAllText(Path.Combine(_directory, "docktray.log")));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private SettingsStore Open() => new(SettingsPath, NullLogger.Instance);
}
