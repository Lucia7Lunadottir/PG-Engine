using System.Numerics;
using PG.UIElements;

namespace PG.Editor.PageDesigner;

/// <summary>Куда встанет перетаскиваемый элемент: полоска на странице, рядом с каким элементом и выше или ниже него.</summary>
public readonly record struct PageDrop(Rect Bar, int Target, string Where);

/// <summary>Страница, как её сейчас показывает окно, и ответы «что под мышью» и «куда встанет».</summary>
public sealed class PageScene
{
    public PageState State { get; private set; } = PageState.Empty;

    public void Show(PageState state) => State = state;

    /// <summary>Открыта ли страница.</summary>
    public bool Open => State.File.Length > 0;

    /// <summary>Весь экран в точках страницы.</summary>
    public Rect Screen => new(0, 0, State.Screen.X, State.Screen.Y);

    /// <summary>Ближайший элемент, который написан в HTML: у украшений и кусочков текста — их родитель. -1 — такого нет.</summary>
    public int Real(int index)
    {
        while (index > 0 && !State.Elements[index].Written) index = State.Elements[index].Parent;
        return index > 0 ? index : -1;
    }

    /// <summary>Верхний видимый элемент под точкой страницы; -1 — пусто.</summary>
    public int At(Vector2 point)
    {
        for (int i = State.Elements.Count - 1; i > 0; i--)
        {
            var box = State.Elements[i].Box;
            bool inside = point.X >= box.x && point.X < box.xMax && point.Y >= box.y && point.Y < box.yMax;
            if (inside && Visible(i)) return Real(i);
        }
        return -1;
    }

    /// <summary>Виден ли элемент: ни он, ни его родители не спрятаны.</summary>
    private bool Visible(int index)
    {
        for (; index > 0; index = State.Elements[index].Parent)
            if (State.Elements[index].Hidden) return false;
        return true;
    }

    /// <summary>Элементы с тем же родителем, написанные в HTML.</summary>
    public List<int> Siblings(int index)
    {
        int parent = State.Elements[index].Parent;
        List<int> found = [];
        for (int i = 0; i < State.Elements.Count; i++)
            if (i != index && State.Elements[i].Parent == parent && State.Elements[i].Written) found.Add(i);
        return found;
    }

    /// <summary>
    /// Куда встанет выделенный элемент списка, если отпустить его в точке at: рядом с ближайшим соседом, до или после —
    /// по тому, с какой стороны от его середины мышь (в ряду — слева или справа, в столбике — выше или ниже). null — соседей нет.
    /// </summary>
    public PageDrop? DropAt(Vector2 at)
    {
        int best = -1;
        float nearest = float.MaxValue;
        foreach (int i in Siblings(State.Selected))
        {
            var box = State.Elements[i].Box;
            float away = MathF.Abs(box.x + box.width / 2 - at.X) + MathF.Abs(box.y + box.height / 2 - at.Y);
            if (away >= nearest) continue;
            nearest = away;
            best = i;
        }
        if (best < 0) return null;
        var near = State.Elements[best].Box;
        bool row = State.Elements[Math.Max(0, State.Elements[best].Parent)].Row;
        bool after = row ? at.X > near.x + near.width / 2 : at.Y > near.y + near.height / 2;
        var bar = row
            ? new Rect((after ? near.xMax : near.x) - 1, near.y, 2, near.height)
            : new Rect(near.x, (after ? near.yMax : near.y) - 1, near.width, 2);
        return new PageDrop(bar, best, after ? "below" : "above");
    }
}
