"""Writes the application area (0x1000-0x7FFF) of the pad through its bootloader, as the vendor's site does.
The bootloader itself (0x0000-0x0FFF) is never written. AT YOUR OWN RISK: see docs/firmware.md first.

  python flash.py <image.bin> --backup <dump.bin>          checks everything, writes nothing
  python flash.py <image.bin> --backup <dump.bin> --write  checks, writes, compares the whole memory

<dump.bin> is the full dump of THIS pad made with bootdump.py. Accepted images: the vendor's v105 for 6D80:DC81,
or the dump itself, to go back.
If it fails: run it again, best without unplugging. If the pad does not answer any more, or after any replug, enter the
bootloader with the same two keys (see bootdump.py) and run it again. The bootloader is never written, so it stays reachable.
"""
import ctypes as C, hashlib, os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bootdump, pad
from pad import k

VENDOR = {'2dfbd25aee719b13136d3bb3986778d089d8857f32627f5aa7813d1140bca991': 'vendor v105 for 6D80:DC81'}
APP, SIZE = 0x1000, 0x8000
MODEL = bytes([0x80, 0x6D, 0x81, 0xDC])       # 6D80:DC81 as in a USB device descriptor
BOOTLOADER = bytes([0x66, 0x55, 0x09, 0x00])  # 5566:0009

def check_backup(dump):
    assert len(dump) == SIZE, 'the backup is not 32768 bytes'
    assert BOOTLOADER in dump[:APP], 'the backup has no bootloader in it: it is not a full dump of a pad'
    assert MODEL in dump[APP:], 'the backup is not from a 6D80:DC81 pad'

class Flasher(bootdump.Boot):
    def put(s, frame):
        assert len(frame) == 64
        b = C.create_string_buffer(b'\0' + frame, 65)
        n = s._io(k.WriteFile, b, 2000)
        if n != 65: raise IOError(f'frame not accepted ({n})')
    def cmd(s, *c, ms=5000):
        while s.get(30): pass
        s.put(bytes([0x55, 0xFF, *c]).ljust(64, b'\0'))
        r = s.get(ms)
        if not r or r[:3] != bytes([0xAA, 0xFF, c[0]]): raise IOError(f'answer to {c[0]}: {r and r[:8].hex(" ")}')
        return r
    def sync(s):
        """A bootloader left in the middle of the data takes everything as data, so repeat CONNECT until it answers."""
        for i in range((SIZE - APP) // 64 + 2):
            while s.get(1): pass
            s.put(bootdump.CONNECT.ljust(64, b'\0'))
            r = s.get(500 if i == 0 else 60)
            if r and r[:3] == b'\xaa\xff\x01': return
        raise IOError('the bootloader does not answer. Replug holding the two keys and run again')
    def write_app(s, data):
        """Returns True once the bootloader has confirmed the checksum."""
        assert len(data) == SIZE - APP
        s.sync()
        r = s.cmd(2, 4, APP >> 8, APP & 255, len(data) >> 8, len(data) & 255)
        if r[3:5] != b'\x01\x01': raise IOError('write refused: ' + r[:8].hex(' '))
        for i in range(0, len(data), 64):
            s.put(data[i:i + 64]); time.sleep(.003)
        time.sleep(.5)
        r = s.cmd(4, 0); got, want = r[4] << 8 | r[5], sum(data) & 0xFFFF
        if got != want: raise IOError(f'checksum {got:04x}, expected {want:04x}')
        try: s.cmd(5, 1, 1)
        except IOError: pass  # the pad may restart before it answers; everything is written by now

def read_back(b):
    """The whole memory, or None if the pad has restarted or does not answer any more."""
    for _ in range(3):
        try:
            b.sync(); return b.dump()
        except (IOError, AssertionError): time.sleep(1)

def run(b, image, backup, write):
    check_backup(backup)
    name = VENDOR.get(hashlib.sha256(image).hexdigest()) or ('your own backup' if image == backup else None)
    assert name and len(image) == SIZE, 'unknown image: only the vendor v105 for this model or your own backup is accepted'
    print('image:', name)
    check = ('Replug without holding any key, then check it with ' +
             ('"python hidinfo.py vid_6d80": the settings channel should be as it was before.' if image == backup else '"python v105.py".'))
    b.sync()
    now = b.dump(); assert now == b.dump(), 'two reads differ'
    assert now[:APP] == backup[:APP], 'this is not the pad the backup was taken from'
    print('bootloader matches the backup; application bytes to change:', sum(x != y for x, y in zip(now[APP:], image[APP:])))
    if not write: return print('check only, nothing written')
    for attempt in (1, 2, 3):
        try:
            print(f'writing, attempt {attempt}. Do not unplug...', flush=True)
            b.write_app(image[APP:])
        except (IOError, AssertionError) as e: print('  failed:', e, flush=True); time.sleep(1); continue
        after = read_back(b)
        if after is None: return print('DONE: the checksum was accepted and the pad has left the bootloader.', check)
        if after[:APP] != backup[:APP]: sys.exit('BOOTLOADER AREA CHANGED. Do not unplug.')
        bad = sum(x != y for x, y in zip(after[APP:], image[APP:]))
        if not bad: return print('DONE: all 32 KB read back and match.', check)
        print(f'  failed: {bad} bytes differ after writing', flush=True)
    sys.exit('NOT WRITTEN CORRECTLY. Run again; if there is no answer, replug holding the two keys and run again.')

if __name__ == '__main__':
    args = sys.argv[1:]
    if len(args) < 3 or args[1] != '--backup': sys.exit(__doc__)
    image, backup = open(args[0], 'rb').read(), open(args[2], 'rb').read()
    p = pad.paths(); assert len(p) == 1, ('exactly one pad must be in bootloader mode, found', p)
    run(Flasher(p[0]), image, backup, '--write' in args[3:])
