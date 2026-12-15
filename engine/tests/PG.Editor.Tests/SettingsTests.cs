using System.Text.Json;
using PG.Editor.Settings;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Окно «Настройки» на C#: чтение ответа редактора, поиск страниц и полей, страница по её виду.</summary>
public sealed class SettingsTests
{
    private const string Fields = """
        [{"name": "Shadows", "kind": "enum", "default": "High", "min": 0, "max": 1, "options": ["Off", "High"], "slider": false, "tip": "", "do": ""},
         {"name": "Far", "kind": "header", "default": "", "min": 0, "max": 1, "options": [], "slider": false, "tip": "", "do": ""},
         {"name": "ShadowDistance", "kind": "float", "default": 80, "min": 0, "max": 500, "options": [], "slider": false, "tip": "", "do": "",
          "unless": {"Shadows": ["Off"]}},
         {"name": "Grass", "kind": "float", "default": 1, "min": 0, "max": 1, "options": [], "slider": true, "tip": "", "do": ""}]
        """;

    private const string Answer = """
        {"groups": [{"title": "Проект", "pages": [{"name": "Quality", "title": "Качество", "words": "качество quality shadows ssr"},
                                                 {"name": "input", "title": "Управление", "words": "управление input геймпад"}]},
                    {"title": "Сцена", "pages": [{"name": "Sky", "title": "Небо", "words": "небо sky"}]}],
         "page": "Quality",
         "shown": {"name": "Quality", "kind": "KIND", "title": "Качество", "hint": "Насколько красиво", "fields": FIELDS, "values": VALUES, "target": "TARGET"}}
        """;

    private static SettingsState State(string kind = "project", string values = """{"Shadows": "High", "Grass": 0.5}""", string target = "")
    {
        string fields = kind is "project" or "scene" ? Fields : "[]";
        string json = Answer.Replace("KIND", kind).Replace("FIELDS", fields).Replace("VALUES", values).Replace("TARGET", target);
        return SettingsState.Read(JsonDocument.Parse(json).RootElement);
    }

    private sealed class Ruler : PG.Pages.IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public System.Numerics.Vector2 Picture(string name) => default;
    }

    /// <summary>Страница на настоящей странице интерфейса: чтобы нажимать её кнопки.</summary>
    private static PG.Pages.UiDocument Opened(SettingsPage page)
    {
        var document = new PG.Pages.UiDocument(PG.Pages.HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        VisualElement.Of(document.Root).Add(page);
        return document;
    }

    [Fact]
    public void SearchFindsPagesByTheirWords()
    {
        var state = State();
        Assert.Equal(["Quality", "input", "Sky"], state.Found("").Select(p => p.Name));
        Assert.Equal(["Quality"], state.Found(" SSR ").Select(p => p.Name));        // без учёта регистра
        Assert.Equal(["input"], state.Found("геймпад").Select(p => p.Name));
        Assert.Empty(state.Found("нет такого"));
        Assert.Equal("Проект", state.Groups[0].Title);
        Assert.Equal(.5f, state.Shown.Value(state.Shown.Fields[3]).GetSingle());
        Assert.Equal(80, state.Shown.Value(state.Shown.Fields[2]).GetSingle());      // значения нет — по умолчанию из описания
    }

    [Fact]
    public void SearchLeavesOnlyTheWantedFields()
    {
        var fields = State().Shown.Fields;
        Assert.Empty(SettingsSearch.Fields(fields, "  "));                          // пустой поиск — показывать все
        Assert.Equal(["ShadowDistance"], SettingsSearch.Fields(fields, "distance"));
        Assert.Equal(["Shadows", "ShadowDistance"], SettingsSearch.Fields(fields, "shadow").Order(StringComparer.Ordinal).Reverse());
        Assert.Equal(["ShadowDistance"], SettingsSearch.Fields(fields, "Shadow D"));  // и по подписи: «Shadow Distance»
    }

    [Fact]
    public void ProjectPageShowsFieldsHidesByRulesAndAsksToSet()
    {
        var page = new SettingsPage();
        var asked = new List<string>();
        page.Do += (name, with) => asked.Add($"{name} {string.Join(",", with.Select(p => $"{p.Key}={p.Value}"))}");
        page.Show(State().Shown, "");
        Assert.Equal(["Shadows", "ShadowDistance", "Grass"], page.FieldNames);       // заголовок раздела — не поле
        Assert.Equal(["Качество", "Far"], page.Query<Label>(className: "st-title").Select(l => l.text));      // название страницы и раздел
        Assert.Equal(["Насколько красиво"], page.Query<Label>(className: "st-hint").Select(l => l.text));
        var first = page.Q<DropdownField>()!;
        Assert.Equal("High", first.value);
        first.value = "Off";                                                         // поле пишет командой, а не в сцену
        Assert.Equal(["settings_set name=Shadows,value=Off"], asked);
        page.Show(State(values: """{"Shadows": "Off", "Grass": 0.5}""").Shown, "");
        Assert.Same(first, page.Q<DropdownField>());                                 // та же страница: поля те же, только значения
        Assert.Equal("Off", first.value);
        var distance = page.Query<FloatField>().First(f => f.label == "Shadow Distance");
        Assert.Equal(DisplayStyle.None, distance.style.display);                     // теней нет — дальность теней не нужна
        page.Show(State().Shown, "grass");
        Assert.Equal(["Grass"], page.FieldNames);                                    // поиск: только найденное поле, без разделов
        Assert.DoesNotContain("Far", page.Query<Label>(className: "st-title").Select(l => l.text));
    }

    [Fact]
    public void OtherKindsOfPagesOfferWhatTheyAreFor()
    {
        var page = new SettingsPage();
        var document = Opened(page);
        var asked = new List<string>();
        page.Do += (name, with) => asked.Add($"{name} {string.Join(",", with.Select(p => $"{p.Key}={p.Value}"))}".Trim());
        page.Show(State("link").Shown, "");
        Assert.Empty(page.FieldNames);
        document.Press(page.Q<Button>()!.Node);
        Assert.Equal(["settings_go name=Quality"], asked);
        page.Show(State("scene").Shown, "");                                         // компонента в сцене нет: объяснить и предложить добавить
        Assert.Empty(page.FieldNames);
        document.Press(page.Q<Button>()!.Node);
        Assert.Equal("settings_add", asked[^1]);
        page.Show(State("embed").Shown, "");                                         // другое окно целиком: редактор ставит его по имени
        var inside = page.Q(className: "pg-embed")!;
        Assert.Equal("Quality", inside.tooltip);
        Assert.Null(page.Q<Button>());
    }
}
