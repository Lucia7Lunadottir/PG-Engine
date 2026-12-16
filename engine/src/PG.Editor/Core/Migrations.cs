using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Старые сцены: компонент поменялся — его значения переводятся на новый лад (перенос с editor core/migrations.py).
/// Новый перевод = метод + строка в <see cref="ByComponent"/>. Испорченные значения не чинит — их чинит заполнение полей.
/// </summary>
public static class Migrations
{
    private static readonly Dictionary<string, Func<JsonObject, JsonObject>> ByComponent = new()
    {
        ["Trees"] = Trees, ["LightProbes"] = Light, ["ParticleSystem"] = Particles, ["VirtualCamera"] = Camera, ["AudioSource"] = Sound,
    };

    /// <summary>Узлы графов, сменившие имя: старые файлы открываются с новым (её 12.12).</summary>
    public static readonly IReadOnlyDictionary<string, string> RenamedNodes = new Dictionary<string, string> { ["DoesImplement"] = "DoesImplementInterface" };

    private static readonly string[] Heroes = ["ThirdPersonMovement", "FirstPersonMovement"];

    public static JsonNode? Upgrade(string name, JsonNode? values)
    {
        if (!ByComponent.TryGetValue(name, out var change) || values is not JsonObject old) return values;
        try
        {
            return change(old);
        }
        catch (Exception e) when (e is FormatException or InvalidOperationException or InvalidCastException)
        {
            return values;
        }
    }

    private static JsonObject Clone(JsonObject o) => (JsonObject)o.DeepClone();

    /// <summary>float(x) у Python: число или строка с числом; иначе — ошибка (перевод не делается).</summary>
    private static double Num(JsonNode? node, double fallback)
    {
        if (node is null) return fallback;
        if (Section.Number(node) is { } n) return n;
        if (node is JsonValue v && v.TryGetValue<string>(out var s) && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)) return parsed;
        if (node is JsonValue b && b.TryGetValue<bool>(out var flag)) return flag ? 1 : 0;
        throw new FormatException("not a number");
    }

    private static bool Truthy(JsonNode? node) => node switch
    {
        null => false,
        JsonArray a => a.Count > 0,
        JsonObject o => o.Count > 0,
        JsonValue v when v.TryGetValue<bool>(out var b) => b,
        JsonValue v when v.TryGetValue<string>(out var s) => s.Length > 0,
        _ => Section.Number(node) is not (null or 0),
    };

    /// <summary>До 07.12.2026 у виртуальной камеры был один режим.</summary>
    private static JsonObject Camera(JsonObject old)
    {
        if (old.ContainsKey("PositionControl")) return old;
        double damping = Num(old["Damping"], .3);
        var fresh = new JsonObject();
        foreach (var (k, v) in old)
            if (k is not ("Damping" or "TurnWithTarget" or "LookHeight" or "Shake")) fresh[k] = v?.DeepClone();
        fresh["PositionDamping"] = new JsonArray(damping, damping, damping);
        fresh["AimDamping"] = damping;
        fresh["LookOffset"] = new JsonArray(0, Num(old["LookHeight"], .5), 0);
        fresh["Binding"] = Truthy(old["TurnWithTarget"]) ? "LockToTargetNoRoll" : "World";
        if (Truthy(old["Shake"]))
        {
            fresh["Noise"] = "Shake";
            fresh["NoiseAmplitude"] = Num(old["Shake"], 0);
        }
        return fresh;
    }

    /// <summary>10.12.2026 Plasma и Clusters стали одним живым светом Realtime.</summary>
    private static JsonObject Light(JsonObject old)
    {
        if ((string?)(old["Mode"] as JsonValue) is not ("Plasma" or "Clusters")) return old;
        var fresh = Clone(old);
        fresh["Mode"] = "Realtime";
        return fresh;
    }

    /// <summary>Первый день звука: кривая называлась иначе.</summary>
    private static JsonObject Sound(JsonObject old)
    {
        if (old["Rolloff"] is not JsonValue r || !r.TryGetValue<string>(out var s) || s != "Logarithmic") return old;
        var fresh = Clone(old);
        fresh["Rolloff"] = "Smooth";
        return fresh;
    }

    /// <summary>До 08.12.2026 у частиц было два цвета и два размера вместо градиента и кривой.</summary>
    private static JsonObject Particles(JsonObject old)
    {
        if (old.ContainsKey("Colors") || !old.ContainsKey("StartColor")) return old;
        var start = old["StartColor"];
        JsonNode end = old["EndColor"]?.DeepClone() ?? "#ff330d";
        double first = Num(old["StartOpacity"], 1), last = Num(old["EndOpacity"], .5), size = Num(old["StartSize"], .2);
        bool burst = old["Emission"] is JsonValue e && e.TryGetValue<string>(out var em) && em == "Burst";
        double count = burst ? Num(old["Count"], 50) : Num(old["Rate"], 50) * Num(old["Lifetime"], 2);
        var fresh = new JsonObject();
        foreach (var (k, v) in old)
            if (k is not ("StartColor" or "EndColor" or "StartOpacity" or "EndOpacity" or "EndSize")) fresh[k] = v?.DeepClone();
        fresh["Simulation"] = count > 1000 ? "GPU" : "CPU";
        fresh["Colors"] = new JsonArray(new JsonArray(0.0, start?.DeepClone(), 0.0), new JsonArray(.08, start?.DeepClone(), first),
            new JsonArray(.85, end.DeepClone(), last), new JsonArray(1.0, end.DeepClone(), 0.0));
        fresh["SizeOverLife"] = new JsonArray(new JsonArray(0.0, 1.0), new JsonArray(1.0, size > 0 ? Math.Round(Num(old["EndSize"], .05) / size, 4) : 1.0));
        return fresh;
    }

    /// <summary>16.12.2026 у леса стало несколько видов деревьев (Kinds). Старая модель — первый вид; строки с Prefab — в Model.</summary>
    private static JsonObject Trees(JsonObject old)
    {
        if (Truthy(old["Kinds"]))
        {
            if (old["Kinds"] is not JsonArray kinds || !kinds.Any(r => r is JsonObject o && Truthy(o["Prefab"]))) return old;
            var rows = new JsonArray();
            foreach (var r in kinds)
            {
                if (r is not JsonObject row)
                {
                    rows.Add(r?.DeepClone());
                    continue;
                }
                var fresh = new JsonObject();
                foreach (var (k, v) in row)
                    if (k != "Prefab") fresh[k] = v?.DeepClone();
                fresh["Model"] = Truthy(row["Prefab"]) ? row["Prefab"]!.DeepClone() : row["Model"]?.DeepClone() ?? "";
                rows.Add(fresh);
            }
            var result = Clone(old);
            result["Kinds"] = rows;
            return result;
        }
        if (!Truthy(old["Model"])) return old;
        var made = Clone(old);
        made["Kinds"] = new JsonArray(new JsonObject
        {
            ["Model"] = old["Model"]!.DeepClone(), ["Material"] = old["Material"]?.DeepClone() ?? "",
            ["Materials"] = Truthy(old["Materials"]) ? old["Materials"]!.DeepClone() : new JsonObject(), ["Weight"] = 1.0,
        });
        return made;
    }

    /// <summary>До 08.12.2026 весь герой был одним компонентом; теперь он из частей. Части встают сразу за героем.</summary>
    public static void SplitHero(JsonObject item)
    {
        if (item["components"] is not JsonObject components) return;
        foreach (var name in Heroes)
        {
            if (components[name] is not JsonObject old || !old.ContainsKey("WalkSpeed")) continue;
            JsonObject parts;
            try
            {
                parts = HeroParts(name, old);
            }
            catch (FormatException)
            {
                parts = new JsonObject { [name] = new JsonObject() };
            }
            var fresh = new JsonObject();
            foreach (var (key, values) in components.ToList())
            {
                if (key != name)
                {
                    if (!fresh.ContainsKey(key)) fresh[key] = values?.DeepClone();
                    continue;
                }
                foreach (var (n, v) in parts)
                    if (n == name || !components.ContainsKey(n)) fresh[n] = v?.DeepClone();
            }
            item["components"] = fresh;
            if (item["off"] is JsonArray off && off.Any(o => (string?)(o as JsonValue) == name))
                foreach (var n in parts.Select(p => p.Key).Where(n => !components.ContainsKey(n))) off.Add(n);
            return;
        }
    }

    private static JsonObject HeroParts(string name, JsonObject old)
    {
        double N(string key, double fallback) => Num(old[key], fallback);
        double gravity = N("Gravity", 20), coyote = N("CoyoteTime", .15), wide = N("FieldOfView", 60);
        double power = Math.Round(Math.Sqrt(gravity * gravity * coyote * coyote + 2 * gravity * N("JumpHeight", 1.2)) - gravity * coyote, 3);
        var hero = new JsonObject { ["MoveSpeed"] = N("WalkSpeed", 3), ["RunSpeed"] = N("RunSpeed", 6) };
        if (old.ContainsKey("TurnTime") && N("TurnTime", .1) != .1) hero["TurnSmoothTime"] = N("TurnTime", .1);
        if (name == "FirstPersonMovement")
        {
            foreach (var k in new[] { "LookHeight", "LookSpeed", "MinPitch", "MaxPitch", "FieldOfView", "HideBody" })
                if (old.ContainsKey(k)) hero[k] = old[k]?.DeepClone();
            hero.Remove("TurnSmoothTime");
        }
        var parts = new JsonObject
        {
            [name] = hero,
            ["CharacterController"] = new JsonObject { ["SlopeLimit"] = N("MaxSlope", 50), ["StepOffset"] = N("StepHeight", .35), ["PushForce"] = N("PushForce", 300) },
            ["GravityCharacter"] = new JsonObject { ["Gravity"] = -gravity, ["CoyoteTime"] = coyote },
            ["JumpController"] = new JsonObject { ["JumpPower"] = power, ["UltraJumpPower"] = Math.Round(power * 2, 3) },
            ["MovementCameraFOV"] = new JsonObject { ["BaseFOV"] = wide, ["WalkFOV"] = wide, ["RunFOV"] = N("RunFieldOfView", 68) },
        };
        if (N("DashTime", .2) > 0)
            parts["DashController"] = new JsonObject { ["DashSpeed"] = N("DashSpeed", 12), ["DashDuration"] = N("DashTime", .2), ["DashCooldown"] = N("DashCooldown", 1) };
        return parts;
    }
}
