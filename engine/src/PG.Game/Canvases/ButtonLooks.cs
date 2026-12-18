using PG.Core;

namespace PG.UI;

/// <summary>
/// Вид кнопки в каждом состоянии, как аниматор кнопки с Transition = Animation в Unity. States — JSON:
/// <c>{"selected": [{"object": "id", "property": "Color", "value": "#6faaf8"}, {"object": "id", "property": "Active", "value": true}]}</c>.
/// Состояния: normal, hover, selected, pressed, disabled. Свойства: Color и Alpha — картинка объекта, Active — включён ли он,
/// X и Width — место и ширина в родителе. Из Unity переносится само; Transition у кнопки — Animation.
/// </summary>
[AddComponentMenu("interface")]
public record struct ButtonLooks : IComponent
{
    /// <summary>Вид по состояниям, JSON (в файле — объект, не строка: так копия префаба переводит номера объектов).</summary>
    [Kind("json")]
    public string States;

    internal static ButtonLooks Read(ComponentReader c)
    {
        var states = c.Json("States");
        bool given = states.ValueKind is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.String;
        return new() { States = !given ? "" : states.ValueKind == System.Text.Json.JsonValueKind.String ? states.GetString() ?? "" : states.GetRawText() };
    }
}
