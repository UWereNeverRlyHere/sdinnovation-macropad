"""v105 settings channel: interface 2, usage FF00:0002, 64-byte reports without ID. Frames start with 06; answers with AA."""
import ctypes as C, os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pad
from pad import k, hid

class V105(pad.Pad):
    OK = {0x05, 0x08, 0x0A, 0x0B, 0x10, 0x13, 0x14, 0xFB}   # never 0F (reset), 55, 5A (updater)
    def __init__(s):
        pad.MATCH = ('vid_6d80&pid_dc81&mi_02',); p = pad.paths(); assert len(p) == 1, p
        s.f = k.CreateFileW(p[0], 0xC0000000, 3, None, 3, 0x40000000, None); assert s.f != C.c_void_p(-1).value, C.get_last_error()
        s.ev = k.CreateEventW(None, True, False, None)
    def get(s, ms=1500):
        b = C.create_string_buffer(65); n = s._io(k.ReadFile, b, ms); return None if n is None else b.raw[1:n]
    def ask(s, *c):
        assert c[0] in s.OK
        while s.get(20): pass
        b = C.create_string_buffer(bytes([0, 6, *c]).ljust(65, b'\0'), 65); assert s._io(k.WriteFile, b, 1000) == 65
        while True:
            r = s.get(); assert r, 'no answer'
            if r[0] == 0xAA and r[1] == (7 if c[0] == 8 else c[0]): return r
    def keys(s, layer=0, n=19):
        d = b''
        while len(d) < n * 4: d += s.ask(8, 0x3A, len(d) & 255, len(d) >> 8, 0, layer)[8:64]
        return [d[i * 4:i * 4 + 4] for i in range(n)]
    def light(s): return s.ask(0x0A)[5:16]
    def set_light(s, type_, mode, bright, speed, direction, flag, h, sat, v): return s.ask(0x0B, 11, 0, 0, type_, 0, mode, bright, speed, direction, flag, 0, h, sat, v)

if __name__ == '__main__':
    p = V105(); i = p.ask(5); d = i[5:]
    print('info:', i[:24].hex(' ')); print('firmware', d[4] | d[5] << 8, ' pid %04x' % (d[2] | d[3] << 8), ' profiles', d[10], ' active', d[11], ' layers', d[12])
    for n, e in enumerate(p.keys()): print(n, e.hex(' '), end='   ' if n % 4 != 3 else '\n')
    print('\nlight:', p.light().hex(' ')); print('colours:', p.ask(0x13, 0x3A, 0, 0)[8:8 + 57].hex(' '))
