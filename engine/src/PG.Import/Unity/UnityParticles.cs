using System.Text.Json.Nodes;

namespace PG.Import.Unity;

/// <summary>Материал частиц: картинка (путь в нашем проекте), светится ли (сложение), цвет в количестве света.</summary>
public sealed record ParticleLook(string Texture, bool Additive, double[] Tint)
{
    public static readonly ParticleLook Plain = new("", false, [1, 1, 1, 1]);
}

/// <summary>
/// Частицы Unity (Particle System) → наш ParticleSystem. Чего у нас нет, называется в lost.
/// Python-предшественник: core/unity/unity_particles.py.
/// </summary>
public static class UnityParticles
{
    private const double Earth = 9.81;
    private const int Most = 20_000;
    private const int Curve = 1, TwoCurves = 2, TwoNumbers = 3;

    private static readonly Dictionary<int, string> Shapes = new()
    {
        [0] = "Sphere", [1] = "Sphere", [2] = "Hemisphere", [3] = "Hemisphere", [4] = "Cone", [5] = "Box", [7] = "Cone", [8] = "Cone", [9] = "Cone",
        [10] = "Circle", [11] = "Circle", [12] = "Edge", [15] = "Box", [16] = "Box", [17] = "Circle", [18] = "Box",
    };

    private static readonly Dictionary<int, string> Renders = new() { [1] = "Stretched", [2] = "Horizontal", [4] = "Mesh" };

    private static double N(JsonNode? value, double fallback = 0) => UnityYaml.Number(value, fallback);

    /// <summary>Число Unity: одно, два (между ними случайно) или кривая.</summary>
    private sealed class Value(JsonNode? raw)
    {
        private readonly JsonObject data = raw as JsonObject ?? [];

        public int Kind => (int)N(data["minMaxState"]);

        public double Scalar => N(data["scalar"]);

        public List<(double Time, double Value)> Keys() =>
            [.. ((data["maxCurve"] as JsonObject)?["m_Curve"] as JsonArray ?? []).OfType<JsonObject>().Select(k => (N(k["time"]), N(k["value"])))];

        /// <summary>(меньшее по модулю, большее по модулю).</summary>
        public (double Low, double High) Range
        {
            get
            {
                double low, high;
                if (Kind == TwoNumbers) (low, high) = (N(data["minScalar"]), Scalar);
                else if (Kind is Curve or TwoCurves && Keys() is { Count: > 0 } keys)
                {
                    double biggest = keys[0].Value;
                    foreach (var (_, v) in keys) if (Math.Abs(v) > Math.Abs(biggest)) biggest = v;
                    low = high = Scalar * biggest;
                }
                else low = high = Scalar;
                return Math.Abs(high) < Math.Abs(low) ? (high, low) : (low, high);
            }
        }

        public double Top => Range.High;

        public double Average => (Range.Low + Range.High) / 2;

        /// <summary>На какую долю меньше бывает.</summary>
        public double Spread(double most)
        {
            var (low, high) = Range;
            return high == 0 ? 0 : Math.Min(most, Math.Max(0, 1 - low / high));
        }
    }

    private static bool On(JsonObject module) => N(module["enabled"]) > .5;

    private static JsonObject Module(JsonObject raw, string name) => raw[name] as JsonObject ?? [];

    // --- цвет -------------------------------------------------------------------------------------
    private sealed record Gradient(List<(double Time, double[] Rgb)> Rgb, List<(double Time, double A)> Alpha);

    private static Gradient GradientOf(JsonNode? value)
    {
        var raw = value as JsonObject ?? [];
        int Count(string name) => (int)Math.Min(8, Math.Max(1, N(raw[name], 2)));
        var rgb = Enumerable.Range(0, Count("m_NumColorKeys")).Select(n => (N(raw[$"ctime{n}"]) / 65535, UnityYaml.Vector(raw[$"key{n}"], "rgb", 1))).OrderBy(k => k.Item1).ToList();
        var alpha = Enumerable.Range(0, Count("m_NumAlphaKeys")).Select(n => (N(raw[$"atime{n}"]) / 65535, UnityYaml.Vector(raw[$"key{n}"], "a", 1)[0])).OrderBy(k => k.Item1).ToList();
        return new(rgb, alpha);
    }

    /// <summary>Поле цвета: один цвет, градиент или случайный между двумя.</summary>
    private static Gradient ColorsOf(JsonNode? value)
    {
        var raw = value as JsonObject ?? [];
        if ((int)N(raw["minMaxState"]) is 1 or 3 or 4) return GradientOf(raw["maxGradient"]);
        var c = UnityYaml.Vector(raw["maxColor"], "rgba", 1);
        return new([(0, [c[0], c[1], c[2]])], [(0, c[3])]);
    }

    private static T Mixed<T>(List<(double Time, T Value)> keys, double time, Func<T, T, double, T> mix)
    {
        for (int i = 0; i + 1 < keys.Count; i++)
        {
            var ((ta, a), (tb, b)) = (keys[i], keys[i + 1]);
            if (ta <= time && time <= tb) return mix(a, b, tb > ta ? (time - ta) / (tb - ta) : 1);
        }
        return time <= keys[0].Time ? keys[0].Value : keys[^1].Value;
    }

    /// <summary>Цвет, каким его видит глаз → сколько в нём света.</summary>
    public static double Linear(double c) => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);

    private static double Seen(double c)
    {
        c = Math.Min(1, Math.Max(0, c));
        return c <= .0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - .055;
    }

    /// <summary>(наш градиент, яркость). start — цвет при рождении, over — по жизни или null, tint — цвет материала в количестве света.</summary>
    private static (JsonArray Colors, double Glow) Colors(Gradient start, Gradient? over, double[] tint)
    {
        over ??= new([(0, [1, 1, 1])], [(0, 1)]);
        var born = start.Rgb[0].Rgb;
        double solid = start.Alpha[0].A;
        var times = new SortedSet<double> { 0, 1 };
        foreach (var (t, _) in over.Rgb) times.Add(t);
        foreach (var (t, _) in over.Alpha) times.Add(t);
        var result = new List<(double Time, double[] Color, double Alpha)>();
        foreach (var time in times)
        {
            var color = Mixed(over.Rgb, time, (a, b, k) => [.. a.Zip(b, (x, y) => x + (y - x) * k)]);
            var lit = color.Select((c, i) => Linear(c) * Linear(born[i]) * tint[i]).ToArray();
            result.Add((time, lit, Mixed(over.Alpha, time, (a, b, k) => a + (b - a) * k) * solid * tint[3]));
        }
        double glow = Math.Max(1, result.SelectMany(r => r.Color).DefaultIfEmpty(1).Max());
        var colors = new JsonArray();
        foreach (var (t, color, a) in result)
            colors.Add(new JsonArray(Math.Round(t, 4), "#" + string.Concat(color.Select(c => ((int)Math.Round(255 * Seen(c / glow), MidpointRounding.ToEven)).ToString("x2"))),
                                     Math.Round(Math.Min(1, Math.Max(0, a)), 4)));
        return (colors, Math.Round(glow, 3));
    }

    // --- источник ---------------------------------------------------------------------------------
    private static void Emission(JsonObject raw, JsonObject result, ISet<string> lost)
    {
        var module = Module(raw, "EmissionModule");
        if (!On(module))
        {
            result["Rate"] = 0.0;
            return;
        }
        var rate = new Value(module["rateOverTime"]);
        var bursts = (module["m_Bursts"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        result["RateOverDistance"] = Math.Max(0, new Value(module["rateOverDistance"]).Top);
        double count = bursts.Sum(b => new Value(b["countCurve"]).Top * Math.Max(1, N(b["cycleCount"], 1)));
        if (rate.Top > 0 || bursts.Count == 0)
        {
            result["Rate"] = Math.Max(0, rate.Average);
            if (bursts.Count > 0) lost.Add("bursts");
        }
        else
        {
            result["Emission"] = "Burst";
            result["Count"] = (int)Math.Min(Most, Math.Max(1, Math.Round(count, MidpointRounding.ToEven)));
        }
    }

    private static JsonObject Birth(JsonObject raw, JsonObject result)
    {
        var first = Module(raw, "InitialModule");
        foreach (var (field, spread, name, most) in new[] { ("Lifetime", "LifetimeSpread", "startLifetime", .95), ("Speed", "SpeedSpread", "startSpeed", 1.0), ("StartSize", "SizeSpread", "startSize", .95) })
        {
            var value = new Value(first[name]);
            result[field] = value.Top;
            result[spread] = value.Spread(most);
        }
        result["Lifetime"] = Math.Min(60, Math.Max(.01, (double)result["Lifetime"]!));
        result["MaxParticles"] = (int)Math.Min(Most, Math.Max(1, N(first["maxNumParticles"], 1000)));
        var turn = new Value(first["startRotation"]).Range;
        result["RandomRotation"] = Math.Abs(turn.High - turn.Low) > .1;
        result["Gravity"] = new Value(first["gravityModifier"]).Average * Earth;
        return first;
    }

    /// <summary>Возвращает (место, поворот) источника внутри объекта.</summary>
    private static (double[] Place, double[] Angles) Shape(JsonObject raw, JsonObject result, ISet<string> lost)
    {
        var module = Module(raw, "ShapeModule");
        if (!On(module))
        {
            (result["Shape"], result["Radius"], result["Angle"]) = ("Cone", 0.0, 0.0);
            return ([0, 0, 0], [0, 0, 0]);
        }
        int kind = (int)N(module["type"]);
        var scale = UnityYaml.Vector(module["m_Scale"], fallback: 1).Select(Math.Abs).ToArray();
        if (!Shapes.ContainsKey(kind)) lost.Add("mesh shape");
        var radiusNode = module["radius"];
        double radius = N(radiusNode is JsonObject r ? r["value"] : radiusNode, 1) * scale.Max();
        var shape = Shapes.GetValueOrDefault(kind, "Sphere");
        if (kind == 10 && N(module["radiusThickness"], 1) > .3) shape = "Disk";
        result["Shape"] = shape;
        result["Radius"] = shape == "Box" ? scale.Max() / 2 : Math.Max(0, radius);
        result["Angle"] = shape == "Box" ? 0.0 : Math.Min(180, Math.Max(0, N(module["angle"], 25)));
        return (UnityYaml.Vector(module["m_Position"]), UnityYaml.Vector(module["m_Rotation"]));
    }

    private static double Degrees(double radians) => radians * 180 / Math.PI;

    private static void Motion(JsonObject raw, JsonObject result, ISet<string> lost)
    {
        if (Module(raw, "VelocityModule") is var velocity && On(velocity))
        {
            var (x, y, z) = (new Value(velocity["x"]).Average, new Value(velocity["y"]).Average, new Value(velocity["z"]).Average);
            result["Wind"] = new JsonArray(x, y, -z);
            result["Orbit"] = Degrees(new Value(velocity["orbitalY"]).Average);
            if (new[] { "orbitalX", "orbitalZ", "radial" }.Any(n => new Value(velocity[n]).Top != 0)) lost.Add("orbital velocity");
        }
        if (Module(raw, "ForceModule") is var force && On(force))
        {
            result["Gravity"] = (double)result["Gravity"]! - new Value(force["y"]).Average;
            if (new Value(force["x"]).Top != 0 || new Value(force["z"]).Top != 0) lost.Add("force");
        }
        if (Module(raw, "ClampVelocityModule") is var clamp && On(clamp))
        {
            result["Drag"] = Math.Max(0, new Value(clamp["drag"]).Average);
            if (N(clamp["dampen"]) > 0) result["SpeedLimit"] = Math.Max(0, new Value(clamp["magnitude"]).Top);
        }
        if (Module(raw, "NoiseModule") is var noise && On(noise))
        {
            result["Turbulence"] = Math.Abs(new Value(noise["strength"]).Average) / 2;
            result["TurbulenceScale"] = Math.Max(.01, N(noise["frequency"], .5) * 2);
        }
    }

    private static void OverLife(JsonObject raw, JsonObject result)
    {
        if (Module(raw, "SizeModule") is var size && On(size))
        {
            var curve = new Value(size["curve"]);
            var keys = curve.Keys().Select(k => (JsonNode)new JsonArray(Math.Min(1, Math.Max(0, k.Time)), k.Value * curve.Scalar)).ToArray();
            result["SizeOverLife"] = keys.Length > 0 ? new JsonArray(keys) : new JsonArray(new JsonArray(0.0, curve.Scalar));
        }
        else result["SizeOverLife"] = new JsonArray(new JsonArray(0.0, 1.0), new JsonArray(1.0, 1.0));
        if (Module(raw, "RotationModule") is var rotation && On(rotation)) result["Spin"] = Degrees(new Value(rotation["curve"]).Average);
        if (Module(raw, "UVModule") is var uv && On(uv))
        {
            result["TilesX"] = (int)Math.Min(64, Math.Max(1, N(uv["tilesX"], 1)));
            result["TilesY"] = (int)Math.Min(64, Math.Max(1, N(uv["tilesY"], 1)));
            result["Cycles"] = Math.Max(0, N(uv["cycles"], 1));
        }
    }

    private static void Extras(JsonObject raw, JsonObject result, ISet<string> lost)
    {
        if (Module(raw, "CollisionModule") is var collision && On(collision))
        {
            result["Collision"] = true;
            foreach (var (field, name) in new[] { ("Bounce", "m_Bounce"), ("Friction", "m_Dampen"), ("LifeLoss", "m_EnergyLossOnCollision") })
                result[field] = Math.Min(1, Math.Max(0, new Value(collision[name]).Average));
        }
        if (Module(raw, "TrailModule") is var trail && On(trail))
        {
            result["Trails"] = true;
            result["TrailTime"] = Math.Min(10, Math.Max(.02, new Value(trail["lifetime"]).Average * (double)result["Lifetime"]!));
            result["TrailWidth"] = Math.Max(0, new Value(trail["widthOverTrail"]).Top);
        }
        result["CastLight"] = On(Module(raw, "LightsModule"));
        foreach (var (name, word) in new[] { ("TriggerModule", "triggers"), ("ExternalForcesModule", "external forces"), ("InheritVelocityModule", "inherited velocity") })
            if (On(Module(raw, name))) lost.Add(word);
    }

    /// <summary>Номера источников, которые срабатывают, когда частица исчезла.</summary>
    public static List<long> ChildrenOnDeath(JsonObject raw)
    {
        var module = Module(raw, "SubModule");
        var subs = On(module) ? module["subEmitters"] as JsonArray ?? [] : [];
        return [.. subs.OfType<JsonObject>().Where(s => N(s["type"]) == 2).Select(s => UnityGraph.Ref(s["emitter"]))];
    }

    /// <summary>(поля ParticleSystem, место и поворот источника). renderer — запись ParticleSystemRenderer.</summary>
    public static (JsonObject Values, double[] Place, double[] Angles) Convert(JsonObject raw, JsonObject renderer, ParticleLook look, ISet<string> lost, FieldDefaults component)
    {
        var result = component.Defaults();
        result["PlayOnAwake"] = N(raw["playOnAwake"], 1) > .5;
        result["Loop"] = N(raw["looping"], 1) > .5;
        result["Duration"] = Math.Max(.05, N(raw["lengthInSec"], 5));
        result["Prewarm"] = N(raw["prewarm"]) > .5;
        result["Delay"] = Math.Max(0, new Value(raw["startDelay"]).Average);
        result["Space"] = N(raw["moveWithTransform"]) == 1 ? "World" : "Local";
        var first = Birth(raw, result);
        Emission(raw, result, lost);
        var (place, angles) = Shape(raw, result, lost);
        Motion(raw, result, lost);
        OverLife(raw, result);
        Extras(raw, result, lost);
        var over = Module(raw, "ColorModule");
        var (colors, glow) = Colors(ColorsOf(first["startColor"]), On(over) ? ColorsOf(over["gradient"]) : null, look.Tint);
        (result["Colors"], result["Glow"]) = (colors, glow);
        int render = (int)N(renderer["m_RenderMode"]);
        result["Render"] = Renders.GetValueOrDefault(render, "Billboard");
        double Num(string key) => result[key] is JsonValue v && v.TryGetValue(out double d) ? d : N(result[key]);
        if (render == 1)
            result["Stretch"] = Math.Max(0, N(renderer["m_VelocityScale"])) + (N(renderer["m_LengthScale"]) - 1) * Num("StartSize") / Math.Max(.1, Math.Abs(Num("Speed")));
        result["Stretch"] = Math.Max(0, Num("Stretch"));
        if (render == 4)
        {
            lost.Add("mesh particles");
            result["Render"] = "Billboard";
        }
        if (render == 5 || N(renderer["m_Enabled"], 1) < .5) result["Render"] = "None";     // сами частицы не рисуются: нужны только следы или дети
        result["Texture"] = look.Texture;
        result["Blend"] = look.Additive ? "Additive" : "Transparent";
        foreach (var key in result.Select(p => p.Key).ToList())
            if (result[key] is JsonValue v && v.TryGetValue(out double d) && !IsWhole(v)) result[key] = Math.Round(d, 5, MidpointRounding.ToEven);
        return (result, place, angles);
    }

    private static bool IsWhole(JsonValue v) => v.TryGetValue(out int _) || v.TryGetValue(out long _);
}
