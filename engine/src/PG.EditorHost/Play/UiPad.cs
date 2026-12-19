using System.Numerics;
using PG.Pages;

namespace PG.EditorHost;

/// <summary>Меню с геймпада и стрелок: шаг сразу, потом повторяется, пока держат.</summary>
public sealed class UiPad
{
    private const float First = .4f, Next = .12f, Push = .5f;

    private Vector2 before;
    private float wait;
    private bool submit, touched, back, tab;

    /// <summary>«Назад» нажали, а на странице его некому принять (нет onback): пусть услышит код игры (Ui.BackPressed).</summary>
    public event Action? Unhandled;

    /// <summary>
    /// Меню нет: только запомнить, что зажато. Иначе Esc, открывший паузу из игры, открывшаяся в этом же кадре страница
    /// приняла бы за свой «Назад» и сразу закрыла бы паузу (18.12, шаблон меню паузы).
    /// </summary>
    public void Remember(InputActions input)
    {
        var now = input.Now;
        before = Way(now);
        submit = now.Value("Pad/South") > Push || now.Value("Key/Enter") > Push;
        back = BackHeld(now);
        tab = TabWay(input, ("", "")) != 0;
    }

    private static bool BackHeld(InputSnapshot now) => now.Value("Pad/East") > Push || now.Value("Key/Escape") > Push;

    /// <summary>Куда листать вкладки: +1, −1 или 0. actions — свои действия ряда (TabBar.Previous / Next); нет такого — Q/E и бамперы.</summary>
    private static int TabWay(InputActions input, (string Previous, string Next) actions)
    {
        bool Held(string action, string key, string shoulder) =>
            action.Length > 0 && input.Has(action) ? input.Button(action).Held : input.Now.Value(key) > Push || input.Now.Value(shoulder) > Push;
        return Held(actions.Next, "Key/E", "Pad/RightShoulder") ? 1 : Held(actions.Previous, "Key/Q", "Pad/LeftShoulder") ? -1 : 0;
    }

    public void Step(UiDocument page, InputActions input, float delta)
    {
        var now = input.Now;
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
        bool backNow = BackHeld(now);
        if (backNow && !back && !page.Back()) Unhandled?.Invoke();
        back = backNow;
        int way2 = TabWay(input, page.TabActions());
        if (way2 != 0 && !tab) page.SwitchTab(way2);
        tab = way2 != 0;
    }

    private static Vector2 Way(InputSnapshot now)
    {
        var stick = now.Vector("Pad/LeftStick") + now.Vector("Pad/DPad");
        float x = stick.X + now.Value("Key/Right") - now.Value("Key/Left"), y = -stick.Y + now.Value("Key/Down") - now.Value("Key/Up");
        if (Math.Max(MathF.Abs(x), MathF.Abs(y)) < Push) return default;
        return MathF.Abs(x) > MathF.Abs(y) ? new Vector2(MathF.Sign(x), 0) : new Vector2(0, MathF.Sign(y));
    }
}
