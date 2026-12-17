using System.IO;
using System.Threading.Channels;
using MacroPad;

/// <summary>Settings channel of firmware v105, as observed on the real pad.</summary>
internal sealed class SimulatedPad
{
    private readonly List<Pipe> _open = []; // each open handle gets every report, as on Windows

    private readonly byte[][] _tables = [.. Enumerable.Range(0, 6).Select(_ => new byte[112])];
    public int Profile;
    public byte[] Keys => _tables[Profile];
    public byte[] Light = [1, 0, 4, 4, 2, 0, 0, 7, 255, 255, 255];
    public bool Plugged = true, Mute, AbortWrites, Hang, IgnoreWrites, Chatty;
    public int Writes, LoseAck, Firmware = 105;
    public byte[]? Foreign; // an answer to someone else, sent before ours

    public SimulatedPad() { foreach (var t in _tables) Tests.Factory().CopyTo(t, 0); }
    public void Reset() { LoseAck = 0; Plugged = true; }
    public Stream Open() => Plugged ? new Pipe(this) : throw new PadException(PadError.NotFound, "unplugged");

    private void Say(params byte[] payload)
    {
        if (Mute) return;
        var r = new byte[65]; payload.CopyTo(r, 1);
        foreach (var p in _open) p.In.Writer.TryWrite(r);
    }

    private void Take(byte[] report)
    {
        if (report.Length != 65 || report[0] != 0 || report[1] != 6) throw new InvalidOperationException("bad frame");
        var b = report.AsSpan(2);
        int at = b[2] | b[3] << 8;
        // Length, layer and padding as the vendor's site sends them.
        bool good = b[0] switch
        {
            0x05 or 0x0A => b[1..].IndexOfAnyExcept((byte)0) < 0,
            0x08 => b[1] == 0x3A && at % 4 == 0 && at + 56 <= 112 && b[4..].IndexOfAnyExcept((byte)0) < 0,
            0x0B => b[1] == 11 && at == 0 && b[15..].IndexOfAnyExcept((byte)0) < 0,
            0x10 => b[1] == 7 && at % 4 == 0 && at < 76 && b[4] == 0 && b[5] == 0 && b[6] == 0 && b[11..].IndexOfAnyExcept((byte)0) < 0,
            _ => false,
        };
        if (!good) throw new InvalidOperationException("must not be sent: " + Convert.ToHexString(b[..16]));
        if (Foreign is { } f) { Foreign = null; Say(f); }
        if (Chatty) Say(0xAA, 0xFA, 1, 2);
        switch (b[0])
        {
            case 0x05: Say(0xAA, 5, 14, 0, 0, 1, 0, 0x81, 0xDC, (byte)Firmware, 0, 0, 1, 100, 0, 6, (byte)Profile, 1, 1); break;
            case 0x08: Say([0xAA, 7, 0x3A, b[2], b[3], 0, b[5], 0, .. Keys[at..(at + 56)]]); break;
            case 0x0A: Say([0xAA, 0x0A, 11, 0, 0, .. Light]); break;
            case 0x0B: Store(() => Light, b.Slice(4, 11).ToArray(), 0, 0x0B); break;
            case 0x10: Store(() => Keys, b.Slice(7, 4).ToArray(), at, 0x10); break;
            default: throw new InvalidOperationException($"command {b[0]:X2} must not be sent");
        }
    }

    private void Store(Func<byte[]> where, byte[] data, int at, byte command)
    {
        Writes++;
        if (!IgnoreWrites) data.CopyTo(where(), at);
        if (LoseAck == 0 || --LoseAck != 0) Say(0xAA, command);
    }

    private sealed class Pipe : Stream
    {
        private readonly SimulatedPad pad;
        public readonly Channel<byte[]> In = Channel.CreateUnbounded<byte[]>();
        public Pipe(SimulatedPad pad) { this.pad = pad; pad._open.Add(this); }
        protected override void Dispose(bool disposing) { pad._open.Remove(this); base.Dispose(disposing); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            var r = await In.Reader.ReadAsync(ct).ConfigureAwait(false);
            r.CopyTo(buffer);
            return r.Length;
        }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            if (pad.AbortWrites) throw new OperationCanceledException();
            if (pad.Hang) await Task.Delay(-1, ct).ConfigureAwait(false);
            pad.Take(buffer.ToArray());
        }
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
    }
}
