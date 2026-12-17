using static MacroPad.ProgramWindows;

namespace MacroPad;

/// <summary>What <see cref="Toggler"/> needs from Windows; tests replace it.</summary>
public interface IDesktop
{
    long Now { get; }
    /// <summary>Application windows, topmost first.</summary>
    IReadOnlyList<Win> Windows();
    /// <summary>The window in front; for a dialog, the window that owns it.</summary>
    nint Front();
    bool IsMinimised(nint h);
    void Minimise(nint h);
    void Restore(nint h);
    void Activate(nint h);
    void Start(ProgramTarget t);
    bool IsRunning(ProgramTarget t);
    /// <summary>The real path of an exe chosen through a linked folder, or null.</summary>
    string? RealPath(string exe);
}

/// <summary>
/// One key, one program. Not running: start it. Already in front: minimise. Otherwise: bring to the front.
/// Used from one thread.
/// </summary>
public sealed class Toggler(IDesktop desktop)
{
    /// <summary>A program that was started and has not shown its window yet.</summary>
    private sealed class Launch(ProgramTarget target, long at, HashSet<nint> before, bool wasRunning)
    {
        public ProgramTarget Target => target;
        public long At => at;
        public HashSet<nint> Before => before;
        public bool WasRunning => wasRunning;
        public bool MayLearn = true;
    }

    internal const int GiveUpAfter = 30000, LearnWithin = 15000, NoRepeatWithin = 5000;

    private readonly Dictionary<string, Launch> _started = [];
    private readonly Dictionary<string, List<nint>> _minimised = [];
    private readonly Dictionary<string, nint> _learned = [];

    /// <summary>While true, call <see cref="Watch"/> every half a second.</summary>
    public bool Watching => _started.Count > 0;

    /// <summary>Follows started programs until their window appears.</summary>
    public void Watch() { if (Watching) Watch(desktop.Windows(), desktop.Front()); }

    private void Watch(IReadOnlyList<Win> all, nint front)
    {
        foreach (var (key, l) in _started.ToList())
        {
            long age = desktop.Now - l.At;
            if (Own(all, l.Target).Count > 0) { _started.Remove(key); _learned.Remove(key); continue; }
            if (age > GiveUpAfter) { _started.Remove(key); continue; }
            if (_learned.TryGetValue(key, out var known))
            {
                if (all.All(w => w.Handle != known)) { _started.Remove(key); _learned.Remove(key); }
                continue;
            }
            // Some programs show their window from another exe (a console in Windows Terminal, a launcher's child).
            // A window that appears in front right after the start is taken for the program's own,
            // unless another key was used meanwhile. If its real window comes later, that one wins.
            if (l.MayLearn && age <= LearnWithin && all.Any(w => w.Handle == front) && !l.Before.Contains(front)) _learned[key] = front;
        }
    }

    private List<Win> Own(IReadOnlyList<Win> all, ProgramTarget t)
    {
        var wins = Match(all, t);
        if (wins.Count == 0 && t.Exe != null && desktop.RealPath(t.Exe) is { } real && !real.Equals(t.Exe, StringComparison.OrdinalIgnoreCase))
            wins = Match(all, t with { Exe = real });
        return wins;
    }

    /// <summary>Returns what was done, for the log.</summary>
    public string Toggle(ProgramTarget t)
    {
        var key = InstalledPrograms.Id(t);
        var all = desktop.Windows();
        var front = desktop.Front();
        Watch(all, front);
        foreach (var (k, l) in _started) if (k != key) l.MayLearn = false;

        var wins = Own(all, t);
        if (wins.Count > 0) _learned.Remove(key);
        else if (_learned.TryGetValue(key, out var known))
        {
            wins = all.Where(w => w.Handle == known).ToList();
            if (wins.Count == 0) _learned.Remove(key);
        }

        if (wins.Count == 0)
        {
            if (_started.TryGetValue(key, out var l))
            {
                // Slow starters: a second press must not start a second copy.
                long age = desktop.Now - l.At;
                if (age < NoRepeatWithin || !l.WasRunning && desktop.IsRunning(t)) return "starting";
            }
            bool running = desktop.IsRunning(t);
            desktop.Start(t);
            _started[key] = new(t, desktop.Now, all.Select(w => w.Handle).ToHashSet(), running);
            return "started";
        }

        var open = wins.Where(w => !desktop.IsMinimised(w.Handle)).Select(w => w.Handle).ToList();
        if (open.Contains(front))
        {
            _minimised[key] = open;
            foreach (var h in Enumerable.Reverse(open)) desktop.Minimise(h);
            return "minimised";
        }
        if (open.Count == 0)
        {
            // Restore what the previous press minimised, topmost window last.
            if (_minimised.Remove(key, out var last)) open = last.Where(h => wins.Any(w => w.Handle == h)).ToList();
            if (open.Count == 0) open = [wins[0].Handle];
            foreach (var h in Enumerable.Reverse(open)) desktop.Restore(h);
        }
        desktop.Activate(open[0]);
        return "activated";
    }
}
