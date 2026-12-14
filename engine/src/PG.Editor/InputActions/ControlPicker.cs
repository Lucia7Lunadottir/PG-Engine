using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.InputActions;

/// <summary>
/// Окно «Чем вызывать действие» поверх «Управления»: все устройства деревом, поиск и «Слушать» — нажать кнопку или
/// сдвинуть стик на чём угодно (её слова 10.12: меню Input «не поддерживает все типы устройств»).
/// <para>
/// Устройство и группа раскрываются щелчком; щелчок по кнопке или оси — выбор. Группа, которая действию обычно не подходит
/// (стик для кнопки), бледная — это подсказка, выбрать из неё всё равно можно: у части составного («Вверх» у WASD)
/// нужна как раз кнопка. В поиске видны только найденные строки, сразу раскрытыми.
/// </para>
/// <para>
/// Клавиши и кнопки геймпада слушает редактор (ему видно место клавиши на клавиатуре, а не букву); левую кнопку мыши —
/// само окно: щелчок мимо кнопки «Слушать», пока слушаем, значит «Mouse/Left».
/// </para>
/// </summary>
public sealed class ControlPicker : VisualElement
{
    private readonly VisualElement panel = new();
    private readonly Button listen;
    private readonly TextField search = new();
    private readonly ScrollView list = new();
    private readonly HashSet<string> open = [];
    private IReadOnlyList<ControlDevice> devices = [];
    private string current = "";
    private bool listening;

    /// <summary>Выбрали кнопку или ось: её путь.</summary>
    public event Action<string>? Picked;

    /// <summary>Нажали «Слушать»: включить или выключить.</summary>
    public event Action<bool>? ListenWanted;

    /// <summary>Щёлкнули мимо окна выбора: закрыть.</summary>
    public event Action? Closed;

    public TextField Search => search;

    public Button Listen => listen;

    /// <summary>Видимые строки по порядку: путь (у устройства и группы — пусто) и текст.</summary>
    public IReadOnlyList<(string Path, string Text)> Rows { get; private set; } = [];

    public ControlPicker()
    {
        AddToClassList("in-picker-back");
        RegisterCallback<PointerDownEvent>(e =>
        {
            if (!panel.layout.Contains(e.position)) Closed?.Invoke();       // щёлкнули по затемнению вокруг окна выбора
        });
        panel.AddToClassList("in-picker");
        var title = new Label(EditorWords.Of("input.pick_title"));
        title.AddToClassList("in-form-title");
        listen = new Button(() => ListenWanted?.Invoke(!listening));
        listen.AddToClassList("in-listen");
        search.placeholder = EditorWords.Of("input.pick_search");
        search.RegisterValueChangedCallback(_ => Rebuild());
        list.AddToClassList("in-picker-list");
        // пока слушаем, левая кнопка мыши где угодно в окне выбора, кроме кнопки «Слушать», — это и есть «что нажали»
        panel.RegisterCallback<PointerDownEvent>(e =>
        {
            if (listening && e.button == 0 && !listen.layout.Contains(e.position)) Picked?.Invoke("Mouse/Left");
        });
        panel.Add(title);
        panel.Add(listen);
        panel.Add(search);
        panel.Add(list);
        Add(panel);
        Listening(false);
    }

    /// <summary>Показать устройства; path — что выбрано сейчас: его устройство и группа раскрыты.</summary>
    public void Show(IReadOnlyList<ControlDevice> all, string path)
    {
        devices = all;
        current = path;
        open.Clear();
        foreach (var device in all)
            foreach (var group in device.Groups)
                if (group.Controls.Any(c => c.Value == path))
                {
                    open.Add(device.Title);
                    open.Add(Key(device, group));
                }
        search.SetValueWithoutNotify("");
        Rebuild();
        search.Focus();
    }

    /// <summary>Редактор слушает нажатия или перестал.</summary>
    public void Listening(bool on)
    {
        listening = on;
        listen.text = EditorWords.Of(on ? "input.pick_listening" : "input.pick_listen");
        listen.EnableInClassList("in-listening", on);
    }

    private static string Key(ControlDevice device, ControlGroup group) => $"{device.Title}/{group.Title}";

    private void Rebuild()
    {
        string wanted = search.value.Trim();
        var rows = new List<(string, string)>();
        list.Clear();
        foreach (var device in devices)
        {
            var groups = device.Groups.Select(g => (Group: g, Found: Found(g, wanted))).Where(g => g.Found.Count > 0).ToList();
            if (groups.Count == 0) continue;
            bool deviceOpen = wanted.Length > 0 || open.Contains(device.Title);
            list.Add(Fold(device.Title, device.Title, deviceOpen, 0, true, wanted.Length == 0));
            rows.Add(("", device.Title));
            if (!deviceOpen) continue;
            foreach (var (group, found) in groups)
            {
                bool groupOpen = wanted.Length > 0 || open.Contains(Key(device, group));
                list.Add(Fold(Key(device, group), group.Title, groupOpen, 1, group.Fits, wanted.Length == 0));
                rows.Add(("", group.Title));
                if (!groupOpen) continue;
                foreach (var control in found)
                {
                    list.Add(Control(control));
                    rows.Add((control.Value, control.Title));
                }
            }
        }
        Rows = rows;
    }

    /// <summary>Кнопки и оси группы, которые подходят под поиск: по названию или по пути, без учёта регистра.</summary>
    private static List<Choice> Found(ControlGroup group, string wanted)
    {
        if (wanted.Length == 0) return [.. group.Controls];
        return [.. group.Controls.Where(c => c.Title.Contains(wanted, StringComparison.OrdinalIgnoreCase) || c.Value.Contains(wanted, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>Строка устройства или группы: щелчок раскрывает и сворачивает.</summary>
    private VisualElement Fold(string key, string text, bool opened, int depth, bool fits, bool folds)
    {
        var row = new Row();
        row.AddToClassList("in-pick-row");
        row.AddToClassList("in-pick-fold");
        row.EnableInClassList("in-pick-off", !fits);
        row.style.paddingLeft = 8 + depth * 18;
        row.Add(new Label($"{(opened ? "▾" : "▸")} {text}"));
        if (folds)
            row.RegisterCallback<ClickEvent>(_ =>
            {
                if (!open.Remove(key)) open.Add(key);
                Rebuild();
            });
        return row;
    }

    /// <summary>Строка кнопки или оси: название слева, путь справа. Щелчок — выбор.</summary>
    private VisualElement Control(Choice control)
    {
        var row = new Row();
        row.AddToClassList("in-pick-row");
        row.EnableInClassList("in-on", control.Value == current);
        row.style.paddingLeft = 8 + 2 * 18;
        var name = new Label(control.Title);
        name.AddToClassList("in-pick-name");
        var path = new Label(control.Value);
        path.AddToClassList("in-pick-path");
        row.Add(name);
        row.Add(path);
        row.RegisterCallback<ClickEvent>(_ => Picked?.Invoke(control.Value));
        return row;
    }

    /// <summary>Выбрать строку по пути, как щелчком (для тестов). false — такой строки сейчас не видно.</summary>
    public bool Pick(string path)
    {
        if (!Rows.Any(r => r.Path == path)) return false;
        Picked?.Invoke(path);
        return true;
    }
}
