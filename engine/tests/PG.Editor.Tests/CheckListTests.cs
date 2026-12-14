using System.Numerics;
using PG.Editor.Building;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Список с галочками (сцены и графические API окна «Сборка игры»): выбор, галочка, порядок мышью и стрелками.</summary>
public sealed class CheckListTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    private static readonly Vector2 Size = new(400, 300);

    private static CheckItem[] Apis() => [new("Vulkan", "Vulkan", true), new("Direct3D11", "Direct3D 11", true), new("Direct3D12", "Direct3D 12", false), new("OpenGL", "OpenGL", false, Enabled: false, Tip: "нет")];

    private static (UiDocument Page, CheckList List) Opened()
    {
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        var list = new CheckList();
        list.style.width = 300;
        VisualElement.Of(page.Root).Add(list);
        list.Show(Apis());
        page.Draw(Size);
        return (page, list);
    }

    /// <summary>Середина подписи строки с таким номером.</summary>
    private static Vector2 Row(CheckList list, int n) => new(list.layout.x + 150, list.layout.y + CheckList.RowHeight * (n + .5f) + 2);

    [Fact]
    public void ClickChoosesAndTheBoxTicks()
    {
        var (page, list) = Opened();
        var said = new List<string>();
        list.Chosen += row => said.Add($"chosen {row}");
        list.Toggled += (key, on) => said.Add($"{key} {on}");
        page.Mouse(Row(list, 2), true);
        page.Mouse(Row(list, 2), false);
        Assert.Equal(["chosen 2"], said);
        Assert.Equal(2, list.Current);
        page.Draw(Size);
        var box = list.Query<Toggle>().ElementAt(2);
        var at = new Vector2(box.layout.x + 8, box.layout.y + box.layout.height / 2);
        page.Mouse(at, true);
        page.Mouse(at, false);
        Assert.Contains("Direct3D12 True", said);                          // галочка — отдельно от выбора строки
    }

    [Fact]
    public void RowIsDraggedToANewPlaceOrMovedByArrows()
    {
        var (page, list) = Opened();
        var moved = new List<(int, int)>();
        list.Moved += (from, to) => moved.Add((from, to));
        page.Mouse(Row(list, 0), true);
        page.Mouse(Row(list, 0) + new Vector2(0, 3), true);                // дрогнула мышь — это ещё не перенос
        page.Mouse(Row(list, 0) + new Vector2(0, 3), false);
        Assert.Empty(moved);
        page.Mouse(Row(list, 0), true);
        page.Mouse(Row(list, 1), true);
        page.Mouse(Row(list, 2), true);
        page.Mouse(Row(list, 2), false);
        Assert.Equal([(0, 2)], moved);
        list.Show(BuildForm.Reordered(Apis(), 0, 2), 2);
        list.MoveChosen(-1);                                               // стрелка ↑
        Assert.Equal((2, 1), moved[^1]);
        list.Show(Apis(), 0);
        list.MoveChosen(-1);                                               // выше первой не поднять
        Assert.Equal(2, moved.Count);
        list.Reorders = false;                                             // список без порядка (профили): перенос не начинается
        page.Mouse(Row(list, 0), true);
        page.Mouse(Row(list, 2), true);
        page.Mouse(Row(list, 2), false);
        Assert.Equal(2, moved.Count);
    }

    [Fact]
    public void OrderAndChecksBecomeTheListForTheProfile()
    {
        var apis = Apis();
        Assert.Equal(["Vulkan", "Direct3D11"], BuildForm.Checked(apis));
        Assert.Equal(["Vulkan", "Direct3D11", "Direct3D12"], BuildForm.Checked(apis, "Direct3D12", on: true));
        Assert.Equal(["Vulkan"], BuildForm.Checked(apis, "Direct3D11", on: false));
        Assert.Equal(["Vulkan", "Direct3D11"], BuildForm.Checked(apis, "OpenGL", on: true));       // серую строку не взять
        Assert.Equal(["Direct3D11", "Vulkan"], BuildForm.Checked(BuildForm.Reordered(apis, 0, 1)));
    }
}
