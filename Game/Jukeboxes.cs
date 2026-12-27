using System.Reflection;
using Keen.Game2.Simulation.GameSystems.EntityConfigurators;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using SE2Core;

namespace SE2Jukebox.Game;

/// <summary>One jukebox on the server, with what the player set on it.</summary>
internal sealed class ServerJukebox(PowerableBlockComponent block, int id)
{
    public readonly PowerableBlockComponent Block = block;
    public readonly int Id = id;
    public JukeboxSettings Settings = new();
    /// <summary>Its settings were taken from what the save holds.</summary>
    public bool Loaded;
    /// <summary>What its display was last told to say.</summary>
    public string? Shown;
}

/// <summary>The jukeboxes that are in the world, one list for the server's blocks and one for the client's.</summary>
internal static class Jukeboxes
{
    private static readonly object Gate = new();
    private static readonly Dictionary<PowerableBlockComponent, ServerJukebox> OnServer = new();
    private static readonly HashSet<PowerableBlockComponent> OnClient = new();
    private static volatile ServerJukebox[] _server = [];
    private static volatile PowerableBlockComponent[] _client = [];
    private static FieldInfo? _side;
    private static int _nextId;

    public static ServerJukebox[] Server => _server;
    public static PowerableBlockComponent[] Client => _client;
    public static bool Any => _server.Length + _client.Length > 0;

    public static void Declare(Feature f) => _side = f.NeedField(typeof(PowerableBlockComponent), "_serverInfoProvider");

    private static bool IsServer(PowerableBlockComponent block) => _side!.GetValue(block) is ServerInfoProvider { IsServer: true };

    public static void Added(PowerableBlockComponent block)
    {
        bool server = IsServer(block);
        lock (Gate)
        {
            if (server)
            {
                OnServer[block] = new ServerJukebox(block, Interlocked.Increment(ref _nextId));
                _server = [.. OnServer.Values];
            }
            else
            {
                OnClient.Add(block);
                _client = [.. OnClient];
            }
        }
    }

    public static void Removed(PowerableBlockComponent block)
    {
        lock (Gate)
        {
            if (OnServer.Remove(block))
                _server = [.. OnServer.Values];
            else if (OnClient.Remove(block))
                _client = [.. OnClient];
        }
    }

    /// <summary>The feature switched itself off: nothing tells us of removed blocks any more.</summary>
    public static void Stop()
    {
        lock (Gate)
        {
            OnServer.Clear();
            OnClient.Clear();
            _server = [];
            _client = [];
        }
    }

    public static ServerJukebox? Find(PowerableBlockComponent block)
    {
        lock (Gate)
            return OnServer.GetValueOrDefault(block);
    }
}
