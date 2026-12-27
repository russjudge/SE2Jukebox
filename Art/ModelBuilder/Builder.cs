using System.Collections.Immutable;
using Keen.VRage.ContentPipeline.Project.Features.AssetProcessing;
using Keen.VRage.ContentPipeline.Models;
using Keen.VRage.ContentPipeline.ModelsBase;
using Keen.VRage.Core.EngineComponents.Utils;
using Keen.VRage.Core.Model;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Library.Memory;
using Keen.VRage.Library.Reflection;
using Keen.VRage.Library.Utils;
using Keen.VRage.Physics;
using Keen.VRage.Physics.Colliders;
using Keen.VRage.Physics.Havok;

static class Builder
{
    const string Block = "Jukebox250", Body = "7b3e91d4-5c2a-4f18-9a6d-3e84c1f70020";
    // our own material, and the game's own by the names used in Blender
    static readonly Dictionary<string, string> Whole = new()
    {
        ["JukeboxBody"] = Body, ["JukeboxScreen"] = "73b146d6-2a17-405c-ac00-dd7ddb4454d6", /* the stock switched-off screen */ ["ClearGlass"] = "30072ea8-c740-4a4c-8c5c-1276d102d939", ["BrushedMetal"] = "0c3be477-8bff-4e2c-8a0e-d7d842905ae9",
    };
    static readonly Dictionary<string, string> Broken = new()
    {
        ["JukeboxBody"] = Body, ["JukeboxScreen"] = "73b146d6-2a17-405c-ac00-dd7ddb4454d6", ["ClearGlass"] = "8badb36c-3551-4f48-b1c1-b86c34bed900", /* cracked window glass */ ["BrushedMetal"] = "d2d76bf2-2c7c-4798-8eec-c515c07b84cc",
    };

    // In metres, on the 0.25 m cells: the whole 2.5 m cell, and the box round the jukebox itself (see build_jukebox.py's BLOCK line).
    static readonly (Vector3 Min, Vector3 Max) Cell = (new(-1.125f), new(1.375f)), Cabinet = (new(-0.262f, -1.125f, -1.105f), new(0.512f, 0.379f, -0.451f));

    public static int Run(string fbx, string output)
    {
        var physics = VRageHavok.Create((s, m) => { if (s >= Keen.VRage.Library.Diagnostics.LogSeverity.Warning) Console.WriteLine($"  physics {s}: {m}"); });
        // the engine part keeps its services in its own execution context; work inside that one
        var inner = ((Keen.VRage.DCS.Components.Component)physics).Entity.Get<SelfContainedEngineComponent>();
        ExecutionContext.Restore((ExecutionContext)typeof(SelfContainedEngineComponent).GetField("_context", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(inner));
        if (!BumpAllocator.Instance.Initialized) BumpAllocator.Instance.Initialize();
        var loader = new ModelProcessorLoader(physics);
        Directory.CreateDirectory(output);
        byte[] Bytes((Vector3 Min, Vector3 Max) b)
        {
            var args = new BoxColliderArgs(new OrientedBoundingBox((b.Min + b.Max) * 0.5f, (b.Max - b.Min) * 0.5f, Quaternion.Identity));
            args.ConvexParameters.BuildMassProperties = true;
            IPhysicsCollider whole = physics.Colliders.AllocateBox(args);
            physics.Colliders.SetScaledMassProperties(whole);   // the game refuses a block model without them
            if (!whole.TryGetMassProperties(out var mass)) throw new Exception("the collider has no mass properties");
            Console.WriteLine($"  collider: volume {mass.Volume}");
            using Buffer<byte> bytes = default;
            physics.Colliders.SerializeColliders(new ReadOnlySpan<IPhysicsCollider>(in whole), bytes);
            return bytes.Data.ToArray();
        }
        // solid: what you bump into, the cabinet only. cells: the whole cell is taken. mounts: the cell's sides (the definition says which).
        byte[] solid = Bytes(Cabinet), cells = Bytes(Cell), mounts = Bytes(Cell);
        int bad = 0;
        foreach (var (kind, name, materials) in new[] { ("NonFractured", Block, Whole), ("Fractured", Block + "_Fractured", Whole), ("Deformed", Block + "_Deformed", Broken) })
        {
            var lods = new List<ModelData>();
            for (int i = 0; File.Exists(Path.Combine(fbx, kind, name + (i > 0 ? $"_LOD{i}" : "") + ".fbx")); i++)
            {
                var problems = new List<ProcessingProblem>();
                if (!loader.LoadModel(Path.Combine(fbx, kind, name + (i > 0 ? $"_LOD{i}" : "") + ".fbx")).IsSuccess(problems, out ModelData m)) { Report(name, problems); return 1; }
                Report(name, problems);
                lods.Add(m);
            }
            var settings = new ModelAssetData { MaterialAssignments = new(), MaterialStateOverrides = new(), GeometryAssets = new() };
            var shapes = settings.CollisionShapesAsset; shapes.GeneratePreciseCollider = true; settings.CollisionShapesAsset = shapes;
            var found = new List<ProcessingProblem>();
            if (!ModelAssetProcessorUtils.ProcessModelData(lods.ToArray(), new ModelPhysicsData(physics, solid, cells, mounts, 0, ImmutableArray<PhysicsColliderData>.Empty), settings).IsSuccess(found, out ProcessedModelData data)) { Report(name, found); return 1; }
            Report(name, found);
            var used = data.LODs.SelectMany(l => l.Mesh.Parts).Select(p => p.Material.ToString()).Distinct().ToList();
            foreach (var u in used.Where(u => !materials.ContainsKey(u))) { Console.WriteLine($"  {name}: unknown material '{u}'"); bad++; }
            var model = data.Model;
            model.MaterialAssignments = used.Where(materials.ContainsKey).ToDictionary(u => new MeshMaterialId(u), u => Guid.Parse(materials[u]));
            data = data with { Model = model };
            if (!ModelAssetProcessorUtils.Serialize(output, name + ".model", data).IsSuccess(found, out _)) { Report(name, found); return 1; }
            Console.WriteLine($"{name}.vrm: {new FileInfo(Path.Combine(output, name + ".vrm")).Length:n0} bytes, box {model.BoundingBox.Min} to {model.BoundingBox.Max}, parts {string.Join(", ", data.LODs[0].Mesh.Parts.Select(p => p.PartId))}; sections {string.Join(", ", data.LODs[0].Mesh.Sections.Select(x => x.Name))}");
        }
        return bad;
    }

    static void Report(string name, List<ProcessingProblem> problems) { foreach (var p in problems) Console.WriteLine($"  {name}: {p}"); problems.Clear(); }
}
