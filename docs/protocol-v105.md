# Protocol of firmware v104 and later

Facts marked **[checked]** were seen on the one pad used for this project, which runs v105. **[reference]** means they come
from [sd-macro-pad](https://github.com/rickskelton/sd-macro-pad/blob/main/docs/TECHNICAL_REFERENCE.md) or from the vendor's
web configurator and were not tried here. All numbers are hexadecimal unless stated otherwise.

## USB interfaces [checked]

| Interface | HID collection | Reports |
|---|---|---|
| 0 | keyboard, mouse, consumer control, system control, radio | report IDs; consumer control is ID 3 with a 16-bit usage |
| 1 | boot keyboard, usages 00–DD, so F13–F24 are possible (not tried) | 8 bytes, no ID |
| 2 | **settings**: usage page `FF00`, usage `0002` | 64 bytes in and out, no ID |

USB strings: manufacturer `SDINNOVATION`; products `SDStdKeyboard`, `SDConflictfree` and `SIDE-KEYBOARD` for interfaces 0, 1, 2.

## Framing [checked]

- A request is 64 bytes: `06`, command, arguments, then zeros. On Windows, put a `00` report ID in front (65 bytes).
- The pad answers every request with `AA`, command, data. The answer to `08` carries `07` as its command.
- Wait for each answer before sending the next request.
- Windows delivers every answer to **every** program that has the interface open. The answer to `08` repeats length and offset
  in bytes 2 and 3, so check them, or you may take an answer meant for a browser tab with the vendor's site.
- The pad can also send `AA FA …` by itself **[reference]**.

| Request after `06` | Meaning | |
|---|---|---|
| `05` | device info | checked |
| `08 3A <off lo> <off hi> 00 00` | read 38 (56 decimal) bytes of the key table; data starts at byte 8 | checked |
| `10 07 <off lo> <off hi> 00 00 00 <4 bytes>` | write one key | checked |
| `0A` | read the lighting block; data starts at byte 5 | checked |
| `0B 0B 00 00 <11 bytes>` | write the lighting block | checked |
| `13 3A <off lo> <off hi>` | read the colour table, 3 bytes per key | checked |
| `14 03 <off lo> <off hi> 00 00 00 <R> <G> <B>` | write one key's colour, shown in effect 5 | checked |
| `FB <n>` | select profile 0–5 | reference |
| `0C`, `0D` | read and write macros | reference |
| `0F …` | **reset. Never send by accident** | reference |
| `55 …`, `5A …` | **firmware update. Never send by accident** | reference |

Device info, counted from byte 5 of the answer: 2–3 product ID, 4–5 firmware version (69 00 = 105), 10 number of profiles,
11 active profile. Each profile has its own key table, and reads and writes go to the active one.

## Key table

Four bytes per entry, at offset 4 × index.

| Index | Control, with the knob at the top |
|---|---|
| 0, 1, 2 | left column, **bottom to top** |
| 3, 4, 5 | right column, bottom to top |
| 10 (16 decimal) | knob press |
| 11 (17) | knob **anticlockwise** |
| 12 (18) | knob **clockwise** |

The reference has the two turns the other way round, and its author also tested them. On the pad used here 17 is
anticlockwise, confirmed by turning it. Pads may differ, so try yours.

| Entry | Meaning | |
|---|---|---|
| `20 <modifiers> <usage> 00` | keystroke; modifiers: 1 Ctrl, 2 Shift, 4 Alt, 8 Win | checked |
| `30 <lo> <hi> 00` | consumer (media) usage | checked |
| `13 00 00 00` | nothing | checked |
| `10 …`, `60 …`, `40 …` | mouse, macro, system control | reference |

The pad sends any consumer usage it is given, including unassigned ones. The app uses `0010`–`0018`, which Windows ignores,
as private signals. See [app.md](app.md).

## Lighting block

| Byte | Meaning |
|---|---|
| 0 | type, 1 on this pad |
| 2 | effect: 0 off, 1 steady, 2 breathing, 3 the pressed key lights up, 4 wave, 5 a colour per key |
| 3 | brightness 0–4 |
| 4 | speed 0–4 |
| 5 | direction |
| 6 | 1 = one colour from bytes 8–10, 0 = the pad's own palette |
| 7 | palette index; the pad changes it by itself, so ignore it when comparing |
| 8, 9, 10 | hue (0 red, 55 green, AA blue), saturation, value |

Seen on the pad:

- Effect 1 with the palette is static: each key has a different colour. It does not cycle.
- Effect 3 lights only the pressed key, not its neighbours.
- With one colour, the value byte dims more finely than the brightness byte. The wave ignores the colour **[reference]**.
- There is one effect at a time. No command was found that combines two.

## Every write goes to flash

Reading takes about 2 ms. Writing a key, a colour or the lighting block takes about 7 ms, **even when the value does not
change**. The extra 5 ms are most likely the erasing and programming of a flash page. This is evidence, not proof: the
memory chip's data sheet was not available.

So do not stream colours to the pad to animate them, and do not write on every slider movement. Flash of this kind usually
survives 10,000 to 100,000 writes. One flash of light per key press, at 200 presses a day with two writes each, would use
10,000 writes in 25 days.

## Knob reports [checked]

Consumer reports while the knob is used, with the time of a real recording:

```
41386 ms  0016      button down: its code
41809 ms  0017      one click of a turn: the turn's code ...
41810 ms  0000      ... and 0 about a millisecond later
43234 ms  0017
43235 ms  0000
47140 ms  0000      button up: another 0
```

Only one code is reported at a time, so "the button is still held" has to be worked out from the order. Two clicks can
arrive within 2 ms. In three recorded holds on v105 the final 0 always came. On the factory firmware it was
missing in one of two.
