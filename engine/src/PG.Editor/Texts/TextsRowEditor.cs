using PG.UIElements;

namespace PG.Editor.Texts;

/// <summary>
/// Справа от таблицы: выбранный ключ на всех языках, каждое поле — в несколько строк (реплики с переносами правят здесь).
/// Поля не строятся заново, пока ключ и языки те же: то, что печатают, не сбивается.
/// </summary>
public sealed class TextsRowEditor : ScrollView
{
    private readonly List<TextField> boxes = [];
    private string shape = "\0";

    public TextsRowEditor()
    {
        AddToClassList("tx-side");
    }

    /// <summary>В поле языка напечатали: столбец таблицы (1 — первый язык) и новый текст.</summary>
    public event Action<int, string>? Edited;

    /// <summary>Поля языков по порядку.</summary>
    public IReadOnlyList<TextField> Boxes => boxes;

    /// <summary>Показать строку: row — (ключ, переводы…) или null — ничего не выбрано.</summary>
    public void Show(IReadOnlyList<string> languages, string[]? row)
    {
        string wanted = row is null ? "" : $"{row[0]}|{string.Join('|', languages)}";
        if (wanted != shape)
        {
            shape = wanted;
            Build(row?[0] ?? "", row is null ? [] : languages);
        }
        for (int i = 0; i < boxes.Count && row is not null && i + 1 < row.Length; i++)
            if (boxes[i].value != row[i + 1]) boxes[i].SetValueWithoutNotify(row[i + 1]);
    }

    private void Build(string key, IReadOnlyList<string> languages)
    {
        Clear();
        boxes.Clear();
        var title = new Label(key);
        title.AddToClassList("tx-side-title");
        Add(title);
        for (int n = 0; n < languages.Count; n++)
        {
            int column = n + 1;
            var name = new Label(languages[n]);
            name.AddToClassList("tx-side-name");
            var box = new TextField { multiline = true };
            box.AddToClassList("tx-words");
            box.RegisterValueChangedCallback(e => Edited?.Invoke(column, e.newValue));
            Add(name);
            Add(box);
            boxes.Add(box);
        }
    }
}
