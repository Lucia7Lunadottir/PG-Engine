using System.Globalization;
using System.Xml.Linq;
using PG.Pages;

namespace PG.UIElements;

/// <summary>
/// UXML Unity -> страница. Элементы собираются теми же классами, что и из C# (Button, Toggle, Slider…), поэтому найти их
/// можно так же: <c>root.Q&lt;Button&gt;("play")</c>. Стили — из &lt;Style src&gt; (USS) и атрибута style.
/// Шаблоны: &lt;Template name src&gt; и &lt;Instance template&gt;.
/// </summary>
public sealed class UxmlReader
{
    private const int Deepest = 16;                 // шаблон в шаблоне: дальше — по кругу

    private readonly Func<string, string?> file;
    private readonly CssSheet sheet = new();
    private readonly List<string> lost;

    private UxmlReader(Func<string, string?> file, List<string> lost) => (this.file, this.lost) = (file, lost);

    /// <summary>file — прочитать файл проекта (USS, другой UXML) по пути от папки проекта. lost — что не понято.</summary>
    public static UiPage Read(string uxml, Func<string, string?> file, List<string>? lost = null)
    {
        var reader = new UxmlReader(file, lost ?? []);
        var root = VisualElement.Of(new UiElement("body"));
        reader.Fill(root, Parse(uxml), [], 0);
        UiPseudo.Add(root.Node, reader.sheet.Rules);
        return new UiPage(root.Node, reader.sheet.Rules) { Fonts = reader.sheet.Fonts, Animations = reader.sheet.Animations };
    }

    private static XElement Parse(string uxml)
    {
        try
        {
            return XDocument.Parse(uxml).Root ?? new XElement("UXML");
        }
        catch (System.Xml.XmlException)
        {
            return new XElement("UXML");
        }
    }

    private void Fill(VisualElement into, XElement xml, Dictionary<string, string> templates, int depth)
    {
        foreach (var child in xml.Elements())
        {
            string kind = child.Name.LocalName;
            switch (kind)
            {
                case "Style":
                    if (Attr(child, "src") is { Length: > 0 } src && file(UssReader.Clean(src)) is { } uss)
                        UssReader.Read(uss, sheet);
                    continue;
                case "Template":
                    if (Attr(child, "name") is { Length: > 0 } name)
                        templates[name] = UssReader.Clean(Attr(child, "src"));
                    continue;
                case "Instance":
                    Instance(into, child, templates, depth);
                    continue;
            }
            var element = Make(kind, child);
            Common(element, child);
            into.Add(element);
            Fill(element, child, templates, depth);
        }
    }

    private void Instance(VisualElement into, XElement xml, Dictionary<string, string> templates, int depth)
    {
        var holder = new VisualElement();
        holder.AddToClassList("unity-template-container");
        Common(holder, xml);
        into.Add(holder);
        if (depth < Deepest && templates.TryGetValue(Attr(xml, "template"), out var path) && file(path) is { } inner)
            Fill(holder, Parse(inner), new Dictionary<string, string>(templates), depth + 1);
        else lost.Add($"шаблон {Attr(xml, "template")}");
    }

    /// <summary>Элемент по имени тега, как его создала бы Unity.</summary>
    private VisualElement Make(string kind, XElement x) => kind switch
    {
        "Label" => new Label(Attr(x, "text")),
        "Button" => new Button { text = Attr(x, "text") },
        "Toggle" => new Toggle(Attr(x, "label")) { value = Attr(x, "value") == "true" },
        "Slider" => new Slider(Attr(x, "label"), Number(x, "low-value", 0), Number(x, "high-value", 10)) { value = Number(x, "value", Number(x, "low-value", 0)) },
        "SliderInt" => new SliderInt(Attr(x, "label"), (int)Number(x, "low-value", 0), (int)Number(x, "high-value", 10)) { value = (int)Number(x, "value", Number(x, "low-value", 0)) },
        "TextField" => new TextField(Attr(x, "label")) { value = Attr(x, "value"), isPasswordField = Attr(x, "password") == "true" },
        "DropdownField" => new DropdownField(Attr(x, "label"), [.. Attr(x, "choices").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)], (int)Number(x, "index", 0)),
        "ProgressBar" => new ProgressBar { lowValue = Number(x, "low-value", 0), highValue = Number(x, "high-value", 100), value = Number(x, "value", 0), title = Attr(x, "title") },
        "Image" => new Image(),
        "ScrollView" => new ScrollView(),
        "Foldout" => new Foldout { text = Attr(x, "text"), value = Attr(x, "value") != "false" },
        "HelpBox" => new HelpBox(Attr(x, "text"), HelpBoxMessageType.Info),
        "VisualElement" or "GroupBox" or "TemplateContainer" => new VisualElement(),
        _ => Unknown(kind),
    };

    private VisualElement Unknown(string kind)
    {
        lost.Add(kind);
        return new VisualElement();
    }

    /// <summary>Что есть у любого элемента: имя, классы, стиль, подсказка.</summary>
    private static void Common(VisualElement e, XElement x)
    {
        e.name = Attr(x, "name");
        foreach (var name in Attr(x, "class").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            e.AddToClassList(name);
        if (Attr(x, "tooltip") is { Length: > 0 } tip) e.tooltip = tip;
        if (Attr(x, "enabled") == "false") e.SetEnabled(false);
        if (Attr(x, "focusable") == "true") e.focusable = true;
        foreach (var (property, value) in CssReader.Declarations(UssReader.Body(Attr(x, "style"))))
            e.style.Set(property, value);
    }

    private static string Attr(XElement x, string name) => x.Attribute(name)?.Value ?? "";

    private static float Number(XElement x, string name, float usual) =>
        float.TryParse(Attr(x, name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : usual;
}
