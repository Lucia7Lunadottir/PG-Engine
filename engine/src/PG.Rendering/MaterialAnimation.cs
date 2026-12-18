using Stride.Core.Mathematics;
using Stride.Rendering;
using Stride.Rendering.Materials;

namespace PG.Rendering;

/// <summary>Меняет материалы на ходу. Шейдер при этом не пересобирается: видеокарте отправляются только новые числа.</summary>
public sealed class MaterialAnimation
{
    private sealed record Own(Material Material, MaterialLook Look, Vector4[] Values);

    private readonly Dictionary<string, List<Own>> all = [];

    /// <summary>Что из полей материала умеет меняться на ходу.</summary>
    public static readonly string[] Fields = ["Color", "Metallic", "Roughness", "Emission", "EmissionPower", "Opacity"];

    internal void Add(MaterialLook look, Material material)
    {
        if (!all.TryGetValue(look.Instance, out var list)) all[look.Instance] = list = [];
        list.Add(new Own(material, look, look.Graph?.Copy() ?? []));
    }

    /// <summary>Вид для личного материала: то, чего в общем не было, анимация может включить.</summary>
    public static MaterialLook Prepare(MaterialLook look, string instance, string fields) => look with
    {
        Instance = instance,
        EmissionPower = look.EmissionPower <= 0 && fields.Contains("Emission", StringComparison.Ordinal) ? 1e-4f : look.EmissionPower,
        Blend = look.Blend == "Opaque" && fields.Contains("Opacity", StringComparison.Ordinal) ? "Transparent" : look.Blend,
    };

    /// <summary>Общие числа шейдеров (Shader.SetGlobal…) — и в личные материалы.</summary>
    public void Global(IReadOnlyDictionary<string, System.Numerics.Vector3> globals)
    {
        foreach (var list in all.Values)
            foreach (var own in list)
                if (own.Look.Graph is { } graph && graph.Global(own.Values, globals))
                    foreach (var pass in own.Material.Passes) pass.Parameters.Set(PgGraphBaseKeys.PgValues, own.Values);
    }

    public void Set(string instance, string field, System.Numerics.Vector3 v)
    {
        if (!all.TryGetValue(instance, out var list)) return;
        foreach (var own in list)
            if (field.StartsWith("Values.", StringComparison.Ordinal))
                own.Look.Graph?.Change(own.Material, own.Values, field[7..], v);
            else
                foreach (var pass in own.Material.Passes) Set(pass.Parameters, field, v);
    }

    private static void Set(ParameterCollection to, string field, System.Numerics.Vector3 v)
    {
        Color4 Linear() => new(new Color3(v.X, v.Y, v.Z).ToLinear(), 1f);
        switch (field)
        {
            case "Color": to.Set(MaterialKeys.DiffuseValue, Linear()); break;
            case "Metallic": to.Set(MaterialKeys.MetalnessValue, Math.Clamp(v.X, 0, 1)); break;
            case "Roughness": to.Set(MaterialKeys.GlossinessValue, 1 - Math.Clamp(v.X, .05f, 1)); break;
            case "Emission": to.Set(MaterialKeys.EmissiveValue, Linear()); break;
            case "EmissionPower": to.Set(MaterialKeys.EmissiveIntensity, Math.Max(0, v.X)); break;
            case "Opacity": to.Set(MaterialKeys.DiffuseSpecularAlphaBlendValue, Math.Clamp(v.X, 0, 1)); break;
        }
    }
}
