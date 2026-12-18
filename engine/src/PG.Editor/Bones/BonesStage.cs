using System.Globalization;
using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Bones;

/// <summary>
/// Кусок картинки спрайта, вписанный в квадрат, и кости поверх него: полоска от начала к концу, кружок в начале.
/// Тянешь мышью — Drawn(начало, конец) в пикселях куска; просто щёлкнула — Clicked.
/// </summary>
public sealed class BonesStage : VisualElement
{
    public const float Side = 560;
    private const float Thickness = 6;
    private const float Joint = 12;

    private float fit = 1;
    private Vector2? pressed;

    /// <summary>Протянули мышью: начало и конец в пикселях куска.</summary>
    public event Action<Vector2, Vector2>? Drawn;

    /// <summary>Щёлкнули, не протянув.</summary>
    public event Action? Clicked;

    public BonesStage()
    {
        AddToClassList("bn-stage");
        style.overflow = Overflow.Hidden;
        RegisterCallback<PointerDownEvent>(e => { if (e.button == 0) pressed = e.localPosition; });
        RegisterCallback<PointerUpEvent>(e => Released(e.localPosition));
    }

    /// <summary>Сколько точек экрана на пиксель картинки.</summary>
    public float Fit => fit;

    public void Show(SpriteBonesState state)
    {
        Clear();
        if (state.Picture.Length == 0 || state.Size.X <= 0 || state.Size.Y <= 0) return;
        fit = Side / Math.Max(state.Size.X, state.Size.Y);
        style.width = state.Size.X * fit;
        style.height = state.Size.Y * fit;
        var picture = new Image { source = state.Picture };
        picture.AddToClassList("bn-picture");
        picture.style.left = -state.Corner.X * fit;
        picture.style.top = -state.Corner.Y * fit;
        picture.style.width = state.Whole.X * fit;
        picture.style.height = state.Whole.Y * fit;
        Add(picture);
        foreach (var bone in state.Bones) Draw(bone, bone.Id == state.Chosen);
    }

    private void Draw(BoneShown bone, bool chosen)
    {
        var start = bone.Start * fit;
        var end = bone.End * fit;
        float length = Vector2.Distance(start, end);
        float angle = MathF.Atan2(end.Y - start.Y, end.X - start.X) * 180 / MathF.PI;
        var middle = (start + end) / 2;
        var line = new VisualElement { tooltip = bone.Name };
        line.AddToClassList("bn-bone");
        if (chosen) line.AddToClassList("bn-chosen");
        line.style.left = middle.X - length / 2;
        line.style.top = middle.Y - Thickness / 2;
        line.style.width = length;
        line.style.height = Thickness;
        line.Node.SetStyle("transform", $"rotate({angle.ToString("0.###", CultureInfo.InvariantCulture)}deg)");
        Add(line);
        var joint = new VisualElement();
        joint.AddToClassList("bn-joint");
        if (chosen) joint.AddToClassList("bn-chosen");
        joint.style.left = start.X - Joint / 2;
        joint.style.top = start.Y - Joint / 2;
        Add(joint);
    }

    private void Released(Vector2 at)
    {
        if (pressed is not { } from) return;
        pressed = null;
        if (Vector2.Distance(from, at) < 6) Clicked?.Invoke();
        else Drawn?.Invoke(from / fit, at / fit);
    }
}
