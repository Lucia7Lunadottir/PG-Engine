using System.Text.Json.Nodes;
using PG.Core;

namespace PG.Editor.Core;

/// <summary>
/// Положение объектов в мире (перенос с editor core/transforms.py): Transform объекта и родителей. Считается в одинарной
/// точности теми же формулами, что QMatrix4x4 и QQuaternion у Python-редактора (<see cref="Turn"/>), — чтобы числа
/// в сцене выходили те же до пятого знака.
/// </summary>
public static class Transforms
{
    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static float F(JsonNode? node) => (float)(Section.Number(node) ?? throw new FormatException("not a number"));

    public static (float X, float Y, float Z) Vector(JsonNode? values) => (F(values![0]), F(values[1]), F(values[2]));

    /// <summary>[x, y, z] до 5 знаков (transforms.numbers).</summary>
    public static JsonArray Numbers(float x, float y, float z) => new([.. Turn.Rounded(x, y, z).Select(v => (JsonNode)v)]);

    /// <summary>Transform объекта и всех родителей, начиная с корня. Папки ничего не сдвигают.</summary>
    private static List<JsonObject> Chain(JsonObject scene, string? id)
    {
        var chain = new List<JsonObject>();
        while (id is not null && scene[id] is JsonObject item)
        {
            if (item["components"]?["Transform"] is JsonObject t) chain.Add(t);
            id = Text(item["parent"]);
        }
        chain.Reverse();
        return chain;
    }

    /// <summary>Матрица объекта в мире (как localToWorldMatrix).</summary>
    public static Matrix World(JsonObject scene, string? id)
    {
        var m = Matrix.Identity;
        foreach (var t in Chain(scene, id))
        {
            m = m.Translated(Vector(t["Position"]));
            var (x, y, z) = Vector(t["Rotation"]);
            m = m.Rotated(Turn.FromEuler(x, y, z));
            m = m.Scaled(Vector(t["Scale"]));
        }
        return m;
    }

    public static Turn WorldRotation(JsonObject scene, string? id)
    {
        var q = Turn.None;
        foreach (var t in Chain(scene, id))
        {
            var (x, y, z) = Vector(t["Rotation"]);
            q *= Turn.FromEuler(x, y, z);
        }
        return q;
    }

    /// <summary>Где объект в мире (его точка 0, 0, 0).</summary>
    public static (float X, float Y, float Z) Origin(JsonObject scene, string id) => World(scene, id).Map(0, 0, 0);

    /// <summary>Включён ли объект и все его родители.</summary>
    public static bool Visible(JsonObject scene, string? id)
    {
        while (id is not null && scene[id] is JsonObject item)
        {
            if (item["active"] is JsonValue a && a.TryGetValue<bool>(out var on) && !on) return false;
            id = Text(item["parent"]);
        }
        return true;
    }

    private static JsonObject With(JsonObject item, string key, JsonNode value)
    {
        var copy = (JsonObject)item.DeepClone();
        copy["components"]!["Transform"]![key] = value;
        return copy;
    }

    /// <summary>Копия записи, сдвинутая в мире на shift. null — у родителя масштаб 0.</summary>
    public static JsonObject? Moved(JsonObject scene, JsonObject item, (float X, float Y, float Z) shift)
    {
        var parent = Text(item["parent"]);
        if (parent is not null && scene.ContainsKey(parent))
        {
            if (World(scene, parent).Inverted() is not { } inverse) return null;
            shift = inverse.MapVector(shift.X, shift.Y, shift.Z);
        }
        double At(int n) => Section.Number(item["components"]!["Transform"]!["Position"]![n])!.Value;
        return With(item, "Position", new JsonArray(Round(At(0) + shift.X), Round(At(1) + shift.Y), Round(At(2) + shift.Z)));
    }

    private static double Round(double v) => Math.Round(v, 5, MidpointRounding.ToEven);

    /// <summary>Копия записи, повёрнутая в мире на turn вокруг своей точки.</summary>
    public static JsonObject Rotated(JsonObject scene, JsonObject item, Turn turn)
    {
        var parent = WorldRotation(scene, Text(item["parent"]));
        var (x, y, z) = Vector(item["components"]!["Transform"]!["Rotation"]);
        var q = (Conjugated(parent) * turn * parent * Turn.FromEuler(x, y, z)).Normalized();
        var e = q.Euler();
        return With(item, "Rotation", Numbers(e[0], e[1], e[2]));
    }

    private static Turn Conjugated(Turn q) => new(q.W, -q.X, -q.Y, -q.Z);

    /// <summary>Копия записи с новым родителем; на экране объект остаётся на месте.</summary>
    public static JsonObject WithParent(JsonObject scene, string id, string? parent)
    {
        var result = (JsonObject)scene[id]!.DeepClone();
        var old = World(scene, Text(result["parent"]));
        var fresh = World(scene, parent);
        result["parent"] = parent;
        if (result["components"]?["Transform"] is not JsonObject t || fresh.Inverted() is not { } inverse || old.Equals(fresh)) return result;
        var local = inverse * World(scene, id);
        var (px, py, pz) = local.Map(0, 0, 0);
        t["Position"] = Numbers(px, py, pz);
        t["Scale"] = Numbers(local.ColumnLength(0), local.ColumnLength(1), local.ColumnLength(2));
        var e = (Conjugated(WorldRotation(scene, parent)) * WorldRotation(scene, id)).Normalized().Euler();
        t["Rotation"] = Numbers(e[0], e[1], e[2]);
        return result;
    }
}
