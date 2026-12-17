# How the app works

.NET 10, WPF, no NuGet packages. One process with an icon near the clock.

| File | Job |
|---|---|
| `PadDevice.cs` | settings channel: read and write keys and lighting |
| `PadListener.cs` | media-key reports of this pad only, through Raw Input, also in the background |
| `Knob.cs` | tells a turn from "press and turn" |
| `Toggler.cs` | decides what a program key does; `Programs.cs` finds windows and programs |
| `Runner.cs` | carries out actions that the app performs instead of the pad |
| `Model.cs` | actions, the mapping between the pad's table and the settings file |
| `Light.cs` | the lighting block |
| `MainWindow`, `ProgramPicker`, `L.cs` | interface and its three languages |

## Program keys

A pad key cannot start a program, and a global hotkey would collide with other programs. So a program key sends a consumer
usage that the HID standard leaves unassigned, `0010`–`0018`. Windows ignores it. The app receives it through Raw Input, which
also tells which device it came from.

One key press then does one of three things: start the program, bring it to the front, or minimise it. The hard part is
knowing which windows belong to a program:

- Store apps are matched by their app ID.
- Web apps installed from Chrome are windows of `chrome.exe`, but carry their own taskbar ID. Chrome's own key leaves them alone.
- Self-updating programs (Discord, Slack) run from a folder named after the version, or start through `Update.exe`.
- Some programs show their window from another exe (Steam, a console in Windows Terminal). Child processes from the program's
  own folder are accepted. Otherwise a window that comes to the front within 15 seconds after the start is remembered.
- Bringing a window to the front is refused by Windows unless the caller has just handled input. Sending an empty mouse event
  first solves this. A minimised window must be restored before it is brought forward, so the app waits for that.

## Press and turn

The pad has no such function. When it is used, all three knob entries in the pad send private codes and the app does the
rest, including the volume. For media actions it sends `WM_APPCOMMAND` to its own window, from where Windows handles it like a
real media key. Unlike simulated key presses, this is not blocked while a program run as administrator is in front.

## Writing safely

- Only what changed is written, and everything is read back.
- If the pad no longer holds what the app last read, because the vendor's site or another PC changed it or another profile is
  active, nothing is written. The app shows the new state with your edits on top and asks you to press Write again.
- The settings file is saved after the pad has been written. Exiting waits for both.
- Moving a slider never writes. See [why](protocol-v105.md#every-write-goes-to-flash).

## Options

| Option | Meaning |
|---|---|
| `--hidden` | start with the icon only |
| `--settings <file>` | use another settings file |
| `--log <file>` | log the codes received from the pad and what was done; the first thing to try when a key does nothing |
