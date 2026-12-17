using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Key = System.Windows.Input.Key;

namespace MacroPad;

public enum ActionKind { Program, Shortcut, Media, None, Other }

/// <summary>
/// A program to open or minimise. Packaged (Store) apps are identified by AppId, others by Exe;
/// ShellId is the Start menu's id of the latter, which some windows carry too (web apps of Chrome, launchers).
/// </summary>
public sealed record ProgramTarget(string Name, string? Exe = null, string? Arguments = null, string? AppId = null, string? ShellId = null);

/// <summary>A control of the pad. Positions are as seen with the knob at the top.</summary>
public sealed record Control(int Slot, string NameKey, ushort ProgramCode)
{
    /// <summary>
    /// Index in the pad's key table. Slots are numbered as on the factory firmware, and settings files keep that.
    /// Firmware v105 reports the turns of this pad the other way round: 17 is anticlockwise, 18 clockwise.
    /// </summary>
    public int Entry => Slot switch { Controls.KnobPress => 16, Controls.KnobLeft => 17, Controls.KnobRight => 18, _ => Slot };
}

public static class Controls
{
    // Programs are signalled with consumer usages 0x10-0x18, which the HID standard leaves unassigned,
    // so Windows ignores them and only this app reacts.
    public static readonly Control[] All =
    [
        new(2, "key.topLeft", 0x12),    new(5, "key.topRight", 0x15),
        new(1, "key.midLeft", 0x11),    new(4, "key.midRight", 0x14),
        new(0, "key.bottomLeft", 0x10), new(3, "key.bottomRight", 0x13),
        new(17, "knob.left", 0x18), new(15, "knob.press", 0x16), new(16, "knob.right", 0x17),
    ];
    public const int KnobPress = 15, KnobRight = 16, KnobLeft = 17;

    /// <summary>Turning the knob while it is pressed. The pad has no such entries: the app works it out.</summary>
    public const int HoldLeft = 100, HoldRight = 101;
    public static readonly Control[] Hold = [new(HoldLeft, "knob.holdLeft", 0), new(HoldRight, "knob.holdRight", 0)];

    public static bool IsKnob(int slot) => slot is KnobPress or KnobRight or KnobLeft;
    public static Control BySlot(int slot) => All.Concat(Hold).First(c => c.Slot == slot);
    public static Control? ByCode(int code) => All.FirstOrDefault(c => c.ProgramCode == code);
}

public sealed record SlotAction(ActionKind Kind, byte Mods = 0, byte Usage = 0, ushort Media = 0, ProgramTarget? Program = null, byte[]? Raw = null)
{
    public byte[] ToBytes(Control c) => Kind switch
    {
        ActionKind.Shortcut => [0x20, Mods, Usage, 0],
        ActionKind.Media => [0x30, (byte)Media, (byte)(Media >> 8), 0],
        ActionKind.Program => [0x30, (byte)c.ProgramCode, (byte)(c.ProgramCode >> 8), 0],
        ActionKind.None => [0x13, 0, 0, 0],
        _ => Raw!,
    };

    public static SlotAction FromBytes(Control c, ReadOnlySpan<byte> b, ProgramTarget? program)
    {
        if (b[0] == 0x13) return new(ActionKind.None);
        if (b[0] == 0x20) return new(ActionKind.Shortcut, b[1], b[2]);
        if (b[0] == 0x30)
        {
            var u = (ushort)(b[1] | b[2] << 8);
            return u == c.ProgramCode ? new(ActionKind.Program, Program: program) : new(ActionKind.Media, Media: u);
        }
        return new(ActionKind.Other, Raw: b.ToArray());
    }
}

/// <summary>Splits the actions between the pad's key table and the app's settings.</summary>
public static class Mapping
{
    private static readonly SlotAction Nothing = new(ActionKind.None);

    /// <summary>With a press-and-turn action the app has to run every knob action, so the pad only sends codes.</summary>
    public static bool HoldUsed(IReadOnlyDictionary<int, SlotAction> actions) =>
        Controls.Hold.Any(c => actions.TryGetValue(c.Slot, out var a) && a.Kind != ActionKind.None);

    /// <summary>True if the pad leaves all knob actions to the app. Another PC may have changed that.</summary>
    public static bool KnobCoded(byte[] table) => Controls.All.Where(c => Controls.IsKnob(c.Slot))
        .All(c => Entry(table, c).SequenceEqual(new SlotAction(ActionKind.Program).ToBytes(c)));

    private static ReadOnlySpan<byte> Entry(byte[] table, Control c) => table.AsSpan(c.Entry * 4, 4);

    /// <summary>What a report of the pad asks for, or null.</summary>
    public static SlotAction? Due(int usage, int? tracked, Settings s)
    {
        bool own = s.KnobCoded && HoldUsed(s.Actions);
        int? slot = own ? tracked : Controls.ByCode(usage)?.Slot;
        if (slot == null) return null;
        if (own && s.Actions.TryGetValue(slot.Value, out var a)) return a;
        return s.Programs.TryGetValue(slot.Value, out var p) ? new(ActionKind.Program, Program: p) : null;
    }

    public static Dictionary<int, SlotAction> Load(byte[] table, Settings s)
    {
        bool coded = KnobCoded(table);
        var d = new Dictionary<int, SlotAction>();
        foreach (var c in Controls.All)
        {
            var a = SlotAction.FromBytes(c, Entry(table, c), s.Programs.GetValueOrDefault(c.Slot));
            d[c.Slot] = coded && Controls.IsKnob(c.Slot) && s.Actions.TryGetValue(c.Slot, out var own) ? own : a;
        }
        foreach (var c in Controls.Hold) d[c.Slot] = coded ? s.Actions.GetValueOrDefault(c.Slot, Nothing) : Nothing;
        return d;
    }

    public static byte[] Table(byte[] current, IReadOnlyDictionary<int, SlotAction> actions)
    {
        var t = (byte[])current.Clone();
        bool hold = HoldUsed(actions);
        foreach (var c in Controls.All)
            (hold && Controls.IsKnob(c.Slot) ? new SlotAction(ActionKind.Program) : actions[c.Slot]).ToBytes(c).CopyTo(t, c.Entry * 4);
        return t;
    }

    public static void Store(IReadOnlyDictionary<int, SlotAction> actions, Settings s)
    {
        bool hold = HoldUsed(actions);
        bool ByApp(int slot) => hold && (Controls.IsKnob(slot) || slot >= Controls.HoldLeft);
        s.Actions = actions.Where(a => ByApp(a.Key)).ToDictionary();
        s.Programs = actions.Where(a => !ByApp(a.Key) && a.Value is { Kind: ActionKind.Program, Program: not null }).ToDictionary(a => a.Key, a => a.Value.Program!);
    }
}

public sealed class Settings
{
    public string? Language { get; set; }
    /// <summary>Program per key-table slot.</summary>
    public Dictionary<int, ProgramTarget> Programs { get; set; } = [];
    /// <summary>Knob actions, used only together with press-and-turn actions.</summary>
    public Dictionary<int, SlotAction> Actions { get; set; } = [];

    /// <summary><see cref="Mapping.KnobCoded"/> of the table last seen; assumed until one is read.</summary>
    [JsonIgnore] public bool KnobCoded { get; set; } = true;

    [JsonIgnore] public string FilePath { get; private set; } = "";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MacroPad", "settings.json");

    public static Settings Load(string path)
    {
        Settings? s = null;
        // A file that exists but cannot be read must not be taken for empty settings: the next save would erase it.
        if (File.Exists(path))
        {
            var text = Retry(() => File.ReadAllText(path));
            try { s = JsonSerializer.Deserialize<Settings>(text, Json); }
            catch (JsonException) { Retry(() => { File.Copy(path, path + ".broken", true); return 0; }); }
        }
        s ??= new();
        s.Programs ??= [];
        s.Actions ??= [];
        s.FilePath = path;
        return s;
    }

    public static bool IsFileError(Exception e) => e is IOException or UnauthorizedAccessException;

    /// <summary>Antivirus and backup programs hold files for a moment.</summary>
    private static T Retry<T>(Func<T> work)
    {
        for (int i = 0; ; i++)
        {
            try { return work(); }
            catch (Exception e) when (IsFileError(e) && i < 5) { Thread.Sleep(100); }
        }
    }

    /// <summary>Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> if the file stays locked.</summary>
    public void Save()
    {
        var text = JsonSerializer.Serialize(this, Json);
        Retry(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath + ".tmp", text);
            File.Move(FilePath + ".tmp", FilePath, true);
            return 0;
        });
    }
}

public static class KeyNames
{
    public static readonly (byte Bit, string Name)[] Mods = [(1, "Ctrl"), (8, "Win"), (4, "Alt"), (2, "Shift")];

    /// <summary>HID usages the pad can send as a key by itself.</summary>
    public static readonly (byte Usage, string Name)[] Keys = Build();

    private static (byte, string)[] Build()
    {
        var l = new List<(byte, string)>();
        for (int i = 0; i < 26; i++) l.Add(((byte)(4 + i), ((char)('A' + i)).ToString()));
        for (int i = 0; i < 10; i++) l.Add(((byte)(30 + i), "1234567890"[i].ToString()));
        for (int i = 0; i < 12; i++) l.Add(((byte)(0x3A + i), "F" + (i + 1)));
        for (int i = 0; i < 12; i++) l.Add(((byte)(0x68 + i), "F" + (i + 13)));
        l.AddRange([
            (0x2C, "Space"), (0x28, "Enter"), (0x29, "Esc"), (0x2B, "Tab"), (0x2A, "Backspace"), (0x4C, "Delete"), (0x49, "Insert"),
            (0x4A, "Home"), (0x4D, "End"), (0x4B, "Page Up"), (0x4E, "Page Down"), (0x52, "↑"), (0x51, "↓"), (0x50, "←"), (0x4F, "→"),
            (0x46, "Print Screen"), (0x47, "Scroll Lock"), (0x48, "Pause"), (0x39, "Caps Lock"), (0x53, "Num Lock"), (0x65, "Menu"),
            (0x2D, "-"), (0x2E, "="), (0x2F, "["), (0x30, "]"), (0x31, "\\"), (0x33, ";"), (0x34, "'"), (0x35, "`"), (0x36, ","), (0x37, "."), (0x38, "/"),
            (0x54, "Num /"), (0x55, "Num *"), (0x56, "Num -"), (0x57, "Num +"), (0x58, "Num Enter"), (0x63, "Num ."), (0x62, "Num 0")]);
        for (int i = 1; i <= 9; i++) l.Add(((byte)(0x58 + i), "Num " + i));
        return [.. l];
    }

    /// <summary>Folds right-hand modifiers (high nibble) into the left-hand ones.</summary>
    public static byte Fold(byte mods) => (byte)((mods | mods >> 4) & 0x0F);

    public static string Shortcut(byte mods, byte usage)
    {
        var parts = Mods.Where(m => (Fold(mods) & m.Bit) != 0).Select(m => m.Name).ToList();
        if (usage != 0) parts.Add(Keys.FirstOrDefault(k => k.Usage == usage).Name ?? $"0x{usage:X2}");
        return string.Join(" + ", parts);
    }

    /// <summary>HID usage of a key pressed on an ordinary keyboard, 0 if the pad cannot send it.</summary>
    public static byte FromWpf(Key k) => k switch
    {
        >= Key.A and <= Key.Z => (byte)(4 + (k - Key.A)),
        >= Key.D1 and <= Key.D9 => (byte)(30 + (k - Key.D1)),
        >= Key.F1 and <= Key.F12 => (byte)(0x3A + (k - Key.F1)),
        >= Key.F13 and <= Key.F24 => (byte)(0x68 + (k - Key.F13)),
        >= Key.NumPad1 and <= Key.NumPad9 => (byte)(0x59 + (k - Key.NumPad1)),
        Key.D0 => 39, Key.NumPad0 => 0x62, Key.Space => 0x2C, Key.Enter => 0x28, Key.Escape => 0x29, Key.Tab => 0x2B,
        Key.Back => 0x2A, Key.Delete => 0x4C, Key.Insert => 0x49, Key.Home => 0x4A, Key.End => 0x4D, Key.PageUp => 0x4B,
        Key.PageDown => 0x4E, Key.Up => 0x52, Key.Down => 0x51, Key.Left => 0x50, Key.Right => 0x4F, Key.PrintScreen => 0x46,
        Key.Scroll => 0x47, Key.Pause => 0x48, Key.CapsLock => 0x39, Key.NumLock => 0x53, Key.Apps => 0x65,
        Key.OemMinus => 0x2D, Key.OemPlus => 0x2E, Key.OemOpenBrackets => 0x2F, Key.OemCloseBrackets => 0x30, Key.OemPipe => 0x31,
        Key.OemSemicolon => 0x33, Key.OemQuotes => 0x34, Key.OemTilde => 0x35, Key.OemComma => 0x36, Key.OemPeriod => 0x37,
        Key.OemQuestion => 0x38, Key.Divide => 0x54, Key.Multiply => 0x55, Key.Subtract => 0x56, Key.Add => 0x57, Key.Decimal => 0x63,
        _ => 0,
    };
}
