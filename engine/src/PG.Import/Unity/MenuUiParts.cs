using System.Text.Json.Nodes;

namespace PG.Import.Unity;

/// <summary>Её меню и настройки (пакет com.pg.menu, скрипты звука и графики) → встроенное движка. Сами части — ниже.</summary>
internal static class MenuCalls
{
    /// <summary>
    /// Методы её скриптов меню (пакет com.pg.menu, настройки звука и графики) → встроенные вызовы движка:
    /// «Класс.Метод» Unity → наш вызов. Цель не задана (в префабе её подставляла сцена) — вызывается у самого объекта.
    /// </summary>
    internal static readonly Dictionary<string, string> Known = new()
    {
        ["Menu.NewGame"] = "Object.LoadScene", ["Menu.Continue"] = "Object.LoadScene", ["Menu.Restart"] = "Object.RestartScene", ["Menu.OnQuit"] = "Object.Quit",
        ["Selectable.Select"] = "Object.Select", ["Button.Select"] = "Object.Select", ["Toggle.Select"] = "Object.Select", ["Slider.Select"] = "Object.Select", ["ButtonWithText.Select"] = "Object.Select",
        ["AudioSettings.OnMasterSoundChange"] = "Settings.MasterVolumeDecibels", ["AudioSettings.OnMusicSoundChange"] = "Settings.MusicVolumeDecibels",
        ["AudioSettings.OnEffectsSoundChange"] = "Settings.EffectsVolumeDecibels", ["AudioSettings.OnVoiceSoundChange"] = "Settings.VoiceVolumeDecibels",
        ["AudioSettings.OnEnviromentSoundChange"] = "Settings.EnvironmentVolumeDecibels", ["AudioSettings.OnEnvironmentSoundChange"] = "Settings.EnvironmentVolumeDecibels",
        ["GraphicsSettings.OnTextureResolutionChange"] = "Settings.TextureQuality", ["GraphicsSettings.OnRenderScaleChange"] = "Settings.RenderScale",
        ["GraphicsSettings.OnLODChange"] = "Settings.Detail", ["GraphicsSettings.OnPostProcessingChange"] = "Settings.PostProcessing",
        ["GraphicsSettings.OnShadowDistanceChange"] = "Settings.ShadowDistanceLevel", ["GraphicsSettings.OnShadowQualityChange"] = "Settings.ShadowLevel",
        ["GraphicsSettings.OnVSyncChange"] = "Settings.VSync", ["LocalizationChanger.OnLanguageChange"] = "Object.SetLanguage",
        ["LocalizationManager.SetLanguage"] = "Object.SetLanguage",
    };

    /// <summary>Её UIShowHide: показать или спрятать панель (её въезд и выезд пока без анимации) — включить или выключить объект.</summary>
    internal static readonly Dictionary<string, bool> ShowHide = new() { ["UIShowHide.Show"] = true, ["UIShowHide.Hide"] = false };

    /// <summary>Вызовы, которые у нас делает сам список (Dropdown): режим окна, разрешение, язык.</summary>
    internal static readonly Dictionary<string, string> ListJobs = new()
    {
        ["GraphicsSettings.OnFullscreenDropdown"] = "ScreenModeList", ["GraphicsSettings.OnResolutionDropdown"] = "ResolutionList",
        ["LocalizationChanger.OnLanguageChange"] = "LanguageList", ["LocalizationManager.SetLanguage"] = "LanguageList",
    };

    /// <summary>«Класс.Метод» вызовов события, как в Unity (без перевода).</summary>
    internal static IEnumerable<string> CallNames(JsonNode? value) =>
        (((value as JsonObject)?["m_PersistentCalls"] as JsonObject)?["m_Calls"] as JsonArray ?? []).OfType<JsonObject>()
        .Select(call => $"{UnityYaml.Text(call["m_TargetAssemblyTypeName"]).Split(',')[0].Split('.')[^1]}.{UnityYaml.Text(call["m_MethodName"])}");

}

/// <summary>
/// Выпадающий список TextMeshPro и старый Dropdown. Варианты — из m_Options; список-шаблон (Template) Unity — как был,
/// выключенный: наш список рисует варианты сам. Её списки режима окна, разрешения и языка — встроенные списки движка.
/// </summary>
public sealed class DropdownPart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["TMP_Dropdown", "Dropdown", "TMP_DropdownWithText"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var options = ((data["m_Options"] as JsonObject)?["m_Options"] as JsonArray ?? []).OfType<JsonObject>().Select(o => UnityYaml.Text(o["m_Text"]));
        var jobs = MenuCalls.CallNames(data["m_OnValueChanged"]).Where(MenuCalls.ListJobs.ContainsKey).ToList();
        foreach (var job in jobs) parts[MenuCalls.ListJobs[job]] = new JsonObject();
        parts["Dropdown"] = new JsonObject
        {
            ["Options"] = jobs.Count > 0 ? "" : string.Join('\n', options), ["Value"] = (int)UiParts.N(data["m_Value"]),
            ["Interactable"] = UiParts.N(data["m_Interactable"], 1) > .5, ["OnChange"] = UiParts.Events(ctx, data["m_OnValueChanged"], data, jobs),
        };
    }
}

/// <summary>Полоса прокрутки: ползунок (Handle), направление, значение и размер.</summary>
public sealed class ScrollbarPart : IUnityPart
{
    private static readonly string[] Directions = ["LeftToRight", "RightToLeft", "BottomToTop", "TopToBottom"];

    public IReadOnlyCollection<string> Scripts => ["Scrollbar"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["Scrollbar"] = new JsonObject
    {
        ["Value"] = UiParts.N(data["m_Value"]), ["Size"] = UiParts.N(data["m_Size"], 1), ["Direction"] = Directions[Math.Clamp((int)UiParts.N(data["m_Direction"]), 0, 3)],
        ["Interactable"] = UiParts.N(data["m_Interactable"], 1) > .5, ["Handle"] = ctx.IdOf(UnityGraph.Ref(data["m_HandleRect"])) ?? "",
        ["OnChange"] = UiParts.Events(ctx, data["m_OnValueChanged"], data),
    };
}

/// <summary>EventTrigger: номера событий Unity (EventTriggerType) → наши поля.</summary>
public sealed class EventTriggerPart : IUnityPart
{
    private static readonly Dictionary<int, string> Fields = new()
    {
        [0] = "OnPointerEnter", [1] = "OnPointerExit", [2] = "OnPointerDown", [3] = "OnPointerUp", [4] = "OnPointerClick",
        [9] = "OnSelect", [10] = "OnDeselect", [15] = "OnSubmit", [16] = "OnCancel",
    };

    public IReadOnlyCollection<string> Scripts => ["EventTrigger"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        var trigger = new JsonObject();
        foreach (var one in (data["m_Delegates"] as JsonArray ?? []).OfType<JsonObject>())
        {
            int id = (int)UiParts.N(one["eventID"], -1);
            if (!Fields.TryGetValue(id, out var field))
            {
                ctx.Lose($"EventTrigger: событие {id} (перетаскивание, колесо) пока не переносится");
                continue;
            }
            var calls = UiParts.Events(ctx, one["callback"], data);
            if (trigger[field] is JsonArray before) foreach (var call in calls.ToList()) before.Add(call!.DeepClone());
            else trigger[field] = calls;
        }
        parts["EventTrigger"] = trigger;
    }
}

/// <summary>
/// Просто Selectable (выбираемый геймпадом элемент без нажатия): у нас — кнопка без OnClick, с теми же цветами.
/// Её SelectableCell и SoundSelectable — так же.
/// </summary>
public sealed class SelectablePart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["Selectable", "SelectableCell", "SoundSelectable"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data)
    {
        if (parts.ContainsKey("Button")) return;
        var colors = data["m_Colors"] as JsonObject ?? [];
        parts["Button"] = new JsonObject
        {
            ["Interactable"] = UiParts.N(data["m_Interactable"], 1) > .5, ["HoverColor"] = UnityColors.Rgba(colors["m_HighlightedColor"]).Hex,
            ["PressedColor"] = UnityColors.Rgba(colors["m_PressedColor"]).Hex, ["DisabledColor"] = UnityColors.Rgba(colors["m_DisabledColor"]).Hex,
            ["FadeTime"] = UiParts.N(colors["m_FadeDuration"], .1),
        };
    }
}

/// <summary>Её CursorVisibleMenuChanger (пакет com.pg.menu): курсор свободен, пока меню открыто.</summary>
public sealed class MenuCursorPart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["CursorVisibleMenuChanger"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["MenuCursor"] = new JsonObject();
}

/// <summary>Её VersionSelector (пакет Menu): «{company}» и «{ver}» в надписи — компания и версия игры. У нас — VersionText.</summary>
public sealed class VersionTextPart : IUnityPart
{
    public IReadOnlyCollection<string> Scripts => ["VersionSelector"];

    public void Put(SceneContext ctx, JsonObject parts, JsonObject data) => parts["VersionText"] = new JsonObject();
}
