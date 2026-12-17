# App for the factory firmware

The version of the app for pads that still have the factory firmware (settings channel `FF00:0001`, see
[docs/protocol-factory.md](../docs/protocol-factory.md)). It assigns keys and the knob without flashing. The lighting cannot be
changed on that firmware. It was used for several hours on one pad and gets no further updates.

```powershell
dotnet publish MacroPad -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o app
```

The key table lies next to program code in the pad's memory. The app writes exactly 72 bytes and compares the memory
afterwards. If a write is interrupted, unplug the pad before anything else.
