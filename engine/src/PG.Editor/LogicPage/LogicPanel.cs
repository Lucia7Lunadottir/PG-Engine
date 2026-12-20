using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.LogicPage;

/// <summary>
/// Раздел панели справа от графа «Логики»: заголовок, своё содержимое и пояснение внизу.
/// Общее для переменных, интерфейсов и своих типов — вид и мелкие заготовки.
/// </summary>
public abstract class LogicPanel : VisualElement
{
    /// <param name="edits">Кому говорить о правках.</param>
    /// <param name="title">Ключ перевода заголовка.</param>
    protected LogicPanel(ILogicEdits edits, string title)
    {
        Edits = edits;
        AddToClassList("lg-panel");
        var head = new Label(EditorWords.Of(title));
        head.AddToClassList("lg-title");
        Add(head);
    }

    protected ILogicEdits Edits { get; }

    /// <summary>Показать то, что прислал редактор.</summary>
    public abstract void Show(LogicState state);

    /// <summary>Пояснение мелким серым текстом.</summary>
    protected static Label Hint(string wordKey)
    {
        var hint = new Label(EditorWords.Of(wordKey));
        hint.AddToClassList("lg-hint");
        return hint;
    }

    /// <summary>Кнопки в ряд; не поместились — остальные на следующей строке.</summary>
    protected static Row Buttons(params Button[] buttons)
    {
        var row = new Row();
        row.AddToClassList("lg-buttons");
        foreach (var button in buttons) row.Add(button);
        return row;
    }

    /// <summary>Строки для команды: [{Name, <paramref name="type"/>}]; type пуст — только имя.</summary>
    protected static List<Dictionary<string, string>> Plain(IReadOnlyList<NamedRow> rows, string type)
    {
        List<Dictionary<string, string>> plain = [];
        foreach (var row in rows)
        {
            Dictionary<string, string> one = new() { ["Name"] = row.Name };
            if (type.Length > 0) one[type] = row.Type;
            plain.Add(one);
        }
        return plain;
    }
}
