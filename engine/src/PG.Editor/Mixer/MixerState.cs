using System.Text.Json;

namespace PG.Editor.Mixer;

/// <summary>Ручка эффекта: какое поле группы крутит, в каких пределах и что стоит сейчас.</summary>
public sealed record MixKnob(string Field, double Low, double High, double Usual, double Value, string Tip);

/// <summary>Включённый эффект группы и его ручки.</summary>
public sealed record MixEffect(string Name, string Title, IReadOnlyList<MixKnob> Knobs);

/// <summary>Группа микшера, как её прислал редактор (команда mixer_state).</summary>
/// <param name="Name">Имя группы.</param>
/// <param name="Master">Главная группа: её нельзя удалить и слушать отдельно.</param>
/// <param name="Volume">Громкость: 1 — как записано, до 1,5.</param>
/// <param name="Mute">Выключена.</param>
/// <param name="Solo">Слушать только её.</param>
/// <param name="Zones">Слушается зон с эхом.</param>
/// <param name="DuckBy">Под какую группу делается тише («Тише, пока звучит…»).</param>
/// <param name="Others">Остальные группы — из них выбирают DuckBy.</param>
/// <param name="Effects">Включённые эффекты.</param>
/// <param name="Menu">Все эффекты для меню «＋»: имя, подпись, включён ли.</param>
public sealed record MixGroup(string Name, bool Master, double Volume, bool Mute, bool Solo, bool Zones, string DuckBy, IReadOnlyList<string> Others,
    IReadOnlyList<MixEffect> Effects, IReadOnlyList<(string Effect, string Title, bool On)> Menu)
{
    /// <summary>От чего зависит, из чего полоска собрана (а не что на ней стоит): сменилось — её надо строить заново.</summary>
    public string Shape => $"{Name}|{Master}|{string.Join(',', Effects.Select(e => e.Name))}|{string.Join(',', Others)}";

    /// <summary>Громкость в децибелах, как пишут на микшерах: «+0.0», «−6.0», «−∞».</summary>
    public static string Decibels(double volume) =>
        volume <= .001 ? "−∞" : (20 * Math.Log10(volume)).ToString("+0.0;−0.0", System.Globalization.CultureInfo.InvariantCulture);

    public static List<MixGroup> Read(JsonElement state) => [.. state.GetProperty("groups").EnumerateArray().Select(One)];

    private static string Text(JsonElement v) => v.GetString() ?? "";

    private static MixGroup One(JsonElement g) => new(
        Text(g.GetProperty("name")), g.GetProperty("master").GetBoolean(), g.GetProperty("volume").GetDouble(), g.GetProperty("mute").GetBoolean(),
        g.GetProperty("solo").GetBoolean(), g.GetProperty("zones").GetBoolean(), Text(g.GetProperty("duck_by")),
        [.. g.GetProperty("others").EnumerateArray().Select(Text)],
        [.. g.GetProperty("effects").EnumerateArray().Select(e => new MixEffect(Text(e.GetProperty("name")), Text(e.GetProperty("title")),
            [.. e.GetProperty("knobs").EnumerateArray().Select(k => new MixKnob(Text(k.GetProperty("field")), k.GetProperty("low").GetDouble(),
                k.GetProperty("high").GetDouble(), k.GetProperty("usual").GetDouble(), k.GetProperty("value").GetDouble(), Text(k.GetProperty("tip"))))]))],
        [.. g.GetProperty("menu").EnumerateArray().Select(m => (Text(m.GetProperty("effect")), Text(m.GetProperty("title")), m.GetProperty("on").GetBoolean()))]);
}
