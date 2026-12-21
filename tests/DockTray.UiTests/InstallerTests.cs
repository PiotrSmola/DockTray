using System.Diagnostics;
using DockTray.FakeDocker;
using Microsoft.Win32;

namespace DockTray.UiTests;

/// <summary>Pełna droga użytkownika: Setup.exe, aktualizacja do nowszej wersji i odinstalowanie.</summary>
[Trait("Category", "Installer")]
public sealed class InstallerTests
{
    private const string PipeName = "docktray_installer";
    private const string RunKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string UninstallKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\DockTray";

    private static readonly string s_installDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DockTray");

    [Fact]
    public async Task Instalacja_aktualizacja_i_odinstalowanie()
    {
        await using var docker = FakeDockerServer.OnPipe(PipeName);
        SampleData.Fill(docker);
        var data = Directory.CreateTempSubdirectory("docktray-installer").FullName;
        File.WriteAllText(Path.Combine(data, "settings.json"), """{ "language": "pl", "checkForUpdates": false }""");

        var setup = new ProcessStartInfo(Required("DOCKTRAY_SETUP")) { UseShellExecute = false };
        setup.Environment["DOCKER_HOST"] = "npipe:////./pipe/" + PipeName;
        setup.Environment["DOCKTRAY_DATA_DIR"] = data;
        setup.Environment["DOCKTRAY_UPDATE_SOURCE"] = Required("DOCKTRAY_UPDATE_SOURCE");
        using (var process = Process.Start(setup)!)
        {
            Assert.True(process.WaitForExit(TimeSpan.FromSeconds(90)), "Instalator nie skończył pracy.");
            Assert.Equal(0, process.ExitCode);
        }

        using var app = DockTrayApp.Attach(data);
        app.WaitForFlyout();
        app.Screenshot("20-po-instalacji");
        app.WaitFor(() => Registry.GetValue(RunKey, "DockTray", null), "wpis autostartu");
        Assert.Equal($"\"{Path.Combine(s_installDirectory, "current", "DockTray.exe")}\" --background", Registry.GetValue(RunKey, "DockTray", null));
        Assert.NotNull(Registry.GetValue(UninstallKey, "UninstallString", null));
        Assert.True(File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "DockTray.lnk")), "Brak skrótu w menu Start.");

        Desktop.Click(app.Find("SettingsButton"));
        DockTrayApp.ScrollIntoView(app.Find("CheckNowButton"));
        Desktop.Click(app.Find("CheckNowButton"));
        app.WaitFor(() => app.Dump().Contains("99.0.0") ? "jest" : null, "wykrycie nowej wersji");
        Desktop.Click(app.Find("BackButton"));
        app.Find("UpdateButton");
        app.Screenshot("21-aktualizacja");
        Desktop.Click(app.Find("UpdateButton"));

        app.FollowRestart();
        app.WaitForFlyout();
        Desktop.Click(app.Find("SettingsButton"));
        app.WaitFor(() => app.Dump().Contains("DockTray 99.0.0") ? "jest" : null, "nowa wersja w ustawieniach");
        app.Screenshot("22-po-aktualizacji");
        Assert.DoesNotContain("Nieobsłużony", app.ReadLog());

        var uninstall = (string)Registry.GetValue(UninstallKey, "QuietUninstallString", null)!;
        using (var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/s /c \"{uninstall}\"") { UseShellExecute = false })!)
        {
            Assert.True(process.WaitForExit(TimeSpan.FromSeconds(60)), "Odinstalowanie nie skończyło się na czas.");
        }

        Assert.True(app.WaitForExit(), "Odinstalowanie powinno zamknąć aplikację.");
        Assert.Null(Registry.GetValue(RunKey, "DockTray", null));
        Assert.Null(Registry.GetValue(UninstallKey, "UninstallString", null));
        Assert.False(Directory.Exists(Path.Combine(s_installDirectory, "current")), "Pliki programu zostały na dysku.");
        Assert.True(File.Exists(Path.Combine(data, "settings.json")), "Ustawienia mają przetrwać odinstalowanie.");
    }

    private static string Required(string variable) =>
        Environment.GetEnvironmentVariable(variable) ?? throw new InvalidOperationException($"Ustaw zmienną {variable}.");
}
