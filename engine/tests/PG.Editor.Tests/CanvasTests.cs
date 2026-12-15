using System.Numerics;
using System.Text.Json;
using PG.Editor.UiCanvas;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Окно холста «Интерфейса» на C#: чтение ответа редактора, прилипание, «что под мышью», картинка холста и мышь на поле.</summary>
public sealed class CanvasTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    private static readonly Vector2 Size = new(920, 720);       // холст 800×600 с полями по 60 встаёт в такое окно один к одному

    private const string Draw = """
        {"box": [10, 20, 30, 40], "clip": [0, 0, 800, 600], "color": [1, 0, 0, 1], "radius": 4, "border": 1, "edge": [0, 0, 0, 1], "soft": 0,
         "opacity": 1, "image": "", "text": "", "size": 16, "bold": false, "slice": 0, "part": [0, 0, 1, 1], "turn": null, "italic": false,
         "font": "", "spacing": 0, "gradient": null}
        """;

    /// <summary>Холст 800×600: панель p (пустышка) с кнопкой a внутри и отдельная картинка b.</summary>
    private static CanvasState State(string chosen = "", string a = "[100, 100, 50, 50]") => CanvasState.Read(JsonDocument.Parse($$"""
        {"version": 1, "canvas": "c", "size": [800, 600], "draws": [{{Draw}}], "ids": ["p", "a", "b"],
         "boxes": {"p": [80, 80, 300, 200], "a": {{a}}, "b": [500, 350, 50, 50]},
         "around": {"p": [0, 0, 800, 600], "a": [80, 80, 300, 200], "b": [0, 0, 800, 600]},
         "parents": {"p": "c", "a": "p", "b": "c"}, "plain": ["p"], "placed": [],
         "chosen": [{{(chosen.Length > 0 ? $"\"{chosen}\"" : "")}}], "movable": [{{(chosen.Length > 0 ? $"\"{chosen}\"" : "")}}],
         "presets": [["ui_text", "Текст"], ["ui_button", "Кнопка"]]}
        """).RootElement);

    private static UiDocument Opened(VisualElement element)
    {
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        element.style.width = Size.X;
        element.style.height = Size.Y;
        VisualElement.Of(page.Root).Add(element);
        page.Draw(Size);
        return page;
    }

    /// <summary>Поле с холстом; выделение, о котором оно просит, сразу «приходит от редактора».</summary>
    private static (CanvasField Field, UiDocument Page, List<string> Said) Field()
    {
        var field = new CanvasField();
        var page = Opened(field);
        List<string> said = [];
        field.Selected += ids =>
        {
            said.Add($"select {string.Join(',', ids)}");
            field.Show(State(ids.Count == 1 ? ids[0] : ""));
        };
        field.Placed += (boxes, _) => said.Add("put " + string.Join(' ', boxes.Select(b => $"{b.Key}={b.Value.x},{b.Value.y},{b.Value.width},{b.Value.height}")));
        field.Show(State());
        page.Draw(Size);
        return (field, page, said);
    }

    /// <summary>Нажать в точке холста, провести до другой и отпустить.</summary>
    private static void Drag(CanvasField field, UiDocument page, Vector2 from, Vector2 to)
    {
        var corner = new Vector2(field.layout.x, field.layout.y);
        var a = corner + field.View.ToScreen(from);
        var b = corner + field.View.ToScreen(to);
        page.Mouse(a, false);
        page.Mouse(a, true);
        page.Mouse((a + b) / 2, true);
        page.Mouse(b, true);
        page.Mouse(b, false);
        page.Draw(Size);
    }

    [Fact]
    public void StateIsRead()
    {
        var state = State("a");
        Assert.Equal("c", state.Canvas);
        Assert.Equal(new Vector2(800, 600), state.Size);
        Assert.Equal(["p", "a", "b"], state.Ids);               // порядок рисования сохранён: нижние первыми
        Assert.Equal(new Rect(100, 100, 50, 50), state.Boxes["a"]);
        Assert.Equal(new Rect(80, 80, 300, 200), state.Around["a"]);
        Assert.True(state.Plain.Contains("p") && state.Chosen.SequenceEqual(["a"]));
        Assert.Equal(("ui_button", "Кнопка"), state.Presets[1]);
        var draw = Assert.Single(state.Draws);
        Assert.Equal(new UiBox(10, 20, 30, 40), draw.Box);
        Assert.Equal(new Vector4(1, 0, 0, 1), draw.Color);
        Assert.Equal(4, draw.Radius);
        Assert.Null(draw.Turn);
    }

    [Fact]
    public void SnapTakesTheNearestLine()
    {
        List<Rect> others = [new Rect(0, 0, 800, 600), new Rect(200, 300, 100, 100)];
        var (x, y, guides) = CanvasSnap.Snap(new Rect(197, 150, 50, 50), others, 5);
        Assert.Equal(3, x);                                     // левый край 197 → линия 200 соседа
        Assert.Equal(0, y);                                     // по вертикали рядом ничего
        Assert.Equal([new SnapGuide(true, 200)], guides);
        var (farX, farY, none) = CanvasSnap.Snap(new Rect(120, 150, 50, 50), others, 5);
        Assert.True(farX == 0 && farY == 0 && none.Count == 0); // далеко от всех линий — не прилипает
        var (middle, _, _) = CanvasSnap.Snap(new Rect(373, 10, 50, 50), others, 5);
        Assert.Equal(2, middle);                                // середина 398 → середина экрана 400
    }

    [Fact]
    public void SceneKnowsWhatIsUnderThePoint()
    {
        var scene = new CanvasScene();
        scene.Show(State("a"));
        Assert.Equal(["a", "p"], scene.At(new Vector2(120, 120)));          // кнопка сверху, под ней пустышка-панель
        Assert.Equal(["p"], scene.At(new Vector2(300, 200)));
        Assert.Empty(scene.At(new Vector2(700, 100)));
        Assert.Equal(["a"], scene.Within(new Rect(90, 90, 100, 100)));      // целиком внутри — только кнопка
        Assert.Equal("a", scene.Stretched);
        Assert.Equal([new Rect(80, 80, 300, 200)], scene.Others(["a"]));    // у кнопки соседей нет: только рамка панели
        Assert.Equal([new Rect(0, 0, 800, 600), new Rect(80, 80, 300, 200)], scene.Others(["b"]));
    }

    [Fact]
    public void PictureMovesAndGrowsWithItsSheet()
    {
        var sheet = new VisualElement();
        sheet.style.position = Position.Absolute;
        sheet.Node.SetStyle("left", "0px");
        sheet.Node.SetStyle("top", "0px");
        sheet.Node.SetStyle("transform", "translate(100px, 50px) scale(2)");
        var picture = new PictureElement();
        picture.style.position = Position.Absolute;
        picture.Node.SetStyle("width", "800px");
        picture.Node.SetStyle("height", "600px");
        sheet.Add(picture);
        var holder = new VisualElement();           // у листа нет своего размера, как на поле: он растёт от своего угла
        holder.Add(sheet);
        var page = Opened(holder);
        picture.Show(State().Draws);
        var corner = new Vector2(sheet.layout.x, sheet.layout.y);
        var drawn = page.Draw(Size).Single(d => d.Color == new Vector4(1, 0, 0, 1));
        Assert.Equal(corner.X + 100 + 10 * 2, drawn.Box.X, 2);
        Assert.Equal(corner.Y + 50 + 20 * 2, drawn.Box.Y, 2);
        Assert.Equal(60, drawn.Box.Width, 2);
        Assert.Equal(80, drawn.Box.Height, 2);
        Assert.Equal(8, drawn.Radius, 2);                       // скругление выросло вместе с картинкой
        picture.Show([]);
        Assert.DoesNotContain(page.Draw(Size), d => d.Color == new Vector4(1, 0, 0, 1));
    }

    [Fact]
    public void FieldSelectsMovesAndStretchesByMouse()
    {
        var (field, page, said) = Field();
        Assert.Equal(1, field.View.Zoom, 3);                    // холст целиком, с полями
        Drag(field, page, new Vector2(120, 120), new Vector2(180, 125));
        Assert.Equal("select a", said[0]);                      // нажали на кнопку — выделена, и сразу тащится
        Assert.Equal("put a=160,105,50,50", said[^1]);
        said.Clear();
        field.Show(State("a"));
        Drag(field, page, new Vector2(150, 150), new Vector2(170, 160));    // правая нижняя ручка
        Assert.Equal("put a=100,100,70,60", said[^1]);
        Assert.DoesNotContain(said, s => s.StartsWith("select"));
        said.Clear();
        Drag(field, page, new Vector2(100, 125), new Vector2(76, 125));     // левая средняя ручка: рядом с краем панели — прилипает к 80
        Assert.Equal("put a=80,100,70,50", said[^1]);
        Drag(field, page, new Vector2(100, 125), new Vector2(60, 125));     // далеко от края — встаёт, где отпустили
        Assert.Equal("put a=60,100,90,50", said[^1]);
        said.Clear();
        Drag(field, page, new Vector2(450, 300), new Vector2(600, 450));    // рамка по пустому месту
        Assert.Equal(["select ", "select b"], said);            // нажали мимо — прежнее выделение снято; отпустили — выделено то, что в рамке
        said.Clear();
        Drag(field, page, new Vector2(700, 50), new Vector2(700, 50));      // щелчок по пустому — выделение снято
        Assert.Equal(["select "], said);
    }

    [Fact]
    public void ArrowsNudgeAndClickGoesDeeper()
    {
        var (field, page, said) = Field();
        field.Show(State("a"));
        var over = new Vector2(field.layout.x, field.layout.y) + field.View.ToScreen(new Vector2(120, 120));
        page.Mouse(over, false);
        page.Key("Left");
        Assert.Equal("put a=99,100,50,50", said[^1]);
        page.Modifiers(false, true, false, false);
        page.Key("Down");
        Assert.Equal("put a=100,110,50,50", said[^1]);
        page.Modifiers(false, false, false, false);
        said.Clear();
        Drag(field, page, new Vector2(120, 120), new Vector2(120, 120));    // щелчок по уже выделенной кнопке — панель под ней
        Assert.Equal(["select p"], said);
        float zoom = field.View.Zoom;
        page.Key("f");
        Assert.Equal(zoom, field.View.Zoom, 3);
    }
}
