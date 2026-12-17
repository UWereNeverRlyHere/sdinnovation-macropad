# MacroPad for the SDINNOVATION 6-key + knob pad (6D80:DC81)

A Windows app for the cheap 6-key USB macro pad with a knob that is sold without a brand on Temu and AliExpress, plus
notes on how the pad works: both of its USB protocols, its memory, its bootloader and its firmware.

<p>
  <img src="docs/images/pad-front.jpg" height="420" alt="The pad: six black keys in two columns, a metal knob above them, purple lighting">
  <img src="docs/images/program.png" height="420" alt="The app: a picture of the pad on the left, the action of the selected key on the right">
</p>

> **Written by AI.** All code, tests and documentation in this repository were written by Claude, Anthropic's AI model.
> The owner of the pad decided what to build, pressed the keys, watched the lights and reported what happened, but did
> not write a single line of code. Read it with that in mind, especially before you flash anything.

## Is this your pad?

- Six keys in two columns of three, a knob that can also be pressed, and a USB-C port on the side.
- **As delivered, every key types Ctrl+A** and the knob changes the volume.
- The vendor's websites, sdcx-tech.com and huali-tech.com, do not find it.
- In Device Manager, the hardware ID contains `VID_6D80&PID_DC81`. To check, run this in PowerShell:

```powershell
Get-PnpDevice -PresentOnly | Where-Object InstanceId -match 'VID_6D80&PID_DC81' | Select-Object FriendlyName, InstanceId
```

If the list contains `MI_02`, the pad has firmware v104 or later and works with this app. If it has only `MI_00` and
`MI_01`, it still has the **factory firmware**. Then you have two choices, described in [docs/firmware.md](docs/firmware.md):
update the firmware, or keep it and use the older version of the app in [factory-firmware-app](factory-firmware-app).

Other sizes from the same vendor (3 to 16 keys) use the same protocol but other USB IDs. The app does not support them.

## What the app does

- **Opens programs.** One key per program: it starts the program, brings its window to the front, or minimises it.
- **Shortcuts and media keys**, stored in the pad itself, so they work on any computer without the app.
- **The knob**: turn left, turn right, press, and two more actions for *press and turn*, such as previous and next track.
- **Lighting**: one colour, a different colour per key, breathing, wave, or the pressed key lights up.
- English, Ukrainian and Russian interface.

| Press and turn | Lighting |
|---|---|
| ![Action for pressing and turning the knob](docs/images/knob.png) | ![Lighting page with colour, brightness and speed](docs/images/lighting.png) |

## Install

1. Install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) for Windows x64.
2. Download the zip from the [Releases page](https://github.com/UWereNeverRlyHere/sdinnovation-macropad/releases), unpack it to a folder where it can stay, and run `MacroPad.exe`.
   The program is not signed, so Windows SmartScreen may warn about it.
3. Click a key in the picture, choose an action, and press **Write to the pad**.
4. Turn on **Start with Windows** if you use program keys or press-and-turn: those need the app to be running.

The app stores the list of programs in `%APPDATA%\MacroPad\settings.json`. It does not use the network.
To uninstall, turn off *Start with Windows*, exit the app from its icon near the clock, and delete the folder and that file.

## Build

Needs the .NET 10 SDK (or later) on Windows. There are no NuGet dependencies.

```powershell
dotnet publish src/MacroPad -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o app
dotnet run --project tests/MacroPad.Tests
dotnet run --project tests/MacroPad.Tests -- ui
python tests/test_flash.py
```

The tests use a simulated pad and a simulated bootloader. They need no hardware.

## Limits

- Tested on **one** pad, on one Windows 11 PC. What was and was not tested is listed in [docs/testing.md](docs/testing.md).
- Program keys and, while press-and-turn is in use, the whole knob work only while the app is running.
- Windows does not let the app minimise or restore windows of programs that run as administrator.
- The pad shows one lighting effect at a time. "Wave, and the pressed key flashes" is not possible. Drawing effects from
  the PC would wear out the pad's memory: see [docs/protocol-v105.md](docs/protocol-v105.md#every-write-goes-to-flash).
- The pad can hold six profiles and sixteen macros. The app uses only the active profile and no macros.

## Documentation

| File | Contents |
|---|---|
| [docs/protocol-v105.md](docs/protocol-v105.md) | USB protocol of firmware v104 and later: keys, lighting, knob reports |
| [docs/protocol-factory.md](docs/protocol-factory.md) | Protocol and memory layout of the factory firmware |
| [docs/firmware.md](docs/firmware.md) | Bootloader, backup, flashing, and the risk |
| [docs/app.md](docs/app.md) | How the app works, and what was hard to get right |
| [docs/testing.md](docs/testing.md) | What was tested, how, and what was not |

## What is not here, and where to get it

- **Firmware images.** They belong to the vendor, who gives no licence to redistribute them. [docs/firmware.md](docs/firmware.md)
  says where the vendor offers them and which checksum to expect.
- **The vendor's manual.** The PDF that came up for this pad describes a different model (16 keys, two knobs, USB hub).

## Credits

- [rickskelton/sd-macro-pad](https://github.com/rickskelton/sd-macro-pad) (MIT): the technical reference for the same pad
  that made this possible, including the factory protocol, the v105 protocol and the bootloader's read command.
- [parsaj-dev/sdcx-keypad](https://github.com/parsaj-dev/sdcx-keypad) (MIT): protocol notes for the same family.

No code was copied from them. This project is not affiliated with SDINNOVATION, SDCX, Huali or Shenzhen Hongyeyuan Technology.

## Licence

[MIT](LICENSE). Third-party parts of the release build: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
There is no warranty. Flashing firmware can make the pad unusable, and you do it at your own risk.
