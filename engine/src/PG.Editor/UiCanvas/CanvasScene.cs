using System.Numerics;
using PG.UIElements;

namespace PG.Editor.UiCanvas;

/// <summary>Холст, как его сейчас показывает окно, и ответы «что под мышью» и «к чему прилипать».</summary>
public sealed class CanvasScene
{
    public CanvasState State { get; private set; } = CanvasState.Empty;

    public void Show(CanvasState state) => State = state;

    /// <summary>Открыт ли холст.</summary>
    public bool Open => State.Canvas.Length > 0;

    /// <summary>Весь экран в точках холста.</summary>
    public Rect Screen => new(0, 0, State.Size.X, State.Size.Y);

    /// <summary>Единственный выделенный элемент, который можно растягивать за ручки; null — такого нет.</summary>
    public string? Stretched => State.Chosen.Count == 1 && !State.Placed.Contains(State.Chosen[0]) ? State.Chosen[0] : null;

    /// <summary>Все элементы под точкой, верхний первым. Пустышки — после картинок и текста: сквозь них видно.</summary>
    public List<string> At(Vector2 point)
    {
        List<string> found = [.. State.Ids.Where(id => Has(State.Boxes[id], point)).Reverse()];
        List<string> drawn = [.. found.Where(id => !State.Plain.Contains(id))];
        return [.. drawn, .. found.Where(State.Plain.Contains)];
    }

    /// <summary>Элементы, целиком попавшие в область.</summary>
    public List<string> Within(Rect area) => [.. State.Ids.Where(id =>
    {
        var box = State.Boxes[id];
        return box.x >= area.x && box.y >= area.y && box.xMax <= area.xMax && box.yMax <= area.yMax;
    })];

    /// <summary>К кому прилипать, двигая moving: рамка их родителя и соседи с тем же родителем.</summary>
    public List<Rect> Others(IReadOnlyCollection<string> moving)
    {
        string first = moving.First();
        string parent = State.Parents[first];
        List<Rect> others = [State.Around[first]];
        others.AddRange(State.Ids.Where(id => State.Parents[id] == parent && !moving.Contains(id)).Select(id => State.Boxes[id]));
        return others;
    }

    private static bool Has(Rect box, Vector2 point) => point.X >= box.x && point.X < box.xMax && point.Y >= box.y && point.Y < box.yMax;
}
