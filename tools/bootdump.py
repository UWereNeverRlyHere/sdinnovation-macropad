"""Reads the pad's whole 32 KB flash through its bootloader (USB 5566:0009). Never writes.
Bootloader: hold the two keys of the LEFT column's ends (top left and bottom left, knob at the top) while plugging in.
Leave it by replugging without holding keys.
  python bootdump.py <output.bin> [minutes to wait]
"""
import ctypes as C, hashlib, os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pad
from pad import k, hid, W

CONNECT, READ = bytes([0x55, 0xFF, 1, 0]), bytes([0x55, 0xFF, 3, 4, 0x00, 0x00, 0x80, 0x00])
pad.MATCH = ('vid_5566&pid_0009',)

class Boot(pad.Pad):
    def __init__(s, path):
        s.f = k.CreateFileW(path, 0xC0000000, 3, None, 3, 0x40000000, None)
        assert s.f != C.c_void_p(-1).value, ('open', C.get_last_error())
        a = pad.ATTR(); a.s = C.sizeof(a); hid.HidD_GetAttributes(C.c_void_p(s.f), C.byref(a))
        assert (a.vid, a.pid) == (0x5566, 9)
        hid.HidD_SetNumInputBuffers(C.c_void_p(s.f), 512)
        s.ev = k.CreateEventW(None, True, False, None)
    def get(s, ms=2000):
        b = C.create_string_buffer(65); n = s._io(k.ReadFile, b, ms)
        return None if n is None else b.raw[1:n]
    def ask(s, cmd):
        assert cmd in (CONNECT, READ), 'read only'
        while s.get(50): pass
        b = C.create_string_buffer(b'\0' + cmd.ljust(64, b'\0'), 65)
        assert s._io(k.WriteFile, b, 1000) == 65
        r = s.get()
        assert r and r[:3] == bytes([0xAA, 0xFF, cmd[2]]), ('answer', r and r.hex(' '))
        return r
    def dump(s):
        print('read header:', s.ask(READ)[:16].hex(' '))
        d = b''
        while len(d) < 0x8000:
            r = s.get()
            assert r, f'stopped at {len(d)} bytes'
            d += r
        return d[:0x8000]

if __name__ == '__main__':
    out, minutes = sys.argv[1], float(sys.argv[2]) if len(sys.argv) > 2 else 10
    assert not os.path.exists(out), 'output exists'
    print('waiting for the bootloader...', flush=True)
    end = time.time() + minutes * 60
    while not (p := pad.paths()):
        if time.time() > end: sys.exit('not seen')
        time.sleep(.5)
    assert len(p) == 1, p
    time.sleep(1)
    b = Boot(p[0]); print('found', p[0])
    print('connect:', b.ask(CONNECT)[:16].hex(' '))
    d1 = b.dump(); d2 = b.dump()
    print('two reads equal:', d1 == d2)
    if d1 != d2: sys.exit('reads differ, nothing saved')
    open(out, 'wb').write(d1)
    print('saved', out, hashlib.sha256(d1).hexdigest())
