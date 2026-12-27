using System.Diagnostics;
using System.Reflection;
using FMOD;
using FMOD.Studio;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Sound;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2Jukebox.Game;

/// <summary>One track being played.</summary>
internal sealed class Voice
{
    public bool IsEvent;
    public EventInstance Event;
    public Channel Channel;
    public FMOD.Sound Stream;
    /// <summary>The sound engine it was made in; the game can start a new one.</summary>
    public nint Made;
    /// <summary>For a game track that would repeat by itself: when it has played once. 0: it ends by itself.</summary>
    public long Ends;
}

/// <summary>
/// Plays music through the game's sound engine (FMOD): the game's own tracks as the events they are, music files as
/// streams. How loud a jukebox is at the player's ears is worked out by the caller, so both kinds are played "at the
/// listener" and only turned up and down.
/// </summary>
internal static class Speaker
{
    private static PropertyInfo? _instance;
    private static FieldInfo? _core, _studio, _options;

    public static void Declare(Feature f)
    {
        var manager = typeof(FMOD.System).Assembly.GetType("Keen.VRage.Audio.AudioManager");
        _instance = manager?.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy);
        f.Need("AudioManager.Instance", () => _instance != null);
        _core = f.NeedField("Keen.VRage.Audio.AudioManager", "_coreSystem");
        _studio = f.NeedField("Keen.VRage.Audio.AudioManager", "_system");
        _options = f.NeedField("Keen.VRage.Audio.AudioManager", "_audioOptionsPart");
    }

    private static bool Engine(out FMOD.System core, out FMOD.Studio.System studio, out float master)
    {
        (core, studio, master) = (default, default, 1);
        if (_instance!.GetValue(null) is not { } manager || _core!.GetValue(manager) is not FMOD.System c || c.handle == 0 || _studio!.GetValue(manager) is not FMOD.Studio.System s)
            return false;
        (core, studio) = (c, s);
        if (_options!.GetValue(manager) is { } options && Bind.ReadAs<float>(options, "MasterBusVolume") is var v and >= 0 and <= 1)
            master = v;
        return true;
    }

    /// <summary>The game's Sound Block tracks whose title starts with "Music". Empty while the world's definitions aren't there yet.</summary>
    public static List<Track> GameTracks()
    {
        var found = new List<Track>();
        foreach (var block in Singleton<DefinitionManager>.Instance.GetDefinitionsOfTypeAndDescendants<SoundBlockDefinition>())
            foreach (var entry in block.AvailableEvents)
            {
                string name = entry.DisplayName.TextId.ToString() ?? "", path = entry.AudioEvent.ToString() ?? "", title = entry.DisplayName.EvaluateText() ?? "";
                // In another language the title may not start with the English word; the name it is filed under still tells.
                bool music = title.StartsWith("Music", StringComparison.OrdinalIgnoreCase) || name.StartsWith("SoundBlockEvent_Music", StringComparison.Ordinal) || name.StartsWith("SoundBlockEvent_CompetitionTrack", StringComparison.Ordinal);
                if (music && path.Length > 0 && found.All(t => t.Source != path))
                    found.Add(new Track("game:" + path, title.Length > 0 ? title : name, path, TrackKind.Game));
            }
        return found;
    }

    /// <summary>Starts a track, silent until Place is called. Null if it can't be played; `why` says why.</summary>
    public static Voice? Start(Track track, out string why)
    {
        why = "";
        if (!Engine(out var core, out var studio, out _))
        {
            why = "the game's sound engine isn't running";
            return null;
        }
        if (track.Kind == TrackKind.Game)
        {
            EventInstance made = default;
            var r = studio.getEvent(track.Source, out var description);
            if (r == RESULT.OK)
                r = description.createInstance(out made);
            if (r == RESULT.OK)
            {
                description.isOneshot(out bool once);
                description.getLength(out int length);
                if (studio.getListenerAttributes(0, out var ear) == RESULT.OK)
                    made.set3DAttributes(ear);
                made.setVolume(0);
                r = made.start();
                if (r == RESULT.OK)
                    return new Voice { IsEvent = true, Event = made, Made = core.handle, Ends = once || length <= 0 ? 0 : Stopwatch.GetTimestamp() + length * Stopwatch.Frequency / 1000 };
                made.release();
            }
            why = r.ToString();
            return null;
        }
        if (!File.Exists(track.Source))
        {
            why = "the file is gone";
            return null;
        }
        var result = core.createStream(track.Source, MODE.CREATESTREAM | MODE._2D | MODE.LOOP_OFF, out var stream);
        if (result == RESULT.OK)
        {
            result = core.playSound(stream, default, true, out var channel);
            if (result == RESULT.OK)
            {
                channel.setVolume(0);
                channel.setPaused(false);
                return new Voice { Channel = channel, Stream = stream, Made = core.handle };
            }
            stream.release();
        }
        why = result.ToString();
        return null;
    }

    /// <summary>loud: 0 to 1 at the player's ears. side: -1 left to 1 right. clear: 1 near, less for the dull sound of far away.</summary>
    public static void Place(Voice v, float loud, float side, float clear)
    {
        if (!Engine(out var core, out var studio, out float master) || core.handle != v.Made)
            return;
        if (v.IsEvent)
        {
            // It is kept at the listener's own place, so that the game's own fading with distance does nothing.
            if (studio.getListenerAttributes(0, out var ear) == RESULT.OK)
                v.Event.set3DAttributes(ear);
            v.Event.setVolume(loud);
            return;
        }
        v.Channel.setVolume(loud * master);
        v.Channel.setPan(side);
        v.Channel.setLowPassGain(clear);
    }

    /// <summary>Has it played to its end (or was its sound engine shut down)?</summary>
    public static bool Done(Voice v)
    {
        if (!Engine(out var core, out _, out _) || core.handle != v.Made)
            return true;
        if (v.IsEvent)
            return v.Event.getPlaybackState(out var state) != RESULT.OK || state == PLAYBACK_STATE.STOPPED || (v.Ends > 0 && Stopwatch.GetTimestamp() > v.Ends);
        return v.Channel.isPlaying(out bool on) != RESULT.OK || !on;
    }

    public static void Stop(Voice v)
    {
        if (_instance == null || !Engine(out var core, out _, out _) || core.handle != v.Made)
            return;     // what was made in an engine that is gone went with it
        if (v.IsEvent)
        {
            v.Event.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
            v.Event.release();
        }
        else
        {
            v.Channel.stop();
            v.Stream.release();
        }
    }
}
