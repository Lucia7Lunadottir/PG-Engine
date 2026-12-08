using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Emitters;

namespace PG.Rendering.Assets;

/// <summary>Файлы .pgvfx: эффекты, нарисованные на вкладке «VFX».</summary>
public sealed class VfxFiles(ProjectFiles files, ShaderSources? shaders)
{
    private readonly FileCache<JsonDocument> read = new(files, (_, path) => JsonDocument.Parse(GameFiles.ReadAllBytes(path)));
    private readonly Dictionary<string, VfxGraph> graphs = [], edited = [];

    public void Clear()
    {
        read.Clear();
        graphs.Clear();
        edited.Clear();
    }

    /// <summary>Граф правят в редакторе.</summary>
    public void Edit(string name, JsonElement nodes) => edited[name] = Make(nodes);

    public bool ForgetChanged()
    {
        bool changed = read.ForgetChanged();
        if (changed) graphs.Clear();
        return changed;
    }

    public VfxGraph? Find(string name)
    {
        if (name.Length == 0) return null;
        if (edited.TryGetValue(name, out var now)) return now;
        if (graphs.TryGetValue(name, out var known)) return known;
        return read.Get(name)?.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("nodes", out var nodes) ? graphs[name] = Make(nodes) : null;
    }

    private VfxGraph Make(JsonElement nodes)
    {
        var graph = VfxGraph.Read(nodes, Table);
        if (shaders is not null)
            foreach (var system in graph.Systems) Views.VfxRun.Register(system, shaders);
        return graph;
    }

    /// <summary>Кривая или градиент, разложенные в таблицу.</summary>
    private static Vector4[] Table(JsonElement json, bool color)
    {
        if (color) return [.. Gradient.Read(json, 1).Values];
        var ramp = Ramp.Read(json);
        return [.. Enumerable.Range(0, VfxGraph.RampSteps).Select(i => new Vector4(ramp.At(i / (VfxGraph.RampSteps - 1f))))];
    }
}
