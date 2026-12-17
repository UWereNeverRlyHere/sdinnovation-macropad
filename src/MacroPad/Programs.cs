using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MacroPad;

/// <summary>The windows of programs as Windows sees them. <see cref="Toggler"/> decides what to do with them.</summary>
public static class ProgramWindows
{
    /// <param name="ShellId">The taskbar id the window itself declares, if any.</param>
    /// <param name="Parents">Exe files of the process's ancestors, nearest first.</param>
    public sealed record Win(nint Handle, string? Exe, string? AppId, string Title, string? ShellId = null, IReadOnlyList<string>? Parents = null);

    private sealed class RealDesktop : IDesktop
    {
        public long Now => Environment.TickCount64;
        public IReadOnlyList<Win> Windows() => All();
        public nint Front() => GetAncestor(GetForegroundWindow(), 3);
        public bool IsMinimised(nint h) => IsIconic(h);
        public void Minimise(nint h) => Show(h, 6);
        public void Restore(nint h) => Show(h, 9);
        public void Activate(nint h) => ProgramWindows.Activate(h);
        public void Start(ProgramTarget t) => ProgramWindows.Start(t);
        public bool IsRunning(ProgramTarget t) => ProgramWindows.IsRunning(t);
        public string? RealPath(string exe) => ProgramWindows.RealPath(exe);
    }

    public static readonly Toggler Toggler = new(new RealDesktop());

    /// <summary>Windows refuses this for programs run as administrator unless we are one too.</summary>
    private static void Show(nint h, int command)
    {
        if (!ShowWindowAsync(h, command) && Marshal.GetLastPInvokeError() == 5) throw new InvalidOperationException(L.T["error.elevated"]);
    }

    /// <summary>Follows linked folders ("current" of some installers): a process reports the path behind them.</summary>
    internal static string? RealPath(string exe)
    {
        if (exe.StartsWith(@"\\")) return null; // a server may be unreachable
        try
        {
            using var f = File.OpenHandle(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var s = new StringBuilder(1024);
            int n = GetFinalPathNameByHandle(f, s, s.Capacity, 0);
            return n > 0 && n < s.Capacity && s.ToString() is var p && p.StartsWith(@"\\?\") && !p.StartsWith(@"\\?\UNC") ? p[4..] : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    private static void Activate(nint h)
    {
        // Restoring is done by the other program; a window that is still minimised does not stay in front.
        for (int i = 0; i < 30 && IsIconic(h); i++) Thread.Sleep(10);
        for (int i = 0; i < 5; i++)
        {
            var popup = GetLastActivePopup(h); // an open dialog, or the window itself
            if (popup == 0 || !IsWindowVisible(popup)) popup = h;
            // Windows lets a process take the foreground only right after it has sent or received input; an empty mouse event counts.
            SendInput(1, new byte[40], 40);
            SetForegroundWindow(popup);
            Thread.Sleep(20);
            if (GetForegroundWindow() == popup) return;
        }
    }

    private static bool IsRunning(ProgramTarget t)
    {
        if (t.Exe == null) return false;
        var found = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName(t)));
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }

    public static void Start(ProgramTarget t)
    {
        if (t.AppId != null) Process.Start("explorer.exe", "shell:AppsFolder\\" + t.AppId)?.Dispose();
        else Process.Start(new ProcessStartInfo(t.Exe!, t.Arguments ?? "")
        { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(t.Exe!) ?? "" })?.Dispose();
    }

    internal static List<Win> Match(IReadOnlyList<Win> all, ProgramTarget t)
    {
        static bool Same(string? a, string? b) => a != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        if (t.AppId != null) return all.Where(w => Same(w.AppId, t.AppId)).ToList();
        if (t.Exe == null) return [];
        // A web app installed from Chrome or Edge is a window of the browser, but a program of its own.
        var own = all.Where(w => Same(w.ShellId, t.ShellId) || Same(w.Exe, t.Exe) && !IsWebApp(w.ShellId)).ToList();
        if (own.Count > 0) return own;

        // Self-updating apps (Discord, Slack...) live in a folder named after the version and start from there,
        // through Update.exe, or through a small exe of the same name next to that folder.
        bool updater = (t.Arguments ?? "").Contains(ProcessStart, StringComparison.OrdinalIgnoreCase);
        var name = ExeName(t);
        var home = (updater ? null : VersionHome(t.Exe)) ?? Path.GetDirectoryName(t.Exe);
        var updated = all.Where(w => home != null && w.Exe != null && Same(Path.GetFileName(w.Exe), name) && Same(VersionHome(w.Exe), home)).ToList();
        if (updated.Count > 0) return updated;

        // Windows of helper processes the program started from its own folder (Steam, Git Bash).
        var folder = Path.GetDirectoryName(t.Exe) + "\\";
        if (folder.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase)) return [];
        return all.Where(w => w.Exe != null && !IsWebApp(w.ShellId) && w.Exe.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
            && !w.Exe.Contains("\\steamapps\\", StringComparison.OrdinalIgnoreCase) && w.Parents?.Any(p => Same(p, t.Exe)) == true).ToList();
    }

    internal static bool IsWebApp(string? shellId) => shellId?.Contains("_crx_", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>For C:\App\app-1.2.3\a.exe, C:\App; null if the folder is not named after a version.</summary>
    internal static string? VersionHome(string exe)
    {
        var dir = Path.GetDirectoryName(exe);
        return dir != null && System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(dir), @"^(app-)?\d+(\.\d+)+$") ? Path.GetDirectoryName(dir) : null;
    }

    private const string ProcessStart = "--processStart";

    internal static string ExeName(ProgramTarget t)
    {
        var a = t.Arguments ?? "";
        int i = a.IndexOf(ProcessStart, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return Path.GetFileName(t.Exe!);
        var rest = a[(i + ProcessStart.Length)..].TrimStart(' ', '=');
        return Path.GetFileName(rest.StartsWith('"') ? rest[1..].Split('"')[0] : rest.Split(' ')[0]);
    }

    /// <summary>Ordinary application windows, topmost first.</summary>
    public static List<Win> All()
    {
        var list = new List<Win>();
        var me = (uint)Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || GetWindow(h, 4) != 0 || GetWindowTextLength(h) == 0) return true;
            if ((GetWindowLong(h, -20) & 0x80) != 0) return true; // tool window
            var cls = new StringBuilder(64);
            GetClassName(h, cls, 64);
            if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow") return true;
            GetWindowThreadProcessId(h, out var pid);
            if (pid == me) return true;

            bool storeFrame = cls.ToString() == "ApplicationFrameWindow";
            // Cloaked: 1 = hidden by its own app, 2 = by the shell (other virtual desktop, or a suspended Store app).
            if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && (cloaked == 1 || cloaked != 0 && storeFrame)) return true;

            var (exe, appId, parents) = OfProcess(pid);
            var shellId = OfWindow(h);
            if (storeFrame) appId = shellId;
            var title = new StringBuilder(256);
            GetWindowText(h, title, 256);
            list.Add(new(h, exe, appId, title.ToString(), shellId, parents));
            return true;
        }, 0);
        return list;
    }

    private static (string? Exe, string? AppId, List<string> Parents) OfProcess(uint pid)
    {
        string? exe = null, appId = null;
        var parents = new List<string>();
        for (int level = 0; level < 4 && pid != 0; level++)
        {
            var p = OpenProcess(0x1000, false, pid);
            if (p == 0) break;
            try
            {
                int n = 1024; var path = new StringBuilder(n);
                string? name = QueryFullProcessImageName(p, 0, path, ref n) ? path.ToString() : null;
                if (level == 0)
                {
                    exe = name;
                    int m = 512; var id = new StringBuilder(m);
                    if (GetApplicationUserModelId(p, ref m, id) == 0) appId = id.ToString();
                }
                else if (name != null) parents.Add(name);
                var info = new nint[6]; // PROCESS_BASIC_INFORMATION; the last field is the parent's id
                pid = NtQueryInformationProcess(p, 0, info, info.Length * nint.Size, out _) == 0 ? (uint)info[5] : 0;
            }
            finally { CloseHandle(p); }
        }
        return (exe, appId, parents);
    }

    private static string? OfWindow(nint h)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(h, ref iid, out var store) != 0) return null;
        try
        {
            var key = new PropertyKey { Id = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Pid = 5 };
            if (store.GetValue(ref key, out var v) != 0) return null;
            try { return v.Type == 31 ? Marshal.PtrToStringUni(v.Pointer) : null; }
            finally { PropVariantClear(ref v); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    private delegate bool EnumProc(nint h, nint l);
    [StructLayout(LayoutKind.Sequential)] private struct PropertyKey { public Guid Id; public int Pid; }
    [StructLayout(LayoutKind.Sequential)] private struct PropVariant { public ushort Type, R1, R2, R3; public nint Pointer, Extra; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int GetAt(int i, out PropertyKey k);
        [PreserveSig] int GetValue(ref PropertyKey k, out PropVariant v);
    }
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc p, nint l);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint h, int cmd);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint h, int flags);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] private static extern nint GetLastActivePopup(nint h);
    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode)] private static extern int GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle f, StringBuilder s, int n, int flags);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(nint p, int what, [Out] nint[] info, int size, out int got);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool ShowWindowAsync(nint h, int cmd);
    [DllImport("user32.dll")] private static extern uint SendInput(uint n, byte[] inputs, int size);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint h, int i);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW")] private static extern int GetWindowTextLength(nint h);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint h, StringBuilder s, int n);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint h, StringBuilder s, int n);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint h, int a, out int v, int n);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint a, bool i, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(nint p, int f, StringBuilder s, ref int n);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(nint p, ref int n, StringBuilder s);
    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(nint h, ref Guid iid, out IPropertyStore s);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant v);
}

/// <summary>Programs to choose from, and their icons.</summary>
public static class InstalledPrograms
{
    /// <summary>Everything in the Start menu's app list. Call on an STA thread.</summary>
    public static List<ProgramTarget> List()
    {
        var found = new List<ProgramTarget>();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
        {
            string name = item.Name, id = item.Path;
            if (id.Contains('!')) { found.Add(new(name, AppId: id)); continue; }
            var exe = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
            if (exe == null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)) continue;
            var args = item.ExtendedProperty("System.Link.Arguments") as string;
            found.Add(new(name, exe, string.IsNullOrWhiteSpace(args) ? null : args, ShellId: id));
        }
        return [.. found.DistinctBy(Id).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Programs that have a window right now, as installed if the Start menu knows them.</summary>
    public static List<ProgramTarget> Running(IReadOnlyList<ProgramTarget> installed, IReadOnlyList<ProgramWindows.Win> windows)
    {
        var l = new List<ProgramTarget>();
        foreach (var w in windows)
        {
            if (w.AppId != null && w.AppId.Contains('!'))
                l.Add(installed.FirstOrDefault(i => string.Equals(i.AppId, w.AppId, StringComparison.OrdinalIgnoreCase)) ?? new(w.Title, AppId: w.AppId));
            else if (installed.Where(i => i.AppId == null && (IsPlain(i) || SameId(i, w)) && ProgramWindows.Match([w], i).Count > 0).ToList() is { Count: > 0 } known)
                // Several entries may lead to one exe; the window's own id decides, then the plainest entry.
                l.Add(known.FirstOrDefault(i => SameId(i, w))
                      ?? known.OrderBy(i => i.Arguments?.Length ?? 0).First());
            else if (w.Exe != null && !ProgramWindows.IsWebApp(w.ShellId)) l.Add(new(Describe(w.Exe), w.Exe));
        }
        return [.. l.DistinctBy(Id)];
    }

    private static bool SameId(ProgramTarget i, ProgramWindows.Win w) => w.ShellId != null && string.Equals(i.ShellId, w.ShellId, StringComparison.OrdinalIgnoreCase);

    /// <summary>False for entries such as "pythonw.exe idle.pyw" or "cmd.exe /k setup.bat", which are not the program they run.</summary>
    private static bool IsPlain(ProgramTarget i) => i.Arguments == null ||
        System.Text.RegularExpressions.Regex.IsMatch(i.Arguments, @"^\s*(--source-shortcut-location=\S+|--processStart\b.*)\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public static string Id(ProgramTarget p) => (p.AppId ?? p.Exe + "|" + p.Arguments).ToLowerInvariant();

    public static string Describe(string exe)
    {
        string? d = null;
        try { d = FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch (IOException) { }
        return string.IsNullOrWhiteSpace(d) ? Path.GetFileNameWithoutExtension(exe) : d.Trim();
    }

    public static System.Windows.Media.ImageSource? Icon(ProgramTarget t, int size = 48)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(t.AppId != null ? "shell:AppsFolder\\" + t.AppId : t.Exe!, 0, ref iid, out var f) != 0) return null;
        try
        {
            // "Pending" is not a failure: Windows says so when several icons are asked for at once for the first time.
            int result = f.GetImage(new Size { W = size, H = size }, 4, out var bmp);
            for (int i = 0; i < 20 && result == unchecked((int)0x8000000A); i++)
            {
                Thread.Sleep(25);
                result = f.GetImage(new Size { W = size, H = size }, 4, out bmp);
            }
            if (result != 0) return null;
            try
            {
                var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, System.Windows.Int32Rect.Empty, null);
                src.Freeze();
                return src;
            }
            finally { DeleteObject(bmp); }
        }
        finally { Marshal.ReleaseComObject(f); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Size { public int W, H; }
    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory { [PreserveSig] int GetImage(Size s, int flags, out nint bmp); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string n, nint ctx, ref Guid iid, out IShellItemImageFactory f);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint h);
}
