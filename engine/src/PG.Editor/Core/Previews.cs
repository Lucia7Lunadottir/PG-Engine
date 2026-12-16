using System.Text.Json.Nodes;
using PG.Import;

namespace PG.Editor.Core;

/// <summary>
/// Картинка-значение для превью: по K чисел на каждую точку квадрата S × S (перенос массивов [высота, ширина, 1…4] из
/// editor core/assets/preview_ball.py). Операции — поточечно, как у numpy.
/// </summary>
public sealed class Plane(int size, int k, double[] data)
{
    public int Size { get; } = size;
    public int K { get; } = k;
    public double[] D { get; } = data;
    public int Points => Size * Size;

    public static Plane Fill(int size, params double[] numbers)
    {
        var d = new double[size * size * numbers.Length];
        for (int i = 0; i < size * size; i++) numbers.CopyTo(d, i * numbers.Length);
        return new Plane(size, numbers.Length, d);
    }

    public double this[int point, int channel] => D[point * K + channel];

    /// <summary>То же значение, но из k чисел: одно повторяется, лишние отбрасываются, недостающие — нули.</summary>
    public Plane Grown(int k)
    {
        if (k == K) return this;
        var d = new double[Points * k];
        for (int i = 0; i < Points; i++)
            for (int c = 0; c < k; c++) d[i * k + c] = K == 1 ? D[i] : c < K ? D[i * K + c] : 0;
        return new Plane(Size, k, d);
    }

    public Plane Map(Func<double, double> f)
    {
        var d = new double[D.Length];
        for (int i = 0; i < d.Length; i++) d[i] = f(D[i]);
        return new Plane(Size, K, d);
    }

    /// <summary>Поточечно с другим значением того же числа каналов.</summary>
    public Plane Zip(Plane b, Func<double, double, double> f)
    {
        var d = new double[D.Length];
        for (int i = 0; i < d.Length; i++) d[i] = f(D[i], b.D[i]);
        return new Plane(Size, K, d);
    }

    public Plane Channels(int from, int count)
    {
        var d = new double[Points * count];
        for (int i = 0; i < Points; i++)
            for (int c = 0; c < count; c++) d[i * count + c] = D[i * K + from + c];
        return new Plane(Size, count, d);
    }

    public static Plane Join(params Plane[] parts)
    {
        int size = parts[0].Size, k = parts.Sum(p => p.K);
        var d = new double[size * size * k];
        for (int i = 0; i < size * size; i++)
        {
            int at = i * k;
            foreach (var p in parts)
                for (int c = 0; c < p.K; c++) d[at++] = p.D[i * p.K + c];
        }
        return new Plane(size, k, d);
    }

    /// <summary>По точке: одно число из всех каналов (длина, сумма).</summary>
    public Plane Reduce(Func<double[], int, int, double> f)
    {
        var d = new double[Points];
        for (int i = 0; i < Points; i++) d[i] = f(D, i * K, K);
        return new Plane(Size, 1, d);
    }

    /// <summary>#rrggbb → три числа, с которыми считает видеокарта.</summary>
    public static double[] Linear(string? color)
    {
        var c = (color ?? "").TrimStart('#');
        if (c.Length != 6 || !int.TryParse(c, System.Globalization.NumberStyles.HexNumber, null, out var rgb)) return [0, 0, 0];
        return [Math.Pow((rgb >> 16 & 255) / 255.0, 2.2), Math.Pow((rgb >> 8 & 255) / 255.0, 2.2), Math.Pow((rgb & 255) / 255.0, 2.2)];
    }

    /// <summary>В картинку RGBA (байты по рядам): цвет из линейного, alpha — 0…1.</summary>
    public static byte[] ToRgba(Plane color, Plane? alpha = null)
    {
        var a = color.Grown(3);
        var pixels = new byte[a.Points * 4];
        for (int i = 0; i < a.Points; i++)
        {
            for (int c = 0; c < 3; c++)
            {
                double v = a.D[i * 3 + c];
                v = double.IsNaN(v) ? 0 : double.IsPositiveInfinity(v) ? 1 : double.IsNegativeInfinity(v) ? 0 : v;
                pixels[i * 4 + c] = (byte)Math.Clamp(Math.Pow(Math.Clamp(v, 0, 1), 1 / 2.2) * 255 + .5, 0, 255);
            }
            pixels[i * 4 + 3] = alpha is null ? (byte)255 : (byte)(Math.Clamp(alpha.D[i * alpha.K], 0, 1) * 255);
        }
        return pixels;
    }
}

/// <summary>Шар, на который смотрим прямо: его нормали и свет на нём (перенос с preview_ball.py).</summary>
public sealed class PreviewBall
{
    public Plane Normal { get; }
    public Plane Inside { get; }

    public PreviewBall(Plane uv)
    {
        var n = new double[uv.Points * 3];
        var inside = new double[uv.Points];
        for (int i = 0; i < uv.Points; i++)
        {
            double x = uv[i, 0] * 2 - 1, y = 1 - uv[i, 1] * 2;
            inside[i] = x * x + y * y <= 1 ? 1 : 0;
            (n[i * 3], n[i * 3 + 1], n[i * 3 + 2]) = (x, y, Math.Sqrt(Math.Clamp(1 - x * x - y * y, 0, 1)));
        }
        Normal = new Plane(uv.Size, 3, n);
        Inside = new Plane(uv.Size, 1, inside);
    }

    /// <summary>Расстояние от середины шарика: 0 — центр, 1 — край.</summary>
    public Plane Radius => Normal.Reduce((d, at, _) => Math.Sqrt(d[at] * d[at] + d[at + 1] * d[at + 1]));

    /// <summary>Цвет и прозрачность шарика — их ещё можно дорисовать (мех, контур), потом ToRgba.</summary>
    public (Plane Color, Plane Alpha) Lit(Plane color, Plane metallic, Plane roughness, Plane glow, Plane alpha, Plane bump, string style)
    {
        color = color.Grown(3);
        glow = glow.Grown(3);
        bump = bump.Grown(3);
        int points = Normal.Points;
        var lit = new double[points * 3];
        var shown = new double[points];
        double sl = Math.Sqrt(.45 * .45 + .65 * .65 + .6 * .6);
        double sx = -.45 / sl, sy = .65 / sl, sz = .6 / sl;
        double hl = Math.Sqrt(sx * sx + sy * sy + (sz + 1) * (sz + 1));
        double hx = sx / hl, hy = sy / hl, hz = (sz + 1) / hl;
        for (int i = 0; i < points; i++)
        {
            double nx = Normal.D[i * 3] + bump.D[i * 3], ny = Normal.D[i * 3 + 1] + bump.D[i * 3 + 1], nz = Normal.D[i * 3 + 2];
            double len = Math.Max(Math.Sqrt(nx * nx + ny * ny + nz * nz), 1e-4);
            (nx, ny, nz) = (nx / len, ny / len, nz / len);
            double facing = Math.Clamp(nx * sx + ny * sy + nz * sz, 0, 1);
            if (style == "Toon") facing = facing > .35 ? .9 : .35;
            double r = roughness.D[i * roughness.K], m = metallic.D[i * metallic.K];
            double shine = Math.Pow(Math.Clamp(nx * hx + ny * hy + nz * hz, 0, 1), 2 / Math.Pow(Math.Clamp(r, .05, 1), 3)) * (1 - r) * .4;
            double sky = .15 + .2 * (ny * .5 + .5);
            for (int c = 0; c < 3; c++)
            {
                double col = color.D[i * 3 + c];
                lit[i * 3 + c] = (style == "Unlit" ? col : col * (1 - m * .6) * (facing + sky) + shine * (1 - m + col * m)) + glow.D[i * 3 + c];
            }
            shown[i] = Inside.D[i] > 0 ? alpha.D[i * alpha.K] : 0;
        }
        return (new Plane(Normal.Size, 3, lit), new Plane(Normal.Size, 1, shown));
    }

    public byte[] Shade(Plane color, Plane metallic, Plane roughness, Plane glow, Plane alpha, Plane bump, string style)
    {
        var (c, a) = Lit(color, metallic, roughness, glow, alpha, bump, style);
        return Plane.ToRgba(c, a);
    }
}

/// <summary>Картинки проекта, уменьшенные: один и тот же файл читается один раз (пока не поменялся).</summary>
public sealed class PreviewTextures
{
    private readonly Dictionary<string, (DateTime Stamp, double[]? Pixels)> known = [];
    public const int Side = 128;

    /// <summary>RGBA 0…1, Side × Side, ближайшей точкой; не картинка — null.</summary>
    public double[]? Get(string path)
    {
        if (!File.Exists(path)) return null;
        var stamp = File.GetLastWriteTimeUtc(path);
        if (known.TryGetValue(path, out var had) && had.Stamp == stamp) return had.Pixels;
        double[]? pixels = null;
        if (Pictures.Read(path) is { } p)
        {
            pixels = new double[Side * Side * 4];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    int from = ((y * p.Height / Side) * p.Width + x * p.Width / Side) * 4, to = (y * Side + x) * 4;
                    for (int c = 0; c < 4; c++) pixels[to + c] = p.Rgba[from + c] / 255.0;
                }
        }
        known[path] = (stamp, pixels);
        return pixels;
    }
}

/// <summary>
/// Маленькие картинки для Shader Graph: что выходит из каждой ноды; шарик материала (перенос с graph_preview.py,
/// material_preview.py, preview_extras.py). Считает процессор, движок не нужен. Формулы те же, что в ShaderGraph.cs и
/// PgGraphBase.sdsl. Новая нода — строка в Nodes.
/// </summary>
public sealed class GraphPreview
{
    private const int Deepest = 64;
    private static readonly HashSet<string> Plain = ["Float", "Vector2", "Time", "InstanceData", "SceneDepth", "SampleVAT", "Comment", "Reroute"];
    private readonly SchemaRules rules;
    private readonly Dictionary<string, JsonObject> nodes;
    private readonly Dictionary<(string, string), (string, string)> wires = [];
    private readonly string? project;
    private readonly PreviewTextures textures;
    private readonly double time;
    private readonly JsonObject own;
    private readonly Dictionary<(string, string), Plane> made = [];
    private readonly HashSet<string> open = [];
    public int Size { get; }
    public Plane Uv { get; }
    public PreviewBall Ball { get; }

    public GraphPreview(SchemaRules rules, JsonObject graph, string? project = null, PreviewTextures? textures = null, int size = 64, double time = 0, JsonObject? own = null)
    {
        this.rules = rules;
        nodes = graph.Where(n => Records.Text(n.Value!["type"]) != "link").ToDictionary(n => n.Key, n => n.Value!.AsObject());
        foreach (var (_, v) in graph)
            if (Records.Text(v!["type"]) == "link" && v["to"] is JsonArray to && v["from"] is JsonArray from)
                wires[(Records.Text(to[0])!, Records.Text(to[1])!)] = (Records.Text(from[0])!, Records.Text(from[1])!);
        this.project = project;
        this.textures = textures ?? new PreviewTextures();
        this.time = time;
        this.own = own ?? [];
        Size = size;
        var d = new double[size * size * 2];
        for (int row = 0; row < size; row++)
            for (int col = 0; col < size; col++) (d[(row * size + col) * 2], d[(row * size + col) * 2 + 1]) = ((col + .5) / size, (row + .5) / size);
        Uv = new Plane(size, 2, d);
        Ball = new PreviewBall(Uv);
    }

    public Plane Fill(params double[] numbers) => Plane.Fill(Size, numbers);

    // --- входы --------------------------------------------------------------------------------------
    private string Type(string node) => Records.Text(nodes[node]["type"]) ?? "";

    public JsonNode? Field(string node, string name, JsonNode? usual)
    {
        var values = nodes[node]["values"] as JsonObject;
        var value = values is not null && values.ContainsKey(name) ? values[name] : usual;
        var named = Records.Text(values?["Name"]) ?? "";
        return named.Length > 0 && name is "Value" or "Color" or "File" && own.ContainsKey(named) ? own[named] : value;
    }

    private static double? Num(JsonNode? v) => v is JsonValue j && j.TryGetValue<double>(out var d) ? d : null;

    public Plane Number(string node, string name, double usual = 0) => Fill(Num(Field(node, name, usual)) ?? usual);

    private (string, string)? Wired(string node, string port) =>
        wires.TryGetValue((node, port), out var s) && nodes.ContainsKey(s.Item1) && !open.Contains(s.Item1) && open.Count < Deepest ? s : null;

    /// <summary>Что пришло на вход; без провода — число, вписанное у ноды, а если и его нет — usual.</summary>
    public Plane Get(string node, string port, Plane usual, int k = 0)
    {
        Plane a = Wired(node, port) is { } s ? Value(s.Item1, s.Item2) : Num(Field(node, port, null)) is not null ? Number(node, port) : usual;
        return k > 0 ? a.Grown(k) : a;
    }

    public Plane Get(string node, string port, double usual = 0, int k = 0) => Get(node, port, Fill(usual), k);

    public Plane Value(string node, string port)
    {
        if (made.TryGetValue((node, port), out var known)) return known;
        open.Add(node);
        var value = Nodes.TryGetValue(Type(node), out var make) ? make(this, node, port) : Fill(0);
        open.Remove(node);
        return made[(node, port)] = value;
    }

    /// <summary>Входы, которые подстраиваются друг под друга: число и цвет сложить можно.</summary>
    public Plane[] Same(string node, params (string Port, double Usual)[] ports)
    {
        var all = ports.Select(p => Get(node, p.Port, p.Usual)).ToArray();
        int k = all.Max(a => a.K);
        return [.. all.Select(a => a.Grown(k))];
    }

    private Plane Sample(string node, bool data = false)
    {
        var source = Wired(node, "Texture");
        var file = source is { } s && Type(s.Item1) == "Texture" ? Records.Text(Field(s.Item1, "File", "")) ?? "" : "";
        return Read(file, Get(node, "UV", Uv, 2), data);
    }

    /// <summary>Картинка проекта по развёртке uv (RGBA; цвет — в линейный, если не data).</summary>
    public Plane Read(string? file, Plane uv, bool data = false)
    {
        var pixels = !string.IsNullOrEmpty(file) && project is not null ? textures.Get(Path.Combine(project, file)) : null;
        if (pixels is null) return data ? Fill(.5, .5, 1, 1) : Fill(1, 1, 1, 1);
        int side = PreviewTextures.Side;
        var d = new double[uv.Points * 4];
        for (int i = 0; i < uv.Points; i++)
        {
            int Pos(double v) => (((int)((double.IsFinite(v) ? (v % 1 + 1) % 1 : 0) * side)) % side + side) % side;
            int at = (Pos(uv[i, 1]) * side + Pos(uv[i, 0])) * 4;
            for (int c = 0; c < 4; c++) d[i * 4 + c] = data || c == 3 ? pixels[at + c] : Math.Pow(pixels[at + c], 2.2);
        }
        return new Plane(uv.Size, 4, d);
    }

    // --- картинки -----------------------------------------------------------------------------------
    /// <summary>Картинка ноды (RGBA) или null — смотреть не на что.</summary>
    public byte[]? Image(string node)
    {
        var kind = rules.Node("shader", Type(node));
        if (kind is null || Plain.Contains(Type(node))) return null;
        if (Type(node) == "Surface") return Surface(node);
        var first = (kind["out"] as JsonObject)?.FirstOrDefault().Key;
        return first is null ? null : Plane.ToRgba(Value(node, first));
    }

    /// <summary>Шарик из этого материала. above — что материал поменял у поверхности.</summary>
    public byte[] Surface(string node, JsonObject? above = null)
    {
        var look = Records.Merge(SchemaRules.DefaultsOf(rules.Node("shader", "Surface")?["fields"] as JsonObject ?? []), nodes[node]["values"] as JsonObject ?? [], above ?? []);
        double N(string name) => Num(look[name]) ?? 0;
        Plane Port(string name, int k, Plane usual) => Wired(node, name) is not null ? Get(node, name, usual, k) : usual;
        var glow = Port("Emission", 3, Fill(Plane.Linear(Records.Text(look["Emission"])))).Map(v => v * N("EmissionPower"));
        var bump = Port("Normal", 3, Fill(0, 0, 1));
        return Ball.Shade(Port("Color", 3, Fill(Plane.Linear(Records.Text(look["Color"])))), Port("Metallic", 1, Fill(N("Metallic"))), Port("Roughness", 1, Fill(N("Roughness"))),
            glow, Records.Text(look["Blend"]) != "Opaque" ? Port("Alpha", 1, Fill(N("Alpha"))) : Fill(1), bump, Records.Text(look["Style"]) ?? "Lit");
    }

    // --- узоры --------------------------------------------------------------------------------------
    private static double Random(double x, double y, double a, double b)
    {
        double v = Math.Sin(x * a + y * b) * 43758.5453;
        v -= Math.Truncate(v);
        return (v % 1 + 1) % 1;
    }

    private static double Noise(double x, double y)
    {
        double ix = Math.Floor(x), iy = Math.Floor(y), fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        double At(int dx, int dy) => Random(ix + dx, iy + dy, 127.1, 311.7);
        double low = At(0, 0) + (At(1, 0) - At(0, 0)) * fx, high = At(0, 1) + (At(1, 1) - At(0, 1)) * fx;
        return low + (high - low) * fy;
    }

    private static Plane Fractal(Plane p, Plane detail, Plane roughness, Plane contrast)
    {
        int count = (int)Math.Min(8, Math.Max(1, detail.D.Average()));
        var d = new double[p.Points];
        for (int i = 0; i < p.Points; i++)
        {
            double x = p[i, 0], y = p[i, 1], total = 0, weight = 0, power = 1;
            for (int n = 0; n < count; n++)
            {
                total += Noise(x, y) * power;
                weight += power;
                power *= roughness.D[i];
                (x, y) = (x * 2 + 17.3, y * 2 + 17.3);
            }
            d[i] = Math.Clamp((total / Math.Max(weight, 1e-4) - .5) * contrast.D[i] + .5, 0, 1);
        }
        return new Plane(p.Size, 1, d);
    }

    private static Plane Voronoi(Plane p, Plane randomness)
    {
        var d = new double[p.Points];
        for (int i = 0; i < p.Points; i++)
        {
            double ix = Math.Floor(p[i, 0]), iy = Math.Floor(p[i, 1]), near = 8;
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    double cx = ix + x, cy = iy + y, r = randomness.D[i];
                    double ox = x + .5 + (Random(cx, cy, 127.1, 311.7) - .5) * r - (p[i, 0] - ix), oy = y + .5 + (Random(cx, cy, 269.5, 183.3) - .5) * r - (p[i, 1] - iy);
                    near = Math.Min(near, Math.Sqrt(ox * ox + oy * oy));
                }
            d[i] = near;
        }
        return new Plane(p.Size, 1, d);
    }

    // --- ноды: (превью, нода, выход) → значение -------------------------------------------------------
    private static Func<GraphPreview, string, string, Plane> Two(Func<double, double, double> f, double a = 0, double b = 0) =>
        (g, n, _) => g.Same(n, ("A", a), ("B", b)) is var s ? s[0].Zip(s[1], f) : null!;

    private static Func<GraphPreview, string, string, Plane> One(Func<double, double> f) => (g, n, _) => g.Get(n, "X").Map(f);

    private static Plane Length(Plane a) => a.Reduce((d, at, k) => Math.Sqrt(Enumerable.Range(at, k).Sum(i => d[i] * d[i])));

    private static Plane Dots(GraphPreview g, string n, string port) => g.Get(n, port, g.Fill(0, 0, 0), 3);

    private static Plane Three(GraphPreview g, string n, Func<double, double, double, double> f, params (string, double)[] ports)
    {
        var s = g.Same(n, ports);
        var d = new double[s[0].D.Length];
        for (int i = 0; i < d.Length; i++) d[i] = f(s[0].D[i], s[1].D[i], s[2].D[i]);
        return new Plane(s[0].Size, s[0].K, d);
    }

    private static readonly Dictionary<string, Func<GraphPreview, string, string, Plane>> Nodes = new()
    {
        ["Reroute"] = (g, n, _) => g.Get(n, "In"),
        ["Comment"] = (g, _, _) => g.Fill(0),
        ["Float"] = (g, n, _) => g.Number(n, "Value", 1.0),
        ["Time"] = (g, _, _) => g.Fill(g.time),
        ["Vector2"] = (g, n, _) => g.Fill(Num(g.Field(n, "X", 0)) ?? 0, Num(g.Field(n, "Y", 0)) ?? 0),
        ["Color"] = (g, n, _) => g.Fill(Plane.Linear(Records.Text(g.Field(n, "Color", "#ffffff")))),
        ["UV"] = (g, _, _) => g.Uv,
        ["WorldPosition"] = (g, _, _) => g.Ball.Normal,
        ["WorldNormal"] = (g, _, _) => g.Ball.Normal,
        ["ViewDirection"] = (g, _, _) => g.Fill(0, 0, 1),
        ["Texture"] = (g, n, _) => g.Read(Records.Text(g.Field(n, "File", "")), g.Uv).Channels(0, 3),
        ["SampleTexture"] = (g, n, o) => g.Sample(n) is var f && o == "Alpha" ? f.Channels(3, 1) : g.Sample(n).Channels(0, 3),
        ["SampleNormal"] = (g, n, _) =>
        {
            var a = g.Sample(n, true).Channels(0, 3).Map(v => v * 2 - 1);
            var k = g.Get(n, "Strength", 1.0, 1);
            return Plane.Join(a.Channels(0, 2).Zip(k.Grown(2), (x, s) => x * s), a.Channels(2, 1));
        },
        ["Tiling"] = (g, n, _) =>
        {
            Plane Pair(string x, string y, double usual) => Plane.Join(g.Get(n, x, usual, 1), g.Get(n, y, usual, 1));
            var scroll = Pair("ScrollX", "ScrollY", 0.0);
            return g.Get(n, "UV", g.Uv, 2).Zip(Pair("X", "Y", 1.0), (a, b) => a * b).Zip(scroll, (a, s) => a + s * g.time);
        },
        ["Add"] = Two((a, b) => a + b), ["Subtract"] = Two((a, b) => a - b), ["Multiply"] = Two((a, b) => a * b, 0, 1), ["MultiplyFloat"] = Two((a, b) => a * b, 0, 1),
        ["Divide"] = Two((a, b) => a / b, 0, 1), ["Power"] = Two((a, b) => Math.Pow(Math.Max(a, 1e-5), b), 0, 1), ["Min"] = Two(Math.Min), ["Max"] = Two(Math.Max),
        ["Step"] = Two((a, b) => a >= b ? 1 : 0, 0, .5),
        ["Lerp"] = (g, n, _) =>
        {
            var s = g.Same(n, ("A", 0.0), ("B", 1.0));
            var t = g.Get(n, "T", .5, 1).Grown(s[0].K);
            var d = new double[s[0].D.Length];
            for (int i = 0; i < d.Length; i++) d[i] = s[0].D[i] + (s[1].D[i] - s[0].D[i]) * t.D[i];
            return new Plane(s[0].Size, s[0].K, d);
        },
        ["Sine"] = One(Math.Sin), ["Cosine"] = One(Math.Cos), ["Saturate"] = One(a => Math.Clamp(a, 0, 1)), ["OneMinus"] = One(a => 1 - a), ["Abs"] = One(Math.Abs),
        ["Floor"] = One(Math.Floor), ["Fraction"] = One(a => a - Math.Floor(a)), ["Negate"] = One(a => -a),
        ["Normalize"] = (g, n, _) =>
        {
            var x = g.Get(n, "X");
            var l = Length(x).Grown(x.K);
            return x.Zip(l, (a, b) => a / Math.Max(b, 1e-5));
        },
        ["Clamp"] = (g, n, _) => Three(g, n, (x, lo, hi) => Math.Min(Math.Max(x, lo), hi), ("X", 0.0), ("Min", 0.0), ("Max", 1.0)),
        ["Smoothstep"] = (g, n, _) => Three(g, n, (x, a, b) =>
        {
            double t = Math.Clamp((x - a) / (b == a ? 1e-5 : b - a), 0, 1);
            return t * t * (3 - 2 * t);
        }, ("X", 0.0), ("Min", 0.0), ("Max", 1.0)),
        ["Dot"] = (g, n, _) => Dots(g, n, "A").Zip(g.Get(n, "B", g.Fill(0, 1, 0), 3), (a, b) => a * b).Reduce((d, at, k) => d[at] + d[at + 1] + d[at + 2]),
        ["Distance"] = (g, n, _) => Length(Dots(g, n, "A").Zip(Dots(g, n, "B"), (a, b) => a - b)),
        ["Length"] = (g, n, _) => Length(Dots(g, n, "X")),
        ["Split"] = (g, n, o) => Dots(g, n, "X").Channels(Math.Max(0, "RGB".IndexOf(o, StringComparison.Ordinal)), 1),
        ["Combine"] = (g, n, o) => Plane.Join([.. (o == "RG" ? "RG" : "RGB").Select(c => g.Get(n, c.ToString(), 0.0, 1))]),
        ["Noise"] = (g, n, _) => Fractal(g.Get(n, "UV", g.Uv, 2).Zip(g.Get(n, "Scale", 10.0, 1).Grown(2), (a, b) => a * b), g.Get(n, "Detail", 1.0, 1), g.Get(n, "Roughness", .5, 1), g.Get(n, "Contrast", 1.0, 1)),
        ["Voronoi"] = (g, n, _) => Voronoi(g.Get(n, "UV", g.Uv, 2).Zip(g.Get(n, "Scale", 5.0, 1).Grown(2), (a, b) => a * b), g.Get(n, "Randomness", 1.0, 1)),
        ["Checker"] = (g, n, _) => g.Get(n, "UV", g.Uv, 2).Zip(g.Get(n, "Scale", 4.0, 1).Grown(2), (a, b) => Math.Floor(a * b))
            .Reduce((d, at, _) => ((d[at] + d[at + 1]) * .5 % 1 + 1) % 1 * 2),
        ["Fresnel"] = (g, n, _) => g.Ball.Normal.Channels(2, 1).Zip(g.Get(n, "Power", 3.0, 1), (z, p) => Math.Pow(Math.Clamp(1 - z, 0, 1), Math.Max(p, .001))),
        ["Parallax"] = (g, n, _) => g.Get(n, "UV", g.Uv, 2),
        ["Refraction"] = (g, n, _) => g.Get(n, "UV", g.Uv, 2),
        ["InstanceData"] = (g, _, o) => o == "RGB" ? g.Fill(0, 0, 0) : g.Fill(0),
        ["TerrainLayers"] = (g, _, o) => g.Fill(o == "Layer1" ? 1 : 0),
        ["SceneColor"] = (g, _, _) => g.Fill(.2, .2, .2),
        ["SceneDepth"] = (g, _, _) => g.Fill(0),
    };

    // --- шарик материала -------------------------------------------------------------------------------
    /// <summary>Шарик материала (RGBA size × size). nodes — граф его шейдера или null.</summary>
    public static byte[] Picture(SchemaRules rules, JsonObject values, string? project, PreviewTextures? textures = null, int size = 96, JsonObject? nodes = null)
    {
        var found = nodes?.Select(n => n.Key).Order(StringComparer.Ordinal).FirstOrDefault(i => Records.Text(nodes[i]!["type"]) == "Surface");
        if (found is not null) return new GraphPreview(rules, nodes!, project, textures, size, own: values["Values"] as JsonObject).Surface(found, values["Surface"] as JsonObject);
        var p = new GraphPreview(rules, [], project, textures, size);
        var look = Records.Merge(SchemaRules.DefaultsOf(rules.MaterialFields), values);
        double N(string name) => Num(look[name]) ?? 0;
        string T(string name) => Records.Text(look[name]) ?? "";
        var uv = p.Uv.Map(v => v * N("Tiling"));
        double strength = N("NormalStrength");
        var bump = T("NormalMap").Length > 0
            ? p.Read(T("NormalMap"), uv, true).Channels(0, 3).Map(v => v * 2 - 1).Zip(p.Fill(strength, strength, 1), (a, b) => a * b)
            : p.Fill(0, 0, 1);
        var paint = p.Read(T("Texture"), uv);
        var (color, alpha) = p.Ball.Lit(p.Fill(Plane.Linear(T("Color"))).Zip(paint.Channels(0, 3), (a, b) => a * b), p.Fill(N("Metallic")), p.Fill(N("Roughness")),
            p.Fill(Plane.Linear(T("Emission"))).Map(v => v * N("EmissionPower")), T("Blend") != "Opaque" ? p.Fill(N("Opacity")) : p.Fill(1), bump, T("Style"));
        (color, alpha) = Extras(look, p, uv, color, alpha);
        return Plane.ToRgba(color, alpha);
    }

    /// <summary>Шарик по значениям материала; path — файл .pgmat (от него ищется папка проекта). Шейдер кодом — шарик его цвета.</summary>
    public static byte[] MaterialBall(SchemaRules rules, JsonObject values, string path, int size = 96)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var home = parent;
        for (var p = parent; p is not null; p = Path.GetDirectoryName(p))
            if (new[] { "Shader", "Texture", "NormalMap" }.Any(k => Records.Text(values[k]) is { Length: > 0 } f && File.Exists(Path.Combine(p, f)))) { home = p; break; }
        JsonObject? nodes = null;
        var shader = Records.Text(values["Shader"]) ?? "";
        if (shader.Length > 0 && File.Exists(Path.Combine(home, shader)) && !shader.EndsWith(ShaderCodeFiles.Suffix, StringComparison.OrdinalIgnoreCase))
        {
            try { nodes = new GraphAssets(rules).LoadShader(Path.Combine(home, shader)); }
            catch (Exception e) when (e is FormatException or InvalidOperationException or System.Text.Json.JsonException) { nodes = null; }
        }
        return Picture(rules, values, home, size: size, nodes: nodes);
    }

    /// <summary>Мех и контур поверх шарика — как в игре (Fur/FurShells.cs, Materials.Contour), но на процессоре.</summary>
    private static (Plane, Plane) Extras(JsonObject look, GraphPreview p, Plane uv, Plane color, Plane alpha)
    {
        double N(string name) => Num(look[name]) ?? 0;
        var radius = p.Ball.Radius;
        if (Records.Text(look["Style"]) == "Fur" && N("FurLength") > 0)
        {
            int cells = (int)Math.Clamp(Math.Sqrt(N("FurDensity")) * 2, 12, 64), size = p.Size;
            var grid = new double[cells * cells];
            var random = new Random(7);
            for (int i = 0; i < grid.Length; i++) grid[i] = random.NextDouble();
            var tips = new double[160];
            var r2 = new Random(11);
            for (int i = 0; i < tips.Length; i++) tips[i] = r2.NextDouble();
            double length0 = Math.Clamp(N("FurLength") * 1.5, .03, .25), thickness = N("FurThickness"), shade = N("FurShade");
            var mask = Records.Text(look["FurMask"]) is { Length: > 0 } m ? p.Read(m, uv) : null;
            var c = (double[])color.D.Clone();
            var a = (double[])alpha.D.Clone();
            for (int i = 0; i < color.Points; i++)
            {
                int y = i / size, x = i % size;
                double strand = grid[y * cells / size * cells + x * cells / size];
                double length = mask is null ? length0 : length0 * mask.D[i * 4];
                double k = strand < thickness ? 1 - shade * (1 - strand) * .8 : 1 - shade * .6;
                for (int ch = 0; ch < 3; ch++) c[i * 3 + ch] *= k;
                double angle = (Math.Atan2(p.Ball.Normal.D[i * 3 + 1], p.Ball.Normal.D[i * 3]) / (2 * Math.PI) + .5) * 160;
                if (radius.D[i] > 1 - length * tips[Math.Clamp((int)angle, 0, 159)]) a[i] = 0;
            }
            (color, alpha) = (new Plane(color.Size, 3, c), new Plane(alpha.Size, 1, a));
        }
        if (N("Outline") > 0)
        {
            double width = Math.Clamp(N("Outline") * 4, .02, .2);
            var line = Plane.Linear(Records.Text(look["OutlineColor"]) ?? "#000000");
            var c = (double[])color.D.Clone();
            for (int i = 0; i < color.Points; i++)
                if (radius.D[i] > 1 - width && alpha.D[i] > 0)
                    for (int ch = 0; ch < 3; ch++) c[i * 3 + ch] = line[ch];
            color = new Plane(color.Size, 3, c);
        }
        return (color, alpha);
    }
}
