using System.Numerics;

namespace PG.Pages;

/// <summary>Прокрутка: колесо, полоска сбоку, показать выбранное.</summary>
internal static class UiScroll
{
    private const float Thumb = 6, Shortest = 24, Notch = 60;

    /// <summary>Где сейчас полоска.</summary>
    public static UiBox Bar(UiElement e)
    {
        float all = e.Box.Height + e.Room, high = Math.Max(Shortest, e.Box.Height * e.Box.Height / Math.Max(1, all));
        return new UiBox(e.Box.Right - Thumb - 2, e.Box.Y + (e.Room > 0 ? e.Scroll / e.Room : 0) * (e.Box.Height - high), Thumb, high);
    }

    /// <summary>Мышь над полоской: её тянут.</summary>
    public static UiElement? BarAt(UiElement root, Vector2 at) =>
        root.Everyone().LastOrDefault(e => e.Style is { Scrolls: true, Hidden: false } && e.Room > 0 && e.Box.Has(at) && at.X >= e.Box.Right - Thumb - 8);

    public static void Drag(UiElement e, float move) => e.ScrollTo(e.Scroll + move * e.Room / Math.Max(1, e.Box.Height - Bar(e).Height));

    /// <summary>Крутят колесо: едет самый внутренний, кому есть куда. false — никому.</summary>
    public static bool Wheel(UiElement root, Vector2 at, float notches)
    {
        foreach (var e in root.Everyone().Where(e => e.Style is { Scrolls: true, Hidden: false } && e.Room > 0 && e.Box.Has(at)).Reverse())
        {
            float before = e.Scroll;
            e.ScrollTo(e.Scroll - notches * Notch);
            if (e.Scroll != before) return true;
        }
        return false;
    }

    /// <summary>Прокрутить так, чтобы элемент было видно.</summary>
    public static void Reveal(UiElement e)
    {
        for (var up = e.Parent; up is not null; up = up.Parent)
        {
            if (!up.Style.Scrolls) continue;
            if (e.Box.Y < up.Box.Y) up.ScrollTo(up.Scroll + e.Box.Y - up.Box.Y - 8);
            else if (e.Box.Bottom > up.Box.Bottom) up.ScrollTo(up.Scroll + e.Box.Bottom - up.Box.Bottom + 8);
        }
    }
}
