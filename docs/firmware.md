# Firmware: backup, flashing and the risk

## Should you flash?

| | Factory firmware | v105 |
|---|---|---|
| Keys, shortcuts, media keys | yes, with [factory-firmware-app](../factory-firmware-app) | yes |
| Lighting | fixed | colours and effects |
| Vendor's websites | do not find the pad | should find it: it offers the channel they ask for (not tried) |
| Profiles, macros | none found | yes, according to the reference (not used by this app) |

If you do not care about the lighting, you do not need to flash.

**The risk.** A failed or wrong flash can leave the pad unusable. What speaks for being able to recover: the bootloader lies in
its own area, the update does not write there, and it is entered with two keys while plugging in. The author of
sd-macro-pad recovered his pads this way four times. Another project, sdcx-keypad, warns that a mistake cannot be undone
without hardware tools. On the pad used for this project the update worked at the first attempt, so recovery was never
needed and **going back to the factory firmware was never tried**.

## The bootloader

- **Enter:** hold the top left and the bottom left key (knob at the top) while plugging the pad in. Keys do nothing in this mode.
- It appears as USB `5566:0009`, `ZXWMicroChip` / `Bootloader`, with 64-byte reports without an ID.
- **Leave:** unplug and plug in again without holding keys.

| Request | Meaning | Answer |
|---|---|---|
| `55 FF 01 00` | connect | `AA FF 01 …` |
| `55 FF 03 04 <addr> <len>` | read; raw 64-byte frames follow | `AA FF 03 04` |
| `55 FF 02 04 <addr> <len>`, then raw 64-byte frames | write | `AA FF 02 01 01`, nothing per frame |
| `55 FF 04 00` | checksum: 16-bit sum of the bytes written | `AA FF 04 02 <hi> <lo>` |
| `55 FF 05 01 01` | end | `AA FF 05 …` |

Addresses and lengths are 16-bit, high byte first. An update writes `7000` bytes at `1000`. The vendor's site does the same
in the same order.

After the end command this pad **restarted by itself** into the new firmware. The reference says it stays in the bootloader
until it is replugged. If your own tool then reports "device not connected", the update has probably worked.

## Where to get v105

The vendor's site serves the images. `https://www.sdcx-tech.com/update.json` maps USB IDs to files; for `6d80_dc81` it names
`6key_v105.bin`, at `https://www.sdcx-tech.com/6key_v105.bin`. It is 32,768 bytes long and has this SHA-256:

```
2dfbd25aee719b13136d3bb3986778d089d8857f32627f5aa7813d1140bca991
```

The same checksum is in the sd-macro-pad reference. It is for `6D80:DC81` **only**. The images are not in this repository because
the vendor gives no licence for them. The vendor's GitHub repository,
[Dongqian1618/Customized-keyboard-firmware](https://github.com/Dongqian1618/Customized-keyboard-firmware), has none either. Its
RAR files contain update programs; Chrome reported them as containing a virus, and they were not opened for this project.

## How to flash with the tools here

You need Python 3 on Windows; no packages. Only one pad may be in bootloader mode.

1. Put the pad into bootloader mode and save everything that is on it. The tool reads the memory twice and compares.
   Keep this file: it is your only way back, and it belongs to your pad.

   ```powershell
   python tools/bootdump.py my-pad.bin
   ```

2. Check, without writing. This compares the bootloader in your pad with the one in your backup and refuses any image except
   the v105 above and your own backup.

   ```powershell
   python tools/flash.py 6key_v105.bin --backup my-pad.bin
   ```

3. Write. Do not touch the cable until it says `DONE`. This takes a few seconds.

   ```powershell
   python tools/flash.py 6key_v105.bin --backup my-pad.bin --write
   ```

4. Plug the pad in again without holding keys and run `python tools/v105.py`. It should print `firmware 105`.

All keys are Ctrl+A again after this; assign them in the app. To go back, use `my-pad.bin` as the image.

If writing fails, run it again. If the pad does not answer, enter the bootloader again and repeat. The current `flash.py` was
improved after the one real update, and the new version has run **only against a simulated bootloader**, including lost and
stalled frames, restarts and an update that was cut off in the middle.
