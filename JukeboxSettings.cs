using System.Text;
using System.Text.Json;

namespace SE2Jukebox;

/// <summary>
/// Everything the player sets on one jukebox, but for on/off, which is the block's own switch.
/// Kept with the block itself: see Game\SettingsStore.
/// </summary>
public sealed record JukeboxSettings
{
    public const int MaxRange = 500, MaxAdded = 200;

    /// <summary>Percent, 0 to 100.</summary>
    public int Volume { get; init; } = 60;
    /// <summary>How far it can be heard, in metres.</summary>
    public int Range { get; init; } = 50;
    /// <summary>Random order; if not, the order of the list.</summary>
    public bool Shuffle { get; init; } = true;
    /// <summary>After the last track of the list it starts again; if not, it stops there.</summary>
    public bool Repeat { get; init; } = true;
    /// <summary>The tracks it came with that were taken off its list: their keys (8 letters each), one after the other.</summary>
    public string Removed { get; init; } = "";
    /// <summary>The player's own music files on its list: full paths.</summary>
    public string[] Added { get; init; } = [];

    public bool IsRemoved(string key) => Find(key) >= 0;

    private int Find(string key)
    {
        for (int i = 0; i + Track.KeyLength <= Removed.Length; i += Track.KeyLength)
            if (string.CompareOrdinal(Removed, i, key, 0, Track.KeyLength) == 0)
                return i;
        return -1;
    }

    /// <summary>Takes a track off the list, whichever kind it is.</summary>
    public JukeboxSettings Without(Track track) => track.IsUser
        ? this with { Added = Added.Where(a => !a.Equals(track.Source, StringComparison.OrdinalIgnoreCase)).ToArray() }
        : IsRemoved(track.Key) ? this : this with { Removed = Removed + track.Key };

    /// <summary>Puts a track on the list.</summary>
    public JukeboxSettings With(Track track)
    {
        if (!track.IsUser)
            return Find(track.Key) is var at and >= 0 ? this with { Removed = Removed.Remove(at, Track.KeyLength) } : this;
        return Added.Contains(track.Source, StringComparer.OrdinalIgnoreCase) || Added.Length >= MaxAdded ? this : this with { Added = [.. Added, track.Source] };
    }

    /// <summary>The same with every value inside its limits.</summary>
    public JukeboxSettings Checked() => this with
    {
        Volume = Math.Clamp(Volume, 0, 100), Range = Math.Clamp(Range, 1, MaxRange),
        Removed = Removed is { } r && r.Length % Track.KeyLength == 0 ? r : "",
        Added = (Added ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxAdded).ToArray(),
    };

    /// <summary>Marks where a block's name ends and its settings begin. Never typed, never shown.</summary>
    private const string Mark = "\u2063\u2063J1:";

    public static string Append(string? name, JukeboxSettings s) =>
        Strip(name) + Mark + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(s));

    public static string Strip(string? name)
    {
        name ??= "";
        int at = name.IndexOf(Mark, StringComparison.Ordinal);
        return at < 0 ? name : name[..at];
    }

    /// <summary>Null when the name carries no settings, or ones that can't be read.</summary>
    public static JukeboxSettings? Read(string? name)
    {
        int at = name?.IndexOf(Mark, StringComparison.Ordinal) ?? -1;
        if (at < 0)
            return null;
        try
        {
            return JsonSerializer.Deserialize<JukeboxSettings>(Encoding.UTF8.GetString(Convert.FromBase64String(name![(at + Mark.Length)..])))?.Checked();
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return null;
        }
    }
}
