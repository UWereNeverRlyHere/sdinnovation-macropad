# Factory firmware

The firmware the pad was sold with (batch 20240516, USB serial `2022-12-01`). The vendor's websites cannot talk to it, but
**keys can be reassigned without flashing**. Everything here was tried on one pad. The protocol was first described in
section 10 of the [sd-macro-pad reference](https://github.com/rickskelton/sd-macro-pad/blob/main/docs/TECHNICAL_REFERENCE.md).

## Why the vendor's sites do not see the pad

Both sites know the USB ID `6D80:DC81`, but they ask the browser for a HID collection with usage page `FF00` and usage
**`0002`**, and send 64-byte reports without an ID. The factory firmware offers usage **`0001`** with report ID 2 and 32-byte
reports. The browser's device list therefore stays empty. This is in the sites' own JavaScript, in the filter for vendor
28032, product 56449.

## Interfaces

| Interface | Contents |
|---|---|
| 0 | ID 1 keyboard, **ID 2 settings (`FF00:0001`, 31 data bytes each way)**, ID 3 mouse, ID 4 consumer control, ID 5 system control, ID 6 radio |
| 1 | boot keyboard, 8 bytes; key usages only up to 65, so no F13–F24 |

## Commands

Byte 0 of the data is the command.

| Request | Meaning |
|---|---|
| `01` | version |
| `03` | read the lighting block (10 bytes, from data byte 3 of the answer) |
| `02 00 04 00 00 <len hi> <len lo>` | read the key table |
| `04 00 04 00 00 <len hi> <len lo>` | read memory from `7600` on |
| `82 00 04 00 00 00 48`, then the data in frames of 31 bytes | write the key table, 48 (72 decimal) bytes |
| `83 00 0A <10 bytes>` | write the lighting block |

Reads answer with a header frame and then raw data frames. Every frame of a write is acknowledged with `82 00 01 01`.

**After `82` the pad takes everything as table data until the announced length has arrived.** So after a
wrong length or a write that was cut off, the next command, even a read, would end up in the key table, until the pad is
unplugged. This comes from the reference; it was not provoked here. Never send `55` or `5A`.

## Memory

| Address | Contents |
|---|---|
| `0000`–`0FFF` | bootloader |
| `1000`–`7FFF` | application |
| `7600` | colour table, 3 bytes per key (never shown by this firmware) |
| `7780` | key table: 24 entries of 3 bytes: 15 keys, then press, clockwise, anticlockwise for up to three knobs |
| `7F00` | lighting record, empty until the first `83` |

The memory around both tables holds what looks like program code. The firmware keeps it intact when it writes the
table: when `write_slot.py` changed a key, all bytes from `7600` to `7FFF` were compared before and after, and only the intended
ones had changed. The app compares `7600`–`77FF` on every write.

Key entries: `02 <modifiers> <usage>` keystroke, `03 <lo> <hi>` consumer usage. As delivered: `02 01 04` (Ctrl+A) for all keys,
`03 E2 00`, `03 E9 00`, `03 EA 00` for the knob. Keys are numbered as in [protocol-v105.md](protocol-v105.md#key-table).
Here the turns match the labels: the entry after "press" is clockwise, confirmed by a recording.

## Lighting

Thirteen combinations of brightness, effect, speed and colour were written while the owner watched. The pad stores them and
restarts its animation, but nothing else visibly changes. Bytes 4–9 cannot be changed. Byte 3, once set to 1, does not go
back to 0. If you want to choose colours, you need the newer firmware.

## Tools

`tools/pad.py` (read version, keys and lighting), `wide.py` (read the memory window), `backup.py`, `write_slot.py` (change one key
and compare the memory) and `lights.py` talk to this firmware only.
