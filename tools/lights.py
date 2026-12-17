"""Lighting block of the factory firmware: 10 bytes, command 03 reads, 83 writes.
  python lights.py check   write the block that is already there, confirm nothing else changes
  python lights.py show    step through the settings while you watch the pad; restores the block at the end
Result on this pad (2026-12-16): every value is stored, none changes colour or effect; bytes 4-9 cannot be
changed, and byte 3, once set to 1, does not go back to 0 (no visible difference).
"""
import ctypes as C, os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from pad import Pad, k
from wide import wide

p = Pad()
def get():
    r = p.query(3)
    assert len(r) == 1 and r[0][1] == 3 and r[0][3] == 10, r
    return r[0][4:14]
def put(b):
    assert len(b) == 10
    while p.read(30): pass
    x = C.create_string_buffer(bytes([2, 0x83, 0, 10, *b]).ljust(32, b'\0'), 32)
    assert p._io(k.WriteFile, x, 1000) == 32
    return p.read(1000)

old = get()
print('lighting block:', old.hex(' '))
if sys.argv[1:] == ['check']:
    before = wide(p)
    print('answer:', (a := put(old)) and a.hex(' '))
    time.sleep(.3)
    print('block same:', get() == old, ' memory same:', wide(p) == before)
elif sys.argv[1:] == ['show']:
    def v(**c):
        b = bytearray(old)
        for i, x in c.items(): b[int(i[1:])] = x
        return bytes(b)
    steps = [('brightness 0', v(b1=0)), ('brightness 4', v(b1=4))]
    steps += [(f'effect {e}', v(b0=e, b1=4)) for e in (0, 1, 2, 3, 5, 6, 7, 8)]
    steps += [('effect 4, speed 4', v(b1=4, b2=4)), ('effect 4, third byte 1', v(b1=4, b3=1)),
              ('effect 1, colour red', bytes([1, 4, 2, 0, 255, 0, 0, 255, 0, 0]))]
    try:
        for i, (name, b) in enumerate(steps, 1):
            put(b); time.sleep(.2); now = get()
            input(f'{i:2}/{len(steps)} {name:26} {"stored" if now == b else "stored as " + now.hex(" ")}   watch the pad, press a pad key too, then Enter ')
    finally:
        put(old); time.sleep(.2)
        print('restored:', get() == old)
