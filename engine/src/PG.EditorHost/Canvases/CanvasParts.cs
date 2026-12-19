using PG.Core;
using PG.UI;

namespace PG.EditorHost;

/// <summary>Всё, из чего сделан один элемент холста. Сравнивается целиком: не изменилось — элемент не трогаем.</summary>
public record struct CanvasParts
{
    public bool Active, Mask, Scroll, HasButton, Interactable, IsOn, Password;

    /// <summary>У прокрутки своя полоса (ScrollRect.VerticalBar или HorizontalBar): тонкую полоску движка не рисовать.</summary>
    public bool OwnBar;
    public RectTransform Rect;
    public CanvasGroup? Group;
    public PG.UI.Image? Image;
    public PG.UI.Text? Text;
    public PG.UI.Shadow? Shadow;
    public PG.UI.Outline? Outline;
    public LayoutGroup? Layout;
    public ContentSizeFitter? Fitter;
    public LayoutElement? Element;
    public System.Numerics.Vector3 Hover, Selected, Pressed, Disabled;
    public float HoverScale, SelectedScale, Fade, Value, Min, Max;

    /// <summary>Как кнопка показывает состояние (ButtonTransition) и её картинки на состояния.</summary>
    public ButtonTransition Transition;
    public string HoverSprite, SelectedSprite, PressedSprite, DisabledSprite;

    /// <summary>Вид на состояния (ButtonLooks.States, JSON) у кнопки с Transition = Animation; пусто — нет.</summary>
    public string Looks;

    /// <summary>Сдвиг вида от состояния кнопки (ButtonLooks «X») и за сколько секунд он и цвет меняются.</summary>
    public System.Numerics.Vector2 Shift;
    public float LookFade;

    /// <summary>Видимость от состояния кнопки: значок не включается резко, а проявляется (1 — виден).</summary>
    public float LookOpacity;

    /// <summary>Соседи для геймпада — id объектов; пусто — ближайшая кнопка в ту сторону.</summary>
    public string NavUp, NavDown, NavLeft, NavRight;

    /// <summary>Связь Edge: атрибуты edge-* одной строкой (CanvasEdge); пусто — не связь.</summary>
    public string Edge;

    /// <summary>У холста: какой объект выбран первым, когда меню открыли геймпадом или стрелками (Canvas.FirstSelected).</summary>
    public string FirstSelected;

    /// <summary>Ряд вкладок (TabBar) и холст, который слушает «Назад» (Canvas.OnBack).</summary>
    public bool Tabs, Back;

    /// <summary>Действия «Управления», которыми листаются вкладки (TabBar.Previous / Next); пусто — Q/E и бамперы.</summary>
    public string TabPrevious, TabNext;

    /// <summary>Кнопки вкладок по порядку (TabBar.Tabs) — id объектов через пробел; пусто — все кнопки ряда.</summary>
    public string TabList;

    /// <summary>"", button, slider, toggle, input, list.</summary>
    public string Control;

    /// <summary>Слова поля или списка, подсказка, варианты.</summary>
    public string Words, Hint, Options;
    public bool Whole;
    public int MaxLength;

    /// <summary>Чьи части двигает ползунок и прячет галочка.</summary>
    public string Fill, Handle, Mark;

    private static CanvasParts Empty => new()
    {
        Control = "",
        Words = "",
        Hint = "",
        Options = "",
        Fill = "",
        Handle = "",
        Mark = "",
        Edge = "",
        TabPrevious = "",
        TabNext = "",
        TabList = "",
        Interactable = true,
        HoverScale = 1,
        SelectedScale = 1,
        HoverSprite = "",
        SelectedSprite = "",
        PressedSprite = "",
        DisabledSprite = "",
        NavUp = "",
        NavDown = "",
        NavLeft = "",
        NavRight = "",
        FirstSelected = "",
        Looks = "",
        LookOpacity = 1,
    };

    /// <summary>Соседи кнопки и вкладки, «Назад» холста — из записи сцены: там ссылки на объекты лежат как id.</summary>
    private void Links(EntityRecord record)
    {
        string Text(string component, string field) => record.Components.TryGetValue(component, out var json) ? new ComponentReader(json).Text(field, "") : "";
        // соседи — у того выбираемого, что есть на объекте: кнопки, ползунка, галочки, поля, списка
        string[] controls = [CanvasComponents.Button, nameof(Slider), nameof(Toggle), nameof(InputField), nameof(Dropdown)];
        string Nav(string field) => controls.Select(c => Text(c, field)).FirstOrDefault(v => v.Length > 0) ?? "";
        (NavUp, NavDown, NavLeft, NavRight) = (Nav("NavUp"), Nav("NavDown"), Nav("NavLeft"), Nav("NavRight"));
        FirstSelected = Text(nameof(Canvas), "FirstSelected");
        Edge = CanvasEdge.Attributes(record);
        Tabs = record.Components.ContainsKey(nameof(TabBar));
        (TabPrevious, TabNext) = (Text(nameof(TabBar), "Previous"), Text(nameof(TabBar), "Next"));
        TabList = record.Components.TryGetValue(nameof(TabBar), out var bar) ? string.Join(' ', TabBar.TabIds(new ComponentReader(bar))) : "";
        Back = HasCalls(record, nameof(Canvas), "OnBack") || HasCalls(record, nameof(EventTrigger), "OnCancel");
        OwnBar = Text(nameof(ScrollRect), "VerticalBar").Length > 0 || Text(nameof(ScrollRect), "HorizontalBar").Length > 0;
    }

    /// <summary>В компоненте есть событие и в нём хоть один вызов.</summary>
    private static bool HasCalls(EntityRecord record, string component, string field) =>
        record.Components.TryGetValue(component, out var json) && json.ValueKind == System.Text.Json.JsonValueKind.Object
        && json.TryGetProperty(field, out var calls) && calls.ValueKind == System.Text.Json.JsonValueKind.Array && calls.GetArrayLength() > 0;

    /// <summary>Из файла сцены: для дизайнера.</summary>
    public static CanvasParts Read(EntityRecord record)
    {
        ComponentReader? Find(string name) => record.Components.TryGetValue(name, out var json) ? new ComponentReader(json) : null;
        T? Part<T>(string name, Func<ComponentReader, T> read) where T : struct => Find(name) is { } c ? read(c) : null;
        var p = Empty with
        {
            Active = record.Active,
            Rect = Part(nameof(RectTransform), RectTransform.Read) ?? RectTransform.Read(default),
            Group = Part(nameof(CanvasGroup), CanvasGroup.Read),
            Image = Part(nameof(PG.UI.Image), PG.UI.Image.Read),
            Text = Part(nameof(PG.UI.Text), PG.UI.Text.Read),
            Shadow = Part(nameof(PG.UI.Shadow), PG.UI.Shadow.Read),
            Outline = Part(nameof(PG.UI.Outline), PG.UI.Outline.Read),
            Fitter = Part(nameof(ContentSizeFitter), ContentSizeFitter.Read),
            Element = Part(nameof(LayoutElement), LayoutElement.Read),
            Mask = Find(nameof(PG.UI.Mask)) is not null,
            Scroll = Find(nameof(ScrollRect)) is not null,
            Layout = Part(CanvasComponents.Horizontal, c => LayoutGroup.Read(c, GroupKind.Row)) ?? Part(CanvasComponents.Vertical, c => LayoutGroup.Read(c, GroupKind.Column)) ?? Part(CanvasComponents.Grid, c => LayoutGroup.Read(c, GroupKind.Grid)),
        };
        if (Part(nameof(LocalizeText), LocalizeText.Read) is { } words) p.Use(words);
        if (Find(nameof(VersionText)) is not null) p.UseVersion();
        if (Part(CanvasComponents.Button, UiButton.Read) is { } button) p.Use(button);
        if (Part(nameof(ButtonLooks), ButtonLooks.Read) is { } looks) p.Looks = looks.States ?? "";
        if (Part(nameof(Slider), Slider.Read) is { } slider)
            p.Use(slider, Find(nameof(Slider))!.Value.Text("Fill", ""), Find(nameof(Slider))!.Value.Text("Handle", ""));
        if (Part(nameof(Toggle), Toggle.Read) is { } toggle)
            p.Use(toggle, Find(nameof(Toggle))!.Value.Text("Mark", ""));
        if (Part(nameof(InputField), InputField.Read) is { } input) p.Use(input);
        if (Part(nameof(Dropdown), Dropdown.Read) is { } list) p.Use(list);
        p.Links(record);
        return p;
    }

    /// <summary>Из идущей игры. record — откуда ссылки на части ползунка.</summary>
    public static CanvasParts Read(Friflo.Engine.ECS.Entity e, EntityRecord record)
    {
        static T? Part<T>(Friflo.Engine.ECS.Entity e) where T : struct, Friflo.Engine.ECS.IComponent => e.HasComponent<T>() ? e.GetComponent<T>() : null;
        string Link(string component, string field) => record.Components.TryGetValue(component, out var json) ? new ComponentReader(json).Text(field, "") : "";
        var p = Empty with
        {
            Active = e.Enabled,
            Rect = Part<RectTransform>(e) ?? default,
            Group = Part<CanvasGroup>(e),
            Image = Part<PG.UI.Image>(e),
            Text = Part<PG.UI.Text>(e),
            Shadow = Part<PG.UI.Shadow>(e),
            Outline = Part<PG.UI.Outline>(e),
            Layout = Part<LayoutGroup>(e),
            Fitter = Part<ContentSizeFitter>(e),
            Element = Part<LayoutElement>(e),
            Mask = e.HasComponent<PG.UI.Mask>(),
            Scroll = e.HasComponent<ScrollRect>(),
        };
        if (e.HasComponent<LocalizeText>()) p.Use(e.GetComponent<LocalizeText>());
        if (e.HasComponent<VersionText>()) p.UseVersion();
        if (e.HasComponent<LocalizeImage>() && p.Image is { } image)
            p.Image = image with { Sprite = new TextureLink(Localization.FileFor(image.Sprite.Path)) };
        if (e.HasComponent<UiButton>()) p.Use(e.GetComponent<UiButton>());
        if (e.HasComponent<ButtonLooks>()) p.Looks = e.GetComponent<ButtonLooks>().States ?? "";
        if (e.HasComponent<Slider>())
            p.Use(e.GetComponent<Slider>(), Link(nameof(Slider), "Fill"), Link(nameof(Slider), "Handle"));
        if (e.HasComponent<Toggle>()) p.Use(e.GetComponent<Toggle>(), Link(nameof(Toggle), "Mark"));
        if (e.HasComponent<InputField>()) p.Use(e.GetComponent<InputField>());
        if (e.HasComponent<Dropdown>()) p.Use(e.GetComponent<Dropdown>());
        if (e.HasComponent<LanguageList>() && Localization.Languages.Count > 0)
            (p.Options, p.Words) = (string.Join('\n', Localization.Languages.Select(Localization.NameOf)), Localization.NameOf(Localization.Language));
        if (e.HasComponent<ScreenModeList>())
            (p.Options, p.Words) = (string.Join('\n', ScreenModes), ScreenModes[PG.Settings.PlayerOptions.Fullscreen == false ? 1 : 0]);
        if (e.HasComponent<ResolutionList>() && PG.Settings.PlayerOptions.Resolutions.Count > 0)
        {
            var all = PG.Settings.PlayerOptions.Resolutions.Select(r => $"{r.Width} × {r.Height}").ToArray();
            var now = PG.Settings.PlayerOptions.Resolution is { } r ? $"{r.Width} × {r.Height}" : all[^1];
            (p.Options, p.Words) = (string.Join('\n', all), now);
        }
        p.Links(record);
        return p;
    }

    /// <summary>Что показывает список режима окна (ScreenModeList): на языке игрока, русском или английском.</summary>
    public static string[] ScreenModes => Localization.Language.StartsWith("ru", StringComparison.OrdinalIgnoreCase) ? ["Полный экран", "Окно"] : ["Fullscreen", "Windowed"];

    private void Use(in LocalizeText words)
    {
        if (Text is { } text && words.Key is { Length: > 0 })
            Text = text with { Value = Localization.Get(words.Key, text.Value) };
    }

    private void UseVersion()
    {
        if (Text is { } text) Text = text with { Value = VersionText.Fill(text.Value ?? "") };
    }

    private void Use(in UiButton b)
    {
        (HasButton, Control, Interactable, Hover, Selected, Pressed, Disabled, HoverScale, SelectedScale, Fade, Transition) =
            (true, "button", b.Interactable, b.HoverColor, b.SelectedColor, b.PressedColor, b.DisabledColor, b.HoverScale, b.SelectedScale, b.FadeTime, b.Transition);
        (HoverSprite, SelectedSprite, PressedSprite, DisabledSprite) = (b.HoverSprite ?? "", b.SelectedSprite ?? "", b.PressedSprite ?? "", b.DisabledSprite ?? "");
    }

    private void Use(in Slider s, string fill, string handle) => (Control, Interactable, Value, Min, Max, Whole, Fill, Handle) = ("slider", s.Interactable, s.Value, s.Min, s.Max, s.Whole, fill, handle);

    private void Use(in Toggle t, string mark) => (Control, Interactable, IsOn, Mark) = ("toggle", t.Interactable, t.IsOn, mark);

    private void Use(in InputField f) => (Control, Interactable, Words, Hint, Password, MaxLength) = ("input", f.Interactable, f.Value ?? "", f.Placeholder ?? "", f.Password, f.MaxLength);

    private void Use(in Dropdown d)
    {
        var all = d.All.Select(option => Localization.Get(option, option)).ToArray();      // вариант — ключ таблицы переводов или готовые слова
        (Control, Interactable, Options, Words) = ("list", d.Interactable, string.Join('\n', all), all.Length > 0 ? all[Math.Clamp(d.Value, 0, all.Length - 1)] : "");
    }
}
