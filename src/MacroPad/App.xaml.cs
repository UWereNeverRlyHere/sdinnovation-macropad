using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace MacroPad;

public partial class App : Application
{
    private Mutex? _single;
    private EventWaitHandle? _show;
    private Forms.NotifyIcon? _tray;
    private PadListener? _listener;
    private Runner? _runner;
    private readonly KnobTracker _knob = new();
    private MainWindow? _window;
    private Settings _settings = new();
    private bool _noteShown, _exiting;
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private string? _log;

    /// <summary>Options: --hidden (start in the tray), --settings &lt;file&gt;, --log &lt;file&gt; (media codes received from the pad).</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, x) =>
        {
            x.Handled = true;
            if (_tray == null) { MessageBox.Show(x.Exception.Message, L.T["app.title"], MessageBoxButton.OK, MessageBoxImage.Error); Shutdown(1); }
            else _tray.ShowBalloonTip(8000, L.T["error.internal"], x.Exception.Message, Forms.ToolTipIcon.Error);
        };
        L.T.Use(null);
        bool first;
        try
        {
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, "MacroPad.Show");
            _single = new Mutex(true, "MacroPad.Single", out first);
        }
        catch (UnauthorizedAccessException) { Shutdown(); return; } // already running as administrator
        if (!first)
        {
            AllowSetForegroundWindow(-1); // let the running copy bring its window to the front
            _show.Set();
            Shutdown();
            return;
        }

        string? Option(string name) { int i = Array.IndexOf(e.Args, name); return i >= 0 && i + 1 < e.Args.Length ? Path.GetFullPath(e.Args[i + 1]) : null; }
        var file = Option("--settings") ?? Settings.DefaultPath;
        try { _settings = Settings.Load(file); }
        catch (Exception x) when (Settings.IsFileError(x))
        {
            MessageBox.Show($"{L.T["error.Load"]}\n\n{x.Message}", L.T["app.title"], MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        _log = Option("--log");
        L.T.Use(_settings.Language);

        _watch.Tick += (_, _) => { ProgramWindows.Toggler.Watch(); if (!ProgramWindows.Toggler.Watching) _watch.Stop(); };
        _listener = new PadListener();
        _runner = new Runner(_listener.Handle);
        _listener.Reported += OnReported;
        _listener.DevicesChanged += () =>
        {
            _knob.Reset();
            PadDevice.IsConnected(); // notices even a quick replug
            _window?.DevicesChanged();
        };

        using (var ico = GetResourceStream(new Uri("app.ico", UriKind.Relative)).Stream)
            _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(ico, Forms.SystemInformation.SmallIconSize), Visible = true };
        _tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) ShowWindow(); };
        L.T.PropertyChanged += (_, _) => FillTray();
        FillTray();

        ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => Dispatcher.BeginInvoke(ShowWindow), null, -1, false);
        if (!e.Args.Contains("--hidden")) ShowWindow();
    }

    private void FillTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(L.T["tray.open"], null, (_, _) => ShowWindow());
        menu.Items.Add(L.T["tray.exit"], null, (_, _) => { FinishWrite(); Shutdown(); });
        var old = _tray!.ContextMenuStrip;
        _tray.ContextMenuStrip = menu;
        _tray.Text = L.T["app.title"];
        old?.Dispose();
    }

    private void OnReported(int usage)
    {
        // Always track, so that a hold is known even if the settings change in between.
        int? tracked = _knob.Report(usage, Environment.TickCount64);
        if (Mapping.Due(usage, tracked, _settings) is not { } action) { if (usage != 0) Log(usage, "-"); return; }
        try { Log(usage, _runner!.Run(action)); }
        catch (Exception x) when (x is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            Log(usage, $"{action.Program?.Name}: {x.Message}");
            _tray!.ShowBalloonTip(5000, $"{L.T["error.start"]}: {action.Program?.Name}", x.Message, Forms.ToolTipIcon.Warning);
        }
        if (ProgramWindows.Toggler.Watching) _watch.Start();
    }

    private void Log(int usage, string what)
    {
        if (_log == null) return;
        try { File.AppendAllText(_log, $"{DateTime.Now:HH:mm:ss.fff} 0x{usage:X4} {what}{Environment.NewLine}"); }
        catch (Exception x) when (Settings.IsFileError(x)) { }
    }

    private void ShowWindow()
    {
        if (_window == null)
        {
            _window = new MainWindow(_settings);
            _window.Closing += (_, a) =>
            {
                if (_exiting) return;
                a.Cancel = true;
                _window.Hide();
                if (_noteShown) return;
                _noteShown = true;
                _tray!.ShowBalloonTip(4000, L.T["app.title"], L.T["tray.note"], Forms.ToolTipIcon.Info);
            };
        }
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    /// <summary>The pad and the settings file must change together.</summary>
    private void FinishWrite()
    {
        _exiting = true;
        if (_window == null || _window.Pending.IsCompleted) return;
        var frame = new DispatcherFrame();
        Task.WhenAny(_window.Pending, Task.Delay(15000)).ContinueWith(_ => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        FinishWrite();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        PadDevice.WaitIdle();
        _tray?.Dispose();
        _listener?.Dispose();
        _single?.Dispose();
        base.OnExit(e);
    }

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int pid);
}
