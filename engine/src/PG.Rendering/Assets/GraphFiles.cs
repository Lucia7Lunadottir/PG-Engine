using System.Text.Json;
using PG.Core;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>Файлы .pgshader: графы, нарисованные на вкладке «Шейдеры».</summary>
public sealed class GraphFiles(ProjectFiles files)
{
    private readonly FileCache<JsonDocument> read = new(files, (_, path) => JsonDocument.Parse(File.ReadAllBytes(path)));
    private readonly Dictionary<string, ShaderGraph?> graphs = [], edited = [];

    public void Clear()
    {
        read.Clear();
        graphs.Clear();
        edited.Clear();
    }

    /// <summary>Граф правят в редакторе.</summary>
    public void Edit(string name, JsonElement nodes) => edited[name] = ShaderGraph.Read(nodes);

    public bool ForgetChanged()
    {
        bool changed = read.ForgetChanged();
        if (changed) graphs.Clear();
        return changed;
    }

    private ShaderGraph? Find(string name)
    {
        if (edited.TryGetValue(name, out var now)) return now;
        if (graphs.TryGetValue(name, out var known)) return known;
        var file = read.Get(name)?.RootElement;
        return graphs[name] = file is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("nodes", out var nodes) ? ShaderGraph.Read(nodes) : null;
    }

    /// <summary>Какие картинки нужны материалу с этим графом.</summary>
    public IEnumerable<string> Pictures(string name, ComponentReader own) => Find(name)?.Pictures.Select(p => File_(p, own)) ?? [];

    private static string File_(GraphPicture p, ComponentReader own) => p.Name.Length > 0 && own.Text(p.Name, "") is { Length: > 0 } file ? file : p.File;

    /// <summary>own — что материал поменял у графа: имя -> значение.</summary>
    public MaterialLook? Look(string name, ComponentReader own, Func<string, bool, Texture?> picture)
    {
        if (name.Length == 0 || Find(name) is not { } graph) return null;
        var values = graph.Values.Select(v => Value(v, own)).ToArray();
        var s = graph.Surface;
        return new MaterialLook
        {
            Graph = new GraphLook(graph, values, graph.Pictures.Select(p => picture(File_(p, own), p.Linear)).ToArray()),
            Style = s.Text("Style", "Lit"), TwoSided = s.Bool("TwoSided", false), Blend = s.Text("Blend", "Opaque"), Cutoff = s.Float("Cutoff", .5f),
        };
    }

    private static Vector4 Value(GraphValue v, ComponentReader own)
    {
        var plain = new System.Numerics.Vector3(v.Value.X, v.Value.Y, v.Value.Z);
        if (!v.IsColor) return new Vector4(v.Name.Length > 0 ? own.Float(v.Name, v.Value.X) : v.Value.X);
        var c = (v.Name.Length > 0 ? own.Color(v.Name, plain) : plain).ToColor().ToLinear();
        return new Vector4(c.R, c.G, c.B, 1);
    }
}
