using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace WhoDidThat.Core;

/// <summary>
/// Some apps have no program of their own: Netflix from the Store and web apps run in Edge or Chrome, and WhatsApp lets WebView2 do its sound.
/// The user knows the app, not the browser behind it, so the app is named.
/// </summary>
public static partial class Inside
{
    /// <summary>The program with the name of the app that this window belongs to. Unchanged for an ordinary window of a browser.</summary>
    public static ProcessFacts OfWindow(ProcessFacts who, nint window, DateTime at)
    {
        if (!Blocks.Browsers.Contains(who.Exe)) return who;
        string? id = IdOf(window);
        // A first window can be gone before it has its mark. Then the browser was started for the app a moment ago.
        if (id == null && at - who.Started < TimeSpan.FromSeconds(30)) id = IdIn(who);
        return Named(who, id);
    }

    /// <summary>The program behind a sound. Browsers play in a process beside the one that has the windows.</summary>
    public static ProcessFacts OfSound(ProcessFacts who, ProcessTable processes) => OfSound(who, processes, IdsOf);

    internal static ProcessFacts OfSound(ProcessFacts who, ProcessTable processes, Func<int, List<string?>> windows)
    {
        ProcessFacts top = who;
        for (int i = 0; i < 5 && processes.ParentOf(top) is { } up; i++)
        {
            top = up;
            if (!top.Exe.Equals(who.Exe, StringComparison.OrdinalIgnoreCase)) break;
        }
        if (who.Exe.Equals("msedgewebview2.exe", StringComparison.OrdinalIgnoreCase))
            return top.Path == null || top.Exe.Equals(who.Exe, StringComparison.OrdinalIgnoreCase) ? who : who with { Name = Installed.StoreName(top.Path) ?? top.Name, Path = top.Path, Engine = who.Path, Browser = who.Name };
        if (!Blocks.Browsers.Contains(who.Exe)) return who;
        if (!top.Exe.Equals(who.Exe, StringComparison.OrdinalIgnoreCase)) top = processes.ParentOf(who) is { } p && p.Exe.Equals(who.Exe, StringComparison.OrdinalIgnoreCase) ? p : who;
        // Only when nothing else of the browser is open is it certain that the app made the sound.
        var ids = windows(top.Pid).Distinct().ToList();
        return ids.Count == 1 ? Named(who, ids[0]) : who;
    }

    static ProcessFacts Named(ProcessFacts who, string? id) => id != null && IsApp(id) && NameOf(id) is { } name ? who with { Name = name, Browser = who.Name } : who;

    /// <summary>The browser itself has a mark too, such as MSEdge or Chrome.UserData.Profile1.</summary>
    internal static bool IsApp(string id) => id.Contains("_crx_", StringComparison.Ordinal) || id.Contains('!') && !id.StartsWith("Microsoft.MicrosoftEdge", StringComparison.OrdinalIgnoreCase);

    /// <summary>The app that a browser was started for, out of its command line.</summary>
    internal static string? IdIn(ProcessFacts who)
    {
        if (who.Command is not { } c) return null;
        if (StoreApp().Match(c) is { Success: true } store) return store.Groups[1].Value;
        return WebApp().Match(c) is { Success: true } web ? (who.Exe.Equals("msedge.exe", StringComparison.OrdinalIgnoreCase) ? "MSEdge" : "Chrome") + "._crx_" + web.Groups[1].Value : null;
    }

    [GeneratedRegex("--ip-aumid=\"?([^\\s\"]+![^\\s\"]+)")] private static partial Regex StoreApp();
    [GeneratedRegex("--app-id=\"?([a-p]{32})")] private static partial Regex WebApp();

    static readonly ConcurrentDictionary<string, string?> Names = new();
    /// <summary>The name in the Start menu, or null when there is none.</summary>
    static string? NameOf(string id) => Names.GetOrAdd(id, NotificationLog.StartName);

    /// <summary>The marks of all windows of a program that can be seen. An unmarked one counts as null.</summary>
    static List<string?> IdsOf(int pid)
    {
        var found = new List<string?>();
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out int owner);
            if (owner == pid && IsWindowVisible(h) && GetWindow(h, 4) == 0) found.Add(IdOf(h));
            return true;
        }, 0);
        return found;
    }

    /// <summary>The mark by which the taskbar puts windows together. Reading it does not wait for the other program.</summary>
    static string? IdOf(nint window)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(window, ref iid, out var store) != 0) return null;
        try
        {
            var key = Mark;
            if (store.GetValue(ref key, out var v) != 0) return null;
            string? id = v.Type == 31 ? Marshal.PtrToStringUni(v.Text) : null;
            PropVariantClear(ref v);
            return string.IsNullOrEmpty(id) ? null : id;
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    /// <summary>System.AppUserModel.ID</summary>
    internal static Key Mark => new() { Set = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };

    [StructLayout(LayoutKind.Sequential, Pack = 4)] internal struct Key { public Guid Set; public int Id; }
    [StructLayout(LayoutKind.Sequential)] internal struct Value { public ushort Type, A, B, C; public nint Text, More; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        void GetCount(out uint n);
        void GetAt(uint i, out Key key);
        [PreserveSig] int GetValue(ref Key key, out Value v);
        [PreserveSig] int SetValue(ref Key key, ref Value v);
        [PreserveSig] int Commit();
    }

    delegate bool EnumProc(nint h, nint extra);
    [DllImport("shell32")] internal static extern int SHGetPropertyStoreForWindow(nint h, ref Guid iid, out IPropertyStore store);
    [DllImport("ole32")] static extern int PropVariantClear(ref Value v);
    [DllImport("user32")] static extern bool EnumWindows(EnumProc each, nint extra);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] static extern nint GetWindow(nint h, uint which);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint h, out int pid);
}
