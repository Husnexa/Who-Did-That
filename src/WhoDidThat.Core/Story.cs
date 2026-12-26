using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using static WhoDidThat.Core.Words;

namespace WhoDidThat.Core;

/// <summary>What the list says about a program when it is opened: what it is, why it ran and what for.</summary>
public static partial class Story
{
    /// <param name="title">The name of its window, when it had one.</param>
    public static string Of(ProcessFacts p, ProcessTable processes, DateTime at, string title)
    {
        var lines = new List<string> { T("What it is: {0}", What(p)), T("Why it ran: {0}", Why(p, processes, at)) };
        if (Purpose(p, title) is { Length: > 0 } purpose) lines.Add(T("What for: {0}", purpose));
        return string.Join("\n", lines);
    }

    static string What(ProcessFacts p)
    {
        if (p.Browser != null) return T("It runs inside {0}.", p.Browser);
        if (Answers.Helpers.Contains(p.Exe)) return T("A tool that other programs use to get their work done.");
        if (p.Path == null) return T("A program that does not let itself be looked at.");
        if (p.Path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase)) return T("A part of Windows.");
        return Makers.GetOrAdd(p.Path, MakerOf) is { } maker ? T("A program from {0}.", maker) : T("A program that does not say who made it.");
    }

    static readonly ConcurrentDictionary<string, string?> Makers = new();
    static string? MakerOf(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).CompanyName?.Trim() is { Length: > 0 } c
            // Some fill in the name of the file, which says nothing about the maker.
            && !c.Equals(Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase) ? c : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static string Why(ProcessFacts p, ProcessTable processes, DateTime at)
    {
        // Parts of one program start each other, which explains nothing.
        var first = p;
        ProcessFacts? by = processes.ParentOf(p);
        for (int i = 0; i < 20 && by != null && (by.Exe.Equals(p.Exe, StringComparison.OrdinalIgnoreCase) || Answers.Helpers.Contains(by.Exe)); i++) (first, by) = (by, processes.ParentOf(by));
        string why = by == null ? T("It is not known any more who started it.")
            : Answers.IsScheduler(by) ? T("It was started by a scheduled task of Windows.")
            : by.Exe.ToLowerInvariant() switch
            {
                "explorer.exe" => first.Started - by.Started < TimeSpan.FromMinutes(3) && first.Path != null && Answers.StartsWithWindows(first.Path)
                    ? T("It starts together with Windows.") : T("It was opened from the desktop, the taskbar or the Start menu."),
                "svchost.exe" or "services.exe" or "sihost.exe" or "wininit.exe" => T("Windows started it, for you or for another program."),
                _ => T("It was started by {0}.", by.Name),
            };
        return at - p.Started > TimeSpan.FromMinutes(2) ? why + " " + T("It has been running since {0}.", p.Started.Date == at.Date ? p.Started.ToString("t") : p.Started.ToString("g")) : why;
    }

    static string? Purpose(ProcessFacts p, string title)
    {
        if (Task(p) is { } task) return task.Length > 0 ? T("It ran {0}.", task) : T("It ran a command that is hidden in code.");
        if (title.Length > 0 && !title.Equals(p.Path, StringComparison.OrdinalIgnoreCase)) return T("The window was called \"{0}\".", title);
        return Answers.Helpers.Contains(p.Exe) ? T("It did not say.") : null;
    }

    /// <summary>
    /// The script or the names of the commands, never the whole line: that can hold a password. Empty when the line is in code.
    /// </summary>
    internal static string? Task(ProcessFacts p)
    {
        if (p.Command is not { } c || !Runs().IsMatch(p.Exe)) return null;
        // The program itself stands first.
        c = First().Replace(c, "", 1);
        if (Script().Match(c) is { Success: true } s) return Path.GetFileName(s.Value.Trim('"', '\'', ' ').Replace('/', '\\'));
        if (p.Exe.ToLowerInvariant() is "powershell.exe" or "pwsh.exe")
        {
            if (Encoded().IsMatch(c)) return "";
            var names = Commands().Matches(c).Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
            return names.Count > 0 ? string.Join(", ", names) : null;
        }
        return Program().Match(c) is { Success: true } e ? Path.GetFileName(e.Value.Trim('"').Replace('/', '\\')) : null;
    }

    [GeneratedRegex("^(powershell|pwsh|cmd|wscript|cscript|mshta|rundll32|bash|sh|pythonw?|py|node)\\.exe$", RegexOptions.IgnoreCase)] private static partial Regex Runs();
    [GeneratedRegex("^\\s*(\"[^\"]*\"|\\S+)")] private static partial Regex First();
    [GeneratedRegex("\"[^\"<>|?*]+\\.(ps1|psm1|bat|cmd|vbs|vbe|js|mjs|cjs|wsf|hta|py|pyw|sh)\"|[^\\s\"'<>|?*&;=]+\\.(ps1|psm1|bat|cmd|vbs|vbe|js|mjs|cjs|wsf|hta|py|pyw|sh)(?=$|[\\s\"'&;)])", RegexOptions.IgnoreCase)] private static partial Regex Script();
    [GeneratedRegex("\\s[-/](e|ec|en|enc|enco[a-z]*)\\s+[A-Za-z0-9+/=]{16,}", RegexOptions.IgnoreCase)] private static partial Regex Encoded();
    [GeneratedRegex("(?<![\\w-])(Get|Set|New|Start|Stop|Restart|Remove|Add|Invoke|Import|Export|Test|Copy|Move|Rename|Clear|Update|Install|Uninstall|Register|Unregister|Enable|Disable|Expand|Compress|Wait|Register)-[A-Z][A-Za-z]{2,30}(?![\\w-])")] private static partial Regex Commands();
    [GeneratedRegex("\"[^\"<>|?*]+\\.(exe|dll|cpl)\"|[^\\s\"'<>|?*&;=,]+\\.(exe|dll|cpl)(?=$|[\\s\"'&;,)])", RegexOptions.IgnoreCase)] private static partial Regex Program();
}
