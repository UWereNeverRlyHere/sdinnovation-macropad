# What was tested, and what was not

Work was done on 16 December 2026 with one pad and one Windows 11 PC. The AI could send and read USB reports itself. It could not
press keys or see the lights, so the owner did that and said what happened.

## On the real pad, confirmed by the owner

| What | Firmware |
|---|---|
| A key assigned without flashing switches the input language | factory |
| Program keys open and minimise programs | factory, v105 |
| Knob: volume, and press and turn for previous and next track | factory, v105 |
| 13 lighting settings make no visible difference | factory |
| Lighting: steady, breathing, palette, wave, pressed key, a colour per key | v105 |
| Direction of the knob (it was reversed after the update, then corrected) | v105 |

## On the real pad, measured or read back by the tools

- Reading all settings; writing and comparing key table and lighting, on both firmwares.
- Entering the bootloader; a full 32 KB dump, read twice with the same result; one update from factory firmware to v105.
- Time of reads and writes: about 2 ms and 7 ms.

## With simulated devices

Run `dotnet run --project tests/MacroPad.Tests`, the same with `-- ui`, and `python tests/test_flash.py`.

- A simulated pad that rejects malformed requests, and can lose answers, ignore writes, hang, be unplugged, answer other
  programs, or be changed by someone else between reading and writing.
- The real main window, off screen, against that pad: edits kept across a replug, failed writes, a locked settings file, sliders.
- A simulated desktop for program keys: slow starters, windows of other exes, programs that are always running.
- Recorded knob reports.
- A simulated bootloader with lost and stalled frames, restarts and an update cut off half way.

Separate AI agents, also Claude, reviewed the code three times (28, 12 and 9 findings). They were fixed, apart from what Windows
does not allow, which is under *Limits* in the README. No human has reviewed the code.

To check the tests themselves, errors were put into copies of the code; the tests caught them.

## Not tested

- **Going back from v105 to the factory firmware**, and recovery after a failed update.
- The current `flash.py` on a real pad. It was improved after the one real update.
- Any other pad, also of the same model, and the vendor's other models.
- Programs run as administrator, Edge web apps, Discord, Steam and similar programs: only by simulation or from the code.
- Signing out of Windows, or exiting, during a write.
- The vendor's websites with v105, and changing the pad there while the app is open.
- Whether the lighting survives unplugging on v105. The settings are kept in flash, so it should.
- A short press of the knob (play / pause) on v105: the owner said the knob works, but the press is not in any recording.
- Windows 10, ARM PCs, several pads at once, screen readers in practice.
- How many writes the pad's memory survives.
