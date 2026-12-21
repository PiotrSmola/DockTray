using System.Windows.Input;
using DockTray.Presentation.Localization;

namespace DockTray.Presentation.Flyout;

public enum RowMenuIcon
{
    Pin,
    Hide,
    Restart,
    Browser,
    Logs,
    Copy,
    Folder,
}

/// <param name="StartsGroup">Przed pozycją jest kreska.</param>
public sealed record RowMenuItem(string Label, RowMenuIcon Icon, ICommand Command, bool StartsGroup = false);

/// <summary>Menu pod prawym przyciskiem myszy na wierszu listy.</summary>
public static class RowMenu
{
    public static IReadOnlyList<RowMenuItem> For(RowViewModel row, Texts texts) => row switch
    {
        ContainerRowViewModel container => ForContainer(container, texts),
        ProjectRowViewModel { HasFolder: true } project => [new(texts.OpenProjectFolder, RowMenuIcon.Folder, project.OpenFolderCommand)],
        _ => [],
    };

    private static List<RowMenuItem> ForContainer(ContainerRowViewModel row, Texts texts)
    {
        List<RowMenuItem> items =
        [
            new(row.PinLabel, RowMenuIcon.Pin, row.TogglePinCommand),
            new(texts.Hide, RowMenuIcon.Hide, row.HideCommand),
        ];

        if (row.IsLive)
        {
            items.Add(new(texts.Restart, RowMenuIcon.Restart, row.RestartCommand, StartsGroup: true));
            if (row.CanOpenBrowser)
            {
                items.Add(new(texts.OpenInBrowser, RowMenuIcon.Browser, row.OpenBrowserCommand));
            }

            items.Add(new(texts.ShowLogs, RowMenuIcon.Logs, row.ShowLogsCommand));
            items.Add(new(texts.CopyId, RowMenuIcon.Copy, row.CopyIdCommand, StartsGroup: true));
        }

        items.Add(new(texts.CopyName, RowMenuIcon.Copy, row.CopyNameCommand, StartsGroup: !row.IsLive));
        if (row.HasFolder)
        {
            items.Add(new(texts.OpenProjectFolder, RowMenuIcon.Folder, row.OpenFolderCommand));
        }

        return items;
    }
}
