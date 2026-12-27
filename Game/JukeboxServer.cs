using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Lcd;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.CoreData;
using Keen.VRage.Library.Utils;
using Keen.VRage.Multiplayer.SecureIds;
using SE2Core;

namespace SE2Jukebox.Game;

/// <summary>Server tick: keeps every jukebox's settings, where the save keeps them, and tells the client's side about them.</summary>
internal static class JukeboxServer
{
    private const int TellEvery = 20;     // ticks

    private static Session? _session;
    private static int _tick, _told;
    private static object? _asked;

    public static void Tick(Session server)
    {
        if (!ReferenceEquals(server, _session))
        {
            Leave();
            _session = server;
        }
        var all = Jukeboxes.Server;
        bool changed = false;
        while (JukeboxBoard.Commands.TryDequeue(out var c))
        {
            if (all.FirstOrDefault(x => x.Id == c.Id) is not { } target)
                continue;
            Load(target);
            target.Settings = c.Change(target.Settings).Checked();
            SettingsStore.Set(target.Block, target.Settings);
            changed = true;
        }
        if (changed || all.Length != _told || ++_tick % TellEvery == 0)
            Tell(server, all);
        FindSelected(server);
    }

    /// <summary>The world was left.</summary>
    public static void Leave()
    {
        if (_session == null)
            return;
        _session = null;
        _asked = null;
        _told = 0;
        JukeboxBoard.Commands.Clear();
        JukeboxBoard.Jukeboxes = Array.Empty<JukeboxView>();
        JukeboxBoard.Found = null;
    }

    private static void Load(ServerJukebox j)
    {
        if (j.Loaded)
            return;
        j.Loaded = true;
        j.Settings = SettingsStore.Of(j.Block);
        Log.Write($"Jukebox {j.Id}: volume {j.Settings.Volume}%, heard to {j.Settings.Range} m, {j.Settings.Removed.Length / Track.KeyLength} tracks taken off, {j.Settings.Added.Length} added.");
    }

    private static void Tell(Session server, ServerJukebox[] all)
    {
        _told = all.Length;
        var views = new List<JukeboxView>(all.Length);
        foreach (var j in all)
        {
            try
            {
                var e = j.Block.Entity;
                if (!ReferenceEquals(e.Scene, server.Scene) || !Alive(e) || e.TryGet<CubeBlockComponent>() is not { } cube)
                    continue;
                Load(j);
                Show(j);
                views.Add(new JukeboxView(j.Id, j.Settings, cube.AABB.Min, cube.AABB.Max, e.Data.GetWorldTransform().Position));
            }
            catch (Exception ex)
            {
                // one block being taken apart must not stop the others
                Log.Write($"Jukebox {j.Id}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        JukeboxBoard.Jukeboxes = views;
    }

    /// <summary>The display beside the turntable is one of the game's own LCD screens: tell it what is playing.</summary>
    private static void Show(ServerJukebox j)
    {
        string text = j.Block.Working && JukeboxBoard.Playing.TryGetValue(j.Id, out var now) ? Display.Text(now) : "";
        if (text == j.Shown || j.Block.Entity.TryGet<LcdMultiPanelComponent>() is not { SurfaceCount: > 0 } lcd)
            return;
        if (lcd.GetSurfaceState(0).Content == LcdPanelContent.None)
        {
            // A new jukebox. After this its look is the player's to change, in the game's own screen settings.
            lcd.SetSurfaceContent(0, LcdPanelContent.TextAndImage);
            lcd.SetSurfaceFontSize(0, Display.FontSize);
            lcd.SetSurfacePadding(0, Display.Padding);
            lcd.SetSurfaceTextColor(0, new ColorSRGB((byte)255, (byte)176, (byte)64, (byte)255));
            lcd.SetSurfaceBackgroundColor(0, new ColorSRGB((byte)8, (byte)6, (byte)4, (byte)255));
            lcd.SetSurfaceHorizontalAlignment(0, HorizontalAlignment.Center);
            lcd.SetSurfaceVerticalAlignment(0, VerticalAlignment.Center);
        }
        lcd.SetSurfaceText(0, text);
        j.Shown = text;
    }

    private static bool Alive(Entity e) => e.CompositionData != null && e.Data.Scene is { } scene && scene.IsEntityAlive(e.DEntity) && !e.Data.Has<StagingTag>();

    /// <summary>The terminal knows blocks by secure ids; find out which jukebox the selected one is.</summary>
    private static void FindSelected(Session server)
    {
        if (JukeboxBoard.Selected is not EntityId key || key.Equals(_asked))
            return;
        _asked = key;
        var entity = server.SessionComponents.Components.OfType<ISecureEntityIds>().FirstOrDefault()?.TryGetEntity(key, null);
        if (entity?.TryGet<PowerableBlockComponent>() is { } block && Jukeboxes.Find(block) is { } j)
            JukeboxBoard.Found = new FoundJukebox(key, j.Id);
    }
}
