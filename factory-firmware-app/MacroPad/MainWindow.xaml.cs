using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MacroPad;

public partial class MainWindow : Window
{
    private sealed record Preset(string Text, byte Mods, byte Usage);

    private static readonly (string Key, byte Mods, byte Usage)[] Presets =
    [
        ("preset.language", 8, 0x2C), ("preset.copy", 1, 0x06), ("preset.paste", 1, 0x19), ("preset.undo", 1, 0x1D),
        ("preset.selectAll", 1, 0x04), ("preset.screenshot", 10, 0x16), ("preset.desktop", 8, 0x07), ("preset.lock", 8, 0x0F),
        ("preset.taskmgr", 3, 0x29),
    ];
    private static readonly ushort[] MediaUsages = [0xE2, 0xE9, 0xEA, 0xCD, 0xB5, 0xB6, 0xB7, 0x192];
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private readonly Settings _settings;
    private readonly Icons _icons;
    private readonly Dictionary<int, ToggleButton> _tiles = [];
    private readonly Dictionary<int, SlotAction> _actions = [];
    private readonly DispatcherTimer _deviceTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private byte[]? _table;       // as last read from the pad
    private Dictionary<int, SlotAction> _saved = [];
    private int _slot = 2;
    private bool _filling, _busy, _connected;
    private bool _needRead = true; // the editor does not show what the pad holds now
    private bool _unsaved;         // the pad is written, the settings file is not
    private int _retries;
    private string _status = "status.reading";

    public MainWindow(Settings settings)
    {
        _settings = settings;
        _icons = new(Dispatcher);
        _icons.Loaded += Refresh;
        InitializeComponent();
        BuildPad();
        _filling = true;
        LanguageBox.ItemsSource = L.Languages.Select(l => new { l.Code, l.Name }).ToList();
        LanguageBox.SelectedIndex = Array.FindIndex(L.Languages, l => l.Code == L.T.Language);
        AutostartBox.IsChecked = AutostartEnabled();
        _filling = false;
        _deviceTimer.Tick += (_, _) => { _deviceTimer.Stop(); CheckDevice(); };
        Loaded += (_, _) => CheckDevice();
        Refresh();
    }

    private void BuildPad()
    {
        // Slot, row, column, column span
        (int, int, int, int)[] places = [(17, 0, 0, 2), (15, 0, 2, 2), (16, 0, 4, 2), (Controls.HoldLeft, 1, 0, 3), (Controls.HoldRight, 1, 3, 3),
            (2, 2, 0, 3), (5, 2, 3, 3), (1, 3, 0, 3), (4, 3, 3, 3), (0, 4, 0, 3), (3, 4, 3, 3)];
        foreach (var (slot, row, col, span) in places)
        {
            var tile = new ToggleButton
            {
                Margin = new Thickness(5), Style = (Style)FindResource("Tile"),
            };
            tile.Click += (_, _) => { _slot = slot; Refresh(); };
            Grid.SetRow(tile, row); Grid.SetColumn(tile, col); Grid.SetColumnSpan(tile, span);
            Pad.Children.Add(tile);
            _tiles[slot] = tile;
        }
    }

    // ---- device ----

    /// <summary>Windows announces each of the pad's interfaces separately, so wait until it settles.</summary>
    public void DevicesChanged()
    {
        if (!PadDevice.IsConnected()) _needRead = true;
        _retries = 0;
        CheckSoon();
    }

    private void CheckSoon() { _deviceTimer.Stop(); _deviceTimer.Start(); }

    private async void CheckDevice()
    {
        if (_busy) { CheckSoon(); return; }
        _connected = PadDevice.IsConnected();
        if (!_connected) { _needRead = true; _status = "error.NotFound"; }
        else if (_needRead) await ReadPad(true);
        Refresh();
    }

    private async Task ReadPad(bool keepEdits)
    {
        byte[]? table = null;
        if (!await Run("status.reading", () => table = PadDevice.ReadTable()))
        {
            // Right after plugging in, the settings channel can appear later than the rest.
            if (_status != "error.WriteInterrupted" && _retries++ < 3) CheckSoon();
            return;
        }
        ShowTable(table!, keepEdits);
    }

    /// <summary>Takes over what the pad holds; with keepEdits, controls the user has changed but not written stay changed.</summary>
    private void ShowTable(byte[] table, bool keepEdits)
    {
        var edits = keepEdits && _table != null ? _actions.Where(a => a.Value != _saved[a.Key]).ToList() : [];
        _table = table;
        _needRead = false; _retries = 0;
        _settings.KnobCoded = Mapping.KnobCoded(table);
        _saved = Mapping.Load(table, _settings);
        foreach (var (slot, action) in _saved) _actions[slot] = action;
        foreach (var (slot, action) in edits) _actions[slot] = action;
        _status = !PadDevice.Repaired(table).AsSpan().SequenceEqual(table) ? "status.repair" : Dirty() ? "status.changed" : "status.ready";
    }

    private async Task<bool> Run(string status, Action work)
    {
        _busy = true; _status = status;
        Refresh();
        try { await Task.Run(work); return true; }
        catch (PadException e) { _status = "error." + e.Error; return false; }
        catch (Exception) { _status = "error.NoAnswer"; return false; }
        finally { _busy = false; }
    }

    private bool Dirty() => _table != null &&
        (_unsaved || _actions.Any(a => a.Value != _saved[a.Key]) || !Mapping.Table(_table, _actions).AsSpan().SequenceEqual(_table));

    private async void OnWrite(object sender, RoutedEventArgs e)
    {
        // Keys set to a program on another PC have no program here; they must not block other changes.
        var empty = _actions.FirstOrDefault(a => a.Value is { Kind: ActionKind.Program, Program: null } && a.Value != _saved[a.Key]);
        if (empty.Value != null) { Stop(empty.Key, "status.noprogram"); return; }
        var foreign = _actions.FirstOrDefault(a => Mapping.HoldUsed(_actions) && Controls.IsKnob(a.Key) && !Runner.CanRun(a.Value));
        if (foreign.Value != null) { Stop(foreign.Key, "status.knob"); return; }

        var table = Mapping.Table(_table!, _actions);
        if (await Run("status.writing", () => PadDevice.WriteTable(table)))
        {
            _table = table;
            _settings.KnobCoded = Mapping.KnobCoded(table);
            Mapping.Store(_actions, _settings);
            _saved = new(_actions);
            _unsaved = !TrySave();
            if (!_unsaved) _status = "status.written";
        }
        Refresh();
        if (IsActive && Keyboard.FocusedElement is null or Window) _tiles[_slot].Focus(); // the button that had the focus is disabled now
    }

    private void Stop(int slot, string status) { _slot = slot; _status = status; Refresh(); }

    private bool TrySave()
    {
        try { _settings.Save(); return true; }
        catch (Exception e) when (Settings.IsFileError(e)) { _status = "error.Save"; return false; }
    }

    private async void OnReload(object sender, RoutedEventArgs e)
    {
        // Works without the pad too; what it really holds is read as soon as possible.
        foreach (var (slot, action) in _saved) _actions[slot] = action;
        _needRead = true;
        if (_connected) await ReadPad(false); else _status = "error.NotFound";
        Refresh();
    }

    // ---- editor ----

    private void Set(SlotAction a)
    {
        _actions[_slot] = a;
        _status = Dirty() ? "status.changed" : "status.ready";
        Refresh();
    }

    private void OnKind(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || KindBox.SelectedValue is not ActionKind kind) return;
        Set(kind switch
        {
            ActionKind.Program => new(kind, Program: _settings.Programs.GetValueOrDefault(_slot)),
            ActionKind.Shortcut => new(kind, 8, 0x2C),
            ActionKind.Media => new(kind, Media: _slot switch { Controls.HoldLeft => 0xB6, Controls.HoldRight => 0xB5, Controls.KnobLeft => 0xEA, Controls.KnobRight => 0xE9, _ => 0xCD }),
            _ => new(ActionKind.None),
        });
    }

    private void OnChooseProgram(object sender, RoutedEventArgs e)
    {
        var picker = new ProgramPicker { Owner = this };
        if (picker.ShowDialog() == true) Set(new(ActionKind.Program, Program: picker.Chosen));
    }

    private void OnPreset(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling && PresetBox.SelectedItem is Preset p) Set(new(ActionKind.Shortcut, p.Mods, p.Usage));
    }

    private void OnShortcut(object sender, RoutedEventArgs e)
    {
        if (_filling || KeyBox.SelectedValue is not byte usage) return;
        int mods = (CtrlBox.IsChecked == true ? 1 : 0) | (ShiftBox.IsChecked == true ? 2 : 0) | (AltBox.IsChecked == true ? 4 : 0) | (WinBox.IsChecked == true ? 8 : 0);
        _actions[_slot] = new(ActionKind.Shortcut, (byte)mods, usage);
        _status = Dirty() ? "status.changed" : "status.ready";
        Refresh();
    }

    private void OnRecord(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var m = Keyboard.Modifiers;
        if (key == Key.Tab && m is (ModifierKeys.None or ModifierKeys.Shift)) return; // keep Tab for moving focus
        e.Handled = true;
        var usage = KeyNames.FromWpf(key);
        if (usage == 0) return;
        int mods = (m.HasFlag(ModifierKeys.Control) ? 1 : 0) | (m.HasFlag(ModifierKeys.Shift) ? 2 : 0) | (m.HasFlag(ModifierKeys.Alt) ? 4 : 0) | (m.HasFlag(ModifierKeys.Windows) ? 8 : 0);
        Set(new(ActionKind.Shortcut, (byte)mods, usage));
    }

    private void OnMedia(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling && MediaBox.SelectedValue is ushort u) Set(new(ActionKind.Media, Media: u));
    }

    private void OnLanguage(object sender, SelectionChangedEventArgs e)
    {
        if (_filling) return;
        L.T.Use(L.Languages[LanguageBox.SelectedIndex].Code);
        _settings.Language = L.T.Language;
        if (!TrySave()) _status = "error.SaveLanguage";
        Refresh();
    }

    // ---- autostart ----

    private static string AutostartCommand => $"\"{Environment.ProcessPath}\" --hidden";

    // Task Manager keeps its own on/off mark here; an odd first byte means "off".
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private static bool AutostartEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        bool off = approved?.GetValue("MacroPad") is byte[] { Length: > 0 } mark && (mark[0] & 1) != 0;
        return !off && string.Equals(k?.GetValue("MacroPad") as string, AutostartCommand, StringComparison.OrdinalIgnoreCase);
    }

    private void OnAutostart(object sender, RoutedEventArgs e)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (AutostartBox.IsChecked == true)
        {
            k.SetValue("MacroPad", AutostartCommand);
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, true);
            approved?.DeleteValue("MacroPad", false);
        }
        else k.DeleteValue("MacroPad", false);
    }

    // ---- display ----

    private static string MediaName(ushort u) => MediaUsages.Contains(u) ? L.T[$"media.{u:X4}"] : $"{L.T["media.other"]} {u:X4}";

    private static string Describe(SlotAction a) => a.Kind switch
    {
        ActionKind.Shortcut => Presets.Where(p => p.Mods == KeyNames.Fold(a.Mods) && p.Usage == a.Usage).Select(p => L.T[p.Key]).FirstOrDefault()
                               ?? KeyNames.Shortcut(a.Mods, a.Usage),
        ActionKind.Media => MediaName(a.Media),
        ActionKind.Program => a.Program?.Name ?? L.T["program.none"],
        ActionKind.None => "—",
        _ => Convert.ToHexString(a.Raw!),
    };

    private void Refresh()
    {
        _filling = true;
        bool loaded = _actions.Count > 0;
        Lamp.Fill = _connected ? Brushes.LimeGreen : Brushes.Gray;
        Connection.Text = L.T[_connected ? "pad.connected" : "pad.missing"];
        if (Status.Text != L.T[_status])
        {
            Status.Text = L.T[_status];
            // WPF does not announce a live region by itself.
            (UIElementAutomationPeer.FromElement(Status) ?? UIElementAutomationPeer.CreatePeerForElement(Status)).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        Editor.IsEnabled = loaded && !_busy;
        bool dirty = loaded && Dirty();
        WriteButton.IsEnabled = dirty && _connected && !_busy;
        ReloadButton.IsEnabled = dirty && !_busy;

        foreach (var (slot, tile) in _tiles)
        {
            tile.IsChecked = slot == _slot;
            var name = L.T[Controls.BySlot(slot).NameKey];
            tile.ToolTip = name;
            var text = loaded ? Describe(_actions[slot]) : "";
            System.Windows.Automation.AutomationProperties.SetName(tile, $"{name}: {text}");
            var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var symbol = slot switch { 17 => "⟲", 15 => "●", 16 => "⟳", Controls.HoldLeft => "● + ⟲", Controls.HoldRight => "● + ⟳", _ => null };
            if (symbol != null) panel.Children.Add(new TextBlock { Text = symbol, FontSize = slot >= Controls.HoldLeft ? 14 : 22, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brushes.White });
            if (loaded && _actions[slot] is { Kind: ActionKind.Program, Program: { } p } && _icons.Get(p) is { } icon)
                panel.Children.Add(new Image { Source = icon, Width = 28, Height = 28, Margin = new Thickness(0, 0, 0, 4) });
            panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, FontSize = symbol == null ? 13 : 11, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 54 });
            tile.Content = panel;
        }

        ControlName.Text = L.T[Controls.BySlot(_slot).NameKey];
        if (loaded) FillEditor(_actions[_slot]);
        _filling = false;
    }

    private void FillEditor(SlotAction a)
    {
        KindBox.ItemsSource = Enum.GetValues<ActionKind>().Where(k => k != ActionKind.Other || a.Kind == ActionKind.Other)
            .Select(k => KeyValuePair.Create(k, L.T["kind." + k])).ToList();
        KindBox.SelectedValue = a.Kind;
        ProgramPanel.Visibility = Show(a.Kind == ActionKind.Program);
        ShortcutPanel.Visibility = Show(a.Kind == ActionKind.Shortcut);
        MediaPanel.Visibility = Show(a.Kind == ActionKind.Media);
        bool byApp = _slot >= Controls.HoldLeft || Controls.IsKnob(_slot) && Mapping.HoldUsed(_actions);
        Where.Text = L.T[byApp ? "where.app" : "where.pad"];
        Where.Visibility = Show(byApp || a.Kind is ActionKind.Shortcut or ActionKind.Media);

        if (a.Kind == ActionKind.Program)
        {
            ProgramName.Text = a.Program?.Name ?? L.T["program.none"];
            ProgramIcon.Source = a.Program == null ? null : _icons.Get(a.Program);
            ProgramIcon.Visibility = Show(ProgramIcon.Source != null);
        }
        if (a.Kind == ActionKind.Shortcut)
        {
            var mods = KeyNames.Fold(a.Mods);
            var presets = Presets.Select(p => new Preset($"{L.T[p.Key]}  ({KeyNames.Shortcut(p.Mods, p.Usage)})", p.Mods, p.Usage)).ToList();
            PresetBox.ItemsSource = presets;
            PresetBox.SelectedItem = presets.FirstOrDefault(p => p.Mods == mods && p.Usage == a.Usage);
            CtrlBox.IsChecked = (mods & 1) != 0; ShiftBox.IsChecked = (mods & 2) != 0; AltBox.IsChecked = (mods & 4) != 0; WinBox.IsChecked = (mods & 8) != 0;
            KeyBox.ItemsSource = KeyNames.Keys.Select(k => KeyValuePair.Create(k.Usage, k.Name)).Prepend(KeyValuePair.Create((byte)0, L.T["shortcut.nokey"])).ToList();
            KeyBox.SelectedValue = a.Usage;
            Recorder.Text = KeyNames.Shortcut(a.Mods, a.Usage);
        }
        if (a.Kind == ActionKind.Media)
        {
            MediaBox.ItemsSource = MediaUsages.Append(a.Media).Distinct().Select(u => KeyValuePair.Create(u, MediaName(u))).ToList();
            MediaBox.SelectedValue = a.Media;
        }
    }

    private static Visibility Show(bool v) => v ? Visibility.Visible : Visibility.Collapsed;

    // For tests.
    internal string StatusKey => _status;
    internal bool CanWrite => WriteButton.IsEnabled;
    internal SlotAction this[int slot] { get => _actions[slot]; set { _slot = slot; Set(value); } }
    internal void PressWrite() => OnWrite(this, new());
    internal void PressDiscard() => OnReload(this, new());

    /// <summary>For tests and screenshots: shows a table without a pad.</summary>
    internal void Preview(byte[] table, int slot)
    {
        _connected = true; _slot = slot;
        ShowTable(table, false);
        Refresh();
    }
}
