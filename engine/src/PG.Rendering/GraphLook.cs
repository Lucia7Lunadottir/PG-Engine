using PG.Core;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
using Stride.Shaders;

namespace PG.Rendering;

/// <summary>Поля шейдера PgGraphBase.</summary>
public static class PgGraphBaseKeys
{
    public static readonly ValueParameterKey<Vector4> PgValues = ParameterKeys.NewValue<Vector4>();
    public static readonly ValueParameterKey<Vector4> PgClock = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgPicture0 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPicture1 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPicture2 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPicture3 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPicture4 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPicture5 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPicture6 = ParameterKeys.NewObject<Texture>();
    public static readonly ObjectParameterKey<Texture> PgPicture7 = ParameterKeys.NewObject<Texture>();
}

/// <summary>Shader Graph с числами и картинками одного материала.</summary>
public sealed class GraphLook(ShaderGraph graph, Vector4[] values, Texture?[] pictures) : IEquatable<GraphLook>
{
    // не поле: статические поля с ключами Stride регистрирует сам и на массиве падает
    private static ObjectParameterKey<Texture>[] Keys => [PgGraphBaseKeys.PgPicture0, PgGraphBaseKeys.PgPicture1, PgGraphBaseKeys.PgPicture2, PgGraphBaseKeys.PgPicture3,
                                                          PgGraphBaseKeys.PgPicture4, PgGraphBaseKeys.PgPicture5, PgGraphBaseKeys.PgPicture6, PgGraphBaseKeys.PgPicture7];

    public IReadOnlyList<Texture?> Pictures => pictures;

    public bool Has(string port) => graph.Sources.ContainsKey(port);

    private static bool UsesScreen(string body) => body.Contains("PgBehind(", StringComparison.Ordinal) || body.Contains("PgThickness(", StringComparison.Ordinal)
        || body.Contains("PgReflected(", StringComparison.Ordinal);

    /// <summary>Смотрит, что нарисовано позади.</summary>
    public bool NeedsScreen => graph.Sources.Values.Any(UsesScreen);

    /// <summary>Рассказать видеокарте о шейдерах графа. Одинаковые графы — одни и те же шейдеры.</summary>
    public void Register(ShaderSources shaders)
    {
        foreach (var (port, body) in graph.Sources)
            if (port == ShaderGraph.Offset)
                shaders.Add(Name(port), $"shader {Name(port)} : PgGraphVertex\n{{\n    override stage float3 PgOffset()\n    {{\n{body}    }}\n}};\n");
            else shaders.Add(Name(port), $"shader {Name(port)} : {(UsesScreen(body) ? "PgScreen" : "PgGraph")}{(body.Contains("PgData", StringComparison.Ordinal) ? ", PgInstance" : "")}{(body.Contains("PgLayers(", StringComparison.Ordinal) ? ", PgTerrainLayers" : "")}\n{{\n    override float4 Compute()\n    {{\n{body}    }}\n}};\n");
    }

    private string Name(string port) => $"PgGraph{graph.Id}{port}";

    /// <summary>Шейдер кодом: ошибки сборки, уже со строками его файла. Граф всегда собирается — его не проверяем.</summary>
    public List<string> Problems(ShaderSources shaders) =>
        graph.File.Length == 0 ? [] : [.. graph.Sources.Keys.Select(port => shaders.Check(Name(port)) is { } error ? graph.Explain(port, error) : null).OfType<string>().Distinct()];

    public IComputeColor? Color(string port) => Has(port) ? new ComputeShaderClassColor { MixinReference = Name(port) } : null;

    /// <summary>Сдвиг вершин; null — граф их не трогает.</summary>
    public IMaterialDisplacementFeature? Offset => Has(ShaderGraph.Offset) ? new GraphOffset { Shader = Name(ShaderGraph.Offset) } : null;

    public IComputeScalar? Number(string port) => Has(port) ? new ComputeShaderClassScalar { MixinReference = Name(port) } : null;

    public void Fill(ParameterCollection to, Texture white)
    {
        var all = new Vector4[ShaderGraph.MostValues];
        values.CopyTo(all, 0);
        to.Set(PgGraphBaseKeys.PgValues, all);
        for (int i = 0; i < Keys.Length; i++)
            to.Set(Keys[i], (i < pictures.Length ? pictures[i] : null) ?? white);
    }

    /// <summary>Свои числа для личного материала.</summary>
    internal Vector4[] Copy()
    {
        var own = new Vector4[ShaderGraph.MostValues];
        values.CopyTo(own, 0);
        return own;
    }

    /// <summary>Анимация меняет число графа по имени.</summary>
    internal void Change(Material material, Vector4[] own, string name, System.Numerics.Vector3 v)
    {
        Write(own, name, v);
        foreach (var pass in material.Passes) pass.Parameters.Set(PgGraphBaseKeys.PgValues, own);
    }

    /// <summary>Общие числа (Shader.SetGlobal…) в числа материала. false — ни одного такого имени в графе нет.</summary>
    internal bool Global(Vector4[] own, IReadOnlyDictionary<string, System.Numerics.Vector3> globals)
    {
        bool found = false;
        foreach (var value in graph.Values)
            if (globals.TryGetValue(value.Name, out var v))
                found |= Write(own, value.Name, v);
        return found;
    }

    private bool Write(Vector4[] own, string name, System.Numerics.Vector3 v)
    {
        bool found = false;
        for (int i = 0; i < graph.Values.Count && i < own.Length; i++)
        {
            if (graph.Values[i].Name != name) continue;
            var linear = new Color3(v.X, v.Y, v.Z).ToLinear();
            own[i] = graph.Values[i].IsColor ? new Vector4(linear.R, linear.G, linear.B, 1) : new Vector4(v.X);
            found = true;
        }
        return found;
    }

    public bool Equals(GraphLook? other) => other is not null && graph.Id == other.Graph.Id && values.AsSpan().SequenceEqual(other.Values) && pictures.AsSpan().SequenceEqual(other.Shown);

    private ShaderGraph Graph => graph;
    private Vector4[] Values => values;
    private Texture?[] Shown => pictures;

    public override bool Equals(object? other) => Equals(other as GraphLook);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(graph.Id);
        foreach (var v in values) hash.Add(v);
        return hash.ToHashCode();
    }
}

/// <summary>Вставляет в материал шейдер, который двигает вершины.</summary>
public sealed class GraphOffset : MaterialFeature, IMaterialDisplacementFeature
{
    public string Shader { get; init; } = "";

    public override void GenerateShader(MaterialGeneratorContext context)
    {
        context.AddStreamInitializer(MaterialShaderStage.Vertex, "MaterialVertexStream");
        context.AddShaderSource(MaterialShaderStage.Vertex, new ShaderClassSource(Shader));
    }
}

/// <summary>Поля шейдеров обводки и кожи.</summary>
public static class PgOutlineKeys
{
    public static readonly ValueParameterKey<Vector4> PgOutlineWidth = ParameterKeys.NewValue<Vector4>();
}

public static class PgSkinLightKeys
{
    public static readonly ValueParameterKey<Vector4> PgScatter = ParameterKeys.NewValue<Vector4>();
}

public static class PgClothLightKeys
{
    public static readonly ValueParameterKey<Vector4> PgFuzz = ParameterKeys.NewValue<Vector4>();
}

/// <summary>Свой свет вместо обычного: кожа (PgSkinLight), ткань (PgClothLight).</summary>
public sealed class OwnLight : MaterialFeature, IMaterialDiffuseModelFeature, IEquatable<OwnLight>
{
    public string Shader { get; init; } = "";

    public override void GenerateShader(MaterialGeneratorContext context) => context.AddShading(this).LightDependentSurface = new ShaderClassSource(Shader);

    public bool Equals(OwnLight? other) => other?.Shader == Shader;

    public bool Equals(IMaterialShadingModelFeature? other) => Equals(other as OwnLight);

    public override bool Equals(object? other) => Equals(other as OwnLight);

    public override int GetHashCode() => Shader.GetHashCode();
}
