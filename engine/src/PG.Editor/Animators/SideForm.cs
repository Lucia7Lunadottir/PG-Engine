using System.Text.Json.Nodes;
using PG.Editor.InputActions;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>
/// Кусок правой части «Аниматора»: форма состояния, группы, перехода или их часть (анимации, скрипты). Строится один раз
/// по записи, которую прислал редактор; пришла новая запись того же устройства — поля только показывают новые значения
/// (<see cref="Update"/>): форма не пересобирается, и то, что сейчас печатают, не теряется.
/// </summary>
public abstract class SideForm : VisualElement
{
    private readonly List<Action> refills = [];
    private readonly List<SideForm> parts = [];
    private readonly string kind;

    /// <param name="edits">Кому говорить о правках.</param>
    /// <param name="kind">Чья запись: state, group или transition — так её правит команда animator_set.</param>
    /// <param name="data">Сама запись (в ней есть id).</param>
    /// <param name="state">Всё, что показывает окно: отсюда — параметры контроллера и скрипты проекта.</param>
    protected SideForm(IAnimatorEdits edits, string kind, JsonObject data, AnimatorState state)
    {
        (Edits, this.kind, Data, State) = (edits, kind, data, state);
        AddToClassList("sm-form");
    }

    protected IAnimatorEdits Edits { get; }
    protected JsonObject Data { get; private set; }
    protected AnimatorState State { get; private set; }

    private string Id => Text(Data["id"]);

    /// <summary>Пришла новая запись: показать её значения в уже построенных полях.</summary>
    public void Update(JsonObject data, AnimatorState state)
    {
        (Data, State) = (data, state);
        foreach (var refill in refills) refill();
        foreach (var part in parts) part.Update(data, state);
    }

    /// <summary>Что ещё сделать при каждом <see cref="Update"/> (перерисовать то, что не поле).</summary>
    protected void OnUpdate(Action act) => refills.Add(act);

    /// <summary>Вложенная часть формы: обновляется вместе с ней.</summary>
    protected T Part<T>(T form) where T : SideForm
    {
        parts.Add(form);
        Add(form);
        return form;
    }

    /// <summary>Попросить редактор поменять поле записи. merge — метка: число тянут или печатают — одна отмена.</summary>
    protected void Set(string name, JsonNode? value, string merge = "") => Edits.Do("animator_set", new()
    {
        ["kind"] = kind, ["id"] = Id, ["values"] = new JsonObject { [name] = value }, ["merge"] = merge,
    });

    /// <summary>Метка для правок одного и того же поля подряд.</summary>
    protected string MergeOf(string name) => EditMerge.Key($"animator/{Id}/{name}");

    // --- чтение записи ---------------------------------------------------------------------------------

    public static string Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : "";

    public static double Number(JsonNode? node, double usual = 0) => node is JsonValue value && value.TryGetValue(out double number) ? number : usual;

    public static bool Flag(JsonNode? node) => node is JsonValue value && value.TryGetValue(out bool on) && on;

    // --- поля ------------------------------------------------------------------------------------------

    /// <summary>Поле показывает то, что возвращает read, — сейчас и при каждом <see cref="Update"/>.</summary>
    private void Follow<T>(BaseField<T> field, Func<T> read)
    {
        void Refill()
        {
            var now = read();
            if (!EqualityComparer<T>.Default.Equals(field.value, now)) field.SetValueWithoutNotify(now);     // то же число — не трогаем: в поле могут печатать «0.»
        }
        refills.Add(Refill);
        Refill();
    }

    protected FloatField NumberBox(Func<double> read, Action<double> write, double min = -1e6, double max = 1e6)
    {
        var box = new FloatField();
        Follow(box, () => (float)read());
        box.RegisterValueChangedCallback(e => write(Math.Clamp(Math.Round(e.newValue, 4), min, max)));
        return box;
    }

    protected Toggle Check(Func<bool> read, Action<bool> write)
    {
        var box = new Toggle();
        Follow(box, read);
        box.RegisterValueChangedCallback(e => write(e.newValue));
        return box;
    }

    protected DropdownField Pick(IReadOnlyList<Choice> choices, Func<string> read, Action<string> write)
    {
        var box = InputLook.Dropdown(choices);
        Follow(box, read);
        box.RegisterValueChangedCallback(e => write(e.newValue));
        return box;
    }

    /// <summary>Поле названия: записывается, когда из поля ушли (Enter или щелчок мимо); Escape и пустое — не записывается.</summary>
    protected TextField NameBox(Func<string> read, Action<string> write)
    {
        var box = new TextField();
        Follow(box, read);
        box.RegisterCallback<FocusOutEvent>(e =>
        {
            string typed = box.value.Trim();
            if (e.cancelled || typed.Length == 0) box.SetValueWithoutNotify(read());
            else if (typed != read()) write(typed);
        });
        return box;
    }

    /// <summary>Строка формы: подпись слева, поле справа.</summary>
    protected void Line(string wordKey, VisualElement field) => Add(InputLook.Line(Inspector.EditorWords.Of(wordKey), field));

    protected static Label Title(string text)
    {
        var title = new Label(text);
        title.AddToClassList("sm-title");
        return title;
    }

    /// <summary>Пункты списка из имён: значение и подпись одинаковые.</summary>
    protected static List<Choice> Plain(IEnumerable<string> names) => [.. names.Select(n => new Choice(n, n))];
}
