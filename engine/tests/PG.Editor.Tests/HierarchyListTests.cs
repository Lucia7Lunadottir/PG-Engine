using System.Numerics;
using PG.Editor.Hierarchy;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Список «Иерархии» на C#: щелчки, Ctrl и Shift, стрелка папки, перетаскивание, клавиши, переименование.</summary>
public sealed class HierarchyListTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    private static HierarchyRow Row(string id, string parent = "", bool folder = false) => new(id, id, parent, true, folder, false, "");

    /// <summary>Список 300 × 400: World (папка) → Hero → Sword; Lamp; Props (папка) → Barrel. Строки — по 24 точки.</summary>
    private static (UiDocument Page, HierarchyList List, HierarchyTree Tree) Opened()
    {
        var tree = new HierarchyTree();
        tree.Show([Row("World", folder: true), Row("Hero", "World"), Row("Sword", "Hero"), Row("Lamp"), Row("Props", folder: true), Row("Barrel", "Props")]);
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        var list = new HierarchyList(tree);
        list.style.width = 300;
        list.style.height = 400;
        VisualElement.Of(page.Root).Add(list);
        list.Redraw();
        page.Draw(new(300, 400));
        return (page, list, tree);
    }

    /// <summary>Середина имени строки с таким номером сверху.</summary>
    private static Vector2 At(int row, float x = 150, float part = .5f) => new(x, (row + part) * HierarchyList.RowHeight);

    private static void Click(UiDocument page, Vector2 at)
    {
        page.Mouse(at, true);
        page.Mouse(at, false);
        page.Draw(new(300, 400));
    }

    [Fact]
    public void ClickSelectsOnReleaseCtrlAddsShiftTakesARange()
    {
        var (page, list, _) = Opened();
        var chosen = new List<string>();
        list.Selected += ids => chosen.Add(string.Join(",", ids));
        page.Mouse(At(1), true);
        Assert.Empty(chosen);                                       // нажали — ещё не выделено: вдруг потянут
        page.Mouse(At(1), false);
        Assert.Equal(["Hero"], chosen);
        page.Draw(new(300, 400));
        page.Modifiers(ctrl: true, shift: false, alt: false);
        Click(page, At(3));
        Assert.Equal("Hero,Lamp", chosen[^1]);
        Click(page, At(1));                                         // Ctrl по выделенному — убрать
        Assert.Equal("Lamp", chosen[^1]);
        page.Modifiers(false, true, false);
        Click(page, At(1));                                         // Shift: от Lamp до Hero
        Assert.Equal("Hero,Sword,Lamp", chosen[^1]);
        page.Modifiers(false, false, false);
        Click(page, new Vector2(150, 380));                         // по пустому месту — снять выделение
        Assert.Equal("", chosen[^1]);
    }

    [Fact]
    public void ArrowFoldsDoubleClickFocusesAndKeysWalk()
    {
        var (page, list, tree) = Opened();
        int focused = 0;
        var chosen = new List<string>();
        list.FocusWanted += () => focused++;
        list.Selected += ids => chosen.Add(string.Join(",", ids));
        Click(page, At(0, x: 6));                                   // стрелка папки World
        Assert.False(tree.IsOpen("World"));
        Assert.Equal(["World", "Lamp", "Props", "Barrel"], list.ShownRows.Select(s => s.Row.Id));
        Assert.Empty(chosen);                                       // стрелка не выделяет
        Click(page, At(1));
        Click(page, At(1));                                         // двойной щелчок по Lamp
        Assert.Equal(1, focused);
        page.Mouse(At(1), false);
        page.Key("Up");
        Assert.Equal("World", chosen[^1]);
        page.Key("Right");                                          // раскрыть
        Assert.True(tree.IsOpen("World"));
        page.Key("Down");
        Assert.Equal("Hero", chosen[^1]);
        page.Key("Left");                                           // у Hero есть Sword — свернуть
        Assert.False(tree.IsOpen("Hero"));
    }

    [Fact]
    public void DragDropsIntoAboveAndNotIntoItself()
    {
        var (page, list, _) = Opened();
        var drops = new List<string>();
        var carriedOut = new List<string>();
        list.Dropped += (ids, target, place) => drops.Add($"{string.Join(",", ids)} -> {target} {place}");
        list.DraggedOut += ids => carriedOut.Add(string.Join(",", ids));
        page.Mouse(At(3), true);                                    // Lamp
        page.Mouse(At(4), true);                                    // на середину Props — внутрь
        page.Mouse(At(4), false);
        Assert.Equal(["Lamp -> Props Into"], drops);
        page.Mouse(At(3), true);
        page.Mouse(At(1, part: .1f), true);                         // верхняя четверть Hero — выше него
        page.Mouse(At(1, part: .1f), false);
        Assert.Equal("Lamp -> Hero Above", drops[^1]);
        page.Mouse(At(0), true);                                    // World…
        page.Mouse(At(2), true);                                    // …в свой же Sword — нельзя
        page.Mouse(At(2), false);
        Assert.Equal(2, drops.Count);
        page.Mouse(At(3), true);
        page.Mouse(new Vector2(150, 390), true);                    // под строками — в корень сцены
        page.Mouse(new Vector2(150, 390), false);
        Assert.Equal("Lamp ->  Into", drops[^1]);
        page.Mouse(At(3), true);
        page.Mouse(new Vector2(500, 60), true);                     // за край списка — несут в другое окно
        page.Mouse(new Vector2(500, 60), false);
        Assert.Equal(["Lamp"], carriedOut);
        Assert.Equal(3, drops.Count);                               // и здесь ничего не упало
    }

    [Fact]
    public void RenameByF2AcceptsEnterAndEscapeKeepsTheName()
    {
        var (page, list, _) = Opened();
        var renamed = new List<string>();
        list.Renamed += (id, name) => renamed.Add($"{id}={name}");
        Click(page, At(3));
        page.Mouse(At(3), false);
        page.Key("F2");
        page.Draw(new(300, 400));
        Assert.Equal("Lamp", list.Renaming);
        Assert.True(page.Typing);                                   // печатать можно сразу, без щелчка
        page.Type("2");
        page.Key("Enter");
        Assert.Equal(["Lamp=Lamp2"], renamed);
        Assert.Equal("", list.Renaming);
        page.Draw(new(300, 400));
        list.Rename("Lamp");
        page.Draw(new(300, 400));
        page.Type("x");
        page.Key("Escape");
        Assert.Single(renamed);                                     // Escape — имя прежнее
    }

    [Fact]
    public void RightClickSelectsWhatIsUnderItAndAsksForAMenu()
    {
        var (page, list, _) = Opened();
        var asked = new List<string>();
        list.MenuWanted += (id, _) => asked.Add(id);
        page.Context(At(3));
        Assert.Equal(["Lamp"], asked);
        Assert.Equal(["Lamp"], list.Selection);
        page.Context(new Vector2(150, 380));                        // мимо строк — меню сцены
        Assert.Equal("", asked[^1]);
    }
}
