using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Core.Timeline;
using PG.Editor.Inspector;

namespace PG.Editor.Timeline;

/// <summary>
/// Какие поля у клипа, ключа, сигнала и дорожки показывают «Свойства» окна Timeline — по виду дорожки.
/// Поле описано так же, как поле компонента (<see cref="SchemaField"/>), поэтому рисуют его те же строители полей,
/// что в «Свойствах» объекта. Смысл полей — docs/TIMELINE.md.
/// </summary>
public static class ClipFields
{
    /// <summary>Кривые движения (Tween, ключи): имена из движка.</summary>
    private static readonly string[] Eases = Easing.Names;

    /// <summary>Кривые перехода клипа: Auto — плавная движка, остальные — по имени.</summary>
    private static readonly string[] Curves = [TimelineMath.AutoCurve, .. Easing.Names];

    private static readonly string[] Sounds = ["wav", "mp3", "ogg", "flac"];

    /// <summary>Описание одного поля: имя, вид, значение по умолчанию и что ещё нужно (пределы, варианты, «показывать, когда»).</summary>
    private static SchemaField F(string name, string kind, JsonNode? usual, Action<JsonObject>? more = null)
    {
        var about = new JsonObject { ["name"] = name, ["kind"] = kind, ["default"] = usual };
        more?.Invoke(about);
        return Schema.Parse(JsonSerializer.SerializeToElement(about));
    }

    private static Action<JsonObject> Range(double min, double max) => about =>
    {
        about["min"] = min;
        about["max"] = max;
    };

    private static Action<JsonObject> Options(string[] names) => about => about["options"] = new JsonArray([.. names.Select(n => (JsonNode?)n)]);

    /// <summary>Показывать поле, только пока галочка other стоит.</summary>
    private static Action<JsonObject> When(string other) => about => about["when"] = new JsonObject { [other] = new JsonArray(true) };

    private static JsonArray Vec(double x, double y, double z) => new(x, y, z);

    private static readonly SchemaField[] Times = [F("start", "float", 0.0, Range(0, 1e5)), F("length", "float", 2.0, Range(.01, 1e5))];

    private static readonly SchemaField[] Blend =
    [
        F("blendIn", "float", 0.0, Range(0, 60)),
        F("blendInCurve", "enum", TimelineMath.AutoCurve, Options(Curves)),
        F("blendOut", "float", 0.0, Range(0, 60)),
        F("blendOutCurve", "enum", TimelineMath.AutoCurve, Options(Curves)),
    ];

    /// <summary>Поля клипа, ключа или сигнала дорожки вида kind.</summary>
    public static IReadOnlyList<SchemaField> Of(string kind) => kind switch
    {
        "Property" =>
        [
            F("time", "float", 0.0, Range(0, 1e5)),
            F("value", "vec3", Vec(0, 0, 0)),
            F("ease", "enum", "Smooth", Options(["Smooth", .. Eases])),
        ],
        "Signal" =>
        [
            F("time", "float", 0.0, Range(0, 1e5)),
            F("target", "entity", ""),
            F("method", "str", ""),
            F("argument", "str", ""),
        ],
        "Animation" =>
        [
            .. Times,
            F("clip", "clip", ""),
            F("offset", "float", 0.0, Range(0, 1e4)),
            F("speed", "float", 1.0, Range(-10, 10)),
            F("loop", "bool", true),
            .. Blend,
        ],
        "Audio" =>
        [
            .. Times,
            F("sound", "sound", "", Options(Sounds)),
            F("volume", "float", 1.0, Range(0, 4)),
            F("offset", "float", 0.0, Range(0, 1e4)),
            F("group", "audio_group", "Effects"),
            F("spatial", "bool", false),
            .. Blend,
        ],
        "Text" => [.. Times, F("speaker", "str", ""), F("text", "str", ""), .. Blend],
        "Tween" =>
        [
            .. Times,
            F("ease", "enum", "InOutQuad", Options(Eases)),
            F("move", "bool", true),
            F("position", "vec3", Vec(0, 1, 0), When("move")),
            F("turn", "bool", false),
            F("rotation", "vec3", Vec(0, 0, 0), When("turn")),
            F("resize", "bool", false),
            F("scale", "vec3", Vec(1, 1, 1), When("resize")),
            F("relative", "bool", false),
            F("toObject", "entity", ""),
        ],
        "Particles" => [.. Times, F("burst", "int", 0, Range(0, 100000))],
        "Vfx" => [.. Times, F("event", "str", "")],
        "Timeline" => [.. Times, F("timeline", "file", "", Options(["pgtimeline"])), F("offset", "float", 0.0, Range(0, 1e4))],
        _ => Times,
    };

    /// <summary>Поля самой дорожки: имя, объект (у сигналов его нет), свои поля вида, «выключена».</summary>
    public static IReadOnlyList<SchemaField> OfTrack(string kind)
    {
        var fields = new List<SchemaField> { F("name", "str", kind) };
        if (kind != "Signal") fields.Add(F("target", "entity", ""));
        if (kind == "Text") fields.Add(F("element", "str", ""));
        if (kind == "Property") fields.Add(F("field", "str", "Light.Intensity"));
        if (kind == "Animation")
        {
            // Override — поверх другой анимации: кости маски и всё, что ниже них
            fields.Add(F("override", "bool", false));
            fields.Add(F("mask", "bones", "", When("override")));
            fields.Add(F("weight", "float", 1.0, about =>
            {
                Range(0, 1)(about);
                about["slider"] = true;
                When("override")(about);
            }));
        }
        fields.Add(F("muted", "bool", false));
        return fields;
    }

    // --- у Tween «куда» лежит внутри to, а галочки move, turn, resize — есть ли там место, поворот, размер ---

    private static readonly Dictionary<string, string> TweenParts = new() { ["move"] = "position", ["turn"] = "rotation", ["resize"] = "scale" };

    /// <summary>Значение поля так, как его показывают «Свойства»; нет в записи — null (поле покажет своё значение по умолчанию).</summary>
    public static JsonNode? Get(JsonNode item, string name)
    {
        if (TweenParts.TryGetValue(name, out var part)) return item["to"]?[part] is not null;
        if (TweenParts.ContainsValue(name)) return item["to"]?[name];
        return item[name];
    }

    /// <summary>Записать поле так, как его правят «Свойства». У Tween галочки добавляют или убирают «куда».</summary>
    public static void Put(JsonNode item, string name, JsonNode? value, IReadOnlyList<SchemaField> fields)
    {
        if (TweenParts.TryGetValue(name, out var part))
        {
            if (item["to"] is not JsonObject to) item["to"] = to = new JsonObject();
            bool on = value?.GetValue<bool>() == true;
            if (!on) to.Remove(part);
            else to[part] = JsonNode.Parse(fields.First(f => f.Name == part).Default.GetRawText());
            return;
        }
        if (TweenParts.ContainsValue(name))
        {
            if (item["to"] is not JsonObject to) item["to"] = to = new JsonObject();
            to[name] = value;
            return;
        }
        bool empty = value is null || value.ToString().Length == 0;
        if (name is "toObject" or "target" && empty) item.AsObject().Remove(name);      // нет объекта — нет и поля
        else item[name] = value;
    }
}
