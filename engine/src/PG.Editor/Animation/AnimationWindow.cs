using System.Numerics;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Animation;

/// <summary>
/// Окно «Анимация» на C#: посмотреть любой клип на выделенной модели и сделать свой.
/// Сверху — полоска (<see cref="AnimBar"/>), слева — что можно двигать (<see cref="AnimTargets"/>) и поле значения,
/// справа — лента ключей (<see cref="KeyLane"/>) или кривые выбранной дорожки (<see cref="CurveView"/>).
/// <para>
/// Клип лежит в документе редактора: окно спрашивает, что показывать (команда anim_state), а каждую правку просит
/// командой anim_… — поэтому Ctrl+Z отменяет и правки клипа. Поза модели в «Сцене» идёт за бегунком.
/// </para>
/// </summary>
public sealed class AnimationWindow : EditorWindow, ICurveEdits
{
    private AnimBar bar = null!;                // строится в CreateGUI: ей нужны слова перевода, а они приходят там
    private readonly AnimTargets targets = new();
    private readonly KeyLane lane = new();
    private readonly CurveView curves;
    private readonly VisualElement valueHost = new();
    private readonly System.Diagnostics.Stopwatch since = new();
    private AnimState state = AnimState.Empty;
    private PopupMenu? menu;
    private string shape = "";
    private string valueShape = "\0";
    private bool ticking;

    public AnimationWindow()
    {
        curves = new CurveView(this);
    }

    /// <summary>Что редактор сказал показывать.</summary>
    public AnimState State => state;

    public AnimBar Bar => bar;

    public AnimTargets Targets => targets;

    public KeyLane Lane => lane;

    public CurveView Curves => curves;

    /// <summary>Меню ключа кривой, которое сейчас показано (или показывалось последним).</summary>
    public PopupMenu? Menu => menu;

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    public override void CreateGUI()
    {
        titleContent = "Animation";
        EditorWords.Load([.. AnimBar.Words, "anim.curve_none", .. CurveView.Modes.Select(m => $"anim.curve_{m.Name}")]);
        bar = new AnimBar();
        var root = rootVisualElement;
        root.AddToClassList("an-window");
        root.Add(bar);
        var body = new Row();
        body.AddToClassList("an-body");
        body.style.alignItems = Align.Stretch;
        var left = new VisualElement();
        left.AddToClassList("an-left");
        valueHost.AddToClassList("an-value");
        left.Add(targets);
        left.Add(valueHost);
        curves.style.display = DisplayStyle.None;
        body.Add(left);
        body.Add(Split(left));
        body.Add(lane);
        body.Add(curves);
        root.Add(body);
        Wire();
        LoadClips();
        Load();
    }

    /// <summary>Граница между деревом и лентой: её тянут мышью — дерево шире или уже.</summary>
    private static VisualElement Split(VisualElement left)
    {
        var split = new VisualElement();
        split.AddToClassList("an-split");
        float grabbed = 0;
        split.RegisterCallback<PointerDownEvent>(e => grabbed = e.position.X - left.layout.width);
        split.RegisterCallback<PointerMoveEvent>(e =>
        {
            if (e.pressed) left.style.width = Math.Clamp(e.position.X - grabbed, 160, 700);
        });
        return split;
    }

    /// <summary>Что делать, когда в частях окна что-то нажали.</summary>
    private void Wire()
    {
        bar.ClipChosen += clip => Do("anim_open", new() { ["clip"] = clip });
        bar.ClipsWanted += LoadClips;
        bar.NewWanted += () =>
        {
            Do("anim_new");
            LoadClips();
        };
        bar.ConvertWanted += () =>
        {
            Do("anim_convert");
            LoadClips();
        };
        bar.PlayToggled += () => Do("anim_play", new() { ["on"] = !state.Playing });
        bar.KeyWanted += () => Do("anim_add_key");
        bar.EventWanted += name => Do("anim_add_event", new() { ["name"] = name });
        bar.TimeSet += Seek;
        bar.LengthSet += value => Do("anim_change", new() { ["length"] = value });
        bar.LoopSet += on => Do("anim_change", new() { ["loop"] = on });
        bar.CurvesToggled += on =>
        {
            lane.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
            curves.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        };
        targets.Picked += (kind, target) => Do("anim_pick", new() { ["kind"] = kind, ["target"] = target });
        lane.Scrubbed += Seek;
        lane.RowPicked += row => Do("anim_pick", new() { ["row"] = row });
        lane.KeyMoved += (row, old, now) => Do("anim_move_key", new() { ["row"] = row, ["old"] = old, ["new"] = now });
        lane.KeyRemoved += (row, time) => Do("anim_remove_key", new() { ["row"] = row, ["time"] = time });
        curves.Scrubbed += Seek;
        curves.MenuWanted += ShowMenu;
    }

    public override void OnSelectionChange() => Load();

    public override void OnHierarchyChange() => Load();

    // --- что показывать -------------------------------------------------------------------------------

    /// <summary>Клипы проекта — в список выбора.</summary>
    private void LoadClips()
    {
        try
        {
            var listed = Call("anim_clips");
            bar.ShowClips([.. listed.EnumerateArray().Select(pair => (pair[0].GetString() ?? "", pair[1].GetString() ?? ""))]);
        }
        catch (EditorException)
        {
        }
    }

    /// <summary>Спросить редактор, что показывать. Окно перестраивается, только если ответ другой.</summary>
    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("anim_state");
        }
        catch (EditorException)
        {
            return;
        }
        string now = answer.GetRawText();
        if (now == shape) return;
        shape = now;
        state = AnimState.Read(answer);
        bar.Show(state);
        targets.Show(state.Groups, state.Target);
        lane.Show(state.Rows, state.Length, state.Time);
        curves.Show(state.Track, state.Keys, state.Length, state.Smooth, state.Time);
        ShowValue(state.Value);
        if (state.Playing == ticking) return;
        ticking = state.Playing;
        since.Restart();
        KeepUpdating(ticking);
    }

    /// <summary>Под деревом: подсказка или поле значения выбранной дорожки — то же поле, что в «Свойствах».</summary>
    private void ShowValue(AnimValue value)
    {
        string wanted = $"{state.Track}|{value.Shape}";
        if (wanted == valueShape) return;
        valueShape = wanted;
        valueHost.Clear();
        if (value.Field is not { } field)
        {
            var note = new Label(value.Note);
            note.AddToClassList("pg-hint");
            valueHost.Add(note);
            return;
        }
        var slot = new FieldSlot(new SceneObject(value.Owner), value.Component, value.Name, () => Call("anim_value"), written => Do("anim_set", new() { ["value"] = Bridge.Plain(written ?? "") }));
        valueHost.Add(FieldMakers.For(field.Kind).Make(field, slot));
    }

    // --- время ----------------------------------------------------------------------------------------

    /// <summary>Поставить бегунок: поза в «Сцене» — в этот момент. Окно двигает только бегунок, остальное не перестраивает.</summary>
    private void Seek(double time)
    {
        JsonElement answer;
        try
        {
            answer = Call("anim_seek", new() { ["time"] = time });
        }
        catch (EditorException)
        {
            return;
        }
        double now = answer.GetProperty("time").GetDouble();
        state = state with { Time = now, Playing = answer.GetProperty("playing").GetBoolean() };
        shape = "";                                     // время в ответе редактора теперь другое
        bar.ShowTime(now);
        lane.ShowTime(now);
        curves.ShowTime(now);
    }

    /// <summary>Такт окна: пока играет, бегунок идёт по настоящим секундам. Дошёл до конца — по кругу или стоп.</summary>
    public override void Update()
    {
        if (!state.Playing) return;
        double time = state.Time + since.Elapsed.TotalSeconds;
        since.Restart();
        if (time > state.Length)
        {
            if (state.Own && !state.Loop)
            {
                Seek(state.Length);
                Do("anim_play", new() { ["on"] = false });
                return;
            }
            time %= state.Length;
        }
        Seek(time);
    }

    // --- правки ---------------------------------------------------------------------------------------

    /// <summary>Попросить редактор о правке и показать, что получилось.</summary>
    private void Do(string name, Dictionary<string, object?>? with = null)
    {
        try
        {
            Call(name, with);
        }
        catch (EditorException)
        {
        }
        Load();
    }

    public void Drag(IReadOnlyList<object?[]> moves, string gesture) => Do("anim_curve_drag", new() { ["moves"] = moves, ["merge"] = gesture });

    public void Mode(IReadOnlyList<double> times, object mode, string gesture) => Do("anim_curve_mode", new() { ["times"] = times, ["mode"] = mode, ["merge"] = gesture });

    public void Drop(IReadOnlyList<double> times) => Do("anim_curve_drop", new() { ["times"] = times });

    public void Add(double time) => Do("anim_curve_add", new() { ["time"] = time });

    private void ShowMenu(PopupMenu built, Vector2 at)
    {
        menu?.Close();
        menu = built;
        built.Show(rootVisualElement, at);
    }
}
