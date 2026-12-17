"""flash.py against a simulated bootloader. No device and no real firmware needed: python tests/test_flash.py"""
import contextlib, hashlib, io, os, random, sys, time
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'tools'))
import bootdump, flash
time.sleep = lambda *_: None

r = random.Random(1)
boot = r.randbytes(0x800) + flash.BOOTLOADER + r.randbytes(0x7FC)
old = boot + r.randbytes(0x380) + flash.MODEL + r.randbytes(0x6C7C)
new = b'\xff' * 0x1000 + r.randbytes(0x7000)
flash.VENDOR = {hashlib.sha256(new).hexdigest(): 'test image'}
want = boot + new[0x1000:]

class Sim(flash.Flasher):
    """After "begin write" every frame is data until the announced length has arrived."""
    code = 1167
    def __init__(s, mem, fault=None): s.m = bytearray(mem); s.q = []; s.exp = 0; s.buf = b''; s.fault = fault; s.frames = s.ended = s.sum = 0
    def say(s, *b): s.q.append(bytes(b).ljust(64, b'\0'))
    def get(s, ms=0):
        if s.fault == 'loseread' and s.ended and s.q: s.fault = None; s.q.pop(0)
        return s.q.pop(0) if s.q else None
    def _io(s, fn, b, ms):
        if s.fault == 'gone': raise OSError(s.code)
        f = b.raw[1:65]; assert b.raw[0] == 0 and len(b.raw) == 65
        if s.exp:
            s.frames += 1
            if s.fault == 'drop' and s.frames == 100: s.fault = None; return 65
            if s.fault == 'stall' and s.frames == 50: s.fault = None; return None
            s.buf += f
            if len(s.buf) >= s.exp: s.m[s.at:s.at + s.exp] = s.buf[:s.exp]; s.sum = sum(s.buf[:s.exp]) & 0xFFFF; s.exp = 0; s.buf = b''
            return 65
        assert f[:2] == b'\x55\xff', f[:8]
        c = f[2]
        if c == 1: s.say(0xAA, 0xFF, 1, 0x0A, 2)
        elif c == 3: s.say(0xAA, 0xFF, 3, 4); s.q += [bytes(s.m[i:i + 64]) for i in range(0, 0x8000, 64)]
        elif c == 2:
            s.at, s.exp = f[4] << 8 | f[5], f[6] << 8 | f[7]
            assert (s.at, s.exp) == (0x1000, 0x7000), 'must not touch the bootloader'
            s.say(0xAA, 0xFF, 2, 1, 1)
        elif c == 4: x = s.sum ^ (s.fault == 'sum'); s.say(0xAA, 0xFF, 4, 2, x >> 8, x & 255)
        elif c == 5:
            s.ended += 1
            if s.fault != 'noanswer': s.say(0xAA, 0xFF, 5, 1, 1)
            if s.fault in ('noanswer', 'restart'): s.fault = 'gone'
        else: raise AssertionError(c)
        return 65

def go(sim, image, backup=old, write=True):
    out = io.StringIO(); err = None
    with contextlib.redirect_stdout(out):
        try: flash.run(sim, image, backup, write)
        except (SystemExit, AssertionError) as e: err = str(e)
    return out.getvalue(), err

s = Sim(old); o, e = go(s, new, write=False); assert not e and 'check only' in o and bytes(s.m) == old
s = Sim(old); o, e = go(s, new); assert not e and 'DONE' in o and bytes(s.m) == want and s.ended == 1
s = Sim(want); o, e = go(s, old); assert not e and 'DONE' in o and bytes(s.m) == old                      # and back
for fault in ('drop', 'stall'):                                                                        # interrupted transfer
    s = Sim(old, fault); o, e = go(s, new); assert not e and 'failed' in o and bytes(s.m) == want, (fault, o, e)
for fault in ('noanswer', 'restart'):                                                                  # the pad restarts by itself
    for Sim.code in (1167, 995, 31):
        s = Sim(old, fault); o, e = go(s, new); assert not e and 'DONE' in o and 'failed' not in o and bytes(s.m) == want
s = Sim(old, 'loseread'); o, e = go(s, new); assert not e and s.ended == 1 and bytes(s.m) == want         # no second write
s = Sim(old); s.at, s.exp, s.buf = 0x1000, 0x7000, b'x' * 6400                                          # killed half way earlier
o, e = go(s, new); assert not e and bytes(s.m) == want
s = Sim(old, 'sum'); o, e = go(s, new); assert 'NOT WRITTEN' in e and bytes(s.m)[:0x1000] == boot
s = Sim(b'\0' + old[1:]); o, e = go(s, new); assert 'not the pad' in e and not s.ended                    # another pad's backup
s = Sim(old); o, e = go(s, new[:-1] + bytes([new[-1] ^ 1])); assert 'unknown image' in e and not s.ended
for bad in (old[:-1], b'\xff' * 0x1000 + old[0x1000:], boot + b'\0' * 0x7000):
    s = Sim(old); o, e = go(s, new, bad); assert 'backup' in e and not s.ended
print('flash.py: all passed')
