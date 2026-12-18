using System.Numerics;

namespace PG.Navigation.Flat;

/// <summary>
/// Граф для вида сбоку. Узлы — клетки, где тело стоит на твёрдом. Рёбра: шаг влево-вправо (и на ступеньку),
/// падение с края, прыжок на другую площадку — прыжок проверяется по настоящей дуге (сила тяжести, высота прыжка,
/// скорость бега), тело на всей дуге не должно задевать стены.
/// </summary>
public sealed partial class SideViewGraph
{
    /// <summary>Самая высокая ступенька, на которую заходят без прыжка.</summary>
    public const float StepHeight = .3f;

    /// <summary>Прыжки рассчитываются с запасом: не на полную высоту и не на полную скорость.</summary>
    private const float HeightMargin = .9f, SpeedMargin = .85f;

    private const float FallLongest = 40f;

    private readonly record struct Edge(int To, StepKind Kind, float Cost, float Time);

    private readonly FlatGrid grid;
    private readonly Jumper who;
    private readonly int bodyWidth, bodyHeight, step;
    private readonly Dictionary<int, int> nodeAt = [];
    private readonly List<(int X, int Y)> nodes = [];
    private readonly List<List<Edge>> edges = [];
    private int[] groups = [];

    private SideViewGraph(FlatGrid grid, Jumper who)
    {
        (this.grid, this.who) = (grid, who);
        bodyWidth = Math.Max(1, (int)MathF.Round(who.Width * .9f / grid.Cell));
        bodyHeight = Math.Max(1, (int)MathF.Ceiling(who.Height * .95f / grid.Cell));
        step = Math.Max(1, (int)MathF.Floor(StepHeight / grid.Cell));
    }

    public int Count => nodes.Count;

    public Jumper Who => who;

    public static SideViewGraph Build(FlatGrid grid, Jumper who, CancellationToken stop = default)
    {
        var graph = new SideViewGraph(grid, who);
        graph.FindNodes(stop);
        graph.Connect(stop);
        return graph;
    }

    /// <summary>Где стоят ноги того, кто в узле.</summary>
    public Vector2 Feet(int node) => new(grid.Center(nodes[node].X, 0).X, grid.Bottom(nodes[node].Y));

    /// <summary>Узел, где можно стоять, ближе всего к ногам; сначала ищет внизу (точка в воздухе — та земля, что под ней).</summary>
    public int? NodeNear(Vector2 feet, float reach)
    {
        var (centerX, centerY) = grid.CellOf(feet + new Vector2(0, grid.Cell * .5f));
        int cells = (int)MathF.Ceiling(reach / grid.Cell);
        for (int y = centerY; y >= centerY - cells * 4; y--)          // прямо под ногами — та земля, куда он упадёт
            if (nodeAt.TryGetValue(Key(centerX, y), out int below)) return below;
            else if (grid.IsSolid(centerX, y)) break;
        int? best = null;
        float bestDistance = float.MaxValue;
        for (int y = centerY - cells; y <= centerY + cells; y++)
            for (int x = centerX - cells; x <= centerX + cells; x++)
                if (nodeAt.TryGetValue(Key(x, y), out int node) && Vector2.DistanceSquared(Feet(node), feet) is var distance && distance < bestDistance)
                    (best, bestDistance) = (node, distance);
        return best;
    }

    /// <summary>Путь шагами (без начала). false — дойти нельзя; тогда в into путь до самого близкого места.</summary>
    public bool Path(Vector2 fromFeet, Vector2 toFeet, List<FlatStep> into, float reach = 3)
    {
        into.Clear();
        if (NodeNear(fromFeet, 1) is not { } start || NodeNear(toFeet, reach) is not { } goal) return false;
        var costs = new Dictionary<int, float> { [start] = 0 };
        var parents = new Dictionary<int, (int From, Edge By)>();
        var queue = new PriorityQueue<int, float>();
        var closed = new HashSet<int>();
        queue.Enqueue(start, Vector2.Distance(Feet(start), Feet(goal)));
        int closest = start;
        float closestGuess = float.MaxValue;
        while (queue.TryDequeue(out int node, out _))
        {
            if (!closed.Add(node)) continue;
            if (node == goal) break;
            float guess = Vector2.Distance(Feet(node), Feet(goal));
            if (guess < closestGuess) (closest, closestGuess) = (node, guess);
            foreach (var edge in edges[node])
            {
                float cost = costs[node] + edge.Cost;
                if (closed.Contains(edge.To) || (costs.TryGetValue(edge.To, out float known) && known <= cost)) continue;
                costs[edge.To] = cost;
                parents[edge.To] = (node, edge);
                queue.Enqueue(edge.To, cost + Vector2.Distance(Feet(edge.To), Feet(goal)));
            }
        }
        bool whole = closed.Contains(goal);
        var steps = new List<FlatStep>();
        for (int node = whole ? goal : closest; parents.TryGetValue(node, out var back); node = back.From)
            steps.Add(new FlatStep(Feet(node), back.By.Kind, back.By.Time));
        steps.Reverse();
        Straighten(Feet(start), steps, into);
        return whole;
    }

    /// <summary>Группа узлов, между которыми ходят пешком; прыжки соединяют разные группы.</summary>
    public int GroupOf(int node) => groups[node];

    /// <summary>Шаги пешком подряд в одну сторону — один шаг до последней точки.</summary>
    private static void Straighten(Vector2 start, List<FlatStep> steps, List<FlatStep> into)
    {
        var previous = start;
        for (int index = 0; index < steps.Count; index++)
        {
            var now = steps[index];
            bool walksOn = now.Kind == StepKind.Walk && index + 1 < steps.Count && steps[index + 1].Kind == StepKind.Walk
                           && MathF.Sign(now.Point.X - previous.X) == MathF.Sign(steps[index + 1].Point.X - now.Point.X);
            if (walksOn) continue;
            into.Add(now);
            previous = now.Point;
        }
    }

    private static int Key(int x, int y) => (y << 16) ^ (x & 0xFFFF);

    private bool Fits(int x, int y)
    {
        int left = x - (bodyWidth - 1) / 2;
        for (int row = y; row < y + bodyHeight; row++)
            for (int column = left; column < left + bodyWidth; column++)
                if (grid.IsSolid(column, row)) return false;
        return true;
    }

    private bool Supported(int x, int y)
    {
        int left = x - (bodyWidth - 1) / 2;
        for (int column = left; column < left + bodyWidth; column++)
            if (grid.Inside(column, y - 1) && grid.IsSolid(column, y - 1)) return true;
        return false;
    }

    private bool Stands(int x, int y) => Supported(x, y) && Fits(x, y);

    private void FindNodes(CancellationToken stop)
    {
        for (int y = 1; y < grid.Height; y++)
        {
            stop.ThrowIfCancellationRequested();
            for (int x = 0; x < grid.Width; x++)
            {
                if (!Stands(x, y)) continue;
                nodeAt[Key(x, y)] = nodes.Count;
                nodes.Add((x, y));
                edges.Add([]);
            }
        }
    }

    private void Connect(CancellationToken stop)
    {
        for (int node = 0; node < nodes.Count; node++)
        {
            var (x, y) = nodes[node];
            foreach (int side in (ReadOnlySpan<int>)[-1, 1])
                if (!Walk(node, x + side, y)) Fall(node, x + side, y);
        }
        Group();
        if (who.JumpHeight > .05f) Jumps(stop);
    }

    /// <summary>Шаг в соседний столбец: ровно, на ступеньку вверх или вниз.</summary>
    private bool Walk(int node, int x, int y)
    {
        for (int rise = 0; rise <= step; rise++)
            foreach (int to in (ReadOnlySpan<int>)[y + rise, y - rise])
                if (nodeAt.TryGetValue(Key(x, to), out int next) && (to <= y || Fits(nodes[node].X, to)))
                {
                    edges[node].Add(new Edge(next, StepKind.Walk, Vector2.Distance(Feet(node), Feet(next)), 0));
                    return true;
                }
        return false;
    }

    /// <summary>С края вниз: тело должно пролезть на всём пути до земли.</summary>
    private void Fall(int node, int x, int y)
    {
        if (!Fits(x, y)) return;
        int lowest = Math.Max(1, y - (int)(FallLongest / grid.Cell));
        for (int to = y - 1; to >= lowest; to--)
        {
            if (!Fits(x, to)) return;
            if (!nodeAt.TryGetValue(Key(x, to), out int landing)) continue;
            float drop = (y - to) * grid.Cell;
            float time = MathF.Sqrt(2 * drop / Math.Max(who.Gravity, .1f));
            edges[node].Add(new Edge(landing, StepKind.Fall, drop * .5f + grid.Cell + .2f, time));
            return;
        }
    }

    /// <summary>Группы «дойдёшь пешком»: прыгать стоит только между ними.</summary>
    private void Group()
    {
        groups = new int[nodes.Count];
        Array.Fill(groups, -1);
        var stack = new Stack<int>();
        int group = 0;
        for (int first = 0; first < nodes.Count; first++)
        {
            if (groups[first] >= 0) continue;
            stack.Push(first);
            groups[first] = group;
            while (stack.TryPop(out int node))
                foreach (var edge in edges[node])
                    if (edge.Kind == StepKind.Walk && groups[edge.To] < 0)
                    {
                        groups[edge.To] = group;
                        stack.Push(edge.To);
                    }
            group++;
        }
    }
}
