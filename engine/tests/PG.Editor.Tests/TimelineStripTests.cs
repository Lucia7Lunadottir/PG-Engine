using System.Numerics;
using System.Text.Json.Nodes;
using PG.Editor.Timeline;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Лента окна Timeline на C#: рисуется из файла, мышь двигает клипы, шапка дорожки — кнопки, правая кнопка — меню.</summary>
public sealed class TimelineStripTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    /// <summary>Лента на странице 1200 × 400 с одной дорожкой анимации и клипом с первой по третью секунду.</summary>
    private static (UiDocument Page, TimelineStrip Strip, TimelineDocument Doc) Opened()
    {
        var doc = new TimelineDocument();
        int track = TimelineEdits.AddTrack(doc, "Animation", "hero");
        TimelineEdits.AddItem(doc, track, 1);
        TimelineEdits.SetItem(doc, track, 0, "clip", "Models/Hero.glb#Walk");
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        var strip = new TimelineStrip { NameOf = id => id == "hero" ? "Pony" : "" };
        strip.style.width = 1200;
        strip.style.height = 400;
        VisualElement.Of(page.Root).Add(strip);
        strip.Show(doc);
        page.Draw(new(1200, 400));
        return (page, strip, doc);
    }

    private static Vector2 OnLane(TimelineStrip strip, double time, int row = 0) =>
        new(strip.Layout.XOf(time), StripLayout.RowTop(row) + StripLayout.Row / 2);

    private static void Click(UiDocument page, Vector2 at)
    {
        page.Mouse(at, true);
        page.Mouse(at, false);
    }

    [Fact]
    public void StripShowsTracksClipsAndTheBoundObject()
    {
        var (page, strip, _) = Opened();
        var texts = page.Draw(new(1200, 400)).Select(d => d.Text).Where(t => t.Length > 0).ToList();
        Assert.Contains("Animation", texts);                            // имя дорожки в шапке
        Assert.Contains("Pony", texts);                                 // объект дорожки — по имени
        Assert.Contains("Hero.glb#Walk", texts);                        // подпись клипа — без папки
        Assert.Contains("1", texts);                                    // секунды на линейке
        var clip = JsonNode.Parse("""{"start": 1, "length": 2}""")!;        // секунда — 80 точек: клип с 1-й по 3-ю
        Assert.Equal(new Rect(StripLayout.Names + 80, StripLayout.Ruler + 3, 160, StripLayout.Row - 6), strip.Layout.ClipBox(0, clip));
    }

    [Fact]
    public void RulerIsDrawnOnlyAsFarAsTheStripIsWide()
    {
        // её 15.12: «Timeline подвисает»: линейка рисовалась на 6000 точек вправо — 500 элементов на каждый шаг колеса
        var (page, strip, _) = Opened();
        var draws = page.Draw(new(1200, 400));
        Assert.True(draws.Count < 150, $"элементов в ленте: {draws.Count}");
        var marks = draws.Where(d => d.Text.Length > 0 && int.TryParse(d.Text, out _)).Select(d => int.Parse(d.Text)).ToList();
        Assert.Contains(11, marks);                                     // видимое — нарисовано: 1200 точек — это 11 секунд
        Assert.DoesNotContain(40, marks);                               // а за правым краем — нет
        page.Mouse(new Vector2(600, 200), false);
        page.Wheel(new Vector2(600, 200), -30);                         // прокрутили: линейка едет, меток не прибавляется
        var scrolled = page.Draw(new(1200, 400));
        Assert.True(scrolled.Count < 150, $"после прокрутки: {scrolled.Count}");
        Assert.Contains(scrolled, d => d.Text == "30");
        strip.style.width = 2400;                                       // окно стало шире — линейка дорисована до нового края
        Assert.DoesNotContain(scrolled, d => d.Text == "45");
        Assert.Contains(page.Draw(new(2400, 400)), d => d.Text == "45");
    }

    [Fact]
    public void ClickPastTheMenuClosesItAndDoesNothingElse()
    {
        // её 15.12: «клик по пустому месту в Timeline не убирает контекстное меню»: подложка меню прозрачная, и щелчок
        // проходил сквозь неё к ленте — меню оставалось, а лента ещё и выбирала дорожку
        var (page, strip, _) = Opened();
        var picked = new List<int>();
        strip.Picked += (track, _) => picked.Add(track);
        var root = VisualElement.Of(page.Root);
        int chosen = 0;
        var menu = new PopupMenu();
        menu.Add("Animation", () => chosen++);
        menu.Show(root, new Vector2(40, 40));
        Assert.Contains(page.Draw(new(1200, 400)), d => d.Text == "Animation" && d.Box.X < 300 && d.Box.Y > 40);
        Click(page, OnLane(strip, 6));                                  // мимо меню, по ленте
        var after = page.Draw(new(1200, 400));
        Assert.DoesNotContain(after, d => d.Text == "Animation" && d.Box.Y > 40 && d.Box.Y < 70);       // меню закрылось
        Assert.Empty(picked);                                           // а щелчок до ленты не дошёл
        Assert.Equal(0, chosen);
        Click(page, OnLane(strip, 6));                                  // меню уже нет: теперь щелчок — ленте
        Assert.Equal([0], picked);
    }

    [Fact]
    public void ClipIsDraggedByItsBodyAndStretchedByItsEdge()
    {
        var (page, strip, doc) = Opened();
        var moves = new List<(double? Start, double? Length)>();
        int started = 0, dropped = 0;
        strip.DragStarted += () => started++;
        strip.Dropped += () => dropped++;
        strip.Placed += (track, item, start, length) =>
        {
            moves.Add((start, length));
            TimelineEdits.Place(doc, track, item, start, length);       // окно записывает — лента рисует
        };
        page.Mouse(OnLane(strip, 2), true);                             // за середину клипа (1…3)
        page.Mouse(OnLane(strip, 3.5), true);                           // на полторы секунды вправо
        page.Mouse(OnLane(strip, 3.5), false);
        Assert.Equal((1, 1), (started, dropped));
        Assert.Equal(2.5, moves[^1].Start!.Value, 2);
        Assert.Null(moves[^1].Length);
        Assert.Equal((0, 0), strip.Chosen);

        moves.Clear();
        page.Mouse(OnLane(strip, 4.5) - new Vector2(2, 0), true);       // за правый край (клип теперь 2.5…4.5)
        page.Mouse(OnLane(strip, 6), true);
        page.Mouse(OnLane(strip, 6), false);
        Assert.Null(moves[^1].Start);
        Assert.Equal(3.5, moves[^1].Length!.Value, 2);
    }

    [Fact]
    public void HeaderButtonsAndTheRuler()
    {
        var (page, strip, _) = Opened();
        var said = new List<string>();
        strip.FlagToggled += (row, name) => said.Add(FormattableString.Invariant($"{name} {row}"));
        strip.AddWanted += (row, time) => said.Add(FormattableString.Invariant($"add {row} {time:0.##}"));
        strip.Scrubbed += time => said.Add(FormattableString.Invariant($"time {time:0.##}"));
        strip.AddTrackWanted += _ => said.Add("tracks menu");
        strip.Picked += (row, item) => said.Add(FormattableString.Invariant($"picked {row} {item}"));

        Click(page, new Vector2(strip.Layout.XOf(4), 10));              // по линейке: бегунок на четвёртую секунду
        Assert.Equal(4, strip.Time, 2);
        Click(page, Center(StripLayout.ButtonBox(0, "add")));           // «＋» в шапке — клип на бегунке
        Click(page, Center(StripLayout.ButtonBox(0, "muted")));
        Click(page, Center(StripLayout.ButtonBox(0, "locked")));
        Click(page, Center(StripLayout.AddTrackBox));
        Click(page, new Vector2(60, StripLayout.RowTop(0) + 10));       // по имени дорожки — выбрать её
        Assert.Equal(["time 4", "add 0 4", "muted 0", "locked 0", "tracks menu", "picked 0 -1"], said);
    }

    [Fact]
    public void RightButtonWheelDeleteAndDoubleClick()
    {
        var (page, strip, doc) = Opened();
        var said = new List<string>();
        strip.MenuWanted += (row, item, time, _) => said.Add(FormattableString.Invariant($"menu {row} {item} {time:0.#}"));
        strip.RemoveWanted += (row, item) => said.Add(FormattableString.Invariant($"remove {row} {item}"));
        strip.AddWanted += (row, time) => said.Add(FormattableString.Invariant($"add {row} {time:0.#}"));

        page.Context(OnLane(strip, 2));                                 // по клипу
        page.Context(OnLane(strip, 7));                                 // по пустому месту дорожки
        page.Context(new Vector2(600, 300));                            // под дорожками
        Assert.Equal(["menu 0 0 2", "menu 0 -1 7", "menu -1 -1 3.9"], said);

        said.Clear();
        Click(page, OnLane(strip, 2));                                  // выбрать клип
        page.Key("Delete");
        Assert.Equal(["remove 0 0"], said);

        said.Clear();
        Click(page, OnLane(strip, 8));
        Click(page, OnLane(strip, 8));                                  // двойной щелчок по пустому месту — клип здесь
        Assert.Equal(["add 0 8"], said);

        float before = strip.Layout.Scale;
        page.Modifiers(ctrl: true, shift: false, alt: false);
        page.Wheel(OnLane(strip, 2), 1);                                // Ctrl+колесо — крупнее, секунда под мышью на месте
        Assert.True(strip.Layout.Scale > before);
        Assert.Equal(OnLane(strip, 2).X, strip.Layout.XOf(2), 1);
        page.Modifiers(false, false, false);
        page.Wheel(OnLane(strip, 2), -2);                               // колесо — прокрутка по времени
        Assert.True(strip.Layout.Shift > 0);

        doc.Track(0)["locked"] = true;                                  // под замком клипы не тянутся и не удаляются
        strip.Layout.Shift = 0;
        strip.Redraw();
        said.Clear();
        int started = 0;
        strip.DragStarted += () => started++;
        Click(page, OnLane(strip, 2));
        page.Key("Delete");
        Assert.Equal(0, started);
        Assert.Empty(said);
    }

    private static Vector2 Center(Rect box) => new(box.x + box.width / 2, box.y + box.height / 2);
}
