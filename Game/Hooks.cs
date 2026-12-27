using Keen.Game2.Client.UI.TerminalScreen.ControlPanel.Views;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2Jukebox.Game;

/// <summary>
/// The plugin's features and every game hook/member each one needs. SE2Core checks everything exists before
/// patching, then patches only complete features (one ON/OFF log line each).
///
///   Block     - the Jukebox, added to the game's world definitions as they load.
///   Settings  - each jukebox's volume, range and list of tracks, kept in the save with the block.
///   Jukeboxes - which jukeboxes are in the world, and the server tick that keeps their settings.
///   Music     - the client tick that moves the record changer and plays the music.
///   Panel     - the selected jukebox's settings on the terminal's Control page.
/// </summary>
[FeatureDeclarations]
internal static class Hooks
{
    public static Feature Block = null!, Settings = null!, All = null!, Music = null!, Panel = null!;
    private static bool _watchingExit;

    public static void Declare()
    {
        Block = Feature.Define("Jukebox block", JukeboxBlock.Declare);
        Settings = Feature.Define("Settings kept with saves", SettingsStore.Declare, Block);
        All = Feature.Define("Jukeboxes", f =>
        {
            Jukeboxes.Declare(f);
            f.Postfix(typeof(PowerableBlockComponent), "OnAddedToScene", typeof(Hooks), nameof(AddedPostfix));
            f.Prefix(typeof(PowerableBlockComponent), "OnBeforeRemovedFromScene", typeof(Hooks), nameof(RemovedPrefix));
            f.Prefix(typeof(Scene), "Tick", typeof(Hooks), nameof(SceneTickPrefix));
        }, Settings);
        Music = Feature.Define("Music and the record changer", f =>
        {
            Speaker.Declare(f);
            f.Postfix(typeof(Scene), "Tick", typeof(Hooks), nameof(SceneTickPostfix));
        }, All);
        Panel = Feature.Define("Jukebox settings on the Control page",
            f => f.Postfix(typeof(BlockControlsScreen), ".ctor", typeof(Hooks), nameof(BlockControlsPostfix)), All);
    }

    /// <summary>Engine thread, 1 Hz (called by the plugin's pump).</summary>
    public static void Tick()
    {
        if (!_watchingExit)
        {
            _watchingExit = true;
            Singleton<VRageCore>.Instance.OnApplicationExiting += OnExit;
        }
        if (!All.On && Jukeboxes.Any)
            Jukeboxes.Stop();
        if (Sessions.Server == null || !All.On)
            JukeboxServer.Leave();
        if (Sessions.Client == null || !Music.On)
            JukeboxClient.Leave();
    }

    /// <summary>The game's own announcement that it quits, before it takes anything apart. Must never stop it from quitting.</summary>
    private static void OnExit()
    {
        try { JukeboxClient.Exit(); }
        catch (Exception e) { Log.Write($"Cleaning up at exit failed: {e.Message}"); }
    }

    /// <summary>Every powered block of the client and the server passes here, so these two only compare a GUID.</summary>
    private static void AddedPostfix(PowerableBlockComponent __instance)
    {
        if (__instance.Definition is { } d && JukeboxBlock.IsJukebox(d.Guid))
            Jukeboxes.Added(__instance);
    }

    private static void RemovedPrefix(PowerableBlockComponent __instance)
    {
        if (__instance.Definition is { } d && JukeboxBlock.IsJukebox(d.Guid))
            Jukeboxes.Removed(__instance);
    }

    /// <summary>Every scene tick (client, server and others). Must stay cheap for scenes that aren't ours.</summary>
    private static void SceneTickPrefix(Scene __instance)
    {
        var server = Sessions.Server;
        if (server != null && ReferenceEquals(__instance, server.Scene))
            All.Run(() => JukeboxServer.Tick(server));
    }

    /// <summary>After it: the ships are where they will be drawn.</summary>
    private static void SceneTickPostfix(Scene __instance)
    {
        var client = Sessions.Client;
        if (client != null && ReferenceEquals(__instance, client.Scene))
            Music.Run(() => JukeboxClient.Tick(client));
    }

    private static void BlockControlsPostfix(BlockControlsScreen __instance) => Panel.Run(() => JukeboxPanel.AddTo(__instance));
}
