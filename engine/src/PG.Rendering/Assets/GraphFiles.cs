using System.Text.Json;
using PG.Core;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>Файлы .pgshader: графы, нарисованные на вкладке «Шейдеры».</summary>
public sealed class GraphFiles(ProjectFiles files)
{
    private readonly FileCache<JsonDocument> read = new(files, (_, path) => JsonDocument.Parse(GameFiles.ReadAllBytes(path)));
    private readonly FileCache<string> code = new(files, (_, path) => System.Text.Encoding.UTF8.GetString(GameFiles.ReadAllBytes(path)));
    private readonly Dictionary<string, ShaderGraph?> graphs = [], edited = [];

    public void Clear()
    {
        read.Clear();
        code.Clear();
        graphs.Clear();
        edited.Clear();
    }

    /// <summary>Граф правят в редакторе.</summary>
    public void Edit(string name, JsonElement nodes) => edited[name] = ShaderGraph.Read(nodes);

    public bool ForgetChanged()
    {
        bool changed = read.ForgetChanged() | code.ForgetChanged();
        if (changed) graphs.Clear();
        return changed;
    }

    private ShaderGraph? Find(string name)
    {
        if (edited.TryGetValue(name, out var now)) return now;
        if (graphs.TryGetValue(name, out var known)) return known;
        if (name.EndsWith(ShaderCode.Suffix, StringComparison.OrdinalIgnoreCase))
            return graphs[name] = Code(name);
        var file = read.Get(name)?.RootElement;
        return graphs[name] = file is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("nodes", out var nodes) && ShaderGraph.Read(nodes) is { } graph
            ? graph with { Old = new ComponentReader(root).Float("format", 1) < ShaderGraph.Format } : null;
    }

    /// <summary>Шейдер кодом (.pgsl). Что не понято — в консоль редактора, с номером строки.</summary>
    private ShaderGraph? Code(string name)
    {
        if (code.Get(name) is not { } text) return null;
        var problems = new List<string>();
        var graph = ShaderCode.Read(text, problems);
        foreach (var problem in problems) Console.WriteLine($"[Warning] {name}:{problem}");
        return graph is null ? null : graph with { File = name };
    }

    /// <summary>Какие картинки нужны материалу с этим графом.</summary>
    public IEnumerable<string> Pictures(string name, ComponentReader own) => Find(name)?.Pictures.Select(p => File_(p, own)) ?? [];

    private static string File_(GraphPicture p, ComponentReader own) => p.Name.Length > 0 && own.Text(p.Name, "") is { Length: > 0 } file ? file : p.File;

    /// <summary>own — что материал поменял у узлов с именем, above — что поменял у поверхности; остальное берётся из графа.</summary>
    public MaterialLook? Look(string name, ComponentReader own, ComponentReader above, Func<string, bool, Texture?> picture)
    {
        if (name.Length == 0 || Find(name) is not { } graph) return null;
        var values = graph.Values.Select(v => Value(v, own)).ToArray();
        var s = graph.Surface;
        float Number(string field, float usual) => above.Float(field, s.Float(field, usual));
        string Text(string field, string usual) => above.Text(field, s.Text(field, usual));
        Color3 Color(string field, System.Numerics.Vector3 usual) => above.Color(field, s.Color(field, usual)).ToColor();
        var (hair, eye) = CharacterLooks.Read(Number, Color, Text);
        return new MaterialLook
        {
            Look = Text("Look", "Realistic"),
            Hair = hair,
            Eye = eye,
            Graph = new GraphLook(graph, values, graph.Pictures.Select(p => picture(File_(p, own), p.Linear)).ToArray()),
            GraphGlow = graph.Glow(values.Select(v => new System.Numerics.Vector3(v.X, v.Y, v.Z)).ToArray()) is var glow ? new Color3(glow.X, glow.Y, glow.Z) : default,
            Color = Color("Color", System.Numerics.Vector3.One),
            Metallic = Number("Metallic", 0),
            Roughness = Number("Roughness", .6f),
            Opacity = Number("Alpha", 1),
            Emission = Color("Emission", System.Numerics.Vector3.One),
            EmissionPower = graph.Old && graph.Sources.ContainsKey("Emission") && Number("EmissionPower", 0) <= 0 ? 1 : Math.Max(0, Number("EmissionPower", 0)),
            Style = Text("Style", "Lit"),
            TwoSided = above.Bool("TwoSided", s.Bool("TwoSided", false)),
            Blend = Text("Blend", "Opaque"),
            Cutoff = Number("Cutoff", .5f),
            Scatter = Color("ScatterColor", new(1, .3f, .2f)), ScatterPower = Number("ScatterPower", .5f),
            Outline = Math.Max(0, Number("Outline", 0)), OutlineColor = Color("OutlineColor", default),
            Tessellation = Number("Tessellation", 0),
            Stencil = Text("Stencil", "None"),
            StencilBit = (int)Number("StencilNumber", 0),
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
