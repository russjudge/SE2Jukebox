using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel.Views;
using SE2Core;

namespace SE2Jukebox.Game;

/// <summary>
/// The jukebox's settings on the terminal's Control page, under the game's own ones for the selected block (name,
/// on/off switch and so on): volume, how far it is heard, and its list of tracks. Shown only while one jukebox is the
/// whole selection.
/// </summary>
internal sealed class JukeboxPanel : UserControl
{
    private const int MostRows = 400;

    private readonly BlockControlsScreen _screen;
    private readonly TextBlock _status = Text("", 18, FontWeight.SemiBold, wrap: true), _listTitle = Section(""), _offerTitle = Section(""), _note = Text("", 13, wrap: true);
    private readonly Bar _volume, _range;
    private readonly Button _order, _repeat;
    private int _count;
    private readonly StackPanel _list = new() { Spacing = 2 }, _offers = new() { Spacing = 2 };
    private readonly TextBox _search = new() { Width = 300, HorizontalAlignment = HorizontalAlignment.Left }, _path = new() { Width = 460, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly DispatcherTimer _timer;
    private JukeboxView? _now;
    private JukeboxSettings? _shown;
    private IReadOnlyList<Track>? _shownFrom;
    private List<string> _files = [];
    private string _filter = "";
    private bool _stale = true;

    /// <summary>UI thread, as the game builds its view: puts the panel below the list of the block's own settings.</summary>
    public static void AddTo(BlockControlsScreen screen)
    {
        var scroll = (screen.Content as Panel)?.Children.OfType<ScrollViewer>().FirstOrDefault();
        if (scroll?.Content is not Control list)
        {
            Log.Write("The Control page is laid out differently than expected; the jukebox's settings can't be shown.");
            return;
        }
        var panel = new JukeboxPanel(screen);
        if (list is Panel shared)
        {
            shared.Children.Add(panel);   // another plugin got here first
            return;
        }
        scroll.Content = null;
        var both = new StackPanel();
        both.Children.Add(list);
        both.Children.Add(panel);
        scroll.Content = both;
    }

    private JukeboxPanel(BlockControlsScreen screen)
    {
        _screen = screen;
        IsVisible = false;
        _volume = new Bar(0, 100, v => $"{v}%");
        _range = new Bar(1, JukeboxSettings.MaxRange, v => $"{v} m");

        var page = new StackPanel { Margin = new Thickness(0, 12, 0, 12), Spacing = 10, MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        void Add(params Control[] controls) => page.Children.AddRange(controls);
        _order = Button("", () => Set(s => s with { Shuffle = !s.Shuffle }));
        _repeat = Button("", () => Set(s => s with { Repeat = !s.Repeat }));
        _order.MinWidth = _repeat.MinWidth = 210;
        Add(Section("Jukebox"), _status, Row(Button("Next track", () => { if (_now != null) JukeboxBoard.Skips.Enqueue(_now.Id); }), _order, _repeat));
        Add(Section("Sound"), Labelled("Volume", _volume), Labelled("Heard up to", _range),
            Text("The music gets quieter with distance and is gone at that range.", 13, wrap: true));
        Add(_listTitle, Row(Text("Search", 14), _search, Button("Remove all", () => Set(s => Catalog.Playlist(s).Aggregate(s, (x, t) => x.Without(t))))),
            Box(_list, 260));
        Add(_offerTitle, Box(_offers, 170),
            Row(Button("Add all", () => Set(s => Catalog.Offered(s, _files).Aggregate(s, (x, t) => x.With(t)))), Button("Look again", Rescan), Button("Open my music folder", OpenFolder)),
            _note, Row(Text("File", 14), _path, Button("Add file", AddFile)));
        Content = page;

        _search.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                Hooks.Panel.Run(() => { _filter = _search.Text ?? ""; _stale = true; Refresh(); });
        };
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (_, _) => Hooks.Panel.Run(Refresh));
        _timer.Stop();   // that constructor starts it
        AttachedToVisualTree += (_, _) => { _timer.Start(); Hooks.Panel.Run(() => { Rescan(); Refresh(); }); };
        DetachedFromVisualTree += (_, _) => { _timer.Stop(); JukeboxBoard.Selected = null; };
    }

    /// <summary>The secure id of the selected block if it is a jukebox and nothing else is selected.</summary>
    private object? SelectedJukebox() =>
        _screen.DataContext is ControlPanelViewModel vm && vm.BlockTerminalSelection is { Count: 1 } picked && picked[0] is ControlPanelEntityViewModel block
        && block.VisualsDetailModel?.BlockDefinition is { } d && JukeboxBlock.IsJukebox(d.Guid) ? block.Model.EntityId : null;

    private void Set(Func<JukeboxSettings, JukeboxSettings> change)
    {
        Refresh();   // the selection may just have changed
        if (_now != null)
            JukeboxBoard.Commands.Enqueue(new JukeboxCommand(_now.Id, change));
    }

    private void Rescan()
    {
        _files = Catalog.UserFiles();
        _stale = true;
    }

    private void OpenFolder()
    {
        Directory.CreateDirectory(Catalog.UserFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Catalog.UserFolder}\"") { UseShellExecute = true });
    }

    private void AddFile()
    {
        string path = (_path.Text ?? "").Trim().Trim('"');
        if (path.Length == 0)
            return;
        if (!File.Exists(path) || !Catalog.IsMusicFile(path))
        {
            _note.Text = File.Exists(path) ? "That isn't a music file the jukebox can play (" + string.Join(", ", Catalog.Kinds) + ")." : "There is no such file.";
            return;
        }
        Set(s => s.With(Track.OfUser(Path.GetFullPath(path))));
        _path.Text = "";
        _note.Text = Hint;
    }

    private static string Hint => $"Your own music: put {string.Join(", ", Catalog.Kinds)} files in {Catalog.UserFolder} and press \"Look again\", or give a file's full path below.";

    private void Refresh()
    {
        var selected = SelectedJukebox();
        if (!Equals(selected, JukeboxBoard.Selected))
            JukeboxBoard.Selected = selected;
        IsVisible = selected != null;
        _now = selected != null && JukeboxBoard.Found is { } found && found.Key.Equals(selected)
            ? JukeboxBoard.Jukeboxes.FirstOrDefault(p => p.Id == found.Id) : null;
        if (selected == null)
            return;
        IsEnabled = _now != null;
        if (_now == null)
        {
            _status.Text = Sessions.Server == null ? "Only the host can change a jukebox." : "Waiting for the jukebox...";
            return;
        }
        var s = _now.Settings;
        _status.Text = JukeboxBoard.Playing.TryGetValue(_now.Id, out var playing) ? (playing.Title.Length > 0 ? $"{playing.Status}: {playing.Title}" : playing.Status) : "Not working";
        if (_volume.Changed(s.Volume) is { } volume)
            JukeboxBoard.Commands.Enqueue(new JukeboxCommand(_now.Id, x => x with { Volume = volume }));
        if (_range.Changed(s.Range) is { } range)
            JukeboxBoard.Commands.Enqueue(new JukeboxCommand(_now.Id, x => x with { Range = range }));
        ((TextBlock)_order.Content!).Text = s.Shuffle ? "Order: random" : "Order: in sequence";
        ((TextBlock)_repeat.Content!).Text = s.Repeat ? "Repeat the list: on" : "Repeat the list: off";
        if (_note.Text is null or "")
            _note.Text = Hint;
        // Volume and range change the settings too; the lists are only made again when they would differ.
        if (_stale || _shown == null || s.Removed != _shown.Removed || !s.Added.SequenceEqual(_shown.Added) || !ReferenceEquals(Catalog.BuiltIn, _shownFrom))
            Lists(s);
        _listTitle.Text = $"PLAYLIST: {_count} TRACKS, {(s.Shuffle ? "IN RANDOM ORDER" : "IN SEQUENCE")}{(s.Repeat ? "" : ", ONCE")}";
    }

    private void Lists(JukeboxSettings s)
    {
        (_shown, _shownFrom, _stale) = (s, Catalog.BuiltIn, false);
        var on = Catalog.Playlist(s);
        var off = Catalog.Offered(s, _files);
        _count = on.Count;
        _offerTitle.Text = off.Count == 0 ? "MUSIC TO ADD: NONE" : $"MUSIC TO ADD: {off.Count}";
        Fill(_list, on.Where(t => t.Title.Contains(_filter, StringComparison.CurrentCultureIgnoreCase)), "Remove", t => Set(x => x.Without(t)));
        Fill(_offers, off, "Add", t => Set(x => x.With(t)));
    }

    private static void Fill(StackPanel list, IEnumerable<Track> tracks, string verb, Action<Track> act)
    {
        list.Children.Clear();
        foreach (var t in tracks.Take(MostRows))
        {
            var button = Button(verb, () => act(t));
            (button.MinWidth, button.Padding) = (84, new Thickness(10, 3));
            var title = Text(t.Kind == TrackKind.User ? t.Title + "   (your file)" : t.Title, 14);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            list.Children.Add(Row(button, title));
        }
    }

    /// <summary>A slider of our own: the game's theme has none for plain Avalonia. Click or drag to set; - and + for single steps.</summary>
    private sealed class Bar : StackPanel
    {
        private const double Wide = 300;
        private readonly int _min, _max;
        private readonly Func<int, string> _words;
        private readonly Border _fill = new() { Background = new SolidColorBrush(Color.FromRgb(70, 190, 200)), HorizontalAlignment = HorizontalAlignment.Left };
        private readonly TextBlock _value = Text("", 14, FontWeight.SemiBold);
        private int _shown = int.MinValue;
        private int? _wanted;
        private bool _held;
        /// <summary>What the jukebox had when the player's value was sent, and how often that is still looked past.</summary>
        private int _old, _waits;

        public Bar(int min, int max, Func<int, string> words)
        {
            (_min, _max, _words) = (min, max, words);
            (Orientation, Spacing) = (Orientation.Horizontal, 10);
            var track = new Border { Width = Wide, Height = 22, Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), BorderBrush = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)),
                BorderThickness = new Thickness(1), Child = _fill, Cursor = new Cursor(StandardCursorType.Hand) };
            track.PointerPressed += (_, e) => { _held = true; e.Pointer.Capture(track); Aim(e.GetPosition(track).X); };
            track.PointerMoved += (_, e) => { if (_held) Aim(e.GetPosition(track).X); };
            track.PointerReleased += (_, e) => { _held = false; e.Pointer.Capture(null); };
            track.PointerCaptureLost += (_, _) => _held = false;
            _value.Width = 60;
            Children.AddRange(new Control[] { Small("-", () => Want((_wanted ?? _shown) - 1)), track, Small("+", () => Want((_wanted ?? _shown) + 1)), _value });
        }

        private void Aim(double x) => Want(_min + (int)Math.Round(Math.Clamp(x / Wide, 0, 1) * (_max - _min)));

        private void Want(int value)
        {
            _wanted = Math.Clamp(value, _min, _max);
            Show(_wanted.Value);
        }

        private void Show(int value)
        {
            _fill.Width = Math.Max(0, (Wide - 2) * (value - _min) / (_max - _min));
            _value.Text = _words(value);
        }

        /// <summary>Called a few times a second with the value the jukebox has: returns what the player set instead, once.</summary>
        public int? Changed(int actual)
        {
            if (_wanted is { } wanted)
            {
                _wanted = null;
                _shown = wanted;
                if (wanted == actual)
                    return null;
                (_old, _waits) = (actual, 20);
                return wanted;
            }
            // The server hasn't taken the new value yet: don't jump back to the old one meanwhile.
            if (_waits > 0 && actual == _old && _waits-- > 0)
                return null;
            _waits = 0;
            if (!_held && actual != _shown)
            {
                _shown = actual;
                Show(actual);
            }
            return null;
        }

        private static Button Small(string label, Action onClick)
        {
            var b = Button(label, onClick);
            (b.MinWidth, b.Padding) = (34, new Thickness(8, 3));
            return b;
        }
    }

    private static Border Box(Control content, double height) => new()
    {
        BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), BorderThickness = new Thickness(1), Padding = new Thickness(6),
        Child = new ScrollViewer { Content = content, Height = height, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
    };

    private static StackPanel Labelled(string what, params Control[] controls)
    {
        var label = Text(what, 14);
        label.Width = 110;
        return Row([label, .. controls]);
    }

    private static TextBlock Text(string text, double size, FontWeight weight = FontWeight.Normal, bool wrap = false) => new()
    {
        Text = text, FontSize = size, FontWeight = weight, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
    };

    private static TextBlock Section(string title)
    {
        var t = Text(title.ToUpperInvariant(), 13, FontWeight.Bold);
        t.Margin = new Thickness(0, 10, 0, 0);
        return t;
    }

    private static StackPanel Row(params Control[] controls)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.AddRange(controls);
        return row;
    }

    private static Button Button(string label, Action onClick)
    {
        var b = new Button { Content = Text(label, 15, FontWeight.SemiBold), Padding = new Thickness(16, 7), MinWidth = 120 };
        b.Click += (_, _) => Hooks.Panel.Run(onClick);
        return b;
    }
}
