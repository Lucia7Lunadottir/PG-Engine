using System.Numerics;
using PG.Editor.Mixer;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Микшер на C#: ползунки (ровная шкала и «в разах»), полоска группы, её меню и уровень громкости.</summary>
public sealed class MixerTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    /// <summary>Запоминает, о чём полоска просила.</summary>
    private sealed class Edits : IMixerEdits
    {
        public List<string> Said = [];
        public PopupMenu? Shown;

        public void Change(string group, string field, object value, string merge = "") =>
            Said.Add(FormattableString.Invariant($"{group}.{field}={value}{(merge.Length > 0 ? " merge " + merge : "")}"));

        public void Effect(string group, string effect, bool on) => Said.Add($"{group} {effect} {on}");

        public void Remove(string group) => Said.Add($"remove {group}");

        public void ShowMenu(PopupMenu menu, Vector2 at) => Shown = menu;
    }

    private static readonly Vector2 Size = new(400, 500);

    private static UiDocument Page(VisualElement shown)
    {
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        VisualElement.Of(page.Root).Add(shown);
        page.Draw(Size);
        return page;
    }

    private static MixGroup Music(bool reverb = false) => new("Music", false, 1, false, false, true, "", ["Effects", "Voice"],
        reverb ? [new MixEffect("reverb", "Комната", [new MixKnob("reverb", 0, 1, .4, .4, ""), new MixKnob("room_size", 0, 1, .6, .6, "")])] : [],
        [("lowpass", "Глушить высокое", false), ("reverb", "Комната", reverb)]);

    private static Vector2 Middle(VisualElement e) => new(e.layout.x + e.layout.width / 2, e.layout.y + e.layout.height / 2);

    [Fact]
    public void SliderScalesEvenlyOrInRatiosForHertz()
    {
        var volume = new MixSlider(vertical: true, 0, 1.5, 1);
        Assert.Equal(.75, volume.ValueAt(.5), 6);
        Assert.Equal(.5, volume.PartOf(.75), 6);
        var hertz = new MixSlider(vertical: false, 100, 20000, 1500);         // 200 раз: середина шкалы — не 10 000 Гц
        Assert.Equal(Math.Sqrt(100 * 20000), hertz.ValueAt(.5), 3);
        Assert.Equal(.5, hertz.PartOf(Math.Sqrt(100 * 20000)), 6);
        Assert.Equal(100, hertz.ValueAt(-1));                                 // за край не уходит
        Assert.Equal("−∞", MixGroup.Decibels(0));
        Assert.Equal("+0.0", MixGroup.Decibels(1));
        Assert.Equal("−6.0", MixGroup.Decibels(.5012));
    }

    [Fact]
    public void FaderIsDraggedAsOneUndoAndDoubleClickResetsIt()
    {
        var edits = new Edits();
        var strip = new MixerStrip(Music(), edits);
        var page = Page(strip);
        var fader = strip.Fader;
        var top = new Vector2(fader.layout.x + 5, fader.layout.y + 2);
        var bottom = new Vector2(fader.layout.x + 5, fader.layout.y + fader.layout.height - 2);
        page.Mouse(bottom, true);
        page.Mouse(Middle(fader), true);
        page.Mouse(top, true);
        page.Mouse(top, false);
        Assert.Equal("Music.volume=0 merge volume", edits.Said[0]);          // у самого низа — тишина
        Assert.Equal("Music.volume=1.5 merge volume", edits.Said[^1]);       // у верха — полтора
        Assert.All(edits.Said, said => Assert.EndsWith("merge volume", said));     // всё движение — одна отмена
        var fresh = new Edits();                                              // новая полоска: прошлое нажатие не считается первым щелчком
        var again = new MixerStrip(Music(), fresh);
        var other = Page(again);
        other.Mouse(Middle(again.Fader), true);
        other.Mouse(Middle(again.Fader), false);
        Assert.Equal("Music.volume=0.75 merge volume", fresh.Said[^1]);       // один щелчок — куда щёлкнули
        other.Mouse(Middle(again.Fader), true);                               // второй сразу следом — обычная громкость
        other.Mouse(Middle(again.Fader), false);
        Assert.Equal("Music.volume=1 merge volume", fresh.Said[^1]);
    }

    [Fact]
    public void ButtonsEffectsMenuAndLevel()
    {
        var edits = new Edits();
        var strip = new MixerStrip(Music(reverb: true), edits);
        var page = Page(strip);
        var mute = strip.Query<Button>().First(b => b.text == "M");
        page.Mouse(Middle(mute), true);
        page.Mouse(Middle(mute), false);
        Assert.Equal("Music.mute=True", edits.Said[^1]);
        Assert.NotNull(strip.Knob("room_size"));                              // у включённого эффекта — ручки
        Assert.Null(strip.Knob("lowpass"));                                   // у выключенного — нет
        var menu = strip.Menu();
        string remove = "   " + PG.Editor.Inspector.EditorWords.Of("mixer.remove");      // слово или ключ: зависит от того, запущен ли редактор
        Assert.Equal(["   Глушить высокое", "✓ Комната", "", "✓ " + PG.Editor.Inspector.EditorWords.Of("mixer.zones"), remove], menu.Texts);
        menu.Choose("✓ Комната");
        Assert.Equal("Music reverb False", edits.Said[^1]);                   // включённый — выключить
        menu.Choose(remove);
        Assert.Equal("remove Music", edits.Said[^1]);
        var master = new MixerStrip(Music() with { Name = "Master", Master = true }, edits);
        Assert.DoesNotContain(remove, master.Menu().Texts);                   // главную не удалить
        Assert.DoesNotContain(master.Query<Button>(), b => b.text == "S");                      // и отдельно не слушают
        strip.ShowLevel(1);
        Assert.Equal(1, strip.Level);
        strip.ShowLevel(.001);                                                // −60 дБ — самый низ
        Assert.Equal(0, strip.Level, 6);
        strip.ShowLevel(.0316);                                               // −30 дБ — половина высоты: видно и тихое
        Assert.Equal(.5, strip.Level, 2);
    }

    [Fact]
    public void ValuesChangeInPlaceButANewEffectIsANewShape()
    {
        var quiet = Music() with { Volume = .5 };
        Assert.Equal(Music().Shape, quiet.Shape);                             // другая громкость — та же полоска (ползунок под мышью жив)
        Assert.NotEqual(Music().Shape, Music(reverb: true).Shape);            // включили эффект — строить заново
        var strip = new MixerStrip(Music(), new Edits());
        strip.Show(quiet);
        Assert.Equal(.5, strip.Fader.Value);
    }
}
