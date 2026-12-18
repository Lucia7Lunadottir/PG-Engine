using System.Text.Json.Nodes;

namespace PG.Import.Unity;

/// <summary>
/// Холсты Unity (UGUI и TextMeshPro) → наш холст. RectTransform у нас устроен так же, как у Unity: якоря, Pivot, sizeDelta.
/// Python-предшественник: core/unity/unity_ui.py.
/// </summary>
public static class UiParts
{
    public static readonly IUnityPart[] All =
    [
        new CanvasPart(), new GroupPart(), new ImagePart(), new TextPart(), new ButtonPart(), new TogglePart(), new SliderPart(),
        new LayoutPart("HorizontalLayoutGroup"), new LayoutPart("VerticalLayoutGroup"), new ElementPart(), new FitterPart(), new MaskPart(), new ScrollPart(), new LocalizePart(),
        new DropdownPart(), new ScrollbarPart(), new EventTriggerPart(), new SelectablePart(), new MenuCursorPart(), new VersionTextPart(),
    ];

    internal static readonly string[] Align = ["UpperLeft", "UpperCenter", "UpperRight", "MiddleLeft", "MiddleCenter", "MiddleRight", "LowerLeft", "LowerCenter", "LowerRight"];

    internal static double N(JsonNode? value, double fallback = 0) => UnityYaml.Number(value, fallback);

    internal static JsonArray Numbers(double[] values) => new([.. values.Select(v => (JsonNode)v)]);

    /// <summary>RectTransform Unity → наш, поле в поле.</summary>
    public static JsonObject Rect(JsonObject data)
    {
        var q = UnityYaml.Vector(data["m_LocalRotation"], "xyzw");
        double angle = q.Any(v => v != 0) ? 2 * Math.Atan2(q[2], q[3]) * 180 / Math.PI : 0;
        return new JsonObject
        {
            ["Position"] = Numbers(UnityYaml.Vector(data["m_AnchoredPosition"], "xy")), ["Size"] = Numbers(UnityYaml.Vector(data["m_SizeDelta"], "xy")),
            ["AnchorMin"] = Numbers(UnityYaml.Vector(data["m_AnchorMin"], "xy", .5)), ["AnchorMax"] = Numbers(UnityYaml.Vector(data["m_AnchorMax"], "xy", .5)),
            ["Pivot"] = Numbers(UnityYaml.Vector(data["m_Pivot"], "xy", .5)), ["Rotation"] = Math.Round(angle, 4, MidpointRounding.ToEven),
            ["Scale"] = Numbers(UnityYaml.Vector(data["m_LocalScale"], "xy", 1)),
        };
    }

    /// <summary>Объект, на котором стоит компонент с этими данными.</summary>
    internal static string Self(SceneContext ctx, JsonObject? data) => data is not null ? ctx.IdOf(UnityGraph.Ref(data["m_GameObject"])) ?? "" : "";

    /// <summary>UnityEvent (m_OnClick и др.) → наш список вызовов. Метод её скрипта — «Класс.Метод». owner — данные компонента события.</summary>
    internal static JsonArray Events(SceneContext ctx, JsonNode? value, JsonObject? owner = null, ICollection<string>? skip = null)
    {
        var calls = ((value as JsonObject)?["m_PersistentCalls"] as JsonObject)?["m_Calls"] as JsonArray ?? [];
        var result = new JsonArray();
        foreach (var call in calls.OfType<JsonObject>())
        {
            var method = UnityYaml.Text(call["m_MethodName"]);
            if (method.Length == 0) continue;
            var kind = UnityYaml.Text(call["m_TargetAssemblyTypeName"]).Split(',')[0].Split('.')[^1] is { Length: > 0 } k ? k : "Object";
            var args = call["m_Arguments"] as JsonObject ?? [];
            JsonNode? argument = (int)N(call["m_Mode"], 1) switch
            {
                2 => null,                              // ссылка на объект: у нас пока не переносится (как в Python — словарь отбрасывался)
                3 => N(args["m_IntArgument"]),
                4 => N(args["m_FloatArgument"]),
                5 => args["m_StringArgument"]?.DeepClone(),
                6 => N(args["m_BoolArgument"]) > .5,
                _ => null,
            };
            if ((int)N(call["m_Mode"], 1) == 2 && args["m_ObjectArgument"] is not JsonObject) argument = args["m_ObjectArgument"]?.DeepClone();
            var name = $"{kind}.{method}";
            if (skip?.Contains(name) == true) continue;
            var target = ctx.IdOf(UnityGraph.Ref(call["m_Target"])) ?? "";
            if (MenuCalls.ShowHide.TryGetValue(name, out var shown))
                (name, argument) = ("GameObject.SetActive", shown);
            else if (MenuCalls.Known.TryGetValue(name, out var ours))
            {
                if (name is "Menu.NewGame" or "Menu.Continue" && argument is JsonValue scene && scene.ToString() is { Length: > 0 } sceneName)
                    argument = sceneName.EndsWith(".pgscene", StringComparison.Ordinal) ? sceneName : $"Scenes/{sceneName}.pgscene";
                (target, var original) = (target.Length > 0 ? target : Self(ctx, owner), name);
                if (original == "Menu.NewGame") result.Add(new JsonObject { ["object"] = target, ["call"] = "Object.DeleteSaves", ["value"] = null });     // её NewGame стирал сохранения
                name = ours;
            }
            else if (name == "Menu.ClearSave")
                (name, target) = ("Object.DeleteSaves", target.Length > 0 ? target : Self(ctx, owner));
            result.Add(new JsonObject { ["object"] = target, ["call"] = name, ["value"] = argument });
        }
        return result;
    }
}

public sealed class CanvasPart : IUnityPart
{
    public IReadOnlyCollection<string> Kinds => ["223"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var scaler = ctx.Script("CanvasScaler");
        parts["Canvas"] = new JsonObject
        {
            ["Reference"] = scaler is not null ? UiParts.Numbers(UnityYaml.Vector(scaler["m_ReferenceResolution"], "xy", 1080)) : new JsonArray(1920.0, 1080.0),
            ["Match"] = UiParts.N(scaler?["m_MatchWidthOrHeight"], .5), ["Order"] = (int)UiParts.N(data["m_SortingOrder"]),
        };
        if (UiParts.N(data["m_RenderMode"]) == 2) ctx.Lose("Canvas в мире (World Space): пока как экранный");
    }
}

public sealed class GroupPart : IUnityPart
{
    public IReadOnlyCollection<string> Kinds => ["225"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["CanvasGroup"] = new JsonObject
    {
        ["Alpha"] = UiParts.N(data["m_Alpha"], 1), ["Interactable"] = UiParts.N(data["m_Interactable"], 1) > .5, ["BlocksClicks"] = UiParts.N(data["m_BlocksRaycasts"], 1) > .5,
    };
}

public sealed class ImagePart : IUnityPart
{
    private const string WholeSprite = "21300000";                       // картинка-спрайт целиком; иные номера — кусок атласа
    private const string BuiltIn = "0000000000000000f000000000000000";   // встроенные картинки Unity (UISprite, Background, Knob…)
    private static readonly Dictionary<string, double> Rounded = new() { ["10905"] = 4, ["10907"] = 4, ["10917"] = 3, ["10901"] = 0, ["10911"] = 9999 };
    private static readonly Dictionary<string, string> Drawn = new() { ["10913"] = "Checkmark", ["10915"] = "DropdownArrow" };
    private static readonly Dictionary<int, string> Types = new() { [0] = "Simple", [1] = "Sliced", [2] = "Sliced", [3] = "Filled" };

    public IReadOnlyCollection<string> Scripts => ["Image", "RawImage"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var (color, alpha) = UnityColors.Rgba(data["m_Color"]);
        var (fileId, guid) = UnityYaml.Link(data["m_Sprite"] is JsonObject { Count: > 0 } sprite ? sprite : data["m_Texture"]);
        var kind = Types.GetValueOrDefault((int)UiParts.N(data["m_Type"]), "Simple");
        double radius = 0;
        string picture;
        double[]? crop = null;
        if (guid == BuiltIn)
        {
            radius = Rounded.GetValueOrDefault(fileId, 0);
            picture = Drawn.TryGetValue(fileId, out var name) ? ctx.Drawn(name) : "";
            if (!Drawn.ContainsKey(fileId)) kind = "Simple";
        }
        else
        {
            bool piece = guid.Length > 0 && fileId != WholeSprite && data.ContainsKey("m_Sprite");
            crop = piece ? ctx.SpriteRect(guid, long.TryParse(fileId, out var number) ? number : 0) : null;
            if (piece && crop is null) ctx.Lose("Image: кусок атласа — пока картинка целиком");
            picture = ctx.Bring(guid);
        }
        int origin = (int)UiParts.N(data["m_FillOrigin"]);
        bool vertical = (int)UiParts.N(data["m_FillMethod"]) == 1;
        parts["Image"] = new JsonObject
        {
            ["Sprite"] = picture, ["Color"] = color, ["Alpha"] = alpha, ["Type"] = kind, ["Border"] = guid != BuiltIn ? ctx.Border(guid) : 0.0, ["BorderScale"] = Math.Max(.01, UiParts.N(data["m_PixelsPerUnitMultiplier"], 1)), ["Radius"] = radius,
            ["FillAmount"] = UiParts.N(data["m_FillAmount"], 1), ["FillFrom"] = (vertical ? new[] { "Bottom", "Top" } : ["Left", "Right"])[Math.Min(origin, 1)],
            ["PreserveAspect"] = UiParts.N(data["m_PreserveAspect"]) > .5, ["BlocksClicks"] = UiParts.N(data["m_RaycastTarget"], 1) > .5,
        };
        if (crop is not null) parts["Image"]!["SpriteRect"] = new JsonArray([.. crop.Select(v => (JsonNode)v)]);
    }
}

/// <summary>TextMeshPro и старый Text Unity.</summary>
public sealed class TextPart : IUnityPart
{
    private static readonly Dictionary<int, string> Across = new() { [1] = "Left", [2] = "Center", [4] = "Right", [8] = "Left", [16] = "Center", [32] = "Center" };
    private static readonly Dictionary<int, string> Down = new() { [256] = "Top", [512] = "Middle", [1024] = "Bottom", [2048] = "Middle", [4096] = "Middle", [8192] = "Middle" };

    public IReadOnlyCollection<string> Scripts => ["TextMeshProUGUI", "Text"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        if (data.ContainsKey("m_FontData"))                     // старый Text
        {
            var font = data["m_FontData"] as JsonObject ?? [];
            int align = (int)UiParts.N(font["m_Alignment"]);
            var (c, a) = UnityColors.Rgba(data["m_Color"]);
            parts["Text"] = new JsonObject
            {
                ["Value"] = UnityYaml.Text(data["m_Text"]), ["Font"] = ctx.Bring(UnityYaml.Link(font["m_Font"]).Guid), ["FontSize"] = UiParts.N(font["m_FontSize"], 14),
                ["Color"] = c, ["Alpha"] = a, ["Align"] = new[] { "Left", "Center", "Right" }[((align % 3) + 3) % 3], ["Vertical"] = new[] { "Top", "Middle", "Bottom" }[((align / 3 % 3) + 3) % 3],
            };
            return;
        }
        var (color, alpha) = UnityColors.Rgba(data["m_fontColor"]);
        int style = (int)UiParts.N(data["m_fontStyle"]);
        int across = (int)UiParts.N(data["m_HorizontalAlignment"], 1), down = (int)UiParts.N(data["m_VerticalAlignment"], 256);
        bool wrap = UiParts.N(data["m_TextWrappingMode"] ?? data["m_enableWordWrapping"], 1) > .5;
        parts["Text"] = new JsonObject
        {
            ["Value"] = UnityYaml.Text(data["m_text"]), ["Font"] = ctx.Font(UnityYaml.Link(data["m_fontAsset"]).Guid), ["FontSize"] = UiParts.N(data["m_fontSize"], 36),
            ["Color"] = color, ["Alpha"] = alpha, ["Align"] = Across.GetValueOrDefault(across, "Left"), ["Vertical"] = Down.GetValueOrDefault(down, "Top"),
            ["Bold"] = (style & 1) != 0, ["Italic"] = (style & 2) != 0, ["Wrap"] = wrap, ["BestFit"] = UiParts.N(data["m_enableAutoSizing"]) > .5,
            ["Spacing"] = UiParts.N(data["m_characterSpacing"]), ["LineHeight"] = 1.2 + UiParts.N(data["m_lineSpacing"]) / 100,
        };
    }
}

public sealed class ButtonPart : IUnityPart
{
    /// <summary>ButtonWithText из её пакета Menu — тот же Button (наследник), только ещё красит надпись.</summary>
    public IReadOnlyCollection<string> Scripts => ["Button", "ButtonWithText"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var colors = data["m_Colors"] as JsonObject ?? [];
        parts["Button"] = new JsonObject
        {
            ["Interactable"] = UiParts.N(data["m_Interactable"], 1) > .5, ["HoverColor"] = UnityColors.Rgba(colors["m_HighlightedColor"]).Hex,
            ["PressedColor"] = UnityColors.Rgba(colors["m_PressedColor"]).Hex, ["DisabledColor"] = UnityColors.Rgba(colors["m_DisabledColor"]).Hex,
            ["FadeTime"] = UiParts.N(colors["m_FadeDuration"], .1), ["OnClick"] = UiParts.Events(ctx, data["m_OnClick"], data),
        };
        bool animated = (int)UiParts.N(data["m_Transition"], 1) == ButtonAnimations.AnimationTransition;
        if (animated && ButtonAnimations.Read(ctx, data) is { } looks)
        {
            parts["Button"]!["Transition"] = "Animation";
            parts["ButtonLooks"] = new JsonObject { ["States"] = looks };     // не строкой: номера объектов внутри переводит копия префаба
        }
    }
}

public sealed class TogglePart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["Toggle"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["Toggle"] = new JsonObject
    {
        ["IsOn"] = UiParts.N(data["m_IsOn"], 1) > .5, ["Interactable"] = UiParts.N(data["m_Interactable"], 1) > .5,
        ["Mark"] = ctx.IdOf(UnityGraph.Ref(data["graphic"])) ?? "", ["OnChange"] = UiParts.Events(ctx, data["onValueChanged"], data),
    };
}

public sealed class SliderPart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["Slider"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["Slider"] = new JsonObject
    {
        ["Value"] = UiParts.N(data["m_Value"]), ["Min"] = UiParts.N(data["m_MinValue"]), ["Max"] = UiParts.N(data["m_MaxValue"], 1),
        ["Whole"] = UiParts.N(data["m_WholeNumbers"]) > .5, ["Interactable"] = UiParts.N(data["m_Interactable"], 1) > .5,
        ["Fill"] = ctx.IdOf(UnityGraph.Ref(data["m_FillRect"])) ?? "", ["Handle"] = ctx.IdOf(UnityGraph.Ref(data["m_HandleRect"])) ?? "",
        ["OnChange"] = UiParts.Events(ctx, data["m_OnValueChanged"], data),
    };
}

/// <summary>Ряд или столбец: поля одинаковые, имя компонента своё.</summary>
public sealed class LayoutPart(string component) : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => [component];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var pad = data["m_Padding"] as JsonObject ?? [];
        parts[component] = new JsonObject
        {
            ["Left"] = UiParts.N(pad["m_Left"]), ["Right"] = UiParts.N(pad["m_Right"]), ["Top"] = UiParts.N(pad["m_Top"]), ["Bottom"] = UiParts.N(pad["m_Bottom"]),
            ["Spacing"] = UiParts.N(data["m_Spacing"]), ["Align"] = UiParts.Align[Math.Clamp((int)UiParts.N(data["m_ChildAlignment"]), int.MinValue, 8) is var i && i < 0 ? 9 + i : i],
            ["ControlWidth"] = UiParts.N(data["m_ChildControlWidth"]) > .5, ["ControlHeight"] = UiParts.N(data["m_ChildControlHeight"]) > .5,
            ["ExpandWidth"] = UiParts.N(data["m_ChildForceExpandWidth"], 1) > .5, ["ExpandHeight"] = UiParts.N(data["m_ChildForceExpandHeight"], 1) > .5,
            ["Reverse"] = UiParts.N(data["m_ReverseArrangement"]) > .5,
        };
    }
}

public sealed class ElementPart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["LayoutElement"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["LayoutElement"] = new JsonObject
    {
        ["PreferredWidth"] = UiParts.N(data["m_PreferredWidth"], -1), ["PreferredHeight"] = UiParts.N(data["m_PreferredHeight"], -1),
        ["FlexibleWidth"] = UiParts.N(data["m_FlexibleWidth"], -1), ["FlexibleHeight"] = UiParts.N(data["m_FlexibleHeight"], -1), ["Ignore"] = UiParts.N(data["m_IgnoreLayout"]) > .5,
    };
}

public sealed class FitterPart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["ContentSizeFitter"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) =>
        parts["ContentSizeFitter"] = new JsonObject { ["Width"] = UiParts.N(data["m_HorizontalFit"]) > .5, ["Height"] = UiParts.N(data["m_VerticalFit"]) > .5 };
}

public sealed class MaskPart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["Mask", "RectMask2D"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["Mask"] = new JsonObject();
}

public sealed class ScrollPart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["ScrollRect"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["ScrollRect"] = new JsonObject
    {
        ["VerticalBar"] = ctx.IdOf(UnityGraph.Ref(data["m_VerticalScrollbar"])) ?? "", ["HorizontalBar"] = ctx.IdOf(UnityGraph.Ref(data["m_HorizontalScrollbar"])) ?? "",
    };
}

/// <summary>Её LocalizeText (пакет PG.Localization): ключ строки. Таблицы её CSV наш движок читает как есть (LOCALIZATION.md).</summary>
public sealed class LocalizePart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["LocalizeText"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var key = UnityYaml.Text(data["_key"]);
        parts["LocalizeText"] = new JsonObject { ["Key"] = key.Length > 0 ? key : UnityYaml.Text(data["m_Key"]) };
    }
}
