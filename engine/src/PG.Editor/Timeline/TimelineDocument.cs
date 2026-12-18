using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.Editor.Timeline;

/// <summary>
/// Открытый файл .pgtimeline для окна Timeline: дорожки, клипы, ключи, сигналы и своя отмена правок.
/// Формат файла — docs/TIMELINE.md; играет его движок (PG.Core/Timeline, PG.EditorHost/Timeline).
/// <para>
/// Отмена у Timeline своя (снимки файла целиком), а не через сцену: файл живёт отдельно от неё.
/// Каждая правка сначала зовёт <see cref="Remember"/> — это и есть один шаг Ctrl+Z.
/// </para>
/// </summary>
public sealed class TimelineDocument
{
    /// <summary>Виды дорожек — в том порядке, в каком они стоят в меню «добавить дорожку».</summary>
    public static readonly string[] Kinds =
        ["Animation", "Audio", "Text", "Tween", "Property", "Particles", "Vfx", "Activation", "Camera", "Signal", "Timeline"];

    private const int MostSteps = 200;         // сколько шагов отмены помним

    private readonly List<string> past = [];
    private readonly List<string> future = [];

    public TimelineDocument(JsonObject? data = null)
    {
        Data = data ?? new JsonObject { ["format"] = 1, ["length"] = 0.0 };       // длина 0 — «по клипам»
        if (Data["tracks"] is not JsonArray) Data["tracks"] = new JsonArray();
    }

    /// <summary>Содержимое файла.</summary>
    public JsonObject Data { get; private set; }

    /// <summary>Дорожки (менять — только после <see cref="Remember"/>).</summary>
    public JsonArray Tracks => (JsonArray)Data["tracks"]!;

    /// <summary>Дорожка по номеру.</summary>
    public JsonObject Track(int index) => (JsonObject)Tracks[index]!;

    /// <summary>Прочитать файл; не читается или испорчен — пустой Timeline.</summary>
    public static TimelineDocument Read(string path)
    {
        try
        {
            return new TimelineDocument(JsonNode.Parse(File.ReadAllText(path)) as JsonObject);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new TimelineDocument();
        }
    }

    /// <summary>Записать файл целиком и сразу: сначала рядом, потом подменой — никто не прочитает его наполовину записанным.</summary>
    public void Write(string path)
    {
        string draft = path + ".saving";
        File.WriteAllText(draft, Data.ToJsonString(Files));
        File.Move(draft, path, overwrite: true);
    }

    /// <summary>
    /// Файл поменяли снаружи окна (ручки конца Tween в «Сцене»): взять его содержимое, а прежнее оставить шагом отмены.
    /// again — это продолжение той же правки (ручку всё ещё тянут): нового шага отмены не нужно.
    /// </summary>
    public void Reload(string path, bool again)
    {
        JsonObject? fresh;
        try
        {
            fresh = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return;                                     // файл в этот миг пишут: возьмём в следующий раз
        }
        if (fresh is null || fresh.ToJsonString() == Data.ToJsonString()) return;
        if (!again) Remember();
        Data = fresh;
        if (Data["tracks"] is not JsonArray) Data["tracks"] = new JsonArray();
    }

    private static readonly JsonSerializerOptions Files = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // --- отмена --------------------------------------------------------------------------------------

    /// <summary>Запомнить, как было, перед правкой. Повторы (Ctrl+Shift+Z) после новой правки забываются.</summary>
    public void Remember()
    {
        past.Add(Data.ToJsonString());
        if (past.Count > MostSteps) past.RemoveAt(0);
        future.Clear();
    }

    /// <summary>Ctrl+Z: вернуть прошлый снимок. false — возвращать нечего.</summary>
    public bool Undo() => Swap(past, future);

    /// <summary>Ctrl+Shift+Z: снова сделать отменённое.</summary>
    public bool Redo() => Swap(future, past);

    private bool Swap(List<string> from, List<string> into)
    {
        if (from.Count == 0) return false;
        into.Add(Data.ToJsonString());
        Data = (JsonObject)JsonNode.Parse(from[^1])!;
        from.RemoveAt(from.Count - 1);
        return true;
    }

    // --- что внутри ----------------------------------------------------------------------------------

    /// <summary>Где у дорожки лежат её точки: у Property — keys, у Signal — signals, у остальных — clips.</summary>
    public static string SpotsKey(string kind) => kind switch { "Property" => "keys", "Signal" => "signals", _ => "clips" };

    /// <summary>Дорожка из клипов: у ключей и сигналов длины нет.</summary>
    public static bool HasClips(JsonObject track) => SpotsKey(KindOf(track)) == "clips";

    public static string KindOf(JsonObject track) => track["type"]?.GetValue<string>() ?? "";

    /// <summary>Клипы, ключи или сигналы дорожки — список, который можно менять.</summary>
    public static JsonArray Spots(JsonObject track)
    {
        string key = SpotsKey(KindOf(track));
        if (track[key] is not JsonArray spots) track[key] = spots = new JsonArray();
        return spots;
    }

    /// <summary>Число из записи клипа или дорожки; нет поля — otherwise.</summary>
    public static double Number(JsonNode? item, string name, double otherwise = 0) =>
        item?[name] is JsonValue value && value.TryGetValue(out double number) ? number : otherwise;

    /// <summary>Начало и конец точки: у клипа — start и start + length, у ключа и сигнала — одна секунда (time).</summary>
    public static (double Start, double End) Span(JsonNode item)
    {
        double start = item["start"] is null ? Number(item, "time") : Number(item, "start");
        return (start, start + Number(item, "length"));
    }

    /// <summary>
    /// Конец Timeline задан числом (Duration Mode: Fixed Length), а не идёт за клипами (Based On Clips).
    /// В файле это поле length: больше нуля — заданная длина, ноль — по клипам. Так же читает игра (TimelineFile).
    /// </summary>
    public bool FixedLength => Number(Data, "length") > 0;

    /// <summary>
    /// Длина Timeline, секунд. По клипам — до конца последнего клипа, ключа или сигнала (пустой — секунда).
    /// Заданная — ровно столько: клип, который выходит за неё, игра обрежет.
    /// </summary>
    public double Length => FixedLength ? Number(Data, "length") : Math.Max(1, End);

    /// <summary>Наименьшая заданная длина.</summary>
    public const double ShortestLength = .05;

    /// <summary>
    /// Поставить конец Timeline: fixedLength — задать число (seconds), иначе — по клипам. Шаг отмены запоминает тот, кто зовёт.
    /// </summary>
    public void SetLength(bool fixedLength, double seconds)
    {
        Data["length"] = fixedLength ? Rounded(Math.Max(ShortestLength, seconds)) : 0.0;
    }

    /// <summary>Где кончается последний клип, ключ или сигнал.</summary>
    public double End => Tracks.OfType<JsonObject>().SelectMany(Spots).Select(item => Span(item!).End).DefaultIfEmpty(0).Max();

    /// <summary>Округлить секунды до тысячных: так они лежат в файле.</summary>
    public static double Rounded(double seconds) => Math.Round(seconds, 3);

    /// <summary>Новый короткий номер дорожки.</summary>
    public static string NewId() => Guid.NewGuid().ToString("N")[..8];
}
