using System.Windows.Media;
using System.Windows.Threading;

namespace MacroPad;

/// <summary>Program icons, looked up in the background: for a file on an unreachable server Windows takes most of a minute.</summary>
public sealed class Icons(Dispatcher dispatcher)
{
    private readonly Dictionary<string, ImageSource?> _known = [];

    /// <summary>An icon that was not known before has arrived.</summary>
    public event Action? Loaded;

    /// <summary>Returns null until the icon is loaded, and for programs without one.</summary>
    public ImageSource? Get(ProgramTarget t)
    {
        var id = InstalledPrograms.Id(t);
        if (_known.TryGetValue(id, out var icon)) return icon;
        _known[id] = null;
        var thread = new Thread(() =>
        {
            var found = InstalledPrograms.Icon(t);
            if (found != null) dispatcher.BeginInvoke(() => { _known[id] = found; Loaded?.Invoke(); });
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return null;
    }
}
