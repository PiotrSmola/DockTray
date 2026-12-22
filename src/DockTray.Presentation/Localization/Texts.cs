namespace DockTray.Presentation.Localization;

/// <summary>
/// Teksty interfejsu. Zwykłe właściwości zamiast .resw, bo korzystają z nich dwa różne interfejsy,
/// a <c>required</c> pilnuje przy kompilacji, żeby żadnego tłumaczenia nie zabrakło.
/// </summary>
public sealed partial class Texts
{
    /// <summary>Liczebniki i czas – to, czego nie da się zapisać jednym szablonem.</summary>
    public required IGrammar Grammar { get; init; }

    public required string Containers { get; init; }

    public required string MoreOptions { get; init; }

    public required string Settings { get; init; }

    public required string SearchPlaceholder { get; init; }

    public required string Search { get; init; }

    public required string NoResults { get; init; }

    public required string Pinned { get; init; }

    public required string ComposeProjects { get; init; }

    public required string SingleContainers { get; init; }

    public required string OpenDockerDesktop { get; init; }

    public required string StartDocker { get; init; }

    public required string StopDocker { get; init; }

    public required string ReleaseMemory { get; init; }

    public required string OpenDockTray { get; init; }

    public required string Quit { get; init; }

    public required string Close { get; init; }

    public required string Cancel { get; init; }

    public required string Back { get; init; }

    public required string EngineOff { get; init; }

    public required string EngineStarting { get; init; }

    public required string EngineStopping { get; init; }

    public required string EngineConnecting { get; init; }

    public required string EngineAccessDenied { get; init; }

    public required string EngineUnsupported { get; init; }

    public required string EngineOffTitle { get; init; }

    public required string EngineOffText { get; init; }

    public required string EngineOffTextNoDesktop { get; init; }

    public required string EngineOffTextManual { get; init; }

    public required string NotInstalledTitle { get; init; }

    public required string NotInstalledText { get; init; }

    public required string NotInstalledButton { get; init; }

    public required string EmptyTitle { get; init; }

    public required string EmptyText { get; init; }

    public required string AllHiddenText { get; init; }

    public required string AccessDeniedTitle { get; init; }

    public required string AccessDeniedTextWindows { get; init; }

    public required string AccessDeniedTextUnix { get; init; }

    public required string WindowsContainersTitle { get; init; }

    public required string WindowsContainersText { get; init; }

    public required string ApiTooOldTitle { get; init; }

    public required string ApiTooOldText { get; init; }

    public required string RemoteHostTitle { get; init; }

    public required string RemoteHostText { get; init; }

    public required string AfterStart { get; init; }

    public required string QueueHint { get; init; }

    public required string WaitingForEngine { get; init; }

    public required string QueuedProject { get; init; }

    public required string QueuedContainer { get; init; }

    public required string CancelQueued { get; init; }

    public required string Restart { get; init; }

    public required string OpenInBrowser { get; init; }

    public required string ShowLogs { get; init; }

    public required string Pin { get; init; }

    public required string Unpin { get; init; }

    public required string Hide { get; init; }

    public required string CopyId { get; init; }

    public required string CopyName { get; init; }

    public required string OpenProjectFolder { get; init; }

    public required string FolderMissing { get; init; }

    public required string Expand { get; init; }

    public required string Collapse { get; init; }

    public required string StateStarting { get; init; }

    public required string StateStopping { get; init; }

    public required string StateRestarting { get; init; }

    public required string StateCrashLoop { get; init; }

    public required string StatePaused { get; init; }

    public required string StateCreated { get; init; }

    public required string StateStopped { get; init; }

    public required string StateUnhealthy { get; init; }

    public required string StateFailed { get; init; }

    public required string StateDead { get; init; }

    public required string ContainerOn { get; init; }

    public required string ContainerOff { get; init; }

    public required string ContainerBusy { get; init; }

    public required string ProjectStatus { get; init; }

    public required string StartFailed { get; init; }

    public required string StopFailed { get; init; }

    public required string RestartFailed { get; init; }

    public required string PortInUse { get; init; }

    public required string DockerNotResponding { get; init; }

    public required string DependencyFailed { get; init; }

    public required string EngineStartFailed { get; init; }

    public required string EngineStartFailedText { get; init; }

    public required string EngineStartTimedOut { get; init; }

    public required string EngineStopFailed { get; init; }

    public required string ConfirmStopTitle { get; init; }

    public required string ConfirmReleaseTitle { get; init; }

    public required string ConfirmReleaseText { get; init; }

    public required string CrashTitle { get; init; }

    public required string CrashText { get; init; }

    public required string UpdateReady { get; init; }

    public required string RestartToUpdate { get; init; }

    public required string TrayOff { get; init; }

    public required string TrayOffHint { get; init; }

    public required string TrayStarting { get; init; }

    public required string General { get; init; }

    public required string AutostartWindows { get; init; }

    public required string AutostartOther { get; init; }

    public required string StartEngineWithApp { get; init; }

    public required string StartEngineWithAppHint { get; init; }

    public required string Language { get; init; }

    public required string LanguageSystem { get; init; }

    public required string ShowStopped { get; init; }

    public required string StopTimeout { get; init; }

    public required string StopTimeoutHint { get; init; }

    public required string HiddenContainers { get; init; }

    public required string HiddenNone { get; init; }

    public required string Unhide { get; init; }

    public required string Notifications { get; init; }

    public required string NotifyOnCrash { get; init; }

    public required string NotifyOnCrashHint { get; init; }

    public required string Updates { get; init; }

    public required string CheckAutomatically { get; init; }

    public required string CheckAutomaticallyHint { get; init; }

    public required string BetaVersions { get; init; }

    public required string CheckNow { get; init; }

    public required string UpToDate { get; init; }

    public required string Checking { get; init; }

    public required string UpdateFailed { get; init; }

    public required string UpdateNotChecked { get; init; }

    public required string UpdatesUnsupported { get; init; }

    public required string LastChecked { get; init; }

    public required string Hotkey { get; init; }

    public required string OpenFlyout { get; init; }

    public required string Change { get; init; }

    public required string PressKeys { get; init; }

    public required string HotkeyTaken { get; init; }

    public required string HotkeyInvalid { get; init; }

    public required string ProjectOnGitHub { get; init; }

    public required string RemoteContextNote { get; init; }
}
