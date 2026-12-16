using System.Globalization;
using System.Text.Json;
using PG.Editor.Inspector;

namespace PG.Editor.Profiling;

/// <summary>Отчёт идущей игры: времена последних кадров, на что ушёл кадр, память. Присылает движок, раз в полсекунды.</summary>
/// <param name="Frames">Сколько длился каждый кадр, мс.</param>
/// <param name="Parts">Часть кадра → (в среднем, худший), мс. «gpu/…» — видеокарта; «gpu/opaque/Pine» — модель внутри части.</param>
/// <param name="Raw">Отчёт целиком, как прислал движок: память, мусор, вызовы отрисовки.</param>
public sealed record ProfileReport(double[] Frames, Dictionary<string, (double Average, double Worst)> Parts, JsonElement Raw)
{
    public static ProfileReport Read(JsonElement r)
    {
        var parts = r.GetProperty("parts").EnumerateObject().ToDictionary(p => p.Name, p => (p.Value[0].GetDouble(), p.Value[1].GetDouble()));
        return new ProfileReport([.. r.GetProperty("frames").EnumerateArray().Select(f => f.GetDouble())], parts, r.Clone());
    }

    private double Number(string name) => Raw.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    private const double Megabyte = 1 << 20;

    private static string Fixed(double value, int digits) => value.ToString("F" + digits, CultureInfo.InvariantCulture);

    /// <summary>Первая строка: длина кадра, кадров в секунду, худший кадр; вторая — во что упирается кадр.</summary>
    public string Head()
    {
        double average = Frames.Average();
        string head = EditorWords.Format("profiler.head", Fixed(average, 1), Fixed(1000 / Math.Max(average, .01), 0), Fixed(Frames.Max(), 1));
        if (ProfileMath.Verdict(Parts) is not { } found) return head;
        return head + "\n" + EditorWords.Format("profiler.bound", Fixed(found.Gpu, 1), Fixed(found.Cpu, 1), EditorWords.Of($"profiler.bound_{found.Side}"));
    }

    /// <summary>Память, мусор, видеопамять, вызовы отрисовки — и «кто сорит», если движок это прислал.</summary>
    public string Memory()
    {
        string collections = Raw.TryGetProperty("collections", out var c) ? string.Join(" / ", c.EnumerateArray().Select(n => n.ToString())) : "";
        string triangles = ((long)Number("triangles")).ToString("N0", CultureInfo.InvariantCulture).Replace(",", " ");
        string text = EditorWords.Format("profiler.memory", Fixed(Number("memory") / Megabyte, 0), Fixed(Number("heap") / Megabyte, 0),
            Fixed(Number("garbage") / 1024, 1), collections, Fixed((Number("buffers") + Number("textures")) / Megabyte, 0),
            (long)Number("draws"), triangles, (long)Number("objects"));
        if (Raw.TryGetProperty("light", out var light))         // чего в спокойной игре быть не должно (её 16.12: «смотри на формулы»)
            text += "\n" + EditorWords.Format("profiler.churn", light.GetProperty("remakes").GetInt32(), light.GetProperty("portions").GetInt32(),
                EditorWords.Of(light.GetProperty("remaking").GetBoolean() ? "profiler.yes" : "profiler.no"), (long)Number("render_objects"), (long)Number("land_rebuilds"))
                + (Raw.TryGetProperty("views", out var views) && views.GetString() is { Length: > 0 } v ? " · " + v : "");
        if (!Raw.TryGetProperty("garbage_types", out var types) || types.GetArrayLength() == 0) return text;
        var names = types.EnumerateArray().Take(5).Select(t => $"{t[0].GetString()} {t[1]}");
        return text + "\n" + EditorWords.Format("profiler.garbage_types", string.Join(", ", names));
    }
}

/// <summary>Что профайлер считает сам: во что упирается кадр, строка «остальное», подписи частей.</summary>
public static class ProfileMath
{
    /// <summary>60 и 30 кадров в секунду, мс на кадр.</summary>
    public const double Good = 1000.0 / 60;
    public const double Bad = 1000.0 / 30;

    public const string Gpu = "gpu/";
    public const string GpuTotal = "gpu/total";
    public const string Rest = "gpu/rest";

    /// <summary>Процессор ждёт видеокарту и отдаёт кадр: это не его работа.</summary>
    public const string Wait = "gpu";

    private static readonly string[] Known = ["input", "objects", "physics", "navigation", "animation", "placing", "cameras", "sound", "culling", "draw", "gpu"];

    /// <summary>Слова, которые нужны профайлеру всегда; подписи частей видеокарты спрашиваются, когда встретятся.</summary>
    public static IEnumerable<string> Words => ["profiler.freeze", "profiler.churn", "profiler.yes", "profiler.no", "profiler.part", "profiler.average", "profiler.worst", "profiler.start", "profiler.head",
        "profiler.memory", "profiler.bound", "profiler.bound_gpu", "profiler.bound_cpu", "profiler.bound_both", "profiler.on_gpu", "profiler.garbage_types",
        "profiler.model_land", "profiler.model_other", "profiler.gpu_rest", .. Known.Select(k => $"profiler.{k}")];

    /// <summary>(видеокарта, процессор, во что упирается кадр: gpu, cpu или both) в мс; null — замеров видеокарты ещё нет.</summary>
    public static (double Gpu, double Cpu, string Side)? Verdict(IReadOnlyDictionary<string, (double Average, double Worst)> parts)
    {
        if (!parts.TryGetValue(GpuTotal, out var total)) return null;
        // процессор — сумма своих частей. Не считать: видеокарту, ожидание её, весь кадр (frame/…: он и так сумма всего)
        // и строки внутри «Рисования» (draw/…: они уже в нём) — иначе выходило 2386 мс при кадре в 90 (её 16.12)
        double cpu = parts.Where(p => !p.Key.StartsWith(Gpu, StringComparison.Ordinal) && p.Key != Wait
            && !p.Key.StartsWith("frame/", StringComparison.Ordinal) && !p.Key.StartsWith("draw/", StringComparison.Ordinal)).Sum(p => p.Value.Average);
        string side = total.Average > cpu * 1.1 ? "gpu" : cpu > total.Average * 1.1 ? "cpu" : "both";
        return (total.Average, cpu, side);
    }

    /// <summary>Видеокарта целиком минус названные части — строкой «остальное»: список сходится с заголовком.</summary>
    public static Dictionary<string, (double Average, double Worst)> WithRest(IReadOnlyDictionary<string, (double Average, double Worst)> parts)
    {
        var all = parts.ToDictionary(p => p.Key, p => p.Value);
        if (!parts.TryGetValue(GpuTotal, out var total)) return all;
        double named = parts.Where(p => p.Key.StartsWith(Gpu, StringComparison.Ordinal) && Depth(p.Key) == 1 && p.Key != GpuTotal).Sum(p => p.Value.Average);
        double rest = total.Average - named;
        if (rest > .05) all[Rest] = (rest, rest);
        return all;
    }

    /// <summary>Сколько «/» в имени: 0 — часть процессора, 1 — часть видеокарты, 2 — модель внутри части.</summary>
    public static int Depth(string name) => name.Count(c => c == '/');

    /// <summary>Как часть называется в списке.</summary>
    public static string Title(string name)
    {
        if (name.StartsWith("draw/", StringComparison.Ordinal)) return name["draw/".Length..];
        if (Depth(name) > 1)
        {
            string own = name[(name.LastIndexOf('/') + 1)..];
            return own is "land" or "other" ? EditorWords.Of($"profiler.model_{own}") : own;
        }
        if (name.StartsWith(Gpu, StringComparison.Ordinal)) return EditorWords.Format("profiler.on_gpu", EditorWords.Of($"profiler.gpu_{name[Gpu.Length..]}"));
        return Known.Contains(name) ? EditorWords.Of($"profiler.{name}") : name;
    }
}
