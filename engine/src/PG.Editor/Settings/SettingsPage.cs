using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Settings;

/// <summary>
/// Правая часть «Настроек» — одна страница: название, пояснение и то, что на ней. Что именно — решает вид страницы:
/// поля настроек проекта, поля компонента сцены (или «в сцене его нет» и кнопка «Добавить»), кнопка-ссылка на другое окно
/// или само другое окно. Поля — те же, что в «Свойствах» (<see cref="FieldMakers"/>): новый вид поля появляется сразу и тут.
/// </summary>
public sealed class SettingsPage : VisualElement
{
    private readonly List<(SchemaField Field, VisualElement Element)> rows = [];
    private ShownPage page = ShownPage.None;
    private string built = "";

    /// <summary>Просьба редактору: имя команды и параметры.</summary>
    public event Action<string, Dictionary<string, object?>>? Do;

    /// <summary>Поля страницы по именам (для тестов и проверки).</summary>
    public IReadOnlyList<string> FieldNames => [.. rows.Select(r => r.Field.Name)];

    public SettingsPage()
    {
        AddToClassList("st-page-body");
        style.flexDirection = FlexDirection.Column;
        Bindings.Watch(this, Refresh);                  // значения поменялись — спрятать и показать поля по правилам (When, Unless)
    }

    /// <summary>
    /// Показать страницу. search — что ищут: на странице остаются только поля с этим словом. Пока страница, её объект и набор
    /// полей те же, она не строится заново: поля сами показывают новые значения.
    /// </summary>
    public void Show(ShownPage shown, string search)
    {
        page = shown;
        var wanted = SettingsSearch.Fields(shown.Fields, search);
        string now = $"{shown.Name}|{shown.Kind}|{shown.Target}|{string.Join(",", shown.Fields.Select(f => f.Name + f.Kind))}|{string.Join(",", wanted.Order())}";
        if (now != built)
        {
            built = now;
            Rebuild(wanted);
        }
        Refresh();
    }

    private void Rebuild(HashSet<string> wanted)
    {
        Clear();
        rows.Clear();
        Add(Text(page.Title, "st-title"));
        Add(Text(page.Hint, "st-hint"));
        switch (page.Kind)
        {
            case ShownPage.Embed:
                Add(Window());
                break;
            case ShownPage.Link:
                Add(Action("settings.open", "settings_go", new() { ["name"] = page.Name }));
                break;
            case ShownPage.Scene when page.Target.Length == 0:
                Add(Text(EditorWords.Of("settings.absent"), "st-hint"));
                Add(Action("settings.add", "settings_add", []));
                break;
            default:
                Fields(wanted);
                break;
        }
    }

    private static Label Text(string text, string look)
    {
        var label = new Label(text);
        label.AddToClassList(look);
        return label;
    }

    private VisualElement Action(string title, string command, Dictionary<string, object?> with)
    {
        var row = new Row();                            // кнопка — по своей ширине, слева, а не во всю страницу
        row.Add(new Button(() => Do?.Invoke(command, with)) { text = EditorWords.Of(title) });
        return row;
    }

    /// <summary>Другое окно целиком на странице: редактор ставит сюда его второй вид (её 10.12: окно, а не кнопка «Открыть»).</summary>
    private VisualElement Window()
    {
        var inside = new VisualElement { tooltip = page.Name };
        inside.AddToClassList("pg-embed");
        return inside;
    }

    private void Fields(HashSet<string> wanted)
    {
        var owner = new SceneObject(page.Target);
        foreach (var field in page.Fields)
        {
            if (field.Kind == "hidden") continue;
            if (field.Kind == "header")
            {
                if (wanted.Count == 0) Add(Text(Schema.Label(field.Name), "st-title"));       // при поиске разделов нет: только найденные поля
                continue;
            }
            if (wanted.Count > 0 && !wanted.Contains(field.Name)) continue;
            var slot = page.Kind == ShownPage.Project ? ProjectSlot(owner, field) : FieldSlot.Of(owner, page.Name, field.Name);
            var element = FieldMakers.For(field.Kind).Make(field, slot);
            rows.Add((field, element));
            Add(element);
        }
    }

    /// <summary>
    /// Настройка проекта как ячейка поля: читает из того, что прислал редактор, пишет командой settings_set. Она лежит в файле
    /// проекта, а не в сцене: Ctrl+Z её не отменяет, и ключ анимации на неё не ставят (Path нет).
    /// </summary>
    private FieldSlot ProjectSlot(SceneObject owner, SchemaField field) => new(owner, page.Name, field.Name,
        () => page.Value(field),
        value => Do?.Invoke("settings_set", new() { ["name"] = field.Name, ["value"] = Bridge.Plain(value ?? "") }))
    {
        Section = "settings",
    };

    /// <summary>Поля, которым сейчас не место (угол конуса есть только у прожектора), спрятать; остальные показать.</summary>
    private void Refresh()
    {
        if (rows.Count == 0) return;
        JsonElement? Value(string name)
        {
            var field = page.Fields.FirstOrDefault(f => f.Name == name);
            if (field is null) return null;
            return page.Kind == ShownPage.Project ? page.Value(field) : new SceneObject(page.Target).Get(page.Name, name);
        }
        foreach (var (field, element) in rows)
            element.style.display = field.Visible(Value) ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
