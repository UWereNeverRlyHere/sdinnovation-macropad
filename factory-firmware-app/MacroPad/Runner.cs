using System.Runtime.InteropServices;
using System.Windows.Input;

namespace MacroPad;

/// <summary>Carries out actions that the app performs instead of the pad.</summary>
public sealed class Runner(nint window)
{
    private static readonly Dictionary<ushort, int> Commands = new()
    { [0xE2] = 8, [0xEA] = 9, [0xE9] = 10, [0xB5] = 11, [0xB6] = 12, [0xB7] = 13, [0xCD] = 14, [0x192] = 18 };

    private readonly TrackGuard _tracks = new();

    /// <summary>The pad can send any media code or mouse button by itself; the app knows only some of them.</summary>
    public static bool CanRun(SlotAction a) => a.Kind != ActionKind.Other && (a.Kind != ActionKind.Media || Commands.ContainsKey(a.Media));

    /// <summary>Returns what was done, for the log.</summary>
    public string Run(SlotAction a)
    {
        switch (a.Kind)
        {
            case ActionKind.Program when a.Program != null:
                return $"{a.Program.Name}: {ProgramWindows.Toggler.Toggle(a.Program)}";
            case ActionKind.Media when Commands.TryGetValue(a.Media, out int command):
                if (!_tracks.Allow(a.Media, Environment.TickCount64)) return $"media {a.Media:X4} skipped";
                // An unhandled WM_APPCOMMAND goes on to the Windows shell. Unlike simulated key presses,
                // this also works while a program run as administrator is in front.
                SendMessage(window, 0x319, window, command << 16);
                return $"media {a.Media:X4}";
            case ActionKind.Shortcut:
                Press(a.Mods, a.Usage);
                return KeyNames.Shortcut(a.Mods, a.Usage);
            default:
                return "-";
        }
    }

    private static void Press(byte mods, byte usage)
    {
        mods = KeyNames.Fold(mods);
        if (mods == 8 && usage == 0x0F) { LockWorkStation(); return; } // Windows ignores a simulated Win+L
        var keys = new List<int>();
        if ((mods & 1) != 0) keys.Add(0x11);
        if ((mods & 2) != 0) keys.Add(0x10);
        if ((mods & 4) != 0) keys.Add(0x12);
        if ((mods & 8) != 0) keys.Add(0x5B);
        if (usage != 0 && VirtualKeys.TryGetValue(usage, out int vk)) keys.Add(vk);

        var input = new byte[keys.Count * 2 * 40];
        for (int i = 0; i < keys.Count; i++)
        {
            Put(input, i, keys[i], false);
            Put(input, keys.Count * 2 - 1 - i, keys[i], true);
        }
        SendInput((uint)keys.Count * 2, input, 40);
    }

    private static void Put(byte[] b, int index, int vk, bool up)
    {
        bool extended = vk is >= 0x21 and <= 0x2E or 0x5B or 0x5D or 0x6F or 0x90;
        int at = index * 40;
        b[at] = 1; // INPUT_KEYBOARD
        b[at + 8] = (byte)vk;
        b[at + 10] = (byte)MapVirtualKey((uint)vk, 0);
        b[at + 12] = (byte)((extended ? 1 : 0) | (up ? 2 : 0));
    }

    internal static readonly Dictionary<byte, int> VirtualKeys = BuildKeys();

    private static Dictionary<byte, int> BuildKeys()
    {
        var d = new Dictionary<byte, int> { [0x58] = 0x0D }; // numpad Enter has no WPF key of its own
        foreach (var k in Enum.GetValues<Key>())
            if (KeyNames.FromWpf(k) is var u and not 0) d.TryAdd(u, KeyInterop.VirtualKeyFromKey(k));
        return d;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendMessage(nint h, int msg, nint w, nint l);
    [DllImport("user32.dll")] private static extern uint SendInput(uint n, byte[] inputs, int size);
    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")] private static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] private static extern bool LockWorkStation();
}
