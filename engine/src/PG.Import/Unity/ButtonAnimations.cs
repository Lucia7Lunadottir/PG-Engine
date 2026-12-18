using System.Globalization;
using System.Text.Json.Nodes;

namespace PG.Import.Unity;

/// <summary>
/// Кнопка с Transition = Animation: вид на каждое состояние задаёт её Animator (как «Menu Button.controller» в её меню:
/// фон синеет, появляется значок, текст отъезжает). Из клипа берётся то, что он ставит в начале, — этого хватает
/// кнопкам: цвет картинки, включён ли ребёнок, место и ширина ребёнка. У нас это компонент ButtonLooks.
/// </summary>
internal static class ButtonAnimations
{
    public const int AnimationTransition = 3;

    /// <summary>Состояние Unity → наше (Highlighted — под мышью).</summary>
    private static readonly Dictionary<string, string> States = new()
    {
        ["Normal"] = "normal", ["Highlighted"] = "hover", ["Selected"] = "selected", ["Pressed"] = "pressed", ["Disabled"] = "disabled",
    };

    private const string AnimatorKind = "95", StateKind = "1102", ClipKind = "74", TransitionKind = "1101";

    /// <summary>Кнопка с Transition = Animation: вид по состояниям (ButtonLooks) и время перехода аниматора.</summary>
    public static void Apply(SceneContext ctx, JsonObject button, JsonObject parts)
    {
        bool animated = (int)UiParts.N(button["m_Transition"], 1) == AnimationTransition;
        if (!animated || Read(ctx, button) is not { } looks) return;
        parts["Button"]!["Transition"] = "Animation";
        if (Duration(ctx) is { } seconds) parts["Button"]!["FadeTime"] = seconds;      // переход аниматора, а не ColorTint
        parts["ButtonLooks"] = new JsonObject { ["States"] = looks };                   // не строкой: номера объектов внутри переводит копия префаба
    }

    /// <summary>Сколько секунд аниматор кнопки переходит между состояниями (m_TransitionDuration); null — не узнать.</summary>
    public static double? Duration(SceneContext ctx)
    {
        if (ctx.Sibling(AnimatorKind) is not { } animator) return null;
        var controllerGuid = UnityYaml.Text((animator["m_Controller"] as JsonObject)?["guid"]);
        if (controllerGuid.Length == 0 || ctx.Bringer.Files.Find(controllerGuid) is not { } controller || !File.Exists(controller)) return null;
        var durations = UnityYaml.Documents(File.ReadAllText(controller)).Values.Where(d => d.Kind == TransitionKind)
            .Select(d => UnityYaml.Number((d.Body as JsonObject)?["m_TransitionDuration"])).Where(v => v > 0).ToList();
        return durations.Count > 0 ? durations.Max() : null;
    }

    /// <summary>{"selected": [{"object": id, "property": "Color" | "Alpha" | "Active" | "X" | "Width", "value": …}], …}; null — нечего брать.</summary>
    public static JsonObject? Read(SceneContext ctx, JsonObject button)
    {
        if (ctx.Sibling(AnimatorKind) is not { } animator) return null;
        var controllerGuid = UnityYaml.Text((animator["m_Controller"] as JsonObject)?["guid"]);
        if (controllerGuid.Length == 0 || ctx.Bringer.Files.Find(controllerGuid) is not { } controller || !File.Exists(controller)) return null;
        long owner = UnityGraph.Ref(button["m_GameObject"]);
        var documents = UnityYaml.Documents(File.ReadAllText(controller));
        var looks = new JsonObject();
        foreach (var state in documents.Values.Where(d => d.Kind == StateKind))
        {
            if (!States.TryGetValue(UnityYaml.Text(state.Body["m_Name"]), out var ours)) continue;
            var motion = UnityGraph.Ref(state.Body["m_Motion"]).ToString(CultureInfo.InvariantCulture);
            if (!documents.TryGetValue(motion, out var clip) || clip.Kind != ClipKind) continue;
            looks[ours] = Changes(ctx, owner, clip.Body as JsonObject ?? []);
        }
        return looks.Count > 0 ? looks : null;
    }

    /// <summary>Что клип ставит в начале: по одной правке на объект и свойство.</summary>
    private static JsonArray Changes(SceneContext ctx, long owner, JsonObject clip)
    {
        var color = new Dictionary<string, double[]>();
        var result = new JsonArray();
        foreach (var curve in (clip["m_FloatCurves"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var path = UnityYaml.Text(curve["path"]);
            var attribute = UnityYaml.Text(curve["attribute"]);
            var keys = (curve["curve"] as JsonObject)?["m_Curve"] as JsonArray ?? [];
            if (keys.FirstOrDefault() is not JsonObject first) continue;
            double value = UnityYaml.Number(first["value"]);
            if (ctx.ChildAt(owner, path) is not { } target) continue;
            switch (attribute)
            {
                case "m_IsActive":
                    result.Add(Change(target, "Active", value > .5));
                    break;
                case "m_AnchoredPosition.x":
                    result.Add(Change(target, "X", value));
                    break;
                case "m_SizeDelta.x":
                    result.Add(Change(target, "Width", value));
                    break;
                case "m_Color.r" or "m_Color.g" or "m_Color.b" or "m_Color.a":
                    var channels = color.TryGetValue(target, out var known) ? known : color[target] = [double.NaN, double.NaN, double.NaN, double.NaN];
                    channels["rgba".IndexOf(attribute[^1])] = value;
                    break;
            }
        }
        foreach (var (target, channels) in color)
        {
            if (!double.IsNaN(channels[0]) && !double.IsNaN(channels[1]) && !double.IsNaN(channels[2]))
                result.Add(Change(target, "Color", Hex(channels[0], channels[1], channels[2])));
            if (!double.IsNaN(channels[3])) result.Add(Change(target, "Alpha", channels[3]));
        }
        return result;
    }

    /// <summary>Цвет 0…1 → «#rrggbb».</summary>
    private static string Hex(double red, double green, double blue)
    {
        static int Byte(double channel) => (int)Math.Round(Math.Clamp(channel, 0, 1) * 255);
        return $"#{Byte(red):x2}{Byte(green):x2}{Byte(blue):x2}";
    }

    private static JsonObject Change(string target, string property, JsonNode? value) =>
        new() { ["object"] = target, ["property"] = property, ["value"] = value };
}
