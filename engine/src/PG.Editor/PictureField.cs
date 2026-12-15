using System.Globalization;
using System.Numerics;
using PG.UIElements;

namespace PG.Editor;

/// <summary>
/// Поле с готовой картинкой от движка (холст интерфейса, страница HTML): лист с картинкой двигается и увеличивается
/// целиком, колесо меняет масштаб, средняя кнопка двигает вид. Что рисовать поверх и что делает левая кнопка — у наследника.
/// </summary>
public abstract class PictureField : VisualElement
{
    private readonly VisualElement sheet = new();
    private readonly PictureElement picture = new();
    private Vector2 screen = new(1, 1);
    private Vector2 fitted;

    protected PictureField()
    {
        AddToClassList("cv-field");
        sheet.AddToClassList("cv-sheet");
        picture.style.position = Position.Absolute;
        sheet.Add(picture);
        Add(sheet);
        RegisterCallback<PointerDownEvent>(Pressed);
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed) Gesture?.Move(e.localPosition, e.ctrlKey, e.shiftKey); });
        RegisterCallback<PointerUpEvent>(e => Released(e.localPosition));
        RegisterCallback<WheelEvent>(e =>
        {
            View.ZoomAt(e.delta, e.localPosition);
            ViewChanged();
        });
        RegisterCallback<GeometryChangedEvent>(_ => Fit());
    }

    public FieldView View { get; } = new();

    /// <summary>Жест, который сейчас идёт (кнопка мыши зажата); null — мышь отпущена.</summary>
    protected FieldGesture? Gesture { get; set; }

    /// <summary>Сколько точек окна оставить вокруг экрана, показывая его целиком.</summary>
    protected virtual float Around => 60;

    /// <summary>Показать картинку экрана размером size. Экран стал другим — вид снова покажет его целиком.</summary>
    protected void ShowPicture(IReadOnlyList<PG.Pages.UiDraw> draws, Vector2 size, bool refit)
    {
        screen = size;
        picture.Node.SetStyle("width", Px(size.X));
        picture.Node.SetStyle("height", Px(size.Y));
        picture.Show(draws);
        if (refit) fitted = default;
        Fit();
    }

    private static string Px(float value) => value.ToString("0.###", CultureInfo.InvariantCulture) + "px";

    private static string N(float value) => value.ToString("0.#####", CultureInfo.InvariantCulture);

    /// <summary>Показать экран целиком — один раз на каждый размер окна и экрана; дальше вид двигает она сама.</summary>
    private void Fit()
    {
        var size = new Vector2(layout.width, layout.height);
        if (size.X < 2 || size == fitted)
        {
            Repaint();
            return;
        }
        fitted = size;
        FitNow();
    }

    /// <summary>Клавиша F: экран целиком, с полями вокруг.</summary>
    public void FitNow()
    {
        var around = new Rect(-Around, -Around, screen.X + 2 * Around, screen.Y + 2 * Around);
        View.Fit(around, new Vector2(layout.width, layout.height), .02f, 4, screen / 2);
        ViewChanged();
    }

    /// <summary>Вид сдвинули или увеличили: лист с картинкой переезжает целиком, пометки рисуются заново.</summary>
    public void ViewChanged()
    {
        sheet.Node.SetStyle("transform", $"translate({N(View.Pan.X)}px, {N(View.Pan.Y)}px) scale({N(View.Zoom)})");
        Repaint();
    }

    /// <summary>Нарисовать пометки поверх картинки заново.</summary>
    public abstract void Repaint();

    /// <summary>Нажали левую кнопку в точке окна: начать жест (или ничего).</summary>
    protected abstract void Down(Vector2 at, bool ctrl, bool shift, bool alt);

    private void Pressed(PointerDownEvent e)
    {
        if (e.button == 2) Gesture = new PanView(View, e.localPosition, ViewChanged);
        else if (e.button == 0) Down(e.localPosition, e.ctrlKey, e.shiftKey, e.altKey);
    }

    private void Released(Vector2 at)
    {
        var done = Gesture;
        Gesture = null;
        done?.Up(at);
    }
}
