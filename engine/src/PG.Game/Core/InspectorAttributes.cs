namespace PG;

// Атрибуты встроенных компонентов движка: как поле выглядит в «Свойствах» редактора.
// Сборка движка (engine/build.sh → PG.EditorHost --components) читает их и пишет описание для редактора
// (editor/pg_editor/data/generated/components.json). Руками это описание не правят — правят struct.
// Общие с компонентами проекта: [Header], [Tooltip], [Range], [Asset], [TextArea], [HideInInspector] (ScriptAttributes.cs).

/// <summary>
/// Компонент виден в «Добавить компонент» и в «Свойствах»: <c>[AddComponentMenu("audio")] public struct AudioSource : IComponent</c>.
/// Поля — открытые поля struct по порядку. Значение по умолчанию — <c>[Default]</c>, без него — ноль, пустая строка, false.
/// </summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class AddComponentMenuAttribute(string group = "") : Attribute
{
    /// <summary>
    /// Группа в «Добавить компонент»: render, physics, hero, crowd, audio, timeline, turns, interface; пусто — «Другое».
    /// <c>[AddComponentMenu("audio")]</c>.
    /// </summary>
    public string Group => group;
}

/// <summary>Число не меньше этого (без ползунка; с ползунком — [Range]).</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class MinAttribute(float value) : Attribute
{
    public float Value => value;
}

/// <summary>Число не больше этого (без ползунка; с ползунком — [Range]).</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class MaxAttribute(float value) : Attribute
{
    public float Value => value;
}

/// <summary>
/// Показывать поле, только если другое поле равно одному из значений: <c>[ShowIf("Spatial", true)]</c>,
/// <c>[ShowIf("Mode", "Baked", "Mixed")]</c>. Несколько [ShowIf] — должны выполняться все.
/// </summary>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
public sealed class ShowIfAttribute(string other, params object[] values) : Attribute
{
    public string Field => other;
    public object[] Values => values;
}

/// <summary>Наоборот: прятать поле, если другое поле равно одному из значений: <c>[HideIf("Model", "")]</c> — прятать, пока модели нет.</summary>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
public sealed class HideIfAttribute(string other, params object[] values) : Attribute
{
    public string Field => other;
    public object[] Values => values;
}

/// <summary>
/// Особое поле «Свойств», которое не понять по типу C#. Бывают:
/// sound — звук, clip — анимация, bone / bones — кость / кости модели, audio_group — группа микшера,
/// text_key — ключ перевода, materials — материалы модели по слотам, shapes — формы лица, ramp — кривая,
/// gradient — градиент, hidden — хранится в сцене, но не показывается, entity — объект сцены, event — событие,
/// input_action — действие вкладки «Управление».
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class KindAttribute(string kind) : Attribute
{
    public string Kind => kind;
}

/// <summary>Кнопка в «Свойствах» вместо значения: <c>[InspectorButton("bake_light")] public string Bake;</c> — команда редактора.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class InspectorButtonAttribute(string command) : Attribute
{
    public string Command => command;
}

/// <summary>Заполненное поле видно всегда, даже когда [ShowIf] его прячет: иначе его было бы не очистить.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class KeepShownAttribute : Attribute;

/// <summary>Полоса цветов под ползунком: "kelvin" — цвет света этой температуры.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class ColorStripAttribute(string kind) : Attribute
{
    public string Kind => kind;
}

/// <summary>Кривая по умолчанию — пары «время, значение»: <c>[CurveDefault(0, 1, 1, 0.25f)]</c>.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class CurveDefaultAttribute(params float[] pairs) : Attribute
{
    public float[] Pairs => pairs;
}

/// <summary>Градиент по умолчанию — тройки «время, цвет, прозрачность»: <c>[GradientDefault(0f, "#ffcc66", 0f, 1f, "#ff330d", 1f)]</c>.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class GradientDefaultAttribute(params object[] triples) : Attribute
{
    public object[] Triples => triples;
}

/// <summary>Список строк по умолчанию: <c>[DefaultList("Player", "Enemy")] public TeamName[] Teams;</c></summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class DefaultListAttribute(params string[] values) : Attribute
{
    public string[] Values => values;
}

/// <summary>Объект сцены, у которого есть этот компонент: <c>[OnlyWith("Animator")] public ObjectLink Target;</c></summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class OnlyWithAttribute(params string[] components) : Attribute
{
    public string[] Components => components;
}

/// <summary>
/// Поля страницы настроек в «Свойствах», не компонента: <c>[SettingsPage("material")]</c> — материал,
/// <c>"model"</c> — настройки модели, <c>"project/Game"</c> — страница настроек проекта. Описание пишет сборка движка
/// (<c>--settings</c>, data/generated/settings.json).
/// </summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class SettingsPageAttribute(string page) : Attribute
{
    public string Page => page;
}

/// <summary>
/// Без этих компонентов этот не работает: добавляешь его — редактор добавит и их, как RequireComponent в Unity.
/// <c>[RequireComponent("CharacterController", "GravityCharacter")]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class RequireComponentAttribute(params string[] components) : Attribute
{
    public string[] Components => components;
}

/// <summary>
/// Готовый набор значений компонента — кнопка над его полями в «Свойствах» («Закат», «Огонь»):
/// <c>[ComponentPreset("Sky", "sunset")] public static readonly Dictionary&lt;string, object&gt; Sunset = new() { ["Intensity"] = 0.8f };</c>
/// Подпись кнопки — перевод «preset.имя» (Sky → sunset).
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class ComponentPresetAttribute(string component, string name) : Attribute
{
    public string Component => component;
    public string Name => name;
}

/// <summary>
/// Текстовое поле — выбор из списка, который собирает редактор (переменные графа, компоненты проекта, типы…); можно вписать
/// своё. Имя списка — в <c>editor/pg_editor/core/logic/choices.py</c>: <c>[Kind("choice")] [ChoiceFrom("variables")] public string Name = "";</c>
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class ChoiceFromAttribute(string source) : Attribute
{
    public string Source => source;
}
