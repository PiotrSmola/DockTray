namespace DockTray.Presentation.Localization;

public interface IGrammar
{
    /// <summary>„Działa · 5 z 9 kontenerów”.</summary>
    string EngineRunning(int running, int total);

    /// <summary>„Docker: 5 z 9 działa · 1 problem”.</summary>
    string TrayRunning(int running, int total, int problems);

    /// <summary>„Ostatnio: 9 kontenerów, 3 projekty”.</summary>
    string LastKnown(int containers, int projects);

    /// <summary>„Działa 3 kontenery. Zatrzymać je i wyłączyć Dockera?”.</summary>
    string ConfirmStop(int running);

    /// <summary>„działa od 2 godz.”.</summary>
    string UpFor(TimeSpan duration);

    /// <summary>„zatrzymany 3 dni temu”.</summary>
    string StoppedAgo(TimeSpan duration);
}

public sealed class PolishGrammar : IGrammar
{
    public string EngineRunning(int running, int total) => $"Działa · {running} z {total} {(total == 1 ? "kontenera" : "kontenerów")}";

    public string TrayRunning(int running, int total, int problems)
    {
        var text = $"Docker: {running} z {total} działa";
        return problems == 0 ? text : $"{text} · {problems} {Plural(problems, "problem", "problemy", "problemów")}";
    }

    public string LastKnown(int containers, int projects)
    {
        var text = $"Ostatnio: {containers} {Plural(containers, "kontener", "kontenery", "kontenerów")}";
        return projects == 0 ? text : $"{text}, {projects} {Plural(projects, "projekt", "projekty", "projektów")}";
    }

    public string ConfirmStop(int running)
    {
        var verb = Plural(running, "Działa", "Działają", "Działa");
        var question = running == 1 ? "Zatrzymać go i wyłączyć Dockera?" : "Zatrzymać je i wyłączyć Dockera?";
        return $"{verb} {running} {Plural(running, "kontener", "kontenery", "kontenerów")}. {question}";
    }

    public string UpFor(TimeSpan duration) => duration switch
    {
        { TotalMinutes: < 1 } => "działa od chwili",
        { TotalHours: < 1 } => $"działa od {(int)duration.TotalMinutes} min",
        { TotalDays: < 1 } => $"działa od {(int)duration.TotalHours} godz.",
        { TotalDays: < 2 } => "działa od 1 dnia",
        { TotalDays: < 60 } => $"działa od {(int)duration.TotalDays} dni",
        _ => $"działa od {(int)(duration.TotalDays / 30)} mies.",
    };

    public string StoppedAgo(TimeSpan duration) => duration switch
    {
        { TotalMinutes: < 1 } => "zatrzymany przed chwilą",
        { TotalHours: < 1 } => $"zatrzymany {(int)duration.TotalMinutes} min temu",
        { TotalDays: < 1 } => $"zatrzymany {(int)duration.TotalHours} godz. temu",
        { TotalDays: < 2 } => "zatrzymany wczoraj",
        { TotalDays: < 60 } => $"zatrzymany {(int)duration.TotalDays} dni temu",
        _ => $"zatrzymany {(int)(duration.TotalDays / 30)} mies. temu",
    };

    /// <summary>1 kontener, 2–4 kontenery, 5–21 kontenerów, 22–24 kontenery…</summary>
    internal static string Plural(int count, string one, string few, string many)
    {
        if (count == 1)
        {
            return one;
        }

        return count % 10 is >= 2 and <= 4 && count % 100 is not (>= 12 and <= 14) ? few : many;
    }
}

public sealed class EnglishGrammar : IGrammar
{
    public string EngineRunning(int running, int total) => $"Running · {running} of {total} {Plural(total, "container")}";

    public string TrayRunning(int running, int total, int problems)
    {
        var text = $"Docker: {running} of {total} running";
        return problems == 0 ? text : $"{text} · {problems} {Plural(problems, "problem")}";
    }

    public string LastKnown(int containers, int projects)
    {
        var text = $"Last seen: {containers} {Plural(containers, "container")}";
        return projects == 0 ? text : $"{text}, {projects} {Plural(projects, "project")}";
    }

    public string ConfirmStop(int running) => running == 1
        ? "1 container is running. Stop it and shut down Docker?"
        : $"{running} containers are running. Stop them and shut down Docker?";

    public string UpFor(TimeSpan duration) => duration switch
    {
        { TotalMinutes: < 1 } => "up for a moment",
        { TotalHours: < 1 } => $"up {(int)duration.TotalMinutes} min",
        { TotalDays: < 1 } => $"up {(int)duration.TotalHours} h",
        { TotalDays: < 60 } => $"up {(int)duration.TotalDays} {Plural((int)duration.TotalDays, "day")}",
        _ => $"up {(int)(duration.TotalDays / 30)} mo",
    };

    public string StoppedAgo(TimeSpan duration) => duration switch
    {
        { TotalMinutes: < 1 } => "stopped just now",
        { TotalHours: < 1 } => $"stopped {(int)duration.TotalMinutes} min ago",
        { TotalDays: < 1 } => $"stopped {(int)duration.TotalHours} h ago",
        { TotalDays: < 2 } => "stopped yesterday",
        { TotalDays: < 60 } => $"stopped {(int)duration.TotalDays} days ago",
        _ => $"stopped {(int)(duration.TotalDays / 30)} mo ago",
    };

    private static string Plural(int count, string word) => count == 1 ? word : word + "s";
}
