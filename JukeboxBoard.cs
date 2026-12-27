using System.Collections.Concurrent;
using Keen.VRage.Library.Mathematics;

namespace SE2Jukebox;

/// <summary>One jukebox as the server last saw it. Never changed, only replaced.</summary>
/// <param name="CellMin">The grid cells it takes up; with where it is, what finds the player's copy of it.</param>
public sealed record JukeboxView(int Id, JukeboxSettings Settings, Vector3I CellMin, Vector3I CellMax, Vector3D At);

/// <summary>What a jukebox is doing, for the terminal.</summary>
public sealed record NowPlaying(string Status, string Title);

/// <summary>Which jukebox a selected block is.</summary>
public sealed record FoundJukebox(object Key, int Id);

public sealed record JukeboxCommand(int Id, Func<JukeboxSettings, JukeboxSettings> Change);

/// <summary>Where the threads meet: immutable snapshots one way, queues of commands the other.</summary>
public static class JukeboxBoard
{
    public static volatile IReadOnlyList<JukeboxView> Jukeboxes = Array.Empty<JukeboxView>();
    /// <summary>Set by the UI: the id the terminal gave the selected jukebox, if one is.</summary>
    public static volatile object? Selected;
    /// <summary>The server's answer to that.</summary>
    public static volatile FoundJukebox? Found;
    public static readonly ConcurrentQueue<JukeboxCommand> Commands = new();
    /// <summary>Set by the UI: these jukeboxes go on to their next track.</summary>
    public static readonly ConcurrentQueue<int> Skips = new();
    /// <summary>By jukebox id. Written by the client's tick.</summary>
    public static readonly ConcurrentDictionary<int, NowPlaying> Playing = new();
}

/// <summary>What the small screen beside the turntable says.</summary>
public static class Display
{
    public const float FontSize = 26, Padding = 6;     // of its 512 x 128 pixels: three lines of about 38 letters

    /// <summary>The track that is being put on or played; nothing otherwise.</summary>
    public static string Text(NowPlaying? now) => now == null || now.Title.Length == 0 ? "" : Plain(now.Title);

    /// <summary>The game reads a screen's text as Markdown: keep a title's punctuation from being taken for it.</summary>
    private static string Plain(string text)
    {
        var plain = new System.Text.StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            if (c is '\r' or '\n')
            {
                plain.Append(' ');
                continue;
            }
            if (c < 128 && char.IsPunctuation(c) || char.IsSymbol(c) && c < 128)
                plain.Append('\\');
            plain.Append(c);
        }
        return plain.ToString();
    }
}
