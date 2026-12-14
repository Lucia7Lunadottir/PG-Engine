using System.Numerics;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Mixer;

/// <summary>Что полоска группы просит сделать: записывает окно — командами редактору (Ctrl+Z работает).</summary>
public interface IMixerEdits
{
    /// <summary>Поменять поле группы. merge — имя поля, когда его тянут ползунком: всё движение — одна отмена.</summary>
    void Change(string group, string field, object value, string merge = "");

    void Effect(string group, string effect, bool on);

    void Remove(string group);

    /// <summary>Показать меню у этой точки окна.</summary>
    void ShowMenu(PopupMenu menu, Vector2 at);
}

/// <summary>
/// Одна группа микшера: название и «＋» (эффекты), полоска уровня, громкость, децибелы, M (выключить) и S (слушать
/// только её), ниже — включённые эффекты с ручками.
/// </summary>
public sealed class MixerStrip : VisualElement
{
    private readonly IMixerEdits edits;
    private readonly MixSlider fader = new(vertical: true, 0, 1.5, 1);
    private readonly VisualElement level = new();
    private readonly Label number = new();
    private readonly Button mute = new() { text = "M" };
    private readonly Button solo = new() { text = "S" };
    private readonly Dictionary<string, MixSlider> knobs = [];
    private DropdownField? duck;
    private MixGroup group;

    public MixerStrip(MixGroup group, IMixerEdits edits)
    {
        (this.group, this.edits) = (group, edits);
        AddToClassList("mx-strip");
        Add(Head());
        Add(Middle());
        foreach (var effect in group.Effects) Effect(effect);
        Show(group);
    }

    public string Name => group.Name;

    /// <summary>Из чего полоска собрана: другая — строить заново.</summary>
    public string Shape => group.Shape;

    public MixSlider Fader => fader;

    /// <summary>Ручка эффекта по имени поля группы («reverb», «room_size»); null — эффект выключен.</summary>
    public MixSlider? Knob(string field) => knobs.GetValueOrDefault(field);

    /// <summary>Насколько громко сейчас (0…1), как показывает полоска уровня: 60 децибел на всю высоту.</summary>
    public double Level { get; private set; }

    private Row Head()
    {
        var head = new Row();
        head.AddToClassList("mx-head");
        var title = new Label(group.Name);
        title.AddToClassList("mx-title");
        var more = new Button { text = "＋", tooltip = EditorWords.Of("mixer.effect") };
        more.clicked += () => edits.ShowMenu(Menu(), new Vector2(more.layout.x, more.layout.y + more.layout.height));
        head.Add(title);
        head.Add(more);
        return head;
    }

    private Row Middle()
    {
        var middle = new Row();
        middle.AddToClassList("mx-middle");
        middle.style.alignItems = Align.Stretch;
        var meter = new VisualElement();
        meter.AddToClassList("mx-meter");
        level.AddToClassList("mx-level");
        meter.Add(level);
        fader.Changed += value => edits.Change(group.Name, "volume", Math.Round(value, 3), merge: "volume");
        var side = new VisualElement();
        side.AddToClassList("mx-side");
        mute.tooltip = EditorWords.Of("mixer.mute");
        solo.tooltip = EditorWords.Of("mixer.solo");
        mute.clicked += () => edits.Change(group.Name, "mute", !group.Mute);
        solo.clicked += () => edits.Change(group.Name, "solo", !group.Solo);
        side.Add(number);
        side.Add(mute);
        if (!group.Master) side.Add(solo);
        middle.Add(meter);
        middle.Add(fader);
        middle.Add(side);
        return middle;
    }

    /// <summary>Включённый эффект: подпись, «×» (выключить) и его ручки; у «Тише, пока звучит…» — ещё выбор группы.</summary>
    private void Effect(MixEffect effect)
    {
        var line = new Row();
        line.AddToClassList("mx-effect");
        var title = new Label(effect.Title);
        title.AddToClassList("mx-effect-title");
        line.Add(title);
        line.Add(new Button(() => edits.Effect(group.Name, effect.Name, false)) { text = "×" });
        Add(line);
        if (effect.Name == "duck")
        {
            duck = new DropdownField(null, [.. group.Others], Math.Max(0, group.Others.ToList().IndexOf(group.DuckBy)));
            duck.RegisterValueChangedCallback(e => edits.Change(group.Name, "duck_by", e.newValue));
            Add(duck);
        }
        foreach (var knob in effect.Knobs)
        {
            var slider = new MixSlider(vertical: false, knob.Low, knob.High, knob.Usual) { tooltip = knob.Tip };
            slider.Changed += value => edits.Change(group.Name, knob.Field, Math.Round(value, 4), merge: knob.Field);
            knobs[knob.Field] = slider;
            Add(slider);
        }
    }

    /// <summary>Показать значения группы (полоска та же: ползунок под мышью не пересоздаётся).</summary>
    public void Show(MixGroup now)
    {
        group = now;
        fader.Show(now.Volume);
        number.text = MixGroup.Decibels(now.Volume) + " dB";
        mute.EnableInClassList("an-on", now.Mute);
        solo.EnableInClassList("an-on", now.Solo);
        foreach (var knob in now.Effects.SelectMany(e => e.Knobs))
            if (knobs.TryGetValue(knob.Field, out var slider)) slider.Show(knob.Value);
        if (duck is not null && now.Others.Contains(now.DuckBy)) duck.SetValueWithoutNotify(now.DuckBy);
    }

    /// <summary>Громкость сейчас в идущей игре: зелёное — хорошо, красное — перегруз.</summary>
    public void ShowLevel(double loud)
    {
        Level = Math.Clamp(1 + 20 * Math.Log10(Math.Max(loud, 1e-4)) / 60, 0, 1);
        level.style.height = Length.Percent((float)(Level * 100));
    }

    /// <summary>Меню «＋»: эффекты (галочка — включён), «Слушается зон с эхом», «Удалить группу».</summary>
    public PopupMenu Menu()
    {
        var menu = new PopupMenu();
        foreach (var (effect, title, on) in group.Menu)
            menu.Add((on ? "✓ " : "   ") + title, () => edits.Effect(group.Name, effect, !on));
        if (group.Master) return menu;
        menu.AddSeparator();
        menu.Add((group.Zones ? "✓ " : "   ") + EditorWords.Of("mixer.zones"), () => edits.Change(group.Name, "zones", !group.Zones));
        menu.Add("   " + EditorWords.Of("mixer.remove"), () => edits.Remove(group.Name));
        return menu;
    }
}
