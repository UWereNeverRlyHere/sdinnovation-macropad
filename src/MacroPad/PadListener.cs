using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace MacroPad;

/// <summary>Receives media-key reports of this pad only (Raw Input), also while other programs are in front.</summary>
public sealed class PadListener : IDisposable
{
    private readonly HwndSource _window;

    /// <summary>A media-key report arrived: the consumer usage that is down, 0 when none is.</summary>
    public event Action<int>? Reported;
    public event Action? DevicesChanged;
    public nint Handle => _window.Handle;

    public PadListener()
    {
        _window = new HwndSource(new HwndSourceParameters("MacroPadInput") { WindowStyle = 0, Width = 0, Height = 0 });
        _window.AddHook(Hook);
        var d = new RawInputDevice { Page = 0x0C, Usage = 1, Flags = 0x100 | 0x2000, Target = _window.Handle }; // INPUTSINK | DEVNOTIFY
        if (!RegisterRawInputDevices([d], 1, Marshal.SizeOf<RawInputDevice>()))
            throw new System.ComponentModel.Win32Exception();
    }

    private nint Hook(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0xFE) DevicesChanged?.Invoke();
        if (msg == 0xFF) Read(l);
        return 0;
    }

    private void Read(nint handle)
    {
        int size = 0, header = 8 + 2 * nint.Size;
        GetRawInputData(handle, 0x10000003, null, ref size, header);
        if (size <= header + 8) return;
        var b = new byte[size];
        if (GetRawInputData(handle, 0x10000003, b, ref size, header) != b.Length || BitConverter.ToInt32(b, 0) != 2) return;
        if (!IsPad((nint)BitConverter.ToInt64(b, 8))) return;
        int len = BitConverter.ToInt32(b, header), count = BitConverter.ToInt32(b, header + 4);
        for (int i = 0; i < count; i++)
        {
            int at = header + 8 + i * len;
            if (len < 3 || at + 3 > b.Length) return;
            int usage = b[at + 1] | b[at + 2] << 8; // byte 0 is the report ID
            Reported?.Invoke(usage);
        }
    }

    private static bool IsPad(nint device)
    {
        int n = 512;
        var name = new char[n];
        int got = GetRawInputDeviceInfo(device, 0x20000007, name, ref n);
        return got > 0 && new string(name, 0, got).Contains(PadDevice.HardwareId, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose() => _window.Dispose();

    [StructLayout(LayoutKind.Sequential)] private struct RawInputDevice { public ushort Page, Usage; public int Flags; public nint Target; }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterRawInputDevices(RawInputDevice[] d, int n, int size);
    [DllImport("user32.dll")] private static extern int GetRawInputData(nint h, int cmd, byte[]? data, ref int size, int header);
    [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", CharSet = CharSet.Unicode)] private static extern int GetRawInputDeviceInfo(nint h, int cmd, [Out] char[] data, ref int size);
}
