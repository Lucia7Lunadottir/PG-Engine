using System.Text.Json.Nodes;

namespace PG.Editor.Timeline;

/// <summary>С какими значениями появляется новый клип, ключ или сигнал — по виду дорожки. Смысл полей — docs/TIMELINE.md.</summary>
public static class ClipDefaults
{
    /// <summary>Длина нового клипа, секунд.</summary>
    public const double Length = 2;

    /// <summary>Кривая перехода «без своей»: плавная движка (TimelineMath.AutoCurve).</summary>
    public const string AutoCurve = PG.Core.Timeline.TimelineMath.AutoCurve;

    public static JsonObject New(string kind, double time) => kind switch
    {
        "Property" => new JsonObject { ["time"] = time, ["value"] = new JsonArray(0.0, 0.0, 0.0), ["ease"] = "Smooth" },
        "Signal" => new JsonObject { ["time"] = time, ["method"] = "", ["argument"] = "" },
        "Animation" => Blended(Clip(time, ("clip", ""), ("offset", 0.0), ("speed", 1.0), ("loop", true))),
        "Audio" => Blended(Clip(time, ("sound", ""), ("volume", 1.0), ("offset", 0.0), ("group", "Effects"), ("spatial", false))),
        "Text" => Blended(Clip(time, ("speaker", ""), ("text", ""))),
        "Tween" => Tween(time),
        "Particles" => Clip(time, ("burst", 0)),
        "Vfx" => Clip(time, ("event", "")),
        "Timeline" => Clip(time, ("timeline", ""), ("offset", 0.0)),
        _ => Clip(time),
    };

    private static JsonObject Clip(double time, params (string Name, JsonNode? Value)[] fields)
    {
        var clip = new JsonObject { ["start"] = time, ["length"] = Length };
        foreach (var (name, value) in fields) clip[name] = value;
        return clip;
    }

    /// <summary>Клип с плавным появлением и уходом: сначала их нет, кривые — плавные.</summary>
    private static JsonObject Blended(JsonObject clip)
    {
        clip["blendIn"] = 0.0;
        clip["blendInCurve"] = AutoCurve;
        clip["blendOut"] = 0.0;
        clip["blendOutCurve"] = AutoCurve;
        return clip;
    }

    /// <summary>Tween: по умолчанию — на метр вверх.</summary>
    private static JsonObject Tween(double time)
    {
        var clip = Clip(time, ("ease", "InOutQuad"), ("relative", false));
        clip["to"] = new JsonObject { ["position"] = new JsonArray(0.0, 1.0, 0.0) };
        return clip;
    }
}
