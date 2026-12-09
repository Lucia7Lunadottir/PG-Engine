using PG.Pages;

namespace PG.UIElements;

/// <summary>
/// Стиль элемента из кода, как <c>element.style</c> в UI Toolkit. Каждое свойство — строка CSS этого элемента:
/// главнее USS и CSS файла, как inline-стиль в Unity. Прочитать можно то, что сам поставил.
/// </summary>
public sealed class Style
{
    private readonly UiElement node;
    private readonly Dictionary<string, object> set = [];

    internal Style(UiElement node) => this.node = node;

    private T Get<T>(string css) => set.TryGetValue(css, out var v) && v is T t ? t : default!;

    private void Put(string css, object value, string text)
    {
        set[css] = value;
        node.SetStyle(css, text);
    }

    private void Length(string css, StyleLength v) => Put(css, v, v.Css);

    // --- размер и место ----------------------------------------------------------------------
    public StyleLength width { get => Get<StyleLength>("width"); set => Length("width", value); }
    public StyleLength height { get => Get<StyleLength>("height"); set => Length("height", value); }
    public StyleLength minWidth { get => Get<StyleLength>("min-width"); set => Length("min-width", value); }
    public StyleLength minHeight { get => Get<StyleLength>("min-height"); set => Length("min-height", value); }
    public StyleLength maxWidth { get => Get<StyleLength>("max-width"); set => Length("max-width", value); }
    public StyleLength maxHeight { get => Get<StyleLength>("max-height"); set => Length("max-height", value); }
    public StyleLength left { get => Get<StyleLength>("left"); set => Length("left", value); }
    public StyleLength top { get => Get<StyleLength>("top"); set => Length("top", value); }
    public StyleLength right { get => Get<StyleLength>("right"); set => Length("right", value); }
    public StyleLength bottom { get => Get<StyleLength>("bottom"); set => Length("bottom", value); }

    public StyleEnum<Position> position
    {
        get => Get<StyleEnum<Position>>("position");
        set => Put("position", value, value.value == Position.Absolute ? "absolute" : "relative");
    }

    // --- раскладка ----------------------------------------------------------------------------
    public StyleEnum<FlexDirection> flexDirection { get => Get<StyleEnum<FlexDirection>>("flex-direction"); set => Put("flex-direction", value, UssWords.Of(value.value)); }
    public StyleEnum<Wrap> flexWrap { get => Get<StyleEnum<Wrap>>("flex-wrap"); set => Put("flex-wrap", value, UssWords.Of(value.value)); }
    public StyleFloat flexGrow { get => Get<StyleFloat>("flex-grow"); set => Put("flex-grow", value, UIElements.Length.Num(value.value)); }
    public StyleFloat flexShrink { get => Get<StyleFloat>("flex-shrink"); set => Put("flex-shrink", value, UIElements.Length.Num(value.value)); }
    public StyleLength flexBasis { get => Get<StyleLength>("flex-basis"); set => Length("flex-basis", value); }
    public StyleEnum<Justify> justifyContent { get => Get<StyleEnum<Justify>>("justify-content"); set => Put("justify-content", value, UssWords.Of(value.value)); }
    public StyleEnum<Align> alignItems { get => Get<StyleEnum<Align>>("align-items"); set => Put("align-items", value, UssWords.Of(value.value)); }
    public StyleEnum<Align> alignSelf { get => Get<StyleEnum<Align>>("align-self"); set => Put("align-self", value, UssWords.Of(value.value)); }

    public StyleLength marginLeft { get => Get<StyleLength>("margin-left"); set => Length("margin-left", value); }
    public StyleLength marginTop { get => Get<StyleLength>("margin-top"); set => Length("margin-top", value); }
    public StyleLength marginRight { get => Get<StyleLength>("margin-right"); set => Length("margin-right", value); }
    public StyleLength marginBottom { get => Get<StyleLength>("margin-bottom"); set => Length("margin-bottom", value); }
    public StyleLength paddingLeft { get => Get<StyleLength>("padding-left"); set => Length("padding-left", value); }
    public StyleLength paddingTop { get => Get<StyleLength>("padding-top"); set => Length("padding-top", value); }
    public StyleLength paddingRight { get => Get<StyleLength>("padding-right"); set => Length("padding-right", value); }
    public StyleLength paddingBottom { get => Get<StyleLength>("padding-bottom"); set => Length("padding-bottom", value); }

    // --- вид -----------------------------------------------------------------------------------
    public StyleColor backgroundColor { get => Get<StyleColor>("background-color"); set => Put("background-color", value, value.Css); }
    public StyleColor color { get => Get<StyleColor>("color"); set => Put("color", value, value.Css); }
    public StyleFloat opacity { get => Get<StyleFloat>("opacity"); set => Put("opacity", value, UIElements.Length.Num(value.value)); }

    /// <summary>Картинка фоном: путь к файлу в проекте.</summary>
    public string backgroundImage { get => Get<string>("background-image") ?? ""; set => Put("background-image", value, value.Length == 0 ? "none" : $"url(\"{value}\")"); }

    public StyleFloat borderLeftWidth { get => Get<StyleFloat>("border-left-width"); set => Put("border-left-width", value, UIElements.Length.Num(value.value) + "px"); }
    public StyleFloat borderTopWidth { get => Get<StyleFloat>("border-top-width"); set => Put("border-top-width", value, UIElements.Length.Num(value.value) + "px"); }
    public StyleFloat borderRightWidth { get => Get<StyleFloat>("border-right-width"); set => Put("border-right-width", value, UIElements.Length.Num(value.value) + "px"); }
    public StyleFloat borderBottomWidth { get => Get<StyleFloat>("border-bottom-width"); set => Put("border-bottom-width", value, UIElements.Length.Num(value.value) + "px"); }
    public StyleColor borderLeftColor { get => Get<StyleColor>("border-left-color"); set => Put("border-left-color", value, value.Css); }
    public StyleColor borderTopColor { get => Get<StyleColor>("border-top-color"); set => Put("border-top-color", value, value.Css); }
    public StyleColor borderRightColor { get => Get<StyleColor>("border-right-color"); set => Put("border-right-color", value, value.Css); }
    public StyleColor borderBottomColor { get => Get<StyleColor>("border-bottom-color"); set => Put("border-bottom-color", value, value.Css); }
    public StyleLength borderTopLeftRadius { get => Get<StyleLength>("border-top-left-radius"); set => Length("border-top-left-radius", value); }
    public StyleLength borderTopRightRadius { get => Get<StyleLength>("border-top-right-radius"); set => Length("border-top-right-radius", value); }
    public StyleLength borderBottomLeftRadius { get => Get<StyleLength>("border-bottom-left-radius"); set => Length("border-bottom-left-radius", value); }
    public StyleLength borderBottomRightRadius { get => Get<StyleLength>("border-bottom-right-radius"); set => Length("border-bottom-right-radius", value); }

    public StyleEnum<DisplayStyle> display { get => Get<StyleEnum<DisplayStyle>>("display"); set => Put("display", value, value.value == DisplayStyle.None ? "none" : "flex"); }
    public StyleEnum<Visibility> visibility { get => Get<StyleEnum<Visibility>>("visibility"); set => Put("visibility", value, value.value == Visibility.Hidden ? "hidden" : "visible"); }
    public StyleEnum<Overflow> overflow { get => Get<StyleEnum<Overflow>>("overflow"); set => Put("overflow", value, value.value == Overflow.Hidden ? "hidden" : "visible"); }

    // --- текст ---------------------------------------------------------------------------------
    public StyleLength fontSize { get => Get<StyleLength>("font-size"); set => Length("font-size", value); }
    public StyleLength letterSpacing { get => Get<StyleLength>("letter-spacing"); set => Length("letter-spacing", value); }
    public StyleEnum<WhiteSpace> whiteSpace { get => Get<StyleEnum<WhiteSpace>>("white-space"); set => Put("white-space", value, value.value == WhiteSpace.NoWrap ? "nowrap" : "normal"); }

    public StyleEnum<FontStyle> unityFontStyleAndWeight
    {
        get => Get<StyleEnum<FontStyle>>("-unity-font-style");
        set
        {
            set["-unity-font-style"] = value;
            node.SetStyle("font-weight", value.value is FontStyle.Bold or FontStyle.BoldAndItalic ? "bold" : "normal");
            node.SetStyle("font-style", value.value is FontStyle.Italic or FontStyle.BoldAndItalic ? "italic" : "normal");
        }
    }

    public StyleEnum<TextAnchor> unityTextAlign
    {
        get => Get<StyleEnum<TextAnchor>>("-unity-text-align");
        set
        {
            set["-unity-text-align"] = value;
            int n = (int)value.value;
            node.SetStyle("text-align", (n % 3) switch { 0 => "left", 1 => "center", _ => "right" });
            // по вертикали — как flex: так художник страницы понимает «посередине»
            node.SetStyle("display", "flex");
            node.SetStyle("flex-direction", "column");
            node.SetStyle("justify-content", (n / 3) switch { 0 => "flex-start", 1 => "center", _ => "flex-end" });
        }
    }

    /// <summary>Любое свойство CSS, которого нет выше: <c>style.Set("box-shadow", "0 4px 8px #0008")</c>.</summary>
    public void Set(string property, string value)
    {
        set[property] = value;
        node.SetStyle(property, value);
    }
}
