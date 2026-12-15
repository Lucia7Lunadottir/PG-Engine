using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.ProjectFiles;

/// <summary>
/// Строка пути открытой папки «Проекта», как в проводнике: кнопка на каждую папку («Assets › Models › Trees») — щелчок
/// открывает её. Щелчок по пустому месту строки или «✎» — путь становится текстом: Enter — перейти, Esc — отменить.
/// Такой папки нет — строка краснеет и остаётся текстом. Сама ничего не решает: говорит окну, куда хотят (<see cref="Entered"/>).
/// </summary>
public sealed class ProjectPath : VisualElement
{
    private readonly VisualElement crumbs = new();
    private readonly TextField text = new();
    private string root = "";
    private string folder = "";

    /// <summary>Хотят в папку: путь от папки проекта ("" — сама папка проекта).</summary>
    public event Action<string>? Entered;

    /// <summary>Кнопки папок (для тестов).</summary>
    public IEnumerable<Button> Crumbs => crumbs.Children().OfType<Button>();

    public TextField Text => text;

    public bool Typing => text.style.display == DisplayStyle.Flex;

    public ProjectPath()
    {
        AddToClassList("pj-path");
        style.flexDirection = FlexDirection.Row;
        style.alignItems = Align.Center;
        crumbs.AddToClassList("pj-crumbs");
        crumbs.style.flexDirection = FlexDirection.Row;
        crumbs.style.alignItems = Align.Center;
        crumbs.style.flexGrow = 1;
        crumbs.RegisterCallback<ClickEvent>(e => { if (e.target == crumbs) Type(); });   // пустое место строки — ввести путь
        var edit = new Button(Type) { text = "✎", tooltip = EditorWords.Of("project.path_type") };
        edit.AddToClassList("pj-small");
        text.AddToClassList("pj-path-text");
        text.style.flexGrow = 1;
        text.style.display = DisplayStyle.None;
        // поле отпустили: Enter — перейти; Esc или щелчок мимо — отменить
        text.RegisterCallback<FocusOutEvent>(e =>
        {
            if (e.submitted) Go(text.value);
            else Stop();
        });
        Add(crumbs);
        Add(text);
        Add(edit);
    }

    /// <summary>Показать папку folder (от папки проекта) в проекте root.</summary>
    public void Show(string root, string folder)
    {
        if (this.root == root && this.folder == folder && crumbs.childCount > 0) return;
        (this.root, this.folder) = (root, folder);
        crumbs.Clear();
        var parts = folder.Length == 0 ? [] : folder.Split('/');
        Crumb(root, "");
        for (int i = 0; i < parts.Length; i++)
        {
            var separator = new Label("›");
            separator.AddToClassList("pj-crumb-gap");
            crumbs.Add(separator);
            Crumb(parts[i], string.Join('/', parts[..(i + 1)]));
        }
    }

    private void Crumb(string name, string path)
    {
        var button = new Button(() => Go(path.Length == 0 ? root : $"{root}/{path}")) { text = name, tooltip = path.Length == 0 ? name : $"{root}/{path}" };
        button.AddToClassList("pj-crumb");
        crumbs.Add(button);
    }

    /// <summary>Путь — текстом.</summary>
    public void Type()
    {
        text.RemoveFromClassList("pj-path-bad");
        text.SetValueWithoutNotify(folder.Length == 0 ? root : $"{root}/{folder}");
        crumbs.style.display = DisplayStyle.None;
        text.style.display = DisplayStyle.Flex;
        text.Focus();
    }

    private void Stop()
    {
        text.style.display = DisplayStyle.None;
        crumbs.style.display = DisplayStyle.Flex;
    }

    /// <summary>Перейти по пути (кнопка папки или введённый текст). Имя проекта в начале можно писать, можно нет; «\» — как «/».</summary>
    public void Go(string typed)
    {
        var path = typed.Replace('\\', '/').Trim().Trim('/');
        if (path == root) path = "";
        else if (path.StartsWith(root + "/", StringComparison.Ordinal)) path = path[(root.Length + 1)..];
        try
        {
            Entered?.Invoke(path);
            if (Typing) Stop();
        }
        catch (EditorException)
        {
            if (!Typing) Type();
            text.AddToClassList("pj-path-bad");             // такой папки нет: строка красная, текст остаётся
        }
    }
}
