using System.Numerics;
using System.Text.Json;
using PG.Core;

namespace PG.Rendering.Assets;

/// <summary>Настройки импорта модели: файл .pgmodel рядом с ней.</summary>
public sealed record ModelSettings
{
    public float Scale { get; init; } = 1f;
    public Quaternion Rotation { get; init; } = Quaternion.Identity;
    public int LodLevels { get; init; } = 3;
    public float LodQuality { get; init; } = .5f;

    /// <summary>Пороги LOD долей высоты экрана, как LOD Group в Unity; Auto — по треугольникам (LodScreens.cs).</summary>
    public LodScreens Lod { get; init; } = LodScreens.Auto;

    /// <summary>Название материала внутри модели -> файл .pgmat.</summary>
    public IReadOnlyDictionary<string, string> Materials { get; init; } = new Dictionary<string, string>();

    /// <summary>Её правки карты скелета: цепочка («LeftArm») → кости через запятую. Чего нет — угадывается по именам.</summary>
    public IReadOnlyDictionary<string, string> Chains { get; init; } = new Dictionary<string, string>();

    public static ModelSettings Read(JsonElement json)
    {
        var c = new ComponentReader(json);
        var links = new Dictionary<string, string>();
        if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("Materials", out var all) && all.ValueKind == JsonValueKind.Object)
            foreach (var pair in all.EnumerateObject())
                if (pair.Value.ValueKind == JsonValueKind.String) links[pair.Name] = pair.Value.GetString()!;
        var turn = c.Vector("Rotation", Vector3.Zero) * (MathF.PI / 180f);
        return new ModelSettings
        {
            Scale = Math.Max(.0001f, c.Float("Scale", 1f)),
            Rotation = Quaternion.CreateFromYawPitchRoll(turn.Y, turn.X, turn.Z),
            LodLevels = Math.Clamp((int)c.Float("LodLevels", 3), 0, 5),
            LodQuality = Math.Clamp(c.Float("LodQuality", .5f), .1f, .9f),
            Lod = Plan(c) ?? (c.Text("LodMode", "Auto") == "Screen" ? new LodScreens(Screens(c)) : LodScreens.Auto),
            Materials = links,
            Chains = PG.Core.Animation.RigMap.Chains.Where(n => c.Text(n, "").Trim().Length > 0).ToDictionary(n => n, n => c.Text(n, "")),
        };
    }

    /// <summary>Список уровней (Lods) — до четырёх строк по порядку, пороги в процентах убывают; нет списка — null.</summary>
    private static LodScreens? Plan(ComponentReader c)
    {
        if (c.Json("Lods") is not { ValueKind: JsonValueKind.Array } rows) return null;
        var (edges, shares, parts) = (new List<float>(), new List<float>(), new List<string[]>());
        foreach (var row in rows.EnumerateArray().Take(4))
        {
            var r = new ComponentReader(row);
            float edge = Math.Clamp(r.Float("Screen", 0), 0, 100) / 100;
            if (edge <= 0 || (edges.Count > 0 && edge >= edges[^1])) break;
            edges.Add(edge);
            shares.Add(edges.Count == 1 ? 1 : Math.Clamp(r.Float("Triangles", 50), 1, 100) / 100);     // первая строка — полная модель
            parts.Add(r.Text("Parts", "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
        if (edges.Count == 0) return null;
        return new LodScreens([.. edges])
        {
            Planned = true, Triangles = [.. shares], Parts = [.. parts], Impostor = c.Bool("Impostor", true),
            Cull = Math.Clamp(c.Float("Cull", 0), 0, 100) / 100,
        };
    }

    /// <summary>Lod0…Lod3 в процентах; идут, пока больше нуля и каждый меньше прежнего.</summary>
    private static float[] Screens(ComponentReader c)
    {
        var edges = new List<float>();
        for (int k = 0; k < 4; k++)
        {
            float edge = c.Float($"Lod{k}", 0) / 100;
            if (edge <= 0 || (edges.Count > 0 && edge >= edges[^1])) break;
            edges.Add(edge);
        }
        return [.. edges];
    }

    /// <summary>Изменилось то, из-за чего модель надо читать заново.</summary>
    public bool SameShape(ModelSettings other) =>
        Scale == other.Scale && Rotation == other.Rotation && LodLevels == other.LodLevels && LodQuality == other.LodQuality
        && Lod.Edges.SequenceEqual(other.Lod.Edges) && Lod.Triangles.SequenceEqual(other.Lod.Triangles)
        && Lod.Parts.Length == other.Lod.Parts.Length && Lod.Parts.Zip(other.Lod.Parts).All(p => p.First.SequenceEqual(p.Second))
        && Chains.Count == other.Chains.Count && Chains.All(p => other.Chains.TryGetValue(p.Key, out var v) && v == p.Value);
}
