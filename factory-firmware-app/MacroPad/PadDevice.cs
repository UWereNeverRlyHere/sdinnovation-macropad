using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace MacroPad;

public enum PadError { NotFound, OtherFirmware, NoAnswer, UnexpectedData, WriteInterrupted, VerifyFailed, PageDamaged }

public sealed class PadException(PadError error, string detail) : Exception(detail)
{
    public PadError Error { get; } = error;
}

/// <summary>
/// Settings channel of the SDINNOVATION 6D80:DC81 pad on its factory firmware:
/// interface 0, vendor collection FF00:0001, report ID 2, 31 data bytes each way.
/// The key table shares a flash page with firmware code, so only whole tables of exactly
/// <see cref="TableSize"/> bytes are written, and the page is read back and compared every time.
/// Commands 55 and 5A (firmware update) must never be sent here.
/// </summary>
public static class PadDevice
{
    public const string HardwareId = "vid_6d80&pid_dc81";
    private const string ChannelId = HardwareId + "&mi_00&col02";
    private const int ReportSize = 32, PageSize = 0x200, TableOffset = 0x180;
    public const int TableSize = 72; // 15 keys + 3 dials x 3 actions, 3 bytes each

    private const byte CmdReadPage = 0x04, CmdWriteTable = 0x82;

    /// <summary>SHA-256 of the factory settings page with the key table zeroed: tells this firmware even if its table is damaged.</summary>
    private const string KnownPage = "6DF55517024706C360AD1541DA18F0854B8E6CD089CF438698184814413C09CA";

    // Replaced by tests with a simulated pad.
    internal static Func<Stream> Connect = Open;
    /// <summary>Null: Windows gave no answer, which says nothing about the pad.</summary>
    internal static Func<bool?> Present = () => DevicePaths() is { } all ? Find(all, HardwareId) != null : null;

    private static readonly object Gate = new();
    private static volatile bool _replugNeeded; // the pad may be taking everything we send as table data
    private static volatile bool _present;
    private static volatile byte[]? _expected;  // what the page should hold after a write that was not confirmed

    /// <summary>Call on every device change: seeing the pad absent is what clears an interrupted write.</summary>
    public static bool IsConnected()
    {
        if (Present() is not { } now) return _present;
        _present = now;
        if (now) return true;
        _replugNeeded = false;
        _expected = null;
        return false;
    }

    /// <summary>Waits for a running transfer, so that exiting does not cut a write in half.</summary>
    public static void WaitIdle() { if (Monitor.TryEnter(Gate, 15000)) Monitor.Exit(Gate); }

    /// <summary>The table as stored, possibly with damaged entries: see <see cref="Repaired"/>.</summary>
    public static byte[] ReadTable()
    {
        lock (Gate)
        {
            using var s = Start();
            return ReadPage(s).AsSpan(TableOffset, TableSize).ToArray();
        }
    }

    /// <summary>Writes the table if it differs from what the pad holds. Returns true if flash was written.</summary>
    public static bool WriteTable(byte[] table)
    {
        CheckTable(table);
        lock (Gate)
        {
            using var s = Start();
            var before = ReadPage(s);
            if (!before.AsSpan().SequenceEqual(ReadPage(s)))
                throw new PadException(PadError.UnexpectedData, "Two reads of the settings page differ; nothing was written.");
            if (_expected is { } e && !SameOutsideTable(before, e)) throw Damaged();
            if (before.AsSpan(TableOffset, TableSize).SequenceEqual(table)) { _expected = null; return false; }

            var expected = (byte[])before.Clone();
            table.CopyTo(expected, TableOffset);
            SendTable(s, table);

            _expected = expected;
            Thread.Sleep(200);
            byte[] after;
            try { after = ReadPage(s); }
            catch (PadException x) when (x.Error != PadError.WriteInterrupted) { throw new PadException(PadError.VerifyFailed, x.Message); }
            if (!SameOutsideTable(after, expected)) throw Damaged();
            if (!after.AsSpan().SequenceEqual(expected))
                throw new PadException(PadError.VerifyFailed, "The key table does not match what was written.");
            _expected = null;
            return true;
        }
    }

    private static void SendTable(Stream s, byte[] table)
    {
        // From here the pad treats every frame as data until the announced length has arrived.
        Drain(s);
        try
        {
            Send(s, [CmdWriteTable, 0, 4, 0, 0, TableSize >> 8, TableSize & 0xFF]);
            ExpectAck(s);
            for (int i = 0; i < TableSize; i += ReportSize - 1)
            {
                Send(s, table.AsSpan(i, Math.Min(ReportSize - 1, TableSize - i)));
                ExpectAck(s);
            }
        }
        catch (Exception e) { throw Interrupted(e.Message); }
    }

    private static Stream Start()
    {
        if (_replugNeeded) throw Interrupted("A write was interrupted and the pad has not been unplugged since.");
        return Connect();
    }

    /// <summary>The pad may still be waiting for table data and would store our next command as such. Only a replug clears that.</summary>
    private static PadException Interrupted(string detail)
    {
        _replugNeeded = true;
        return new(PadError.WriteInterrupted, detail);
    }

    private static PadException Damaged() => new(PadError.PageDamaged, "Bytes outside the key table have changed.");

    private static bool SameOutsideTable(byte[] a, byte[] b) =>
        a.AsSpan(0, TableOffset).SequenceEqual(b.AsSpan(0, TableOffset)) &&
        a.AsSpan(TableOffset + TableSize).SequenceEqual(b.AsSpan(TableOffset + TableSize));

    private static bool IsKnownPage(byte[] page)
    {
        var p = (byte[])page.Clone();
        p.AsSpan(TableOffset, TableSize).Clear();
        return Convert.ToHexString(SHA256.HashData(p)) == KnownPage;
    }

    private static bool ValidEntry(byte type) => type is >= 1 and <= 5;

    /// <summary>A copy in which entries of unknown type are replaced with their factory values.</summary>
    public static byte[] Repaired(byte[] table)
    {
        var t = (byte[])table.Clone();
        for (int slot = 0; slot * 3 < t.Length; slot++)
        {
            if (ValidEntry(t[slot * 3])) continue;
            byte[] factory = slot < 15 ? [2, 1, 4] : [3, (byte)(((slot - 15) % 3) switch { 0 => 0xE2, 1 => 0xE9, _ => 0xEA }), 0];
            factory.CopyTo(t, slot * 3);
        }
        return t;
    }

    public static void CheckTable(ReadOnlySpan<byte> table)
    {
        if (table.Length != TableSize) throw new PadException(PadError.UnexpectedData, $"Table is {table.Length} bytes.");
        for (int i = 0; i < table.Length; i += 3)
            if (!ValidEntry(table[i]))
                throw new PadException(PadError.UnexpectedData, $"Entry {i / 3} has unknown type {table[i]:X2}.");
    }

    private static byte[] ReadPage(Stream s)
    {
        Drain(s);
        Send(s, [CmdReadPage, 0, 4, 0, 0, PageSize >> 8, PageSize & 0xFF]);
        var head = Receive(s, 1000);
        if (head[0] == CmdWriteTable) throw Interrupted("The pad took a read command as table data.");
        if (head[0] != CmdReadPage || (head[5] << 8 | head[6]) != PageSize)
            throw new PadException(PadError.UnexpectedData, "Unexpected answer to a read: " + Convert.ToHexString(head));
        var page = new byte[PageSize];
        for (int at = 0; at < PageSize;)
        {
            var part = Receive(s, 1000);
            int n = Math.Min(part.Length, PageSize - at);
            part.AsSpan(0, n).CopyTo(page.AsSpan(at));
            at += n;
        }
        // A damaged table is accepted only in a page that is otherwise known, so that it can be repaired.
        if (!IsKnownPage(page)) CheckTable(page.AsSpan(TableOffset, TableSize));
        return page;
    }

    private static void ExpectAck(Stream s)
    {
        var r = Receive(s, 1500);
        if (r[0] != CmdWriteTable || r[2] != 1 || r[3] != 1)
            throw new PadException(PadError.UnexpectedData, "Write was not acknowledged: " + Convert.ToHexString(r));
    }

    private static void Send(Stream s, ReadOnlySpan<byte> payload)
    {
        var report = new byte[ReportSize];
        report[0] = 2;
        payload.CopyTo(report.AsSpan(1));
        using var cts = new CancellationTokenSource(2000);
        try { s.WriteAsync(report, cts.Token).AsTask().GetAwaiter().GetResult(); }
        catch (Exception e) when (IsTransfer(e)) { throw new PadException(PadError.NoAnswer, e.Message); }
    }

    /// <summary>What an unplugged or stuck device turns into: aborted I/O arrives as a cancellation.</summary>
    private static bool IsTransfer(Exception e) => e is IOException or OperationCanceledException or UnauthorizedAccessException or ObjectDisposedException;

    private static byte[] Receive(Stream s, int ms) =>
        TryReceive(s, ms) ?? throw new PadException(PadError.NoAnswer, "The pad did not answer.");

    private static byte[]? TryReceive(Stream s, int ms)
    {
        var report = new byte[ReportSize];
        using var cts = new CancellationTokenSource(ms);
        try
        {
            int n = s.ReadAsync(report, cts.Token).AsTask().GetAwaiter().GetResult();
            if (n != ReportSize || report[0] != 2)
                throw new PadException(PadError.UnexpectedData, $"Report of {n} bytes.");
            return report[1..];
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { return null; }
        catch (Exception e) when (IsTransfer(e)) { throw new PadException(PadError.NoAnswer, e.Message); }
    }

    private static void Drain(Stream s) { while (TryReceive(s, 30) != null) { } }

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
        if (caps[0] != 1 || caps[1] != 0xFF00 || caps[2] != ReportSize || caps[3] != ReportSize)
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
