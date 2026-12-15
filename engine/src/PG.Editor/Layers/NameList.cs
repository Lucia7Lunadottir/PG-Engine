using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Layers;

/// <summary>
/// Список имён в окне «Слои и теги»: заголовок, пояснение, сами имена и кнопки «＋» и «✕». Встроенные имена (слой Default)
/// видны серыми: их не выбрать и не убрать. «＋» открывает поле имени над кнопками: Enter — добавить, Escape — передумать.
/// Сам ничего не хранит: показывает и говорит, что сделали.
/// </summary>
public sealed class NameList : VisualElement
{
    private readonly VisualElement rows = new();
    private readonly TextField asked = new();
    private readonly Label bad = new();
    private readonly List<string> names = [];
    private string chosen = "";
    private bool asking;

    /// <summary>Просят добавить имя.</summary>
    public event Action<string>? Added;

    /// <summary>Просят убрать выбранное имя.</summary>
    public event Action<string>? Removed;

    /// <summary>Имена, которые можно выбрать и убрать (без встроенных).</summary>
    public IReadOnlyList<string> Names => names;

    /// <summary>Выбранное имя; пусто — ничего.</summary>
    public string Chosen => chosen;

    /// <summary>Поле имени нового слоя или тега.</summary>
    public TextField NameField => asked;

    public Button AddButton { get; }

    public Button RemoveButton { get; }

    /// <param name="title">Ключ перевода заголовка.</param>
    /// <param name="hint">Ключ перевода пояснения под заголовком.</param>
    public NameList(string title, string hint)
    {
        AddToClassList("ly-list");
        var head = new Label(EditorWords.Of(title));
        head.AddToClassList("ly-title");
        var about = new Label(EditorWords.Of(hint));
        about.AddToClassList("ly-hint");
        rows.AddToClassList("ly-rows");
        asked.AddToClassList("ly-asked");
        asked.style.display = DisplayStyle.None;
        asked.RegisterCallback<FocusOutEvent>(e => Answered(!e.cancelled));
        bad.AddToClassList("ly-bad");
        bad.text = EditorWords.Of("input.bad_name");
        bad.style.display = DisplayStyle.None;
        AddButton = new Button(Ask) { text = "＋" };
        RemoveButton = new Button(Remove) { text = "✕" };
        var buttons = new Row();
        buttons.AddToClassList("ly-buttons");
        buttons.Add(AddButton);
        buttons.Add(RemoveButton);
        Add(head);
        Add(about);
        Add(rows);
        Add(asked);
        Add(bad);
        Add(buttons);
    }

    /// <summary>Показать имена; fixedNames — встроенные, первыми и серыми. active: false — проекта нет, кнопки серые.</summary>
    public void Show(IReadOnlyList<string> shown, IReadOnlyList<string> fixedNames, bool active)
    {
        names.Clear();
        names.AddRange(shown);
        if (!names.Contains(chosen)) chosen = "";
        rows.Clear();
        foreach (string name in fixedNames)
        {
            var row = new Label(name) { tooltip = EditorWords.Of("layers.builtin") };
            row.AddToClassList("ly-row");
            row.AddToClassList("ly-fixed");
            rows.Add(row);
        }
        foreach (string name in names)
        {
            var row = new Button(() => Choose(name)) { text = name };
            row.AddToClassList("ly-row");
            row.EnableInClassList("ly-on", name == chosen);
            rows.Add(row);
        }
        AddButton.SetEnabled(active);
        RemoveButton.SetEnabled(active && chosen.Length > 0);
    }

    /// <summary>Редактор имя не принял (оно станет словом в C#): объяснить под полем.</summary>
    public void Refuse() => bad.style.display = DisplayStyle.Flex;

    /// <summary>Выбрать имя, как щелчком: «✕» уберёт его.</summary>
    public void Choose(string name)
    {
        chosen = names.Contains(name) ? name : "";
        foreach (var row in rows.Query<Button>(className: "ly-row"))
            row.EnableInClassList("ly-on", row.text == chosen);
        RemoveButton.SetEnabled(AddButton.enabledSelf && chosen.Length > 0);
    }

    private void Ask()
    {
        asking = true;
        bad.style.display = DisplayStyle.None;
        asked.SetValueWithoutNotify("");
        asked.style.display = DisplayStyle.Flex;
        asked.Focus();
    }

    private void Answered(bool accept)
    {
        if (!asking) return;
        asking = false;
        string name = asked.value.Trim();
        asked.style.display = DisplayStyle.None;
        if (accept && name.Length > 0) Added?.Invoke(name);
    }

    private void Remove()
    {
        if (chosen.Length > 0) Removed?.Invoke(chosen);
    }
}
