using System.Text.Json;

namespace SE2Jukebox;

public enum TrackKind
{
    /// <summary>One of the game's own tracks: Source is the name the game's sound engine knows it by.</summary>
    Game,
    /// <summary>A music file that came with the jukebox: Source is its full path.</summary>
    Bundled,
    /// <summary>A music file of the player's: Source is its full path.</summary>
    User,
}

/// <summary>One piece of music a jukebox can play.</summary>
public sealed record Track(string Id, string Title, string Source, TrackKind Kind)
{
    public const int KeyLength = 8;

    public bool IsUser => Kind == TrackKind.User;

    /// <summary>Short and the same in every session: what a jukebox's saved list of removed tracks holds.</summary>
    public string Key { get; } = Hash(Id);

    public static Track OfUser(string path) => new("user:" + path.ToLowerInvariant(), Path.GetFileNameWithoutExtension(path), path, TrackKind.User);

    private static string Hash(string text)
    {
        uint h = 2166136261;
        foreach (char c in text)
            h = (h ^ c) * 16777619;
        return h.ToString("x8");
    }
}

/// <summary>All the music there is: what every new jukebox has on its list, and the player's own files.</summary>
public static class Catalog
{
    public static readonly string[] Kinds = [".mp3", ".ogg", ".wav", ".flac"];

    /// <summary>The game's "Music" tracks and the files in Music\ beside the DLL, by title. Replaced whole, never changed.</summary>
    public static volatile IReadOnlyList<Track> BuiltIn = [];

    /// <summary>Where the player puts music files to have them offered on every jukebox.</summary>
    public static string UserFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SpaceEngineers2", "Jukebox", "My Music");

    /// <summary>The files that came with the jukebox, as Art\convert_music.py listed them.</summary>
    public static List<Track> Bundled(string folder)
    {
        var found = new List<Track>();
        var list = Path.Combine(folder, "tracks.json");
        if (!File.Exists(list))
            return found;
        using var doc = JsonDocument.Parse(File.ReadAllText(list));
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            string? id = e.GetProperty("id").GetString(), title = e.GetProperty("title").GetString(), file = e.GetProperty("file").GetString();
            if (id == null || title == null || file == null)
                continue;
            var path = Path.Combine(folder, file.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(path))
                found.Add(new Track(id, title, path, TrackKind.Bundled));
        }
        return found;
    }

    /// <summary>What this jukebox plays: the music it came with, less what was taken off, and the player's own files.</summary>
    public static List<Track> Playlist(JukeboxSettings s)
    {
        var list = BuiltIn.Where(t => !s.IsRemoved(t.Key)).ToList();
        list.AddRange(s.Added.Select(Track.OfUser));
        return list;
    }

    /// <summary>What could be put on its list: built-in tracks that were taken off, and files in the player's music folder.</summary>
    public static List<Track> Offered(JukeboxSettings s, IReadOnlyList<string> userFiles)
    {
        var list = BuiltIn.Where(t => s.IsRemoved(t.Key)).ToList();
        list.AddRange(userFiles.Where(f => !s.Added.Contains(f, StringComparer.OrdinalIgnoreCase)).Select(Track.OfUser));
        return list;
    }

    public static bool IsMusicFile(string path) => Kinds.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>The music files in the player's folder (made if it isn't there), also in folders inside it.</summary>
    public static List<string> UserFiles()
    {
        try
        {
            Directory.CreateDirectory(UserFolder);
            return Directory.EnumerateFiles(UserFolder, "*", SearchOption.AllDirectories).Where(IsMusicFile).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).Take(2000).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

/// <summary>Which track comes next: every track of the list once, in a random order or in the list's own, then all of them again.</summary>
public sealed class ShuffleBag
{
    private readonly HashSet<string> _played = new();
    private readonly Random _chance = new();

    /// <summary>The next track to play. Null when the list is empty, and when every track was played and the list isn't
    /// to repeat: the call after that starts the list again. `last` is not played twice in a row if there is anything else.</summary>
    public Track? Next(IReadOnlyList<Track> playlist, string? last, bool shuffle, bool repeat)
    {
        if (playlist.Count == 0)
            return null;
        var left = playlist.Where(t => !_played.Contains(t.Id)).ToList();
        if (left.Count == 0)
        {
            bool done = _played.Count > 0 && !repeat;
            _played.Clear();
            if (done)
                return null;
            left.AddRange(playlist);
            if (shuffle && left.Count > 1)
                left.RemoveAll(t => t.Id == last);
        }
        var next = shuffle ? left[_chance.Next(left.Count)] : left[0];
        _played.Add(next.Id);
        return next;
    }

    /// <summary>The list starts again from its beginning.</summary>
    public void Restart() => _played.Clear();
}
/// <summary>How loud a jukebox is for somebody at a distance.</summary>
public static class Hearing
{
    /// <summary>1 beside it, falling to 0 at the edge of its range.</summary>
    public static float Loudness(double distance, double range)
    {
        double x = range <= 0 ? 1 : distance / range;
        return x >= 1 ? 0 : (float)((1 - x) * (1 - x));
    }
}
