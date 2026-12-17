using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MacroPad;

// No arguments: logic tests, no device or windows needed.
// read                 print the pad's key table (read only)
// ui                   the main window (off screen) against a simulated pad
// rewrite              real pad: change the bottom right key, then put it back (two flash writes)
// listen <seconds>     print every media-key report of the pad with its time
// volume               one step down and up through the same path the knob uses
// programs             print what the program picker would offer
// toggle <exe> <n>     press a "program" key n times, 2 s apart (opens and minimises real windows)
// shots <folder>       screenshots for the documentation, with a simulated pad
internal static class Tests
{
    private static int _failed;

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        switch (args.FirstOrDefault())
        {
            case "read": return Read();
            case "ui": return Ui();
            case "rewrite": return Rewrite();
            case "listen": return Listen(int.Parse(args[1]));
            case "volume": return Volume();
            case "programs": return Programs();
            case "toggle": return Toggle(args[1], int.Parse(args[2]));
            case "shots": return Shots(args[1]);
        }
        TableRoundTrip(); Codes(); Texts(); ExeNames(); SettingsFile(); Keys(); Lighting(); Knob(); HoldMapping(); Windows(); Toggling(); Editor(); Writing();
        Console.WriteLine(_failed == 0 ? "all passed" : $"{_failed} FAILED");
        return _failed;
    }

    private static void Check(bool ok, string what) { if (!ok) { _failed++; Console.WriteLine("FAILED: " + what); } }

    internal static byte[] Factory()
    {
        var t = new byte[PadDevice.KeysSize];
        for (int i = 0; i < 16; i++) t[i * 4] = 0x13;
        for (int i = 0; i < 6; i++) new byte[] { 0x20, 1, 4, 0 }.CopyTo(t, i * 4);
        new byte[] { 0x30, 0xE2, 0, 0, 0x30, 0xE9, 0, 0, 0x30, 0xEA, 0, 0 }.CopyTo(t, 64);
        return t;
    }

    /// <summary>Puts an action into a table.</summary>
    private static byte[] With(byte[] table, int slot, params byte[] entry) { entry.CopyTo(table, Controls.BySlot(slot).Entry * 4); return table; }

    private static void TableRoundTrip()
    {
        var t = Factory();
        Check(Mapping.Table(t, Mapping.Load(t, new())).SequenceEqual(t), "factory table round trip");
        Check(Controls.BySlot(0).Entry == 0 && Controls.BySlot(5).Entry == 5 && Controls.BySlot(15).Entry == 16 && Controls.BySlot(17).Entry == 17 && Controls.BySlot(16).Entry == 18, "entries: left is 17, right is 18");
        var key = Controls.BySlot(0);
        foreach (byte[] raw in new byte[][] { [0x20, 8, 0x2C, 0], [0x20, 2, 0, 0], [0x13, 0, 0, 0], [0x30, 0x92, 1, 0], [0x10, 1, 0, 0], [0x60, 0, 1, 0], [0x40, 2, 0, 0], [0x20, 0x10, 4, 0] })
            Check(SlotAction.FromBytes(key, raw, null).ToBytes(key).SequenceEqual(raw), "raw " + Convert.ToHexString(raw));
        var target = new ProgramTarget("x", @"C:\x.exe");
        Check(SlotAction.FromBytes(key, new SlotAction(ActionKind.Program, Program: target).ToBytes(key), target) == new SlotAction(ActionKind.Program, Program: target), "program entry");
    }

    private static void Lighting()
    {
        byte[] now = [1, 0, 4, 4, 2, 0, 0, 7, 255, 255, 255];
        Check(Light.FromBytes(now) is { Mode: LightMode.Tide, Brightness: 10, Speed: 2 }, "default lighting");
        foreach (var mode in Enum.GetValues<LightMode>().Where(m => m != LightMode.Other))
            foreach (int level in new[] { 1, 5, 10 })
            {
                var l = new Light(mode, 85, 200, level, 3);
                var r = Light.FromBytes(l.ToBytes(now));
                Check(r.Mode == mode && (!l.HasColour || r == l), $"lighting {mode} {level}: {r}");
            }
        for (int b = 1; b <= 4; b++) { byte[] x = [1, 0, 1, (byte)b, 2, 0, 0, 0, 0, 0, 0]; Check(Light.FromBytes(x).ToBytes(x).SequenceEqual(x), "palette brightness " + b); }
        Check(new Light(LightMode.Solid, 170, 255, 10, 2).ToBytes(now).SequenceEqual(new byte[] { 1, 0, 1, 4, 2, 0, 1, 0, 170, 255, 255 }), "solid blue as tried on the pad");
        var off = new Light(LightMode.Off, 85, 200, 5, 2);
        Check(Light.FromBytes(off.ToBytes(now)) == off, "off keeps colour and brightness");
        Check(Light.FromBytes([1, 0, 4, 2, 2, 0, 1, 0, 0, 255, 60]) is { Mode: LightMode.Tide, Brightness: 5 }, "wave written by the vendor's site");
        Check(Light.FromBytes([1, 0, 1, 0, 2, 0, 1, 0, 0, 255, 255]) is { Mode: LightMode.Off, Brightness: 10 }, "brightness 0 is off");
        byte[] perKey = [1, 0, 5, 4, 2, 0, 0, 7, 1, 2, 3];
        Check(Light.FromBytes(perKey).ToBytes(perKey).SequenceEqual(perKey), "unknown mode stays as it is");
        Check(Light.Rgb(0, 255) == Colors.Red && Light.Rgb(85, 255) == Colors.Lime && Light.Rgb(170, 255) == Colors.Blue && Light.Rgb(30, 0) == Colors.White, "colours");
    }

    private static void Codes()
    {
        Check(Controls.All.Length == 9 && Controls.All.Select(c => c.Slot).Distinct().Count() == 9, "nine controls");
        Check(Controls.All.Select(c => c.ProgramCode).Distinct().Count() == 9, "unique codes");
        Check(Controls.All.All(c => c.ProgramCode is >= 0x10 and <= 0x18 && Controls.ByCode(c.ProgramCode) == c), "codes in the unassigned range");
    }

    private static void Texts()
    {
        foreach (var (k, v) in L.Texts) Check(v.Length == 3 && v.All(s => s.Length > 0), "text " + k);
        foreach (var e in Enum.GetNames<PadError>()) Check(L.Texts.ContainsKey("error." + e), "error text " + e);
        foreach (var e in Enum.GetNames<ActionKind>()) Check(L.Texts.ContainsKey("kind." + e), "kind text " + e);
        foreach (var c in Controls.All.Concat(Controls.Hold)) Check(L.Texts.ContainsKey(c.NameKey), "name " + c.NameKey);
        L.T.Use("uk"); Check(L.T["tray.exit"] == "Вихід", "Ukrainian");
        L.T.Use("xx"); Check(L.T.Language == "en", "unknown language falls back to English");
    }

    private static void ExeNames()
    {
        Check(ProgramWindows.ExeName(new("a", @"C:\App\a.exe")) == "a.exe", "plain");
        Check(ProgramWindows.ExeName(new("d", @"C:\D\Update.exe", "--processStart Discord.exe")) == "Discord.exe", "processStart");
        Check(ProgramWindows.ExeName(new("s", @"C:\S\Update.exe", "--processStart \"My App.exe\" --x")) == "My App.exe", "quoted processStart");
    }

    private static void SettingsFile()
    {
        var f = Path.Combine(Path.GetTempPath(), "MacroPadTest-" + Guid.NewGuid().ToString("N"), "settings.json");
        try
        {
            var s = Settings.Load(f);
            s.Language = "uk"; s.Programs[2] = new("Програма", @"C:\x.exe", "-a"); s.Programs[5] = new("Store", AppId: "A!B");
            s.Actions[100] = new(ActionKind.Media, Media: 0xB6);
            s.Save();
            var r = Settings.Load(f);
            Check(r.Language == "uk" && r.Programs[2] == s.Programs[2] && r.Programs[5] == s.Programs[5] && r.Actions[100] == s.Actions[100], "settings round trip");
            using (File.Open(f, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Check(Throws(() => s.Save()) is UnauthorizedAccessException or IOException, "locked file: save reports it");
                Check(Throws(() => Settings.Load(f)) is IOException, "locked file is not taken for empty settings");
            }
            File.WriteAllText(f, """{ "Language": "en", "Programs": { "2": { "Name": "x", "Exe": "C:\\x.exe" } } }""");
            Check(Settings.Load(f) is { Actions.Count: 0, Programs.Count: 1 }, "settings of the first version");
            File.WriteAllText(f, "{ broken");
            Check(Settings.Load(f).Programs.Count == 0 && File.Exists(f + ".broken"), "broken settings kept aside");
        }
        finally { Directory.Delete(Path.GetDirectoryName(f)!, true); }
    }

    private static void Keys()
    {
        Check(KeyNames.Keys.All(k => k.Usage is > 0 and <= 0x73), "usages the pad can send");
        Check(KeyNames.Keys.Select(k => k.Usage).Distinct().Count() == KeyNames.Keys.Length, "unique keys");
        Check(KeyNames.Shortcut(8, 0x2C) == "Win + Space" && KeyNames.Shortcut(0x10, 4) == "Ctrl + A", "shortcut names");
        Check(KeyNames.FromWpf(System.Windows.Input.Key.Z) == 29 && KeyNames.FromWpf(System.Windows.Input.Key.F12) == 0x45 && KeyNames.FromWpf(System.Windows.Input.Key.F24) == 0x73 && KeyNames.FromWpf(System.Windows.Input.Key.D9) == 38, "key map");
    }

    private static string Play(params (long At, int Usage)[] reports)
    {
        var k = new KnobTracker();
        return string.Join(" ", reports.Select(r => k.Report(r.Usage, r.At)).Where(s => s != null));
    }

    private static void Knob()
    {
        const int P = 0x16, R = 0x17, L_ = 0x18;
        Check(Play((0, P), (200, 0)) == "15", "click");
        Check(Play((0, P), (1849, 0)) == "15", "long press without turning");
        Check(Play((0, R), (50, 0), (90, L_), (120, 0)) == "16 17", "plain turns");
        // As recorded from the pad: hold, five clicks right, one back, no report of the release.
        Check(Play((75975, P), (76793, R), (76943, 0), (77039, R), (77221, 0), (77555, R), (77793, 0), (78214, R), (78516, 0), (79183, R), (79278, 0), (79834, L_), (79977, 0),
            (83963, P), (85019, L_), (85368, 0), (90797, 0), (92187, R), (92266, 0)) == "101 101 101 101 101 100 100 16", "recorded holds");
        Check(Play((0, P), (300, R), (350, 0), (12400, R), (12450, 0)) == "101 16", "hold ends after a pause when the release is lost");
        Check(Play((0, P), (300, R), (350, 0), (900, 0), (1000, R), (1050, 0), (1200, P), (1300, 0)) == "101 16 15", "turn and click after a hold");
        var k = new KnobTracker();
        k.Report(P, 0); k.Reset();
        Check(k.Report(R, 60000) == 16, "a replug ends the hold");
        Check(Play((0, 0x12), (80, 0), (200, P), (300, 0)) == "2 15", "keys pass through");

        Check(Play((0, P), (300, R), (301, 0), (4000, R), (4001, 0), (5000, 0), (5200, R), (5201, 0)) == "101 101 16", "a pause while holding, as on v105");
        Check(Play((0, P), (300, R), (350, 0), (9000, 0x12), (9100, 0), (11000, R)) == "101 2 16", "a key press does not prolong a lost hold");

        var g = new TrackGuard();
        Check(g.Allow(0xB5, 0) && !g.Allow(0xB5, 100) && g.Allow(0xB5, 300) && !g.Allow(0xB6, 900) && g.Allow(0xB6, 1100) && g.Allow(0xE9, 1101), "track guard");
        Check(KeyNames.Keys.All(x => Runner.VirtualKeys.ContainsKey(x.Usage)), "every key can be simulated");
    }

    private static void HoldMapping()
    {
        var s = new Settings { Programs = { [2] = new("x", @"C:\x.exe") } };
        var t = With(Factory(), 2, 0x30, 0x12, 0, 0);
        var a = Mapping.Load(t, s);
        Check(!Mapping.HoldUsed(a) && Mapping.Table(t, a).SequenceEqual(t), "no hold: the table stays as it is");
        a[Controls.HoldRight] = new(ActionKind.Media, Media: 0xB5);
        var held = Mapping.Table(t, a);
        Check(Convert.ToHexString(held, 64, 12) == "301600003018000030170000" && held[8] == 0x30 && held[9] == 0x12, "hold: the knob sends codes");
        Mapping.Store(a, s);
        Check(s.Programs.Count == 1 && s.Actions.Count == 5 && s.Actions[15].Media == 0xE2, "hold: knob actions kept by the app");
        var b = Mapping.Load(held, s);
        Check(b.All(x => x.Value == a[x.Key]), "hold round trip");
        b[Controls.HoldRight] = new(ActionKind.None);
        Check(Mapping.Table(held, b).SequenceEqual(t), "removing hold restores the native knob");
        Mapping.Store(b, s);
        Check(s.Actions.Count == 0, "no leftovers");
    }

    private static Exception? Throws(Action a) { try { a(); return null; } catch (Exception e) { return e; } }

    private static void Windows()
    {
        const string chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe", proxy = @"C:\Program Files\Google\Chrome\Application\chrome_proxy.exe";
        static ProgramWindows.Win W(nint h, string exe, string? shell = null, params string[] parents) => new(h, exe, null, "t", shell, parents);
        static string M(ProgramTarget t, params ProgramWindows.Win[] all) => string.Join(" ", ProgramWindows.Match(all, t).Select(w => w.Handle));

        var browser = W(1, chrome, "Chrome"); var music = W(2, chrome, "Chrome._crx_abc"); var other = W(3, chrome, "Chrome._crx_xyz");
        Check(M(new("Chrome", chrome), browser, music, other) == "1", "Chrome without its web apps");
        Check(M(new("Music", proxy, "--app-id=abc", ShellId: "Chrome._crx_abc"), browser, music, other) == "2", "a Chrome web app");
        Check(M(new("Chrome", chrome), W(1, @"C:\Program Files\Google\Chrome Beta\Application\chrome.exe")) == "", "Chrome is not Chrome Beta");
        Check(M(new("Firefox", @"C:\Program Files\Mozilla Firefox\firefox.exe"), W(1, @"C:\Program Files\Firefox Developer Edition\firefox.exe")) == "", "Firefox is not its Developer Edition");
        var discord = W(1, @"C:\U\Discord\app-1.0.9\Discord.exe");
        Check(M(new("D", @"C:\U\Discord\Update.exe", "--processStart Discord.exe"), discord) == "1", "started through Update.exe");
        Check(M(new("D", @"C:\U\Discord\app-1.0.8\Discord.exe"), discord) == "1", "updated since it was chosen");
        Check(M(new("D", @"C:\U\Discord\Discord.exe"), discord) == "1", "started through a small exe of the same name");
        const string steam = @"E:\Steam\steam.exe";
        Check(M(new("Steam", steam), W(1, @"E:\Steam\bin\cef\steamwebhelper.exe", null, steam), W(2, @"E:\Steam\steamapps\common\G\g.exe", null, steam)) == "1", "Steam's helper, not a game");
        Check(M(new("Word", @"C:\Office\WINWORD.EXE"), W(1, @"C:\Office\EXCEL.EXE", null, @"C:\Windows\explorer.exe")) == "", "neighbours in one folder");
        Check(M(new("Explorer", @"C:\Windows\explorer.exe"), W(1, @"C:\Windows\System32\notepad.exe", null, @"C:\Windows\explorer.exe")) == "", "Explorer is not what it starts");

        ProgramTarget[] installed = [new("Google Chrome", chrome, "--source=start", ShellId: "Chrome"), new("Music", proxy, "--app-id=abc", ShellId: "Chrome._crx_abc"),
            new("Discord", @"C:\U\Discord\Update.exe", "--processStart Discord.exe", ShellId: "d")];
        const string python = @"C:\Python\pythonw.exe";
        Check(InstalledPrograms.Running([new("IDLE", python, "idle.pyw", ShellId: "idle")], [W(1, python)]) is [{ Arguments: null }], "a script's window is not IDLE");
        Check(InstalledPrograms.Running([new("IDLE", python, "idle.pyw", ShellId: "idle")], [W(1, python, "idle")]) is [{ Name: "IDLE" }], "IDLE itself is");
        Check(string.Join("|", InstalledPrograms.Running(installed, [browser, music, discord, W(9, @"C:\p\q.exe")]).Select(r => r.Name + r.Arguments?.Length)) == "Google Chrome14|Music12|Discord26|q", "running programs take their Start menu entry");
    }

    private static void Toggling()
    {
        ProgramTarget rider = new("Rider", @"C:\R\bin\rider.exe"), explorer = new("Explorer", @"C:\Windows\explorer.exe"), console = new("Console", @"C:\Windows\System32\cmd.exe"), tray = new("Tray", @"C:\T\tray.exe");
        const string word = @"C:\O\word.exe", terminal = @"C:\W\terminal.exe";
        FakeDesktop d = null!; Toggler t = null!;
        void New() { d = new(); t = new(d); d.Show(1, word); }
        void Pass(int ms) { for (int i = 0; i < ms; i += 500) { d.Time += 500; t.Watch(); } }

        New();
        Check(t.Toggle(rider) == "started" && t.Toggle(rider) == "starting", "start once");
        d.Processes.Add(rider.Exe!); Pass(20000);
        Check(t.Toggle(rider) == "starting" && d.Starts == 1, "a slow starter is not started twice");
        d.Show(2, rider.Exe!); Pass(1000);
        Check(!t.Watching && t.Toggle(rider) == "minimised" && d.IsMinimised(2) && t.Toggle(rider) == "activated" && d.Front() == 2, "minimise and back");
        d.Close(2); d.Processes.Clear(); Pass(3600000); d.Show(3, word);
        Check(t.Toggle(rider) == "started" && !d.IsMinimised(3), "closed long ago: started, the window in front is left alone");

        New(); d.Processes.Add(explorer.Exe!);
        t.Toggle(explorer); d.Show(2, explorer.Exe!); Pass(1000); d.Close(2); Pass(500);
        Check(t.Toggle(explorer) == "started", "closed right after opening: opens again at once");
        Pass(6000);
        Check(t.Toggle(explorer) == "started", "a process that always runs does not count as starting");

        New(); d.Processes.Add(console.Exe!);
        t.Toggle(console); d.Show(2, terminal); Pass(1000);
        Check(t.Toggle(console) == "minimised" && d.IsMinimised(2) && t.Toggle(console) == "activated", "window of another exe is learned");
        Pass(3600000);
        Check(t.Toggle(console) == "minimised" && d.Starts == 1, "and remembered");
        d.Close(2);
        Check(t.Toggle(console) == "started", "until it is closed");

        New();
        t.Toggle(tray); t.Toggle(rider); d.Show(2, rider.Exe!); Pass(1000);
        Check(t.Toggle(tray) != "minimised" && !d.IsMinimised(2), "another key's program is not taken");

        New();
        t.Toggle(rider); d.Show(2, terminal); Pass(1000); d.Show(3, rider.Exe!); Pass(1000); d.Close(3); d.Processes.Clear();
        Check(t.Toggle(rider) == "started" && !d.IsMinimised(2), "the real window replaces a wrongly learned one");

        New();
        d.Links[@"C:\S\current\a.exe"] = @"C:\S\1.2.3\a.exe"; d.Show(2, @"C:\S\1.2.3\a.exe");
        Check(t.Toggle(new("A", @"C:\S\current\a.exe")) == "minimised", "chosen through a linked folder");
    }

    private static void Editor()
    {
        var t = Factory();
        var s = new Settings();
        Check(!Runner.CanRun(new(ActionKind.Media, Media: 0x6F)) && !Runner.CanRun(new(ActionKind.Other, Raw: [0x10, 1, 0, 0])) && Runner.CanRun(new(ActionKind.Media, Media: 0xE2)), "what the app can run");
        s.Actions[100] = new(ActionKind.Media, Media: 0xB6); s.Actions[15] = new(ActionKind.Media, Media: 0xCD);
        With(t, 15, 0x30, 0x16, 0, 0);
        var a = Mapping.Load(t, s);
        Check(!Mapping.HoldUsed(a) && a[15].Kind == ActionKind.Program, "press-and-turn needs all three knob codes");
        s.Programs[15] = new("x", @"C:\x.exe");
        s.KnobCoded = Mapping.KnobCoded(t);
        Check(Mapping.Due(0x16, null, s) is { Kind: ActionKind.Program, Program.Name: "x" }, "the knob does what the editor shows after another PC changed it");
        s.KnobCoded = true;
        Check(Mapping.Due(0x16, null, s) == null && Mapping.Due(0, 15, s) is { Media: 0xCD } && Mapping.Due(0x18, 100, s) is { Media: 0xB6 }, "knob actions run by the app");
        Check(Mapping.Due(0x12, 2, new() { Programs = { [2] = new("y", "y") } }) is { Program.Name: "y" }, "program keys");
    }

    /// <summary>The write path against a simulated pad.</summary>
    private static void Writing()
    {
        var (connect, present) = (PadDevice.Connect, PadDevice.Present);
        var sim = new SimulatedPad();
        PadDevice.Connect = () => sim.Open();
        PadDevice.Present = () => sim.Plugged;
        PadState seen = null!;
        int Write(byte[] keys, byte[]? light) { seen = PadDevice.Read(); return PadDevice.Write(seen, keys, light); }
        PadError? Error(Action x) => (Throws(x) as PadException)?.Error;
        try
        {
            var t = Factory();
            Check(PadDevice.Read().Keys.SequenceEqual(t) && Write(t, PadDevice.Read().Light) == 0 && sim.Writes == 0, "nothing changed: flash untouched");
            With(t, 0, 0x20, 8, 0x2C, 0); With(t, 17, 0x30, 0x18, 0, 0);
            Check(Write(t, null) == 2 && sim.Writes == 2 && PadDevice.Read().Keys.SequenceEqual(t), "only what changed is written");
            var blue = new Light(LightMode.Solid, 170, 255, 10, 2).ToBytes(sim.Light);
            Check(Write(t, blue) == 1 && sim.Light.SequenceEqual(blue), "lighting");
            sim.Light[7] = 3;
            Check(Write(t, blue) == 0, "the pad's own palette index does not matter");
            sim.Chatty = true;
            Check(PadDevice.Read().Keys.SequenceEqual(t), "reports the pad sends by itself are skipped");
            sim.Chatty = false;

            With(t, 1, 0x20, 0, 5, 0); With(t, 2, 0x20, 0, 6, 0); With(t, 3, 0x20, 0, 7, 0);
            sim.LoseAck = 2;
            Check(Error(() => Write(t, null)) == PadError.VerifyFailed, "answer lost in the middle");
            Check(Write(t, null) >= 1 && PadDevice.Read().Keys.SequenceEqual(t), "the next attempt completes it");
            With(t, 1, 0x20, 0, 9, 0);
            sim.IgnoreWrites = true;
            Check(Error(() => Write(t, null)) == PadError.VerifyFailed, "a write that did not take is noticed");
            sim.IgnoreWrites = false;

            Check(Write(t, null) == 1, "and can be repeated");
            var red = new Light(LightMode.Solid, 0, 255, 10, 2).ToBytes(sim.Light);
            sim.IgnoreWrites = true;
            Check(Error(() => Write(t, red)) == PadError.VerifyFailed, "lighting that did not take is noticed");
            sim.IgnoreWrites = false;

            // Someone else changes the pad between our read and our write.
            seen = PadDevice.Read();
            With(sim.Keys, 4, 0x20, 0, 30, 0);
            With(t, 1, 0x20, 0, 31, 0);
            int count = sim.Writes;
            Check(Error(() => PadDevice.Write(seen, t, null)) == PadError.Changed && sim.Writes == count, "changes made elsewhere are not overwritten");
            With(t, 4, 0x20, 0, 30, 0);
            Check(Write(t, null) == 1, "after a fresh read only the own change is written");
            seen = PadDevice.Read(); sim.Profile = 1; count = sim.Writes;
            Check(Error(() => PadDevice.Write(seen, t, null)) == PadError.Changed && sim.Writes == count, "another profile is not overwritten");
            sim.Profile = 0;
            seen = PadDevice.Read(); sim.Light = red;
            Check(Error(() => PadDevice.Write(seen, t, blue)) == PadError.Changed && PadDevice.Write(seen, t, null) == 0, "lighting changed elsewhere");
            sim.Foreign = [0xAA, 7, 0x3A, 4, 0, 0, 0, 0, .. new byte[56]];
            Check(PadDevice.Read().Keys.SequenceEqual(t), "an answer to another program is not taken for ours");

            sim.Firmware = 90;
            Check(Error(() => PadDevice.Read()) == PadError.OtherFirmware, "old firmware");
            sim.Firmware = 105; sim.Plugged = false;
            Check(!PadDevice.IsConnected() && Error(() => PadDevice.Read()) == PadError.NotFound, "unplugged");
            sim.Reset(); PadDevice.IsConnected(); PadDevice.Present = () => null;
            Check(PadDevice.IsConnected(), "no answer from Windows is not an unplug");
            PadDevice.Present = () => sim.Plugged;
            sim.AbortWrites = true;
            Check(Error(() => PadDevice.Read()) == PadError.NoAnswer, "unplugged during a transfer");
            sim.AbortWrites = false; sim.Hang = true;
            Check(Error(() => PadDevice.Read()) == PadError.NoAnswer, "a pad that accepts nothing does not block for ever");
            sim.Hang = false; sim.Mute = true;
            Check(Error(() => PadDevice.Read()) == PadError.NoAnswer, "silent pad");
        }
        finally { (PadDevice.Connect, PadDevice.Present) = (connect, present); }
    }

    private static int Read()
    {
        var s = PadDevice.Read();
        L.T.Use("en");
        foreach (var c in Controls.All) Console.WriteLine($"{L.T[c.NameKey],-20} {Convert.ToHexString(s.Keys, c.Entry * 4, 4)}");
        Console.WriteLine($"{Light.FromBytes(s.Light)}  {Convert.ToHexString(s.Light)}");
        Console.WriteLine("writes to flash for the same state: " + PadDevice.Write(s, s.Keys, s.Light));
        return 0;
    }

    private static int Rewrite()
    {
        var old = PadDevice.Read();
        var t = With((byte[])old.Keys.Clone(), 3, 0x13, 0, 0, 0);
        var l = new Light(LightMode.Solid, 170, 255, 5, 2).ToBytes(old.Light);
        Console.WriteLine($"changed: {PadDevice.Write(old, t, l)} writes");
        Thread.Sleep(1500);
        Console.WriteLine($"restored: {PadDevice.Write(PadDevice.Read(), old.Keys, old.Light)} writes, same keys: {PadDevice.Read().Keys.SequenceEqual(old.Keys)}");
        return 0;
    }

    private static int Ui()
    {
        var app = new Application { ThemeMode = ThemeMode.Light, ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var sim = new SimulatedPad();
        byte Key_(int slot) => sim.Keys[Controls.BySlot(slot).Entry * 4 + 2];
        PadDevice.Connect = () => sim.Open();
        PadDevice.Present = () => sim.Plugged;
        var dir = Path.Combine(Path.GetTempPath(), "MacroPadTest-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(dir, "settings.json");
        var s = Settings.Load(file);
        var w = new MainWindow(s) { Left = -4000, Top = -4000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(w.Dispatcher));
        void Wait(int ms)
        {
            var f = new System.Windows.Threading.DispatcherFrame();
            _ = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(ms), System.Windows.Threading.DispatcherPriority.Normal, (t, _) => { ((System.Windows.Threading.DispatcherTimer)t!).Stop(); f.Continue = false; }, w.Dispatcher);
            System.Windows.Threading.Dispatcher.PushFrame(f);
        }
        void Until(string status) { for (int i = 0; i < 60 && w.StatusKey != status; i++) Wait(100); Check(w.StatusKey == status, $"expected {status}, got {w.StatusKey}"); }
        void Unplug() { sim.Plugged = false; w.DevicesChanged(); Until("error.NotFound"); }
        void Plug() { sim.Reset(); w.DevicesChanged(); }
        SlotAction Key(byte usage) => new(ActionKind.Shortcut, 0, usage);
        try
        {
            w.Show();
            Until("status.ready");
            Check(!w.CanWrite, "nothing to write at first");
            w[2] = Key(10); w.PressWrite(); Until("status.written");
            Check(Key_(2) == 10 && !w.CanWrite, "written");

            w[2] = Key(11);
            Unplug();
            With(sim.Keys, 1, 0x20, 0, 20, 0); // another PC changed the middle left key
            Plug(); Until("status.changed");
            Check(w[2].Usage == 11 && w[1].Usage == 20, "own edit kept, the other PC's change taken over");
            w.PressWrite(); Until("status.written");
            Check(Key_(1) == 20 && Key_(2) == 11, "and not overwritten");

            w[2] = Key(12);
            Unplug(); sim.Plugged = true; sim.Mute = true; w.DevicesChanged(); Until("error.NoAnswer");
            sim.Mute = false; Until("status.changed");
            Check(w[2].Usage == 12, "the read is repeated by itself, edits kept");

            sim.IgnoreWrites = true; w.PressWrite(); Until("error.VerifyFailed");
            Check(w.CanWrite && w[2].Usage == 12, "a failed write can be repeated");
            sim.IgnoreWrites = false; w.PressWrite(); Until("status.written");
            Check(Key_(2) == 12, "and then succeeds");
            w[2] = Key(17); sim.LoseAck = 1; w.PressWrite(); Until("status.written");
            Check(Key_(2) == 17 && !w.CanWrite, "only the answer was lost: the pad is read again and everything is there");
            w[2] = new(ActionKind.Program, Program: new("y", @"C:\y.exe")); w.LightNow = w.LightNow with { Mode = LightMode.Press }; sim.LoseAck = 2; w.PressWrite(); Until("error.VerifyFailed");
            Check(w.CanWrite && w[2].Program?.Name == "y", "a program key whose settings are not saved yet stays to be written");
            w.PressWrite(); Until("status.written");
            Check(Settings.Load(file).Programs[2].Name == "y" && sim.Light[2] == 3, "and is completed");

            w[2] = Key(12); With(sim.Keys, 4, 0x20, 0, 33, 0); // the vendor's site, without a replug
            int sent = sim.Writes; w.PressWrite(); Until("error.Changed");
            Check(sim.Writes == sent && w[4].Usage == 33 && w[2].Usage == 12 && w.CanWrite, "changed elsewhere: shown, nothing written");
            w.PressWrite(); Until("status.written");
            Check(Key_(4) == 33 && Key_(2) == 12, "then both are there");

            w[2] = Key(18); Unplug(); sim.Plugged = true; sim.Mute = true; w.DevicesChanged(); Until("error.NoAnswer");
            Check(!w.CanWrite, "no writing from an outdated picture");
            sim.Mute = false; Until("status.changed"); w.PressDiscard(); Until("status.ready");

            w[2] = Key(16); Unplug(); w.PressDiscard(); Wait(100);
            Check(w[2].Usage == 12, "discard without the pad");
            Plug(); Until("status.ready");
            Check(w[2].Usage == 12 && !w.CanWrite, "and nothing comes back");

            int writes = sim.Writes;
            w.LightNow = new(LightMode.Breathing, 85, 255, 5, 3);
            Check(w.CanWrite && w.StatusKey == "status.changed" && sim.Writes == writes, "lighting edits do not reach the pad by themselves");
            w.LightNow = w.LightNow with { Hue = 100 }; w.LightNow = w.LightNow with { Hue = 120 };
            w.PressWrite(); Until("status.written");
            Check(sim.Writes == writes + 1 && sim.Light[2] == 2 && sim.Light[6] == 1 && sim.Light[8] == 120 && !w.CanWrite, "lighting is written once");
            var (hue, saturation, brightness, speed) = w.LightSliders;
            hue.Value = 10; saturation.Value = 100; brightness.Value = 7; speed.Value = 1;
            Check(w.LightNow == new Light(LightMode.Breathing, 10, 100, 7, 1), $"sliders: {w.LightNow}");
            Unplug(); Plug(); Until("status.changed");
            Check(w.LightNow == new Light(LightMode.Breathing, 10, 100, 7, 1), "lighting edits survive a replug");
            foreach (var list in w.Lists) foreach (var item in list.Items) Check(!item.ToString()!.Contains('{') && (item.ToString()!.Length == 1 || !item.ToString()!.StartsWith('[')), "list item for screen readers: " + item);
            w.LightNow = w.LightNow with { Mode = LightMode.Off }; w.PressDiscard(); Until("status.ready");
            Check(w.LightNow.Mode == LightMode.Breathing, "lighting edits can be discarded");

            var exe = new SlotAction(ActionKind.Program, Program: new("x", @"C:\Windows\notepad.exe"));
            s.Language = "en"; s.Save();
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                w[2] = exe; w.PressWrite(); Until("error.Save");
                Check(w.CanWrite && s.Programs.ContainsKey(2), "a locked settings file: no crash, the key works, saving can be repeated");
            }
            w.PressWrite(); Until("status.written");
            Check(Settings.Load(file).Programs.ContainsKey(2), "saved at the second attempt");

            With(sim.Keys, 3, 0x30, 0x13, 0, 0); // a program key set on another PC
            Unplug(); Plug(); Until("status.ready");
            w[1] = Key(14); w.PressWrite(); Until("status.written");
            w[4] = new(ActionKind.Program); w.PressWrite();
            Check(w.StatusKey == "status.noprogram", "a program key without a program is not written");
            w[4] = Key(15);
            With(sim.Keys, 15, 0x30, 0x6F, 0, 0);
            Unplug(); Plug(); Until("status.changed");
            w[101] = new(ActionKind.Media, Media: 0xB5); w.PressWrite();
            Check(w.StatusKey == "status.knob", "press-and-turn refuses a knob action it cannot run");

        }
        finally { w.Close(); Directory.Delete(dir, true); app.Shutdown(); }
        Console.WriteLine(_failed == 0 ? "window: all passed" : $"window: {_failed} FAILED");
        return _failed;
    }

    private static int Listen(int seconds)
    {
        using var l = new PadListener();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        l.Reported += u => { Console.WriteLine($"{clock.ElapsedMilliseconds,7} ms  {u:X4}"); Console.Out.Flush(); };
        var d = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        _ = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(seconds), System.Windows.Threading.DispatcherPriority.Normal, (_, _) => d.InvokeShutdown(), d);
        System.Windows.Threading.Dispatcher.Run();
        return 0;
    }

    private static int Volume()
    {
        using var l = new PadListener();
        var r = new Runner(l.Handle);
        foreach (ushort m in new ushort[] { 0xEA, 0xE9 }) { Console.WriteLine(r.Run(new(ActionKind.Media, Media: m))); Thread.Sleep(1500); }
        return 0;
    }

    private static int Programs()
    {
        L.T.Use("en");
        var rows = ProgramPicker.Build();
        Console.WriteLine($"{rows.Count} programs, {rows.Count(r => r.Note != "")} running, {rows.Count(r => r.Icon == null)} without icon");
        foreach (var r in rows.Where(r => r.Note != "")) Console.WriteLine($"  {r.Target}");
        return 0;
    }

    private static int Toggle(string exe, int times)
    {
        var t = exe.Contains('!') ? new ProgramTarget(exe, AppId: exe) : new ProgramTarget(exe, exe);
        for (int i = 0; i < times; i++)
        {
            var did = ProgramWindows.Toggler.Toggle(t);
            var now = ProgramWindows.All().FirstOrDefault(w => w.Handle == ProgramWindows.GetForegroundWindow());
            Console.WriteLine($"press {i + 1}: {did}, in front: {Path.GetFileName(now?.Exe)}");
            for (int k = 0; k < 4; k++) { Thread.Sleep(500); ProgramWindows.Toggler.Watch(); }
        }
        return 0;
    }

    /// <summary>Screenshots for the documentation. Uses a simulated pad and programs every Windows has, so nothing personal gets in.</summary>
    private static int Shots(string folder)
    {
        Directory.CreateDirectory(folder);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var sim = new SimulatedPad();
        PadDevice.Connect = () => sim.Open();
        PadDevice.Present = () => true;
        var s = Settings.Load(Path.Combine(Path.GetTempPath(), "MacroPadShots-" + Guid.NewGuid().ToString("N") + ".json"));
        With(sim.Keys, 0, 0x20, 8, 0x2C, 0);  // switch language
        With(sim.Keys, 3, 0x20, 10, 0x16, 0); // screen snip
        foreach (var slot in new[] { 1, 2, 4, 5, 15, 16, 17 }) With(sim.Keys, slot, 0x30, (byte)Controls.BySlot(slot).ProgramCode, 0, 0);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        s.Programs[2] = new("Notepad", windows + @"\System32\notepad.exe"); s.Programs[5] = new("File Explorer", windows + @"\explorer.exe");
        s.Programs[1] = new("Task Manager", windows + @"\System32\taskmgr.exe"); s.Programs[4] = new("Character Map", windows + @"\System32\charmap.exe");
        foreach (var (slot, media) in new[] { (15, 0xCD), (16, 0xE9), (17, 0xEA), (100, 0xB6), (101, 0xB5) }) s.Actions[slot] = new(ActionKind.Media, Media: (ushort)media);

        foreach (var (name, lang, slot, theme) in new[] { ("program", "en", 2, ThemeMode.Light), ("lighting", "en", 200, ThemeMode.Dark), ("knob", "en", 101, ThemeMode.Light), ("ukrainian", "uk", 200, ThemeMode.Light), ("russian", "ru", 0, ThemeMode.Light) })
        {
            app.ThemeMode = theme;
            L.T.Use(lang);
            var w = new MainWindow(s) { Left = -4000, Top = -4000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false };
            void Settle(int ms) { Thread.Sleep(ms); w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); }
            w.Show();
            Settle(1500);
            w.Preview(new(sim.Keys[..PadDevice.KeysSize], [1, 0, 2, 4, 2, 0, 1, 0, 200, 255, 204]), slot);
            Settle(1500); Settle(1500); // icons arrive from background threads
            w.UpdateLayout();
            var root = (FrameworkElement)w.Content;
            double width = root.ActualWidth + 40, height = root.ActualHeight + 40;
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
            {
                dc.DrawRectangle(theme == ThemeMode.Dark ? new SolidColorBrush(Color.FromRgb(32, 32, 32)) : Brushes.WhiteSmoke, null, new Rect(0, 0, width, height));
                // The visual is offset by its margin, so say exactly which part to draw.
                var view = new Rect(root.Margin.Left, root.Margin.Top, root.ActualWidth, root.ActualHeight);
                dc.DrawRectangle(new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = view, Stretch = Stretch.None }, null, new Rect(20, 20, view.Width, view.Height));
            }
            var bmp = new RenderTargetBitmap((int)(width * 1.5), (int)(height * 1.5), 144, 144, PixelFormats.Pbgra32);
            bmp.Render(v);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var f = File.Create(Path.Combine(folder, name + ".png"));
            enc.Save(f);
            w.Close();
        }
        app.Shutdown();
        return 0;
    }
}
