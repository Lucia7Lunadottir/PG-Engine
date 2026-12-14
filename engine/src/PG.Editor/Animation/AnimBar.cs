using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Animation;

/// <summary>
/// Полоска сверху окна «Анимация»: выбор клипа, «новый клип», «Править» (у .anim), в начало, играть, ключ, событие,
/// «Кривые», время бегунка, длина клипа и «по кругу». Сама ничего не делает — говорит событиями, что нажали.
/// </summary>
public sealed class AnimBar : VisualElement
{
    private readonly DropdownField chooser = new(null, [""], 0);
    private readonly Dictionary<string, string> titles = [];
    private readonly Button change = new();
    private readonly Button play;
    private readonly Button key;
    private readonly Button flag;
    private readonly Button curvy = new();
    private readonly FloatField clock = new();
    private readonly FloatField length = new();
    private readonly Toggle loop = new();
    private readonly TextField eventName = new();
    private readonly Dictionary<string, Image> pictures = [];
    private bool curves;

    public AnimBar()
    {
        style.flexDirection = FlexDirection.Row;
        style.alignItems = Align.Center;
        AddToClassList("an-bar");
        chooser.AddToClassList("an-chooser");
        chooser.formatListItemCallback = value => titles.GetValueOrDefault(value, value);
        chooser.RegisterValueChangedCallback(e => ClipChosen?.Invoke(e.newValue));
        chooser.RegisterCallback<PointerEnterEvent>(_ => ClipsWanted?.Invoke());       // мышь подошла к списку: в проекте могли появиться клипы
        Add(chooser);
        Add(Icon("plus", "anim.new", () => NewWanted?.Invoke()));
        change.text = EditorWords.Of("anim.edit_unity");
        change.tooltip = EditorWords.Of("anim.edit_unity_tip");
        change.clicked += () => ConvertWanted?.Invoke();
        Add(change);
        Add(Icon("to_start", "anim.to_start", () => TimeSet?.Invoke(0)));
        Add(play = Icon("play", "anim.play", () => PlayToggled?.Invoke()));
        Add(key = Icon("key", "anim.key", () => KeyWanted?.Invoke()));
        Add(flag = Icon("flag", "anim.add_event", AskEvent));
        Add(EventName());
        curvy.text = EditorWords.Of("anim.curves");
        curvy.clicked += () =>
        {
            curves = !curves;
            curvy.EnableInClassList("an-on", curves);
            CurvesToggled?.Invoke(curves);
        };
        Add(curvy);
        Add(Number("anim.time", clock, value => TimeSet?.Invoke(value)));
        Add(Number("anim.length", length, value => LengthSet?.Invoke(Math.Max(.05f, value))));
        loop.RegisterValueChangedCallback(e => LoopSet?.Invoke(e.newValue));
        var looping = new Row();                    // галочка и подпись рядом: у Toggle с подписью галочка уезжает к правому краю
        looping.AddToClassList("an-loop");
        looping.Add(loop);
        looping.Add(new Label(EditorWords.Of("anim.loop")));
        Add(looping);
    }

    /// <summary>Слова полоски: окно просит их у редактора до того, как её строить.</summary>
    public static readonly string[] Words =
    [
        "anim.new", "anim.edit_unity", "anim.edit_unity_tip", "anim.to_start", "anim.play", "anim.key", "anim.add_event", "anim.event_name",
        "anim.curves", "anim.time", "anim.length", "anim.loop",
    ];

    public event Action<string>? ClipChosen;
    /// <summary>Список клипов сейчас откроют: окну — спросить у редактора свежий.</summary>
    public event Action? ClipsWanted;
    public event Action? NewWanted;
    public event Action? ConvertWanted;
    public event Action? PlayToggled;
    public event Action? KeyWanted;
    /// <summary>Новое событие клипа с этим именем — в момент под бегунком.</summary>
    public event Action<string>? EventWanted;
    /// <summary>Показать кривые (true) или ленту ключей (false).</summary>
    public event Action<bool>? CurvesToggled;
    public event Action<double>? TimeSet;
    public event Action<double>? LengthSet;
    public event Action<bool>? LoopSet;

    /// <summary>Клипы проекта, из которых выбирают: (значение, как показать).</summary>
    public void ShowClips(IReadOnlyList<(string Value, string Title)> clips)
    {
        titles.Clear();
        foreach (var (value, title) in clips) titles[value] = title;
        chooser.choices = [.. clips.Select(c => c.Value)];
    }

    /// <summary>Показать состояние окна: клип, время, длину, что можно нажимать.</summary>
    public void Show(AnimState state)
    {
        foreach (var (name, picture) in pictures)
            if (state.Icons.TryGetValue(name, out var file)) picture.source = file;
        if (state.Icons.TryGetValue(state.Playing ? "pause" : "play", out var playing)) pictures["play"].source = playing;
        if (!chooser.choices.Contains(state.Clip)) chooser.choices = [.. chooser.choices, state.Clip];
        chooser.SetValueWithoutNotify(state.Clip);
        change.style.display = state.Convertible ? DisplayStyle.Flex : DisplayStyle.None;
        ShowTime(state.Time);
        length.SetValueWithoutNotify((float)state.Length);
        loop.SetValueWithoutNotify(state.Loop);
        foreach (VisualElement control in (VisualElement[])[key, flag, length, loop]) control.SetEnabled(state.Own);
    }

    public void ShowTime(double time) => clock.SetValueWithoutNotify((float)Math.Round(time, 3));

    /// <summary>Кнопка со значком: картинку (в цвете темы) присылает редактор вместе с состоянием.</summary>
    private Button Icon(string name, string tip, Action act)
    {
        var button = new Button(act) { tooltip = EditorWords.Of(tip) };
        button.AddToClassList("an-icon");
        var picture = new Image();
        pictures[name] = picture;
        button.Add(picture);
        return button;
    }

    private static Row Number(string label, FloatField field, Action<float> changed)
    {
        var row = new Row();
        row.AddToClassList("an-number");
        row.Add(new Label(EditorWords.Of(label)));
        field.RegisterValueChangedCallback(e => changed(e.newValue));
        row.Add(field);
        return row;
    }

    // --- имя события ----------------------------------------------------------------------------------

    /// <summary>Поле «имя события»: появляется по кнопке с флажком; Enter — добавить, Escape — передумать.</summary>
    private TextField EventName()
    {
        eventName.placeholder = EditorWords.Of("anim.event_name");
        eventName.AddToClassList("an-event-name");
        eventName.style.display = DisplayStyle.None;
        eventName.RegisterCallback<FocusOutEvent>(e =>
        {
            string name = eventName.value.Trim();
            eventName.style.display = DisplayStyle.None;
            if (!e.cancelled && name.Length > 0) EventWanted?.Invoke(name);
        });
        return eventName;
    }

    private void AskEvent()
    {
        eventName.SetValueWithoutNotify("");
        eventName.style.display = DisplayStyle.Flex;
        eventName.Focus();
    }
}
