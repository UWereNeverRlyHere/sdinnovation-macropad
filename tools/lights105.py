"""Steps through v105 lighting while you watch the pad; puts the original lighting back at the end.
Windows console may not show Cyrillic from a pipe, so texts are plain English."""
import os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from v105 import V105
p = V105(); old = p.light(); cols = p.ask(0x13, 0x3A, 0, 0)[8:8 + 18]
RED, GREEN, BLUE, PURPLE = 0, 85, 170, 200
S = [  # name, mode, brightness, speed, colour flag, h, s, v
    ('solid RED', 1, 4, 2, 1, RED, 255, 255), ('solid BLUE', 1, 4, 2, 1, BLUE, 255, 255),
    ('solid BLUE, brightness 1', 1, 1, 2, 1, BLUE, 255, 255), ('solid BLUE, dimmed through V', 1, 4, 2, 1, BLUE, 255, 60),
    ('breathing GREEN, speed 0', 2, 4, 0, 1, GREEN, 255, 255), ('breathing GREEN, speed 4', 2, 4, 4, 1, GREEN, 255, 255),
    ('breathing GREEN, speed 4, V 60', 2, 4, 4, 1, GREEN, 255, 60),
    ('solid, palette', 1, 4, 2, 0, 0, 255, 255), ('breathing, palette', 2, 4, 2, 0, 0, 255, 255),
    ('tide, palette (default)', 4, 4, 2, 0, 0, 255, 255),
    ('PRESS KEYS: lit on press, PURPLE', 3, 4, 2, 1, PURPLE, 255, 255), ('PRESS KEYS: lit on press, palette', 3, 4, 2, 0, 0, 255, 255)]
try:
    for i, (name, mode, br, sp, flag, h, s, v) in enumerate(S, 1):
        p.set_light(1, mode, br, sp, 0, flag, h, s, v)
        input(f'{i:2}/14 {name:36} Enter ')
    for n, c in enumerate([(255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 0), (0, 255, 255), (255, 0, 255)]): p.ask(0x14, 3, n * 3, 0, 0, 0, 0, *c)
    p.set_light(1, 5, 4, 2, 0, 0, 0, 255, 255)
    input('13/14 six different colours               Enter ')
    print('14/14 one key fades from the PC, 5 seconds')
    for t in range(40): p.ask(0x14, 3, 0, 0, 0, 0, 0, 255 - t * 6, 0, t * 6)
    input('      was it smooth?                      Enter ')
finally:
    for n in range(6): p.ask(0x14, 3, n * 3, 0, 0, 0, 0, *cols[n * 3:n * 3 + 3])
    p.ask(0x0B, 11, 0, 0, *old)
    print('restored:', p.light() == old)
