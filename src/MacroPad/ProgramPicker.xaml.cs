using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MacroPad;

public partial class ProgramPicker : Window
{
    public sealed class Row(ProgramTarget target, string note)
    {
        private ImageSource? _icon; private bool _tried;
        public ProgramTarget Target => target;
        public string Name => target.Name;
        public string Note => note;
        public ImageSource? Icon { get { if (!_tried) { _tried = true; _icon = InstalledPrograms.Icon(target, 32); } return _icon; } }
        public override string ToString() => Name; // read by screen readers
    }

    private List<Row> _all = [];
    public ProgramTarget? Chosen { get; private set; }

    public ProgramPicker()
    {
        InitializeComponent();
        Search.Focus();
        // The shell's app list needs an STA thread; building it takes a moment.
        var t = new Thread(() =>
        {
            List<Row> rows;
            try { rows = Build(); }
            catch (System.Runtime.InteropServices.COMException) { rows = [.. InstalledPrograms.Running([], ProgramWindows.All()).Select(p => new Row(p, L.T["picker.running"]))]; }
            Dispatcher.BeginInvoke(() => { _all = rows; Loading.Visibility = Visibility.Collapsed; Filter(); });
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    /// <summary>Running programs first, under their Start menu name where there is one.</summary>
    internal static List<Row> Build()
    {
        var installed = InstalledPrograms.List();
        var running = InstalledPrograms.Running(installed, ProgramWindows.All());
        return [.. running.Select(r => new Row(r, L.T["picker.running"])), .. installed.Except(running).Select(i => new Row(i, ""))];
    }

    private void Filter()
    {
        var q = Search.Text.Trim();
        List.ItemsSource = _all.Where(r => r.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (q.Length > 0 && List.Items.Count > 0) List.SelectedIndex = 0;
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => Filter();
    private void OnSelect(object sender, SelectionChangedEventArgs e) => OkButton.IsEnabled = List.SelectedItem != null;
    private void OnDoubleClick(object sender, MouseButtonEventArgs e) { if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(List, d) != null) OnOk(sender, e); }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Chosen = ((Row)List.SelectedItem).Target;
        DialogResult = true;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = L.T["picker.filter"] + "|*.exe" };
        if (d.ShowDialog(this) != true) return;
        Chosen = new(InstalledPrograms.Describe(d.FileName), d.FileName);
        DialogResult = true;
    }
}
