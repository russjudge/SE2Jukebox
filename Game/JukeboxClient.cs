using System.Diagnostics;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Render;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.CoreData;
using Keen.VRage.Library.Utils;
using Keen.VRage.Library.Filesystem;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Render.Data;
using Keen.VRage.Render.EngineComponents;
using SE2Core;

namespace SE2Jukebox.Game;

/// <summary>
/// Client tick: what the player sees and hears of every jukebox. The cabinet is drawn by the game; the record changer and
/// the lamps are a model of their own because they move and light up. With power a jukebox picks a track at random, takes
/// 4.5 seconds to put the record on, plays it to the end, puts the record back and picks the next.
/// </summary>
internal static class JukeboxClient
{
    private const string Load = "load", Play = "play";
    private const float UnloadSeconds = 1.5f;    // putting the record back: the loading movement backwards, faster
    private const double PoseWithin = 120;        // metres from the camera; farther away nobody sees the mechanism move

    private enum Phase { Idle, Loading, Playing, Unloading }

    private sealed class Player
    {
        public RootEntity Root;
        public ModelEntity Model;
        public bool Lit, Seen, Still = true;
        /// <summary>It played its whole list and isn't set to repeat it.</summary>
        public bool Finished;
        /// <summary>The server's number for this jukebox; 0 until it is found.</summary>
        public int Id;
        public Phase Phase;
        /// <summary>Seconds into the loading movement, or into the track.</summary>
        public double T;
        public Track? Current;
        public string? Last;
        public Voice? Voice;
        public readonly ShuffleBag Bag = new();
        public JukeboxSettings? ListOf;
        public IReadOnlyList<Track>? ListFrom;
        public List<Track> List = new();
        public NowPlaying? Told;
    }

    private static readonly Dictionary<PowerableBlockComponent, Player> All = new();
    private static JukeboxClip? _clip;
    private static Session? _client;
    private static ClientPlayersSessionComponent? _players;
    private static List<Track>? _bundled;
    private static long _last, _nextLook;
    private static bool _said, _exiting, _gameTracks;
    private static int _looks;

    public static string MusicFolder => Path.Combine(Path.GetDirectoryName(typeof(JukeboxClient).Assembly.Location) ?? AppContext.BaseDirectory, "Music");

    public static void Tick(Session client)
    {
        if (_exiting)
            return;
        if (!ReferenceEquals(client, _client))
        {
            Leave();
            _client = client;
            _players = client.SessionComponents.Components.OfType<ClientPlayersSessionComponent>().FirstOrDefault();
        }
        long now = Stopwatch.GetTimestamp();
        float dt = _last == 0 ? 0 : Math.Clamp((float)(now - _last) / Stopwatch.Frequency, 0, .25f);
        _last = now;
        FindMusic(now);

        var blocks = Jukeboxes.Client;
        if (blocks.Length == 0 && All.Count == 0)
            return;
        var camera = Camera();
        var views = JukeboxBoard.Jukeboxes;
        var skips = new HashSet<int>();
        while (JukeboxBoard.Skips.TryDequeue(out int id))
            skips.Add(id);
        foreach (var p in All.Values)
            p.Seen = false;
        foreach (var block in blocks)
        {
            if (!ReferenceEquals(block.Entity.Scene, client.Scene) || !block.Functional || !Alive(block.Entity))
                continue;
            var place = block.Entity.Data.GetWorldTransform();
            if (!All.TryGetValue(block, out var p))
                All[block] = p = Make(place);
            p.Seen = true;
            var view = Find(p, block, place.Position, views);
            bool on = view != null && block.Enabled && block.Supplied;
            Step(p, view, on, dt, skips.Contains(p.Id));
            double far = camera is { } c ? Vector3D.Distance(c.Position, place.Position) : double.MaxValue;
            if (p.Voice != null && view != null)
                Hear(p.Voice, view.Settings, place.Position, far, camera);
            Tell(p, on);

            if (p.Lit != on)
            {
                p.Model.Dispose();
                p.Model = Model(p.Root, on);
                p.Lit = on;
                Pose(p);
            }
            p.Root.UpdateTransform(place);
            if (p.Phase != Phase.Idle)
            {
                p.Still = false;
                if (far < PoseWithin)
                    Pose(p);
            }
            else if (!p.Still)
            {
                p.Still = true;     // back where it rests
                Pose(p);
            }
        }
        List<PowerableBlockComponent>? gone = null;
        foreach (var (block, p) in All)
            if (!p.Seen)
                (gone ??= new()).Add(block);
        if (gone != null)
            foreach (var block in gone)
            {
                Remove(All[block]);
                All.Remove(block);
            }
    }

    /// <summary>The music every jukebox starts with: the game's own "Music" tracks, known once a world's definitions are
    /// loaded, and the files in Music\ beside the DLL.</summary>
    private static void FindMusic(long now)
    {
        if (_gameTracks || now < _nextLook)
            return;
        _nextLook = now + 2 * Stopwatch.Frequency;
        _bundled ??= Catalog.Bundled(MusicFolder);
        var game = Speaker.GameTracks();
        _gameTracks = game.Count > 0 || ++_looks >= 10;
        if (game.Count == 0 && !_gameTracks && Catalog.BuiltIn.Count > 0)
            return;
        Catalog.BuiltIn = game.Concat(_bundled).OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
        if (_gameTracks)
            Log.Write($"Music: {game.Count} of the game's own tracks, {_bundled.Count} files in Music\\.");
    }

    private static WorldTransform? Camera()
    {
        var eye = _players?.LocalPlayerController?.CameraSystem?.RenderCameraEntity;
        return eye?.CompositionData == null ? null : eye.Data.GetWorldTransform();
    }

    /// <summary>What the server knows about this jukebox. The two copies of a ship share no id: the same cells in the
    /// grid, and of those the nearest.</summary>
    private static JukeboxView? Find(Player p, PowerableBlockComponent block, Vector3D here, IReadOnlyList<JukeboxView> views)
    {
        if (p.Id != 0)
        {
            foreach (var v in views)
                if (v.Id == p.Id)
                    return v;
            p.Id = 0;
        }
        if (block.Entity.TryGet<CubeBlockComponent>() is not { } cube)
            return null;
        JukeboxView? found = null;
        double best = 150 * 150;
        foreach (var v in views)
            if (v.CellMin == cube.AABB.Min && v.CellMax == cube.AABB.Max && Vector3D.DistanceSquared(v.At, here) is var d && d < best && All.Values.All(o => o.Id != v.Id))
                (best, found) = (d, v);
        p.Id = found?.Id ?? 0;
        return found;
    }

    private static void Step(Player p, JukeboxView? view, bool on, float dt, bool skip)
    {
        float loading = _clip!.Length(Load);
        if (view != null && (!ReferenceEquals(view.Settings, p.ListOf) || !ReferenceEquals(Catalog.BuiltIn, p.ListFrom)))
        {
            (p.ListOf, p.ListFrom) = (view.Settings, Catalog.BuiltIn);
            p.List = Catalog.Playlist(view.Settings);
        }
        bool wanted = on && !skip && p.Current != null && p.List.Any(t => t.Id == p.Current.Id);
        switch (p.Phase)
        {
            case Phase.Idle:
                // A list that isn't repeated is played again after "Next track", after being switched off and on, or with repeat on.
                if (!on || skip || view!.Settings.Repeat)
                    p.Finished = false;
                if (!on || p.Finished)
                    break;
                if (p.Bag.Next(p.List, p.Last, view!.Settings.Shuffle, view.Settings.Repeat) is { } next)
                    (p.Current, p.Phase, p.T) = (next, Phase.Loading, 0);
                else
                    p.Finished = p.List.Count > 0;
                break;
            case Phase.Loading:
                if (!wanted)
                    p.Phase = Phase.Unloading;
                else if ((p.T += dt) >= loading)
                {
                    p.Voice = Speaker.Start(p.Current!, out string why);
                    Log.Write(p.Voice != null ? $"Jukebox {p.Id} plays '{p.Current!.Title}'." : $"Jukebox {p.Id} can't play '{p.Current!.Title}': {why}.");
                    p.Last = p.Current.Id;
                    (p.Phase, p.T) = p.Voice != null ? (Phase.Playing, 0) : (Phase.Unloading, loading);
                }
                break;
            case Phase.Playing:
                p.T += dt;
                if (!wanted || p.Voice == null || Speaker.Done(p.Voice))
                {
                    Hush(p);
                    (p.Phase, p.T) = (Phase.Unloading, loading);
                }
                break;
            case Phase.Unloading:
                if ((p.T -= dt * loading / UnloadSeconds) <= 0)
                    (p.Phase, p.T, p.Current) = (Phase.Idle, 0, null);
                break;
        }
    }

    private static void Hear(Voice voice, JukeboxSettings s, Vector3D at, double far, WorldTransform? camera)
    {
        if (camera is not { } c)
        {
            Speaker.Place(voice, 0, 0, 1);
            return;
        }
        float loud = s.Volume / 100f * Hearing.Loudness(far, s.Range);
        var right = Vector3.Transform(Vector3.Right, c.Orientation);
        double side = far < .5 ? 0 : Vector3D.Dot((at - c.Position) / far, (Vector3D)right) * Math.Min(1, far / 3);
        Speaker.Place(voice, loud, (float)(side * .7), (float)Math.Clamp(1.1 - .8 * far / s.Range, .25, 1));
    }

    /// <summary>For the terminal.</summary>
    private static void Tell(Player p, bool on)
    {
        if (p.Id == 0)
            return;
        var now = p.Phase switch
        {
            Phase.Playing => new NowPlaying("Playing", p.Current?.Title ?? ""),
            Phase.Loading => new NowPlaying("Putting on", p.Current?.Title ?? ""),
            Phase.Unloading => new NowPlaying(on ? "Changing the record" : "Off", ""),
            _ => new NowPlaying(!on ? "Off" : p.List.Count == 0 ? "No music on its list" : p.Finished ? "Played its whole list. \"Next track\" starts it again" : "Choosing a record", ""),
        };
        if (now != p.Told)
            JukeboxBoard.Playing[p.Id] = p.Told = now;
    }

    private static void Hush(Player p)
    {
        if (p.Voice != null)
            Speaker.Stop(p.Voice);
        p.Voice = null;
    }

    private static bool Alive(Entity e) => e.CompositionData != null && e.Data.Scene is { } scene && scene.IsEntityAlive(e.DEntity) && !e.Data.Has<StagingTag>();

    private static Player Make(WorldTransform place)
    {
        _clip ??= JukeboxClip.Read(Path.Combine(JukeboxBlock.Folder, "JukeboxLife.anim"));
        var p = new Player();
        p.Root = RenderEngineComponent.Instance.RenderContracts.CreateRootEntity("Jukebox", place);
        p.Model = Model(p.Root, false);
        Pose(p);
        if (!_said)
        {
            _said = true;
            Log.Write($"First jukebox drawn: {_clip.Bones} bones.");
        }
        return p;
    }

    private static ModelEntity Model(RootEntity root, bool lit)
    {
        Guid model = JukeboxBlock.Life(lit);
        return RenderEngineComponent.Instance.RenderContracts.CreateModelEntity("Jukebox mechanism", new ResourceHandle(in model), RelativeTransform.Identity, root, RenderFlags.Visible);
    }

    private static void Pose(Player p)
    {
        // The renderer takes the buffer over and gives it back to the pool itself.
        var bones = Keen.VRage.Library.Memory.Buffer.CreateCleared<Matrix>(_clip!.Bones, Allocator.Pool);
        bool playing = p.Phase == Phase.Playing;
        for (int b = 0; b < _clip.Bones; b++)
            bones[b] = _clip.Pose(playing ? Play : Load, p.Phase == Phase.Idle ? 0 : p.T, b, playing);
        p.Model.SetBoneTransformations(bones);
    }

    private static void Remove(Player p)
    {
        Hush(p);
        if (p.Id != 0)
            JukeboxBoard.Playing.TryRemove(p.Id, out _);
        if (p.Model.IsValid)
            p.Model.Dispose();
        if (p.Root.IsValid)
            p.Root.Dispose();
    }

    public static void Leave()
    {
        foreach (var p in All.Values)
            Remove(p);
        All.Clear();
        JukeboxBoard.Playing.Clear();
        JukeboxBoard.Skips.Clear();
        _client = null;
        _players = null;
        _last = 0;
    }

    /// <summary>The game is about to quit: the renderer and the sound engine still listen now, soon they don't. Nothing is made after this.</summary>
    public static void Exit()
    {
        _exiting = true;
        Leave();
    }
}
