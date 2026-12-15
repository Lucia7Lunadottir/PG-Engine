using System.Numerics;
using PG.UIElements;

namespace PG.Editor;

/// <summary>
/// Меню по правой кнопке для окон редактора на C#: список пунктов у места щелчка. Выбрали пункт или щёлкнули мимо — закрылось.
/// <code>
/// var menu = new PopupMenu();
/// menu.Add("Дублировать", Duplicate);
/// menu.Add("Разрезать", Split, enabled: CanSplit());
/// menu.AddSeparator();
/// menu.Add("Удалить", Remove);
/// menu.Show(rootVisualElement, e.position);
/// </code>
/// </summary>
public sealed class PopupMenu
{
    private readonly List<(string Text, Action? Act, bool Enabled)> items = [];
    private readonly Dictionary<string, PopupMenu> submenus = [];
    private VisualElement? shown;
    private VisualElement? host;
    private Vector2 place;

    /// <summary>Вложенное меню: пункт «Создать ▸» открывает на том же месте список sub.</summary>
    public void AddSubmenu(string text, PopupMenu sub)
    {
        string title = text + "  ▸";
        submenus[title] = sub;
        items.Add((title, () => { if (host is not null) sub.Show(host, place); }, true));
    }

    /// <summary>Вложенное меню по тексту его пункта (без стрелки); null — такого нет.</summary>
    public PopupMenu? Submenu(string text) => submenus.GetValueOrDefault(text + "  ▸");

    /// <summary>Пункты меню по порядку; у черты текст пустой.</summary>
    public IReadOnlyList<string> Texts => [.. items.Select(i => i.Text)];

    /// <summary>Пункт меню. enabled: false — виден, но серый и не нажимается.</summary>
    public void Add(string text, Action act, bool enabled = true) => items.Add((text, act, enabled));

    /// <summary>Черта между группами пунктов.</summary>
    public void AddSeparator() => items.Add(("", null, false));

    /// <summary>Доступен ли пункт с таким текстом.</summary>
    public bool Enabled(string text) => items.Any(i => i.Text == text && i.Enabled);

    /// <summary>Выбрать пункт по тексту, как щелчком. false — такого нет или он серый.</summary>
    public bool Choose(string text)
    {
        var item = items.FirstOrDefault(i => i.Text == text && i.Enabled);
        if (item.Act is null) return false;
        Close();
        item.Act();
        return true;
    }

    /// <summary>Пункты для редактора: текст, доступен ли, вложенное меню; у черты текст пустой.</summary>
    private object[] Plain() => [.. items.Select(i => (object)new Dictionary<string, object?>
    {
        ["title"] = i.Act is null ? "" : i.Text.Replace("  ▸", ""),
        ["on"] = i.Enabled,
        ["items"] = submenus.TryGetValue(i.Text, out var sub) ? sub.Plain() : [],
    })];

    /// <summary>
    /// Показать меню настоящим всплывающим окном редактора — поверх всего, у курсора. Окно «Проект» — низкая нижняя панель:
    /// меню, нарисованное внутри неё, уходило за её край, и до пунктов было не дотянуться (её 15.12: «нельзя создать папку»).
    /// false — редактора нет или ему негде показать (тесты без экрана): меню рисуем сами, внутри окна.
    /// </summary>
    private bool ShowNative()
    {
        if (ExtensionHost.Current is null) return false;
        System.Text.Json.JsonElement chosen;
        try
        {
            chosen = ExtensionHost.Current.Bridge.Call("popup_menu", new() { ["items"] = Plain() });
        }
        catch (EditorException)
        {
            return false;
        }
        if (chosen.ValueKind != System.Text.Json.JsonValueKind.Array) return false;
        var menu = this;
        foreach (var step in chosen.EnumerateArray())       // путь до выбранного пункта: номера во вложенных меню
        {
            int index = step.GetInt32();
            if (index < 0 || index >= menu.items.Count) return true;
            var item = menu.items[index];
            if (menu.submenus.TryGetValue(item.Text, out var sub)) menu = sub;
            else if (item.Enabled) item.Act?.Invoke();
        }
        return true;
    }

    /// <summary>Показать меню в окне (root) у точки at — в координатах страницы окна, как position у событий мыши.</summary>
    public void Show(VisualElement root, Vector2 at)
    {
        Close();
        if (ShowNative()) return;
        (host, place) = (root, at);
        var back = new VisualElement();                 // прозрачная подложка на всё окно: щелчок мимо меню закрывает его
        back.AddToClassList("pg-menu-back");
        back.RegisterCallback<PointerDownEvent>(_ => Close());
        back.RegisterCallback<ContextClickEvent>(_ => Close());
        var panel = new VisualElement();
        panel.AddToClassList("pg-menu");
        panel.style.left = at.X;
        panel.style.top = at.Y;
        foreach (var (text, act, enabled) in items)
        {
            if (act is null)
            {
                var line = new VisualElement();
                line.AddToClassList("pg-menu-line");
                panel.Add(line);
                continue;
            }
            var row = new Button(() => Choose(text)) { text = text };
            row.AddToClassList("pg-menu-item");
            row.SetEnabled(enabled);
            panel.Add(row);
        }
        back.Add(panel);
        root.Add(back);
        shown = back;
    }

    /// <summary>Убрать меню с экрана.</summary>
    public void Close()
    {
        shown?.RemoveFromHierarchy();
        shown = null;
    }
}
