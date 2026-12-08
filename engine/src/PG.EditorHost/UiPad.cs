using System.Numerics;
using PG.Pages;

namespace PG.EditorHost;

/// <summary>Меню с геймпада и стрелок: шаг сразу, потом повторяется, пока держат.</summary>
public sealed class UiPad
{
    private const float First = .4f, Next = .12f, Push = .5f;

    private Vector2 before;
    private float wait;
    private bool submit, touched;

    public void Step(UiDocument page, InputSnapshot now, float delta)
    {
        var way = Way(now);
        if (way != before) wait = 0;
        wait -= delta;
        if (way != default && wait <= 0)
        {
            wait = way == before ? Next : First;
            page.Navigate(way);
            touched = true;
        }
        before = way;
        bool held = now.Value("Pad/South") > Push || now.Value("Key/Enter") > Push;
        // кнопку, нажатую ещё в игре, меню не замечает, пока её не отпустят
        if (held && !submit && touched) page.Submit();
        else if (held && !submit) page.FocusFirst();
        touched |= held && !submit;
        submit = held;
    }

    private static Vector2 Way(InputSnapshot now)
    {
        var stick = now.Vector("Pad/LeftStick") + now.Vector("Pad/DPad");
        float x = stick.X + now.Value("Key/Right") - now.Value("Key/Left"), y = -stick.Y + now.Value("Key/Down") - now.Value("Key/Up");
        if (Math.Max(MathF.Abs(x), MathF.Abs(y)) < Push) return default;
        return MathF.Abs(x) > MathF.Abs(y) ? new Vector2(MathF.Sign(x), 0) : new Vector2(0, MathF.Sign(y));
    }
}
