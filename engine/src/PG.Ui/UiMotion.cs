using System.Numerics;

namespace PG.Pages;

/// <summary>Плавность: transition (вид меняется не сразу) и animation (@keyframes).</summary>
internal sealed class UiMotion(IReadOnlyDictionary<string, List<CssFrame>> animations)
{
    private sealed class State
    {
        public UiStyle From = UiStyle.Usual, To = UiStyle.Usual;
        public float Part = 1, Age;
        public UiAnimation? Playing;
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<UiElement, State> states = [];

    /// <summary>true — что-то ещё движется.</summary>
    public bool Step(UiElement e, float delta)
    {
        bool moving = Own(e, delta);
        foreach (var child in e.Children) moving |= Step(child, delta);
        return moving;
    }

    private bool Own(UiElement e, float delta)
    {
        var target = e.Target;
        if (!states.TryGetValue(e, out var s))
        {
            states.Add(e, s = new State { To = target });
            s.Playing = target.Animation;
        }
        if (!ReferenceEquals(s.To, target))
        {
            // вид поменяли: плавно идём от того, что видно сейчас
            (s.From, s.Part) = target.Transition > 0 && !s.To.Hidden ? (e.Seen ?? s.To, Same(s.To, target) ? s.Part : 0) : (target, 1);
            s.To = target;
        }
        bool moving = false;
        var style = target;
        if (s.Part < 1 && target.Transition > 0)
        {
            s.Part = Math.Min(1, s.Part + delta / target.Transition);
            style = Blend(s.From, target, Ease(s.Part));
            moving = s.Part < 1;
            if (!moving) style = target;
        }
        if (target.Animation != s.Playing) (s.Playing, s.Age) = (target.Animation, 0);
        if (s.Playing is { } a && animations.TryGetValue(a.Name, out var frames) && frames.Count > 0)
        {
            s.Age += delta;
            style = Frame(e, style, a, frames, s.Age - a.Delay);
            moving |= s.Age - a.Delay < a.Time * a.Count;
        }
        e.Style = e.Seen = style;
        return moving;
    }

    private static UiStyle Frame(UiElement e, UiStyle style, UiAnimation a, List<CssFrame> frames, float age)
    {
        if (age < 0) return style;
        float turn = Math.Min(age / a.Time, a.Count), at = turn >= a.Count ? 1 : turn - MathF.Floor(turn);
        if (a.Alternate && ((int)MathF.Ceiling(Math.Max(turn, 1e-5f)) & 1) == 0) at = 1 - at;
        if (frames.Count == 1) return StyleMaker.With(e, frames[0].Declarations);
        int next = Math.Clamp(frames.FindIndex(f => f.At >= at), 1, frames.Count - 1);
        float span = frames[next].At - frames[next - 1].At, part = span > 1e-5f ? Math.Clamp((at - frames[next - 1].At) / span, 0, 1) : 1;
        return Blend(StyleMaker.With(e, frames[next - 1].Declarations), StyleMaker.With(e, frames[next].Declarations), Ease(part));
    }

    private static float Ease(float t) => t * t * (3 - 2 * t);

    /// <summary>Страницу пересчитали, а вид прежний: переход начинать незачем.</summary>
    private static bool Same(UiStyle a, UiStyle b) => a.Background == b.Background && a.Color == b.Color && a.Opacity == b.Opacity && a.Move == b.Move && a.Scale == b.Scale && a.BorderColor == b.BorderColor
        && a.Radius == b.Radius && a.FontSize == b.FontSize && a.Width == b.Width && a.Height == b.Height && a.Place == b.Place && a.Spacing == b.Spacing && a.Padding == b.Padding && a.Margin == b.Margin;

    private static UiLength Mix(UiLength a, UiLength b, float t) => a.Kind == b.Kind && !a.IsAuto ? b with { Value = a.Value + (b.Value - a.Value) * t } : b;

    private static UiSides Mix(UiSides a, UiSides b, float t) => new(Mix(a.Left, b.Left, t), Mix(a.Top, b.Top, t), Mix(a.Right, b.Right, t), Mix(a.Bottom, b.Bottom, t));

    /// <summary>Прозрачный фон — это тот же цвет, только невидимый: иначе по пути он чернеет.</summary>
    private static Vector4 Mix(Vector4 a, Vector4 b, float t)
    {
        if (a.W <= 0) a = b with { W = 0 };
        else if (b.W <= 0) b = a with { W = 0 };
        return Vector4.Lerp(a, b, t);
    }

    private static UiStyle Blend(UiStyle a, UiStyle b, float t)
    {
        float Number(float x, float y) => x + (y - x) * t;
        return b with
        {
            Background = Mix(a.Background, b.Background, t),
            Color = Vector4.Lerp(a.Color, b.Color, t),
            Opacity = Number(a.Opacity, b.Opacity),
            Move = Vector2.Lerp(a.Move, b.Move, t),
            Scale = Number(a.Scale, b.Scale),
            Turn = Number(a.Turn, b.Turn),
            BorderColor = new(Mix(a.BorderColor.Left, b.BorderColor.Left, t), Mix(a.BorderColor.Top, b.BorderColor.Top, t), Mix(a.BorderColor.Right, b.BorderColor.Right, t), Mix(a.BorderColor.Bottom, b.BorderColor.Bottom, t)),
            Radius = Number(Math.Min(a.Radius, 1000), Math.Min(b.Radius, 1000)),
            FontSize = Number(a.FontSize, b.FontSize),
            Spacing = Number(a.Spacing, b.Spacing),
            Width = Mix(a.Width, b.Width, t),
            Height = Mix(a.Height, b.Height, t),
            Place = Mix(a.Place, b.Place, t),
            Padding = Mix(a.Padding, b.Padding, t),
            Margin = Mix(a.Margin, b.Margin, t),
        };
    }
}
