using System.Numerics;
using PG.Core;

namespace PG;

public enum LandTool { Raise, Flatten, Smooth, Paint }

/// <summary>Одно касание земли. Amount — метры для Raise, сила от 0 до 1 для остальных; Layer — с единицы.</summary>
public readonly record struct LandEdit(LandTool Tool, Vector3 Place, float Radius, float Amount, int Layer = 0);

/// <summary>Земля и лес идущей игры. Мир о том, как они устроены, ничего не знает.</summary>
public interface ILands
{
    void Edit(LandEdit edit);

    float? Height(Vector3 place);

    Vector3 Normal(Vector3 place);

    int Layer(Vector3 place);

    int RemoveTrees(Vector3 place, float radius);

    void PlantTree(string id, Vector3 place, float scale);

    Tree? NearestTree(Vector3 place, float radius);

    string Save();

    void Load(string saved);
}

/// <summary>
/// Земля из кода, прямо в игре: <c>Terrain.Dig(hit.Point, 2, 1)</c>. Меняются и картинка, и физика, и дорога для врагов. Сцена в редакторе остаётся прежней.
/// </summary>
public static class Terrain
{
    private static ILands? Lands => World.Current?.Lands;

    /// <summary>Насыпать: посередине на height метров, к краю меньше.</summary>
    public static void Raise(Vector3 point, float radius, float height) => Lands?.Edit(new(LandTool.Raise, point, radius, height));

    /// <summary>Выкопать.</summary>
    public static void Dig(Vector3 point, float radius, float depth) => Raise(point, radius, -depth);

    /// <summary>Выровнять до высоты этой точки: площадка под дом.</summary>
    public static void Flatten(Vector3 point, float radius, float strength = 1) => Lands?.Edit(new(LandTool.Flatten, point, radius, strength));

    public static void Smooth(Vector3 point, float radius, float strength = .5f) => Lands?.Edit(new(LandTool.Smooth, point, radius, strength));

    /// <summary>Покрасить слоем 1–8: тропинка, выжженная трава.</summary>
    public static void Paint(Vector3 point, float radius, int layer, float strength = 1) => Lands?.Edit(new(LandTool.Paint, point, radius, strength, layer));

    /// <summary>Высота земли в этом месте; null — земли здесь нет.</summary>
    public static float? Height(Vector3 point) => Lands?.Height(point);

    /// <summary>Куда смотрит склон.</summary>
    public static Vector3 Normal(Vector3 point) => Lands?.Normal(point) ?? Vector3.UnitY;

    /// <summary>Какого слоя здесь больше всего, 1–8: звук шагов по снегу. 0 — земли нет.</summary>
    public static int Layer(Vector3 point) => Lands?.Layer(point) ?? 0;

    /// <summary>Всё, что в игре выкопали, насыпали, покрасили, посадили и срубили, одной строкой: положи её в сохранение.</summary>
    public static string Save() => Lands?.Save() ?? "";

    /// <summary>Вернуть сохранённое.</summary>
    public static void Load(string saved) => Lands?.Load(saved);
}

/// <summary>Дерево, найденное в лесу. Kind — объект с компонентом Trees.</summary>
public readonly record struct Tree(ObjectLink Kind, Vector3 Place, float Scale);

/// <summary>Лес из кода: <c>if (Trees.Remove(hit.Point, 1) > 0) …</c></summary>
public static class Trees
{
    private static ILands? Lands => World.Current?.Lands;

    /// <summary>Срубить все деревья не дальше radius. Возвращает, сколько их было.</summary>
    public static int Remove(Vector3 point, float radius) => Lands?.RemoveTrees(point, radius) ?? 0;

    /// <summary>Посадить. kind — объект с компонентом Trees: его модель и вырастет.</summary>
    public static void Plant(ObjectLink kind, Vector3 point, float scale = 1) => Lands?.PlantTree(kind.Id, point, scale);

    /// <summary>Ближайшее дерево не дальше radius.</summary>
    public static bool Nearest(Vector3 point, float radius, out Tree tree)
    {
        var found = Lands?.NearestTree(point, radius);
        tree = found ?? default;
        return found is not null;
    }
}

/// <summary>Оставляет следы на мягкой земле: снегу, песке. Какие слои мягкие, выбирают у Terrain.</summary>
[AddComponentMenu("render")]
public struct GroundTracks : IComponent
{
    /// <summary>Размер одного следа, метров.</summary>
    [Default(0.12f)]
    [Min(0.02f)]
    [Max(5f)]
    public float Radius;

    /// <summary>Насколько глубокий, от 0 до 1.</summary>
    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Depth;

    /// <summary>Сколько ног: 0 — сплошной след, как у шара или саней.</summary>
    [Default(4)]
    [Min(0f)]
    [Max(4f)]
    public int Legs;

    /// <summary>Длина шага.</summary>
    [Default(0.6f)]
    [Min(0.05f)]
    [Max(10f)]
    [ShowIf("Legs", 1, 2, 3, 4)]
    public float Step;

    /// <summary>Расстояние между левым и правым следом, между передними и задними.</summary>
    [Default(0.3f)]
    [Min(0f)]
    [Max(10f)]
    [ShowIf("Legs", 1, 2, 3, 4)]
    public float Width;

    [Default(0.7f)]
    [Min(0f)]
    [Max(10f)]
    [ShowIf("Legs", 3, 4)]
    public float Length;

    /// <summary>Выше этого над землёй следов нет.</summary>
    [Default(0.4f)]
    [Min(0.01f)]
    [Max(10f)]
    public float Reach;

    internal Vector3 Last;
    internal float Walked;
    internal bool Left, Started;

    public static void AddTo(GameCode code) => code.AddComponent("GroundTracks", c => new GroundTracks
    {
        Radius = Math.Clamp(c.Float("Radius", .12f), .02f, 5),
        Depth = Math.Clamp(c.Float("Depth", 1), 0, 1),
        Legs = (int)Math.Clamp(c.Float("Legs", 4), 0, 4),
        Step = Math.Max(.05f, c.Float("Step", .6f)),
        Width = Math.Max(0, c.Float("Width", .3f)),
        Length = Math.Max(0, c.Float("Length", .7f)),
        Reach = Math.Max(.01f, c.Float("Reach", .4f)),
    });

    /// <summary>Куда ступил на этом шаге. place — где он сейчас; stamp — поставить след.</summary>
    public void Walk(Vector3 place, Action<Vector3> stamp)
    {
        var way = (place - Last) with { Y = 0 };
        float far = way.Length();
        if (!Started || far > 5)        // появился или перенесли
        {
            (Last, Started, Walked) = (place, true, 0);
            return;
        }
        float each = Legs == 0 ? Math.Max(Radius * .6f, .03f) : Step;
        if (far < 1e-4f || Walked + far < each)
        {
            Walked += far;
            Last = place;
            return;
        }
        Vector3 ahead = way / far, side = new(-ahead.Z, 0, ahead.X);
        for (float at = each - Walked; at <= far; at += each)
        {
            var here = Last + way * (at / far);
            if (Legs == 0) stamp(here);
            else
            {
                float sign = Left ? -.5f : .5f;
                Left = !Left;
                stamp(here + side * Width * sign + ahead * (Legs > 2 ? Length / 2 : 0));
                if (Legs > 2) stamp(here - side * Width * sign - ahead * Length / 2);       // задняя нога — с другой стороны
            }
        }
        Walked = (Walked + far) % each;
        Last = place;
    }
}
