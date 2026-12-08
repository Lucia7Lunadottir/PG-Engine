using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PG.Core;

/// <summary>
/// Переводит узлы VFX Graph в шейдеры. От источника (Spawn или Burst) по проводам Particles идёт цепочка шагов: Initialize работает, когда частица
/// родилась, остальные — каждый кадр, по порядку; Output рисует. Переменные частицы: position, velocity, color, size, angle, spin, age, life, seed.
/// </summary>
internal sealed class VfxWriter(JsonElement json, Func<JsonElement, bool, Vector4[]> ramp) : GraphCode(json)
{
    private const string Flow = "Particles", Part = "saturate(age / max(life, 0.0001f))";
    private const int Longest = 64;

    private readonly List<Vector4[]> ramps = [];
    private readonly Dictionary<string, int> rampSlots = [];

    protected override int MostValues => VfxGraph.MostValues;

    protected override string ValueText(int i) => $"Values[{i}].V";

    public VfxGraph Write()
    {
        var systems = Nodes.Keys.Order(StringComparer.Ordinal).Where(n => Kind(Nodes[n]) is "Spawn" or "Burst").Select(System).OfType<VfxSystem>().ToList();
        return new VfxGraph(systems, Values, ramps);
    }

    // --- цепочка -----------------------------------------------------------------------------------
    private IEnumerable<string> After(string node) => Wires.Where(w => w.Key.Port == Flow && w.Value.Node == node && Nodes.ContainsKey(w.Key.Node)).Select(w => w.Key.Node).Order(StringComparer.Ordinal);

    private VfxSystem? System(string source)
    {
        var (steps, outputs) = (new List<string>(), new List<VfxOutput>());
        Walk(source, steps, outputs, 0);
        if (outputs.Count == 0) return null;
        Begin();
        foreach (var step in steps.Where(s => Kind(Nodes[s]) == "Initialize")) Birth(step);
        var birth = Lines.ToString();
        Begin();
        foreach (var step in steps.Where(s => Kind(Nodes[s]) is "Update" or "Kill")) Live(step);
        var live = Lines.ToString();
        Begin();
        foreach (var step in steps.Where(s => Kind(Nodes[s]).StartsWith("Collide", StringComparison.Ordinal))) Live(step);
        var body = Simulation(birth, live, Lines.ToString());
        var (c, burst) = (Fields(source), Kind(Nodes[source]) == "Burst");
        var spawn = new VfxSpawn((int)Math.Clamp(c.Float("Capacity", 5000), 1, VfxGraph.MostParticles), c.Bool("Loop", true), Math.Max(.01f, c.Float("Duration", 5)),
            burst ? (int)Math.Clamp(c.Float("Count", 50), 0, VfxGraph.MostParticles) : 0, Math.Max(0, c.Float("Every", 0)), c.Text("Space", "World") == "Local", Math.Max(.1f, c.Float("Bounds", 20)), c.Text("Event", ""));
        return new VfxSystem(IdOf(body), body, spawn, (values, time) => burst ? 0 : Rate(source, "Rate", values, time, 0), outputs);
    }

    private void Walk(string node, List<string> steps, List<VfxOutput> outputs, int deep)
    {
        if (deep > Longest) return;
        foreach (var next in After(node))
        {
            if (Kind(Nodes[next]) is "OutputBillboard" or "OutputMesh") outputs.Add(Output(next));
            else if (!steps.Contains(next))
            {
                steps.Add(next);
                Walk(next, steps, outputs, deep + 1);
            }
        }
    }

    private static string IdOf(string body) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)))[..16];

    private void Line(string text) => Lines.Append("        ").Append(text).Append('\n');

    // --- шаги ------------------------------------------------------------------------------------------
    private void Birth(string n)
    {
        // сначала посчитать всё, потом присвоить: выражения могут читать прежние значения
        (string To, string Text)[] all =
        [
            ("life", $"max({In(n, "Lifetime", 1, "2")}, 0.001f)"), ("size", In(n, "Size", 1, "0.2f")), ("color", $"float4({In(n, "Color", 3, "float3(1, 1, 1)")}, {In(n, "Alpha", 1, "1")})"),
            ("angle", In(n, "Angle", 1, "0")), ("spin", In(n, "Spin", 1, "0")), ("position", In(n, "Position", 3, "float3(0, 0, 0)")), ("velocity", In(n, "Velocity", 3, "float3(0, 0, 0)")),
        ];
        foreach (var (to, text) in all) Line($"{to} = {text};");
    }

    private void Live(string n)
    {
        switch (Kind(Nodes[n]))
        {
            case "Update": Update(n); break;
            case "CollidePlane":
                Line($"if (position.y < {Number(n, "Height", 0)} + size * 0.5f && velocity.y < 0)");
                Line($"{{ position.y = {Number(n, "Height", 0)} + size * 0.5f; velocity = float3(velocity.x, -velocity.y * {Number(n, "Bounce", .4f)}, velocity.z) * (1 - saturate({Number(n, "Friction", .2f)})); {(Fields(n).Bool("Kill", false) ? "age = life;" : "")} }}");
                break;
            case "CollideTerrain":
                const string Ground = "PgLand(position) + size * 0.5f";
                Line($"if (position.y < {Ground} && PgLand(position) > -9999)");
                Line($"{{ float3 up = PgLandNormal(position); float into = min(dot(velocity, up), 0); position.y = {Ground}; velocity = (velocity - up * into) * (1 - saturate({Number(n, "Friction", .2f)})) - up * into * {Number(n, "Bounce", .4f)}; {(Fields(n).Bool("Kill", false) ? "age = life;" : "")} }}");
                break;
            case "Kill":
                Line($"if ({In(n, "When", 1, "0")} > 0.5f) {{ age = life; }}");
                break;
        }
    }

    private void Update(string n)
    {
        var force = In(n, "Force", 3, "float3(0, 0, 0)");
        Line($"velocity = (velocity + ({force} - float3(0, {Number(n, "Gravity", 0)}, 0)) * Clock.y) * exp(-max({In(n, "Drag", 1, "0")}, 0) * Clock.y);");
        if (Wired(n, "Velocity")) Line($"velocity = {In(n, "Velocity", 3, "velocity")};");
        if (Wired(n, "Position")) Line($"position = {In(n, "Position", 3, "position")};");
        if (Wired(n, "Color")) Line($"color.rgb = {In(n, "Color", 3, "color.rgb")};");
        if (Wired(n, "Alpha")) Line($"color.a = {In(n, "Alpha", 1, "color.a")};");
        if (Wired(n, "Size")) Line($"size = {In(n, "Size", 1, "size")};");
    }

    private bool Wired(string n, string port) => Wires.ContainsKey((n, port));

    private VfxOutput Output(string n)
    {
        Begin();
        Line($"float3 tint = {(Wired(n, "Color") ? In(n, "Color", 3, "color.rgb") : "color.rgb")} * max({Number(n, "Glow", 1)}, 0);");
        var alpha = Wired(n, "Alpha") ? In(n, "Alpha", 1, "color.a") : "color.a";
        Line($"float solid = {alpha};");
        var size = Wired(n, "Size") ? In(n, "Size", 1, "size") : "size";
        Line($"float wide = {size};");
        var (c, mesh) = (Fields(n), Kind(Nodes[n]) == "OutputMesh");
        var body = Drawing(Lines.ToString());
        return new VfxOutput(IdOf(body), body, mesh, c.Text("Texture", ""), c.Text("Model", ""), c.Text("Blend", "Additive") == "Additive", c.Text("Facing", "Camera") == "Horizontal", mesh ? 0 : Math.Max(0, c.Float("Stretch", 0)));
    }

    // --- обёртка -----------------------------------------------------------------------------------
    private const string Load = """
                uint me = streams.DispatchThreadId.x;
                uint total = (uint)(Count.x + 0.5f);
                if (me >= total)
                {
                    return;
                }
                float3 position = State[me * 4].V.xyz;
                float age = State[me * 4].V.w;
                float3 velocity = State[me * 4 + 1].V.xyz;
                float life = State[me * 4 + 1].V.w;
                float4 color = State[me * 4 + 2].V;
                float size = State[me * 4 + 3].V.x;
                float angle = State[me * 4 + 3].V.y;
                float spin = State[me * 4 + 3].V.z;
                float seed = State[me * 4 + 3].V.w;

        """;

    /// <summary>collide — после движения: иначе частица на кадр проваливалась бы под пол.</summary>
    private static string Simulation(string birth, string live, string collide) => Load + $$"""
                uint turn = (me + total - (uint)(Count.y + 0.5f)) % total;
                uint fresh = (uint)(Count.z + 0.5f);
                if (turn < fresh)
                {
                    seed = (float)((turn + (uint)(Count.w + 0.5f)) % 1000003u);
                    float late = (turn + 0.5f) / fresh;
                    position = float3(0, 0, 0);
                    velocity = float3(0, 0, 0);
                    color = float4(1, 1, 1, 1);
                    size = 0.2f;
                    life = 2;
                    angle = 0;
                    spin = 0;
                    age = 0;
        {{birth}}
                    age = Clock.y * (1 - late);
                    if (Clock.z < 0.5f)
                    {
                        position = lerp(Past.xyz, Place.xyz, late) + PgTurned(position);
                        velocity = PgTurned(velocity);
                    }
                    position += velocity * age;
                }
                else
                {
                    if (age >= life)
                    {
                        return;
                    }
        {{live}}
                    position += velocity * Clock.y;
                    angle += spin * Clock.y;
                    age += Clock.y;
        {{collide}}
                }
                State[me * 4].V = float4(position, age);
                State[me * 4 + 1].V = float4(velocity, life);
                State[me * 4 + 2].V = color;
                State[me * 4 + 3].V = float4(size, angle, spin, seed);

        """;

    private static string Drawing(string look) => Load + $$"""
                if (age >= life)
                {
                    return;
                }
        {{look}}
                float3 seen = Clock.z > 0.5f ? Place.xyz + PgTurned(position) : position;
                float3 way = Clock.z > 0.5f ? PgTurned(velocity) : velocity;
                uint slot = 0;
                InterlockedAdd(Orders[1], 1, slot);
                Table[slot * 4].V = float4(seen, wide);
                Table[slot * 4 + 1].V = float4(tint, saturate(solid));
                Table[slot * 4 + 2].V = float4(0, 0, 1, 1);
                Table[slot * 4 + 3].V = float4(way * Count.w, angle);

        """;

    // --- узлы -------------------------------------------------------------------------------------------
    private static string Seed(string n)
    {
        int hash = 17;
        foreach (char c in n) hash = unchecked(hash * 31 + c);
        return string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(hash % 9973)}");
    }

    private string Vector(string n, string field, Vector3 usual) => Value(n, field, false, new Vector4(Fields(n).Vector(field, usual), 0), Fields(n).Text("Name", "")) + ".xyz";

    /// <summary>Номер таблицы этой кривой или градиента; null — их уже слишком много.</summary>
    private int? Ramp(string n, bool color)
    {
        if (rampSlots.TryGetValue(n, out int i)) return i;
        if (ramps.Count >= VfxGraph.MostRamps) return null;
        ramps.Add(ramp(Fields(n).Json(color ? "Colors" : "Points"), color));
        return rampSlots[n] = ramps.Count - 1;
    }

    private string Sampled(string n, bool color) => Ramp(n, color) is { } i ? $"PgRamp({i}, {In(n, "T", 1, Part)})" : "float4(1, 1, 1, 1)";

    protected override (string Text, int Size) Node(string n, string port) => Maths(n, port) ?? Kind(Nodes[n]) switch
    {
        "Vector3" => (Vector(n, "Value", default), 3),
        "Time" => ("Clock.x", 1),
        "EffectPosition" => ("Place.xyz", 3),
        "Life" => (Part, 1),
        "Age" => ("age", 1),
        "ParticlePosition" => ("position", 3),
        "ParticleVelocity" => ("velocity", 3),
        "ParticleColor" => ("color.rgb", 3),
        "ParticleSize" => ("size", 1),
        "Speed" => ("length(velocity)", 1),
        "Index" => ("(float)me", 1),
        "Random" => ($"lerp({In(n, "Min", 1, "0")}, {In(n, "Max", 1, "1")}, PgRandom(seed, {Seed(n)}))", 1),
        "Curve" => (Sampled(n, false) + ".x", 1),
        "Gradient" => port == "Alpha" ? (Sampled(n, true) + ".a", 1) : (Sampled(n, true) + ".rgb", 3),
        "RandomVelocity" => ($"lerp({Vector(n, "Min", new(-1, 2, -1))}, {Vector(n, "Max", new(1, 4, 1))}, PgRandom3(seed, {Seed(n)}))", 3),
        "Sphere" => Shape(n, port, $"PgBall(seed, {Seed(n)})", $"{Number(n, "Radius", 1)} * {(Fields(n).Bool("Surface", false) ? "1" : $"pow(PgRandom(seed, {Seed(n)} + 7), 0.3333f)")}"),
        "Circle" => Shape(n, port, $"PgRing(seed, {Seed(n)})", $"{Number(n, "Radius", 1)} * {(Fields(n).Bool("Surface", true) ? "1" : $"sqrt(PgRandom(seed, {Seed(n)} + 7))")}"),
        "Cone" => port == "Direction" ? ($"PgCone(seed, {Seed(n)}, {Number(n, "Angle", 25)} * 0.0174533f)", 3) : ($"PgRing(seed, {Seed(n)}) * {Number(n, "Radius", .5f)} * sqrt(PgRandom(seed, {Seed(n)} + 1))", 3),
        "Box" => ($"(PgRandom3(seed, {Seed(n)}) - 0.5f) * {Vector(n, "Size", Vector3.One)}", 3),
        "Edge" => ($"float3((PgRandom(seed, {Seed(n)}) - 0.5f) * {Number(n, "Length", 1)}, 0, 0)", 3),
        "Gravity" => (Vector(n, "Value", new(0, -9.81f, 0)), 3),
        "Turbulence" => ($"PgWhirl(position * {Number(n, "Scale", 1)}, Clock.x * {Number(n, "Speed", 1)}) * {In(n, "Strength", 1, "1")}", 3),
        "Vortex" => ($"PgVortex(position - {Middle(n)}, {In(n, "Strength", 1, "5")}, {Number(n, "Pull", 1)})", 3),
        "Attract" => ($"PgToward({In(n, "Target", 3, Home)} - position) * {In(n, "Strength", 1, "5")}", 3),
        _ => ("0", 1),
    };

    private const string Home = "(Clock.z > 0.5f ? float3(0, 0, 0) : Place.xyz)";

    private string Middle(string n) => Wired(n, "Center") ? In(n, "Center", 3, Home) : Home;

    private (string, int) Shape(string n, string port, string way, string far) => port == "Direction" ? (way, 3) : ($"{way} * {far}", 3);

    // --- числа, которые нужны процессору -----------------------------------------------------------------
    /// <summary>Сколько частиц в секунду: считает процессор, поэтому понимает только числа, время и простую математику.</summary>
    private float Rate(string n, string port, IReadOnlyList<Vector4> values, float time, int deep)
    {
        if (deep > 16 || !Nodes.ContainsKey(n)) return 0;
        if (!Wires.TryGetValue((n, port), out var from) || !Nodes.TryGetValue(from.Node, out var json)) return Fields(n).Float(port, 0);
        float Arg(string p) => Rate(from.Node, p, values, time, deep + 1);
        return Kind(json) switch
        {
            "Float" => SlotOf(from.Node, "Value") is var i and >= 0 && i < values.Count ? values[i].X : Fields(from.Node).Float("Value", 1),
            "Time" => time, "Sine" => MathF.Sin(Arg("X")), "Abs" => MathF.Abs(Arg("X")), "Negate" => -Arg("X"), "Saturate" => Math.Clamp(Arg("X"), 0, 1),
            "Add" => Arg("A") + Arg("B"), "Subtract" => Arg("A") - Arg("B"), "Multiply" or "MultiplyFloat" => Arg("A") * Arg("B"), "Max" => Math.Max(Arg("A"), Arg("B")), "Min" => Math.Min(Arg("A"), Arg("B")),
            _ => 0,
        };
    }
}
