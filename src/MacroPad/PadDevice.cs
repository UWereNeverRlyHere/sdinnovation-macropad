using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MacroPad;

public enum PadError { NotFound, OtherFirmware, NoAnswer, UnexpectedData, Changed, VerifyFailed }

public sealed class PadException(PadError error, string detail) : Exception(detail)
{
    public PadError Error { get; } = error;
}

/// <param name="Keys">Key table, 4 bytes per entry: see <see cref="Control.Entry"/>.</param>
/// <param name="Light">Lighting block, 11 bytes: see <see cref="MacroPad.Light"/>.</param>
/// <param name="Profile">Active profile, 0-5. The pad keeps a key table for each and shows only the active one.</param>
public sealed record PadState(byte[] Keys, byte[] Light, int Profile = 0);

/// <summary>
/// Settings channel of the SDINNOVATION 6D80:DC81 pad with the vendor's firmware v104 or later:
/// interface 2, vendor collection FF00:0002, 64-byte reports without ID. A request is 06, command, arguments;
/// the answer starts with AA and the command. Every request must be answered before the next one is sent.
/// Every write goes to the pad's flash, which wears out: write only what has changed, never animate.
/// Commands 55 and 5A (firmware update) and 0F (reset) must never be sent here.
/// </summary>
public static class PadDevice
{
    public const string HardwareId = "vid_6d80&pid_dc81";
    private const string ChannelId = HardwareId + "&mi_02";
    private const int ReportSize = 65, MinFirmware = 104;
    public const int Entries = 19, KeysSize = Entries * 4, LightSize = 11;

    private const byte CmdInfo = 0x05, CmdReadKeys = 0x08, CmdReadLight = 0x0A, CmdWriteLight = 0x0B, CmdWriteKey = 0x10;

    // Replaced by tests with a simulated pad.
    internal static Func<Stream> Connect = Open;
    /// <summary>Null: Windows gave no answer, which says nothing about the pad.</summary>
    internal static Func<bool?> Present = () => DevicePaths() is { } all ? Find(all, HardwareId) != null : null;

    private static readonly object Gate = new();
    private static volatile bool _present;

    public static bool IsConnected() => Present() is { } now ? _present = now : _present;

    /// <summary>Waits for a running transfer, so that exiting does not cut a write in half.</summary>
    public static void WaitIdle() { if (Monitor.TryEnter(Gate, 15000)) Monitor.Exit(Gate); }

    public static PadState Read()
    {
        lock (Gate)
        {
            using var s = Start(out int profile);
            return new(ReadKeys(s), ReadLight(s), profile);
        }
    }

    /// <summary>Writes what differs from the pad's contents and reads it back. Returns the number of writes to flash.</summary>
    /// <param name="seen">What the new values were made from. If the pad holds anything else, such as changes made
    /// on the vendor's site, nothing is written and <see cref="PadError.Changed"/> is thrown.</param>
    /// <param name="light">Null: leave the lighting alone.</param>
    public static int Write(PadState seen, byte[] keys, byte[]? light)
    {
        if (keys.Length != KeysSize || light is { Length: not LightSize }) throw new ArgumentException("Wrong size.");
        lock (Gate)
        {
            using var s = Start(out int profile);
            int writes = 0;
            var now = ReadKeys(s);
            var nowLight = ReadLight(s);
            // An entry that already has the new value is what an interrupted write has left.
            bool known = profile == seen.Profile && (light == null || SameLight(nowLight, seen.Light) || SameLight(nowLight, light));
            for (int i = 0; i < KeysSize; i += 4)
                known &= now.AsSpan(i, 4).SequenceEqual(seen.Keys.AsSpan(i, 4)) || now.AsSpan(i, 4).SequenceEqual(keys.AsSpan(i, 4));
            if (!known) throw new PadException(PadError.Changed, "The pad was changed by something else; nothing was written.");
            try
            {
                for (int i = 0; i < KeysSize; i += 4)
                {
                    if (now.AsSpan(i, 4).SequenceEqual(keys.AsSpan(i, 4))) continue;
                    writes++;
                    Ask(s, CmdWriteKey, 7, (byte)i, 0, 0, 0, 0, keys[i], keys[i + 1], keys[i + 2], keys[i + 3]);
                }
                if (light != null && !SameLight(light, nowLight))
                {
                    writes++;
                    Ask(s, [CmdWriteLight, LightSize, 0, 0, .. light]);
                }
                if (writes == 0) return 0;
                if (!ReadKeys(s).AsSpan().SequenceEqual(keys)) throw new PadException(PadError.VerifyFailed, "The key table does not match what was written.");
                if (light != null && !SameLight(ReadLight(s), light)) throw new PadException(PadError.VerifyFailed, "The lighting does not match what was written.");
                return writes;
            }
            catch (PadException e) when (writes > 0 && e.Error != PadError.VerifyFailed) { throw new PadException(PadError.VerifyFailed, e.Message); }
        }
    }

    /// <summary>Byte 7 is an index into the pad's own palette, which the pad sets by itself.</summary>
    private static bool SameLight(byte[] a, byte[] b) => a.AsSpan(0, 7).SequenceEqual(b.AsSpan(0, 7)) && a.AsSpan(8).SequenceEqual(b.AsSpan(8));

    private static Stream Start(out int profile)
    {
        var s = Connect();
        try
        {
            var info = Ask(s, CmdInfo).AsSpan(5);
            int pid = info[2] | info[3] << 8, firmware = info[4] | info[5] << 8;
            if (pid != 0xDC81 || firmware < MinFirmware) throw new PadException(PadError.OtherFirmware, $"Device {pid:X4}, firmware {firmware}.");
            profile = info[11];
            return s;
        }
        catch { s.Dispose(); throw; }
    }

    private static byte[] ReadKeys(Stream s)
    {
        var keys = new byte[KeysSize];
        for (int at = 0; at < KeysSize; at += 56)
            Ask(s, CmdReadKeys, 0x3A, (byte)at, 0, 0, 0).AsSpan(8, Math.Min(56, KeysSize - at)).CopyTo(keys.AsSpan(at));
        return keys;
    }

    private static byte[] ReadLight(Stream s)
    {
        var r = Ask(s, CmdReadLight);
        if (r[2] != LightSize) throw new PadException(PadError.UnexpectedData, "Lighting block of " + r[2] + " bytes.");
        return r.AsSpan(5, LightSize).ToArray();
    }

    /// <summary>Windows hands every report to everyone who has the pad open, so answers to others arrive here too.</summary>
    private static byte[] Ask(Stream s, params byte[] request)
    {
        while (TryReceive(s, 5) != null) { }
        var report = new byte[ReportSize];
        report[1] = 6;
        request.CopyTo(report, 2);
        using (var cts = new CancellationTokenSource(2000))
        {
            try { s.WriteAsync(report, cts.Token).AsTask().GetAwaiter().GetResult(); }
            catch (Exception e) when (IsTransfer(e)) { throw new PadException(PadError.NoAnswer, e.Message); }
        }
        byte answer = request[0] == CmdReadKeys ? (byte)7 : request[0];
        // The pad also reports by itself (AA FA) when the lighting changes.
        for (int i = 0; i < 20; i++)
        {
            var r = TryReceive(s, 1500) ?? throw new PadException(PadError.NoAnswer, $"No answer to {request[0]:X2}.");
            if (r[0] == 0xAA && r[1] == answer && (request[0] != CmdReadKeys || r[2] == request[1] && r[3] == request[2])) return r;
        }
        throw new PadException(PadError.UnexpectedData, $"No answer to {request[0]:X2} among other reports.");
    }

    private static byte[]? TryReceive(Stream s, int ms)
    {
        var report = new byte[ReportSize];
        using var cts = new CancellationTokenSource(ms);
        try
        {
            int n = s.ReadAsync(report, cts.Token).AsTask().GetAwaiter().GetResult();
            if (n != ReportSize) throw new PadException(PadError.UnexpectedData, $"Report of {n} bytes.");
            return report[1..];
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { return null; }
        catch (Exception e) when (IsTransfer(e)) { throw new PadException(PadError.NoAnswer, e.Message); }
    }

    /// <summary>What an unplugged or stuck device turns into: aborted I/O arrives as a cancellation.</summary>
    private static bool IsTransfer(Exception e) => e is IOException or OperationCanceledException or UnauthorizedAccessException or ObjectDisposedException;

    private static Stream Open()
    {
        var all = DevicePaths() ?? throw new PadException(PadError.NoAnswer, "Windows did not list the HID devices.");
        var path = Find(all, ChannelId)
            ?? throw new PadException(Find(all, HardwareId) == null ? PadError.NotFound : PadError.OtherFirmware, "Settings channel not found.");
        var h = CreateFile(path, 0xC0000000, 3, 0, 3, 0x40000000, 0);
        if (h.IsInvalid) throw new PadException(PadError.NotFound, "Cannot open the pad, error " + Marshal.GetLastPInvokeError());
        if (!HidD_GetPreparsedData(h, out var pp)) { h.Dispose(); throw new PadException(PadError.NotFound, "No HID data."); }
        var caps = new ushort[32]; // HIDP_CAPS: usage, page, input, output, feature lengths, ...
        HidP_GetCaps(pp, caps);
        HidD_FreePreparsedData(pp);
        if (caps[0] != 2 || caps[1] != 0xFF00 || caps[2] != ReportSize || caps[3] != ReportSize)
        {
            h.Dispose();
            throw new PadException(PadError.OtherFirmware, $"Channel is {caps[1]:X4}:{caps[0]:X4}, {caps[2]}/{caps[3]} bytes.");
        }
        try { return new FileStream(h, FileAccess.ReadWrite, 0, true); }
        catch (Exception e) when (IsTransfer(e)) { h.Dispose(); throw new PadException(PadError.NoAnswer, e.Message); }
    }

    private static string? Find(string[] paths, string id) => paths.FirstOrDefault(p => p.Contains(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>All HID devices present, or null if Windows does not say. The list may grow between the two calls.</summary>
    private static string[]? DevicePaths()
    {
        HidD_GetHidGuid(out var guid);
        for (int i = 0; i < 10; i++)
        {
            if (CM_Get_Device_Interface_List_Size(out int len, ref guid, 0, 0) != 0) return null;
            var buf = new char[Math.Max(len, 2)];
            int result = CM_Get_Device_Interface_List(ref guid, 0, buf, buf.Length, 0);
            if (result == 0) return new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (result != 0x1A) return null; // CR_BUFFER_SMALL
        }
        return null;
    }

    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_GetPreparsedData(SafeFileHandle h, out nint pp);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_FreePreparsedData(nint pp);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(nint pp, [Out] ushort[] caps);
    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_List_SizeW")] private static extern int CM_Get_Device_Interface_List_Size(out int len, ref Guid g, nint id, int flags);
    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_ListW", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_Interface_List(ref Guid g, nint id, [Out] char[] buf, int len, int flags);
    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFile(string n, uint access, int share, nint sec, int disp, uint flags, nint tmpl);
}
