using System.Numerics;

using AAEmu.Game.Physics.Static;
using AAEmu.Game.Utils.DB;
using AAEmu.Geometry;
using AAEmu.Geometry.Source;

using NLog;

namespace AAEmu.Game.Services.WorldEditor;

/// <summary>An object's shape for the editor, in the object's own frame (game axes: x east, y north, z up), unscaled.</summary>
public sealed record EditorModel(uint Id, uint Phase, string Uri, int Triangles, float[] Positions, int[] Indices, float[] Min, float[] Max);

/// <summary>
/// Object (doodad) shapes for the 3D editor, read from the game files: the template's model, or its build stage's
/// own model (doodad_func_groups.model). Uses the visual (render) mesh, falling back to the collision proxy. Has its
/// own cache and reader so it never touches the collision cache the game itself uses.
/// </summary>
public static class WorldEditorModels
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private const int MaxTriangles = 60000;
    private const int MaxCachedModels = 12;

    private static readonly Lock s_lock = new();
    private static Dictionary<uint, string> s_templateModels;
    private static Dictionary<uint, (uint Template, string Uri)> s_phaseModels;
    private static readonly Dictionary<string, EditorModel> s_byUri = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Queue<string> s_cacheOrder = new();
    private static readonly ClientFileCollisionAssetSource s_source = new();
    private static readonly ShipDoodadModelResolver s_resolver = new(s_source);

    /// <summary>The model URI of a template, or of its build stage when that stage has its own model.</summary>
    public static string UriFor(uint templateId, uint phase)
    {
        lock (s_lock)
        {
            LoadCatalog();
            if (phase != 0 && s_phaseModels.TryGetValue(phase, out var p) && p.Template == templateId)
                return p.Uri;
            return s_templateModels.GetValueOrDefault(templateId);
        }
    }

    /// <summary>Shape of a template (at a build stage), or null if it has no readable model.</summary>
    public static EditorModel Get(uint templateId, uint phase)
    {
        var uri = UriFor(templateId, phase);
        if (string.IsNullOrWhiteSpace(uri))
            return null;

        lock (s_lock)
        {
            if (s_byUri.TryGetValue(uri, out var cached))
                return cached == null ? null : cached with { Id = templateId, Phase = phase };

            EditorModel model = null;
            try
            {
                model = Build(templateId, phase, uri);
            }
            catch (Exception e)
            {
                Logger.Warn(e, $"World editor: could not read the model of object {templateId}");
            }

            if (s_byUri.Count == MaxCachedModels)
                s_byUri.Remove(s_cacheOrder.Dequeue());
            s_byUri.Add(uri, model);
            s_cacheOrder.Enqueue(uri);
            return model;
        }
    }

    private static void LoadCatalog()
    {
        if (s_templateModels != null)
            return;
        var templates = new Dictionary<uint, string>();
        var phases = new Dictionary<uint, (uint, string)>();
        using var connection = SQLite.CreateConnection();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id, model FROM doodad_almighties WHERE model IS NOT NULL AND model <> ''";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                templates[(uint)reader.GetInt64(0)] = reader.GetString(1);
        }
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id, doodad_almighty_id, model FROM doodad_func_groups WHERE model IS NOT NULL AND model <> ''";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                phases[(uint)reader.GetInt64(0)] = ((uint)reader.GetInt64(1), reader.GetString(2));
        }
        s_templateModels = templates;
        s_phaseModels = phases;
        Logger.Info($"World editor: {templates.Count} object models, {phases.Count} build-stage models");
    }

    private static EditorModel Build(uint templateId, uint phase, string uri)
    {
        var positions = new List<float>();
        var indices = new List<int>();
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        var triangles = 0;

        foreach (var part in s_resolver.Resolve(uri))
        {
            var bytes = s_source.TryReadBytes(part.AssetPath);
            if (bytes == null)
                continue;
            var mesh = CgfRenderReader.Read(bytes, out _);
            if (mesh is not { TriangleCount: > 0 })
                mesh = CgfPhysicsReader.Read(bytes, out _);
            if (mesh is not { TriangleCount: > 0 })
                continue;
            if (triangles + mesh.TriangleCount > MaxTriangles)
            {
                Logger.Info($"World editor: model {uri} is over {MaxTriangles} triangles, showing part of it");
                break;
            }

            var baseIndex = positions.Count / 3;
            foreach (var v in mesh.Vertices)
            {
                var w = Vector3.Transform(v, part.Local);
                positions.Add(MathF.Round(w.X, 3));
                positions.Add(MathF.Round(w.Y, 3));
                positions.Add(MathF.Round(w.Z, 3));
                min = Vector3.Min(min, w);
                max = Vector3.Max(max, w);
            }
            foreach (var i in mesh.Triangles)
                indices.Add(baseIndex + i);
            triangles += mesh.TriangleCount;
        }

        if (triangles == 0)
            return null;
        return new EditorModel(templateId, phase, uri, triangles, positions.ToArray(), indices.ToArray(),
            [min.X, min.Y, min.Z], [max.X, max.Y, max.Z]);
    }
}
