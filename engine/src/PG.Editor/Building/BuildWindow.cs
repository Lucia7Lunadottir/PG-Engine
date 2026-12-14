using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Building;

/// <summary>
/// Окно «Сборка игры» на C#: слева профили сборки, справа настройки выбранного (система, папка, Scripting Defines, размер
/// окна, графические API, галочки, сцены), внизу ход сборки и кнопки. Название, значок и версия игры — в окне «Настройки».
/// <para>
/// Профили хранит и собирает игру редактор: окно спрашивает build_state, а правки просит командами build_edit,
/// build_profile, build_start… Форма строится заново, только если поменялась она сама; ход сборки обновляется на месте.
/// </para>
/// </summary>
public sealed class BuildWindow : EditorWindow
{
    private readonly VisualElement formHost = new();
    private readonly Label status = new();
    private readonly ProgressBar bar = new();
    private readonly Label shaders = new();
    private readonly Button open = new();
    private readonly Button stop = new();
    private readonly Button only = new();
    private readonly Button run = new();
    private readonly CheckList profiles = new() { Reorders = false };
    private readonly CheckList graphics = new();
    private readonly CheckList scenes = new();
    private BuildForm? form;
    private string formShape = "";
    private int renaming = -1;

    /// <summary>Форма, как её прислал редактор; null — окно сборки в редакторе ещё не открывали.</summary>
    public BuildForm? Form => form;

    public CheckList Scenes => scenes;

    public CheckList Graphics => graphics;

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    private static readonly string[] Words =
    [
        "edit.rename", "build.game", "build.profile_add", "build.profile_remove", "build.defines", "build.defines_example", "build.defines_hint", "build.folder",
        "build.size", "build.graphics", "build.graphics_auto", "build.scenes", "build.first", "build.open", "build.stop", "build.build", "build.run",
        "build.shaders_shaders", "build.shaders_variants", "build.shaders_total", "build.shaders_passed", "build.shaders_left", "build.shaders_rough",
    ];

    public override void CreateGUI()
    {
        titleContent = "Build";
        EditorWords.Load(Words);
        var root = rootVisualElement;
        root.AddToClassList("bd-window");
        formHost.AddToClassList("bd-form");
        root.Add(formHost);
        status.AddToClassList("bd-status");
        shaders.AddToClassList("bd-shaders");
        root.Add(status);
        root.Add(bar);
        root.Add(shaders);
        root.Add(Buttons());
        profiles.Chosen += index => Do("build_profile", new() { ["do"] = "choose", ["index"] = index });
        graphics.Toggled += (key, on) => Edit("graphics", BuildForm.Checked(graphics.Items, key, on));
        graphics.Moved += (from, to) => Edit("graphics", BuildForm.Checked(BuildForm.Reordered(graphics.Items, from, to)));
        scenes.Toggled += (key, on) => Edit("scenes", BuildForm.Checked(scenes.Items, key, on));
        scenes.Moved += (from, to) => Edit("scenes", BuildForm.Checked(BuildForm.Reordered(scenes.Items, from, to)));
        Load();
    }

    public override void OnHierarchyChange() => Load();

    private Row Buttons()
    {
        var row = new Row();
        row.AddToClassList("bd-buttons");
        (open.text, stop.text, only.text, run.text) = (EditorWords.Of("build.open"), EditorWords.Of("build.stop"), EditorWords.Of("build.build"), EditorWords.Of("build.run"));
        open.clicked += () => Do("build_show", new() { ["what"] = "folder" });
        stop.clicked += () => Do("build_stop");
        only.clicked += () => Do("build_start", new() { ["run"] = false });
        run.clicked += () => Do("build_start", new() { ["run"] = true });
        var gap = new VisualElement();
        gap.style.flexGrow = 1;
        row.Add(open);
        row.Add(gap);
        row.Add(stop);
        row.Add(only);
        row.Add(run);
        return row;
    }

    // --- что показывать -------------------------------------------------------------------------------

    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("build_state");
        }
        catch (EditorException)
        {
            return;                                     // окно сборки в редакторе ещё не открывали
        }
        string shape = answer.GetProperty("form").GetRawText();
        if (shape != formShape)
        {
            formShape = shape;
            form = BuildForm.Read(answer.GetProperty("form"));
            Rebuild(form);
        }
        Show(BuildProgress.Read(answer.GetProperty("progress")));
    }

    /// <summary>Ход сборки: строка «что сейчас», полоса с процентами, табличка шейдеров, какие кнопки доступны.</summary>
    private void Show(BuildProgress progress)
    {
        status.text = progress.Status;
        bar.value = progress.Part * 100;
        bar.title = $"{progress.Part * 100:0}%";
        bar.style.display = progress.Busy ? DisplayStyle.Flex : DisplayStyle.None;
        stop.style.display = progress.Busy ? DisplayStyle.Flex : DisplayStyle.None;
        shaders.text = progress.Shaders is { } counts ? ShaderTable(counts) : "";
        shaders.style.display = progress.Shaders is null ? DisplayStyle.None : DisplayStyle.Flex;
        only.SetEnabled(progress.CanBuild);
        run.SetEnabled(progress.CanRun);
        open.SetEnabled(progress.CanOpen);
        profiles.SetEnabled(!progress.Busy);
    }

    /// <summary>Шейдеры и их варианты: всего, прошло, осталось. «≈» — первая сборка: «всего» взято из кэша редактора.</summary>
    public static string ShaderTable(JsonElement counts)
    {
        bool exact = counts.GetProperty("exact").GetBoolean();
        string rough = exact ? "" : "≈ ";
        string Line(string title, int passed, int total) =>
            $"{EditorWords.Of(title)}:  {EditorWords.Of("build.shaders_total").ToLowerInvariant()} {rough}{total}  ·  " +
            $"{EditorWords.Of("build.shaders_passed").ToLowerInvariant()} {passed}  ·  {EditorWords.Of("build.shaders_left").ToLowerInvariant()} {rough}{Math.Max(total - passed, 0)}";
        string text = Line("build.shaders_shaders", counts.GetProperty("passed").GetInt32(), counts.GetProperty("total").GetInt32()) + "\n" +
                      Line("build.shaders_variants", counts.GetProperty("done").GetInt32(), counts.GetProperty("variants").GetInt32());
        return exact ? text : text + "\n" + EditorWords.Of("build.shaders_rough");
    }

    // --- форма ----------------------------------------------------------------------------------------

    private void Rebuild(BuildForm f)
    {
        formHost.Clear();
        formHost.Add(Top(f));
        var columns = new Row();
        columns.AddToClassList("bd-columns");
        columns.style.alignItems = Align.Stretch;
        columns.Add(Left(f));
        columns.Add(Right(f));
        formHost.Add(columns);
    }

    private Row Top(BuildForm f)
    {
        var top = new Row();
        var about = new Label(f.About);
        about.AddToClassList("bd-about");
        top.Add(about);
        top.Add(new Button(() => Do("build_show", new() { ["what"] = "game" })) { text = EditorWords.Of("build.game") });
        return top;
    }

    /// <summary>Слева: профили, «Добавить» и «Убрать»; двойной щелчок по названию — переименовать.</summary>
    private VisualElement Left(BuildForm f)
    {
        var left = new VisualElement();
        left.AddToClassList("bd-left");
        if (renaming >= 0 && renaming < f.Profiles.Count) left.Add(RenameField(f, renaming));
        profiles.Show([.. f.Profiles.Select((title, n) => new CheckItem(n.ToString(), title, n == f.Active))], f.Active);
        profiles.AddToClassList("bd-profiles");
        left.Add(profiles);
        var buttons = new Row();
        buttons.AddToClassList("bd-profile-buttons");
        buttons.Add(new Button(() =>
        {
            Do("build_profile", new() { ["do"] = "add" });
            renaming = form?.Active ?? -1;              // новый профиль сразу называют
            formShape = "";
            Load();
        }) { text = EditorWords.Of("build.profile_add") });
        var remove = new Button(() => Do("build_profile", new() { ["do"] = "remove" })) { text = EditorWords.Of("build.profile_remove") };
        remove.SetEnabled(f.Profiles.Count > 1);
        buttons.Add(remove);
        var rename = new Button(() =>
        {
            renaming = f.Active;
            formShape = "";
            Load();
        }) { text = "✎", tooltip = EditorWords.Of("edit.rename") };
        buttons.Add(rename);
        left.Add(buttons);
        return left;
    }

    /// <summary>Поле названия профиля: Enter — принять, Escape — оставить как было.</summary>
    private TextField RenameField(BuildForm f, int index)
    {
        var field = new TextField { value = f.Profiles[index] };
        field.AddToClassList("bd-rename");
        field.RegisterCallback<FocusOutEvent>(e =>
        {
            renaming = -1;
            formShape = "";
            if (!e.cancelled) Do("build_profile", new() { ["do"] = "rename", ["index"] = index, ["title"] = field.value });
            else Load();
        });
        field.Focus();
        return field;
    }

    private VisualElement Right(BuildForm f)
    {
        var right = new ScrollView();
        right.AddToClassList("bd-right");
        var targets = new Row();
        targets.AddToClassList("bd-targets");
        foreach (var (key, title) in f.Targets)
        {
            var button = new Button(() => Edit("target", key)) { text = title };
            button.AddToClassList("bd-target");
            button.EnableInClassList("an-on", key == f.Target);
            targets.Add(button);
        }
        right.Add(targets);
        var hint = new Label(EditorWords.Of("build.defines_hint"));
        hint.AddToClassList("pg-hint");
        right.Add(hint);
        right.Add(Typed("build.defines", f.Defines, "defines", EditorWords.Of("build.defines_example")));
        var place = new Row();
        var folder = Typed("build.folder", f.Folder, "folder", "");
        folder.style.flexGrow = 1;
        place.Add(folder);
        place.Add(new Button(() => Do("build_browse")) { text = "…" });
        right.Add(place);
        right.Add(Sizes(f));
        right.Add(GraphicsPart(f));
        foreach (var box in f.Boxes)
        {
            var toggle = new Toggle(box.Title) { value = box.On, tooltip = box.Tip };
            toggle.AddToClassList("bd-box");
            toggle.RegisterValueChangedCallback(e => Edit(box.Key, e.newValue));
            right.Add(toggle);
        }
        right.Add(Caption("build.scenes"));
        scenes.Show([.. f.Scenes.Select(s => s.Key == f.First ? s with { Title = $"{s.Title}   ← {EditorWords.Of("build.first")}" } : s)]);
        right.Add(scenes);
        return right;
    }

    private static Label Caption(string key)
    {
        var caption = new Label(EditorWords.Of(key));
        caption.AddToClassList("bd-caption");
        return caption;
    }

    /// <summary>Поле, которое принимают целиком (Enter или щелчок мимо), а не по букве: Defines и папка.</summary>
    private TextField Typed(string label, string value, string field, string placeholder)
    {
        var box = new TextField(EditorWords.Of(label)) { value = value, placeholder = placeholder };
        box.RegisterCallback<FocusOutEvent>(e =>
        {
            if (!e.cancelled && box.value != value) Edit(field, box.value);
        });
        return box;
    }

    private DropdownField Sizes(BuildForm f)
    {
        var names = f.Sizes.Select(s => $"{s.Width} × {s.Height}").ToList();
        int now = Math.Max(0, f.Sizes.ToList().IndexOf(f.Size));
        var sizes = new DropdownField(EditorWords.Of("build.size"), names, now);
        sizes.RegisterValueChangedCallback(e =>
        {
            int at = names.IndexOf(e.newValue);
            if (at >= 0) Do("build_edit", new() { ["values"] = new Dictionary<string, object> { ["width"] = f.Sizes[at].Width, ["height"] = f.Sizes[at].Height } });
        });
        return sizes;
    }

    /// <summary>Графические API: «Автоматически» или свой список с порядком (стрелки и перетаскивание); под ним — порядок и подсказка.</summary>
    private VisualElement GraphicsPart(BuildForm f)
    {
        var part = new VisualElement();
        part.AddToClassList("bd-graphics");
        part.Add(Caption("build.graphics"));
        var auto = new Toggle(EditorWords.Of("build.graphics_auto")) { value = f.AutoGraphics };
        auto.RegisterValueChangedCallback(e => Edit("auto_graphics", e.newValue));
        part.Add(auto);
        var row = new Row();
        row.style.alignItems = Align.FlexStart;
        graphics.Show(f.Graphics);
        graphics.SetEnabled(!f.AutoGraphics);
        graphics.style.flexGrow = 1;
        row.Add(graphics);
        var arrows = new VisualElement();
        arrows.AddToClassList("bd-arrows");
        foreach (var (text, step) in ((string, int)[])[("↑", -1), ("↓", 1)])
        {
            var arrow = new Button(() => graphics.MoveChosen(step)) { text = text };
            arrow.SetEnabled(!f.AutoGraphics);
            arrows.Add(arrow);
        }
        row.Add(arrows);
        part.Add(row);
        var hint = new Label();
        hint.AddToClassList("pg-hint");
        void Hint() => hint.text = f.GraphicsOrder + "\n" + (graphics.Current < f.Graphics.Count ? f.Graphics[graphics.Current].Tip : "");
        graphics.Chosen += _ => Hint();
        Hint();
        part.Add(hint);
        return part;
    }

    // --- правки ---------------------------------------------------------------------------------------

    private void Edit(string field, object value) => Do("build_edit", new() { ["values"] = new Dictionary<string, object> { [field] = value } });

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
}
