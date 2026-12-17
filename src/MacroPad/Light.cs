using System.Windows.Media;

namespace MacroPad;

public enum LightMode { Off, Solid, Breathing, Cycle, BreathingCycle, Tide, Press, PressCycle, Other }

/// <summary>
/// The pad's lighting. In its 11-byte block: 0 type, 2 effect, 3 brightness 0-4, 4 speed 0-4, 5 direction,
/// 6 one colour (1) or the pad's own palette (0), 7 palette index, 8-10 hue, saturation, value.
/// </summary>
/// <param name="Hue">0-255: 0 red, 85 green, 170 blue.</param>
/// <param name="Brightness">1-10. One colour is dimmed smoothly; with the palette the pad has only four steps.</param>
/// <param name="Speed">0-4.</param>
public sealed record Light(LightMode Mode, byte Hue, byte Saturation, int Brightness, byte Speed)
{
    public bool HasColour => Mode is LightMode.Solid or LightMode.Breathing or LightMode.Press;
    public bool HasSpeed => Mode is LightMode.Breathing or LightMode.BreathingCycle or LightMode.Tide or LightMode.Press or LightMode.PressCycle;

    public static Light FromBytes(ReadOnlySpan<byte> b)
    {
        bool one = b[6] != 0;
        var mode = b[2] switch
        {
            0 => LightMode.Off,
            1 => one ? LightMode.Solid : LightMode.Cycle,
            2 => one ? LightMode.Breathing : LightMode.BreathingCycle,
            3 => one ? LightMode.Press : LightMode.PressCycle,
            4 => LightMode.Tide,
            _ => LightMode.Other, // 5: a colour per key
        };
        double level = Math.Min(b[3], (byte)4) * 10 / 4.0;
        // Value dims one colour only. While the lighting is off it keeps the brightness for later.
        if (mode is LightMode.Off or LightMode.Solid or LightMode.Breathing or LightMode.Press) level *= b[10] / 255.0;
        if (level == 0)
        {
            if (mode != LightMode.Other) mode = LightMode.Off; // dark, whatever the effect
            level = 10;
        }
        return new(mode, b[8], b[9], Math.Clamp((int)Math.Round(level, MidpointRounding.AwayFromZero), 1, 10), Math.Min(b[4], (byte)4));
    }

    /// <summary>The block for the pad; what this app does not know stays as it is.</summary>
    public byte[] ToBytes(byte[] current)
    {
        var b = (byte[])current.Clone();
        if (Mode == LightMode.Other) return b;
        b[2] = (byte)(Mode switch { LightMode.Off => 0, LightMode.Solid or LightMode.Cycle => 1, LightMode.Breathing or LightMode.BreathingCycle => 2, LightMode.Tide => 4, _ => 3 });
        b[6] = (byte)(HasColour ? 1 : 0);
        b[7] = 0;
        bool fine = HasColour || Mode == LightMode.Off;
        b[3] = (byte)(fine ? 4 : Math.Max(1, (int)Math.Round(Brightness * 0.4, MidpointRounding.AwayFromZero)));
        b[4] = Speed;
        if (fine) (b[8], b[9], b[10]) = (Hue, Saturation, (byte)(Brightness * 255 / 10));
        return b;
    }

    public static Color Rgb(byte hue, byte saturation)
    {
        double h = hue / 255.0 * 6, s = saturation / 255.0;
        double Part(double shift)
        {
            double k = (shift + h) % 6;
            return 1 - s * Math.Clamp(Math.Min(k, 4 - k), 0, 1);
        }
        return Color.FromRgb((byte)Math.Round(Part(5) * 255), (byte)Math.Round(Part(3) * 255), (byte)Math.Round(Part(1) * 255));
    }
}
