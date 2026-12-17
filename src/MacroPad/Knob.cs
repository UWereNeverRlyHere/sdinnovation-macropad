namespace MacroPad;

/// <summary>
/// Tells "turn" from "press and turn". The pad reports one media code at a time:
/// button down = its code; every click of a turn = the turn's code, then 0; button up = another 0.
/// After a turn the final 0 is sometimes missing, so a hold also ends after a pause without turning.
/// </summary>
public sealed class KnobTracker
{
    internal const int HoldEndsAfter = 10000; // only a safety net on firmware v105, which reports every release

    private bool _held, _turned, _otherDown, _turnDown;
    private long _lastTurn;

    /// <summary>The pad was plugged in or out: whatever was pressed is not any more.</summary>
    public void Reset() => _held = _turned = _otherDown = _turnDown = false;

    /// <summary>Returns the slot whose action is due, or null.</summary>
    public int? Report(int usage, long now)
    {
        if (usage == 0)
        {
            if (_otherDown)
            {
                _otherDown = false;
                if (_turnDown) _lastTurn = now;
                return null;
            }
            bool click = _held && !_turned;
            _held = false;
            return click ? Controls.KnobPress : null;
        }

        var slot = Controls.ByCode(usage)?.Slot;
        if (slot == Controls.KnobPress)
        {
            _held = true; _turned = false; _otherDown = false;
            return null; // decided on release
        }
        _otherDown = true;
        _turnDown = slot is Controls.KnobLeft or Controls.KnobRight;
        if (!_turnDown) return slot;

        if (_held && _turned && now - _lastTurn > HoldEndsAfter) _held = false;
        _lastTurn = now;
        if (!_held) return slot;
        _turned = true;
        return slot == Controls.KnobLeft ? Controls.HoldLeft : Controls.HoldRight;
    }
}

/// <summary>Keeps one turn from skipping several tracks, and ignores the knob springing back one click.</summary>
public sealed class TrackGuard
{
    private ushort _last;
    private long _at = long.MinValue / 2;

    public bool Allow(ushort media, long now)
    {
        if (media is not (0xB5 or 0xB6)) return true;
        if (now - _at < (media == _last ? 250 : 700)) return false;
        _last = media; _at = now;
        return true;
    }
}
