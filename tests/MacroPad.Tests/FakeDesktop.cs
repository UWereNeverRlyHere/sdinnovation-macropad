using MacroPad;
using static MacroPad.ProgramWindows;

internal sealed class FakeDesktop : IDesktop
{
    public long Time;
    public List<Win> Open = []; // topmost first; the first one that is not minimised is in front
    public readonly HashSet<nint> Small = [];
    public readonly HashSet<string> Processes = [];
    public readonly Dictionary<string, string> Links = [];
    public int Starts;

    public long Now => Time;
    public IReadOnlyList<Win> Windows() => [.. Open];
    public nint Front() => Open.FirstOrDefault(w => !Small.Contains(w.Handle))?.Handle ?? 0;
    public bool IsMinimised(nint h) => Small.Contains(h);
    public void Minimise(nint h) => Small.Add(h);
    public void Restore(nint h) => Small.Remove(h);
    public void Activate(nint h) { var w = Open.First(x => x.Handle == h); Open.Remove(w); Open.Insert(0, w); }
    public void Start(ProgramTarget t) => Starts++;
    public bool IsRunning(ProgramTarget t) => Processes.Contains(t.Exe!);
    public string? RealPath(string exe) => Links.GetValueOrDefault(exe);

    public void Show(nint h, string exe) => Open.Insert(0, new(h, exe, null, "t"));
    public void Close(nint h) => Open.RemoveAll(w => w.Handle == h);
}
