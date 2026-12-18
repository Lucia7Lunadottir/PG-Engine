using System.Numerics;

namespace PG.Navigation.Flat;

/// <summary>
/// Пути для вида сверху: A* по клеткам, где агенту хватает места (Clearance не меньше его радиуса), наискосок — только
/// если оба соседа свободны (углы не срезает). Потом путь выпрямляется: из каждой точки — сразу в самую дальнюю видимую.
/// Звать можно из нескольких потоков: у каждого свои рабочие массивы.
/// </summary>
public sealed class TopDownPlanner(FlatGrid grid)
{
    /// <summary>Столько клеток самое большее раскрывает один поиск; не нашёл — путь до самой близкой к цели.</summary>
    public const int MostSteps = 400_000;

    private static readonly (int X, int Y, float Cost)[] Neighbours =
        [(1, 0, 1), (-1, 0, 1), (0, 1, 1), (0, -1, 1), (1, 1, 1.41421356f), (1, -1, 1.41421356f), (-1, 1, 1.41421356f), (-1, -1, 1.41421356f)];

    [ThreadStatic] private static Search? search;

    public FlatGrid Grid => grid;

    public bool Walkable(int x, int y, float radius) => !grid.IsSolid(x, y) && grid.Clearance(x, y) >= radius;

    /// <summary>Ближайшая середина клетки, где агенту хватает места; null — в пределах reach такой нет.</summary>
    public Vector2? Nearest(Vector2 at, float radius, float reach)
    {
        var (centerX, centerY) = grid.CellOf(at);
        if (Walkable(centerX, centerY, radius)) return at;
        int rings = (int)MathF.Ceiling(reach / grid.Cell);
        Vector2? best = null;
        float bestDistance = float.MaxValue;
        for (int ring = 1; ring <= rings && best is null; ring++)
            for (int y = centerY - ring; y <= centerY + ring; y++)
                for (int x = centerX - ring; x <= centerX + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - centerX), Math.Abs(y - centerY)) != ring || !Walkable(x, y, radius)) continue;
                    float distance = Vector2.DistanceSquared(grid.Center(x, y), at);
                    if (distance < bestDistance) (best, bestDistance) = (grid.Center(x, y), distance);
                }
        return best;
    }

    /// <summary>Видно ли b из a так, чтобы агент прошёл по прямой и нигде не задел стену.</summary>
    public bool Visible(Vector2 from, Vector2 to, float radius)
    {
        float length = Vector2.Distance(from, to);
        int samples = Math.Max(1, (int)MathF.Ceiling(length / (grid.Cell * .5f)));
        for (int sample = 0; sample <= samples; sample++)
        {
            var (x, y) = grid.CellOf(Vector2.Lerp(from, to, sample / (float)samples));
            if (!Walkable(x, y, radius)) return false;
        }
        return true;
    }

    /// <summary>Путь точками (без начала, с концом). false — дойти нельзя; тогда в into путь до самого близкого места.</summary>
    public bool Path(Vector2 from, Vector2 to, float radius, List<Vector2> into)
    {
        into.Clear();
        if (Nearest(from, radius, 2) is not { } start) return false;
        var goal = Nearest(to, radius, 2);
        var (startX, startY) = grid.CellOf(start);
        var (goalX, goalY) = grid.CellOf(goal ?? to);
        if (goal is { } direct && Visible(start, direct, radius))
        {
            into.Add(direct);
            return Vector2.Distance(direct, to) < grid.Cell * 2;
        }
        var cells = new List<int>();
        bool whole = Find(startX, startY, goalX, goalY, radius, cells) && goal is not null;
        var points = new List<Vector2>(cells.Count + 1) { start };
        foreach (int cell in cells) points.Add(grid.Center(cell % grid.Width, cell / grid.Width));
        if (whole) points[^1] = goal!.Value;
        for (int now = 0; now < points.Count - 1;)
        {
            int far = now + 1;
            while (far + 1 < points.Count && Visible(points[now], points[far + 1], radius)) far++;
            into.Add(points[far]);
            now = far;
        }
        return whole && Vector2.Distance(goal!.Value, to) < grid.Cell * 2;
    }

    /// <summary>Случайное место в радиусе, куда отсюда можно дойти.</summary>
    public Vector2? Random(Vector2 center, float radius, float agentRadius, System.Random random)
    {
        var way = new List<Vector2>();
        for (int attempt = 0; attempt < 30; attempt++)
        {
            float angle = random.NextSingle() * MathF.Tau, distance = radius * MathF.Sqrt(random.NextSingle());
            var place = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance;
            var (x, y) = grid.CellOf(place);
            if (Walkable(x, y, agentRadius) && Path(center, place, agentRadius, way)) return place;
        }
        return null;
    }

    private bool Find(int startX, int startY, int goalX, int goalY, float radius, List<int> into)
    {
        var work = search ??= new Search();
        work.Prepare(grid.Width * grid.Height);
        int start = startY * grid.Width + startX, goal = goalY * grid.Width + goalX;
        work.Open(start, 0, Guess(startX, startY, goalX, goalY), -1);
        int closest = start;
        float closestGuess = float.MaxValue;
        for (int steps = 0; steps < MostSteps && work.Queue.TryDequeue(out int cell, out _); steps++)
        {
            if (work.Closed(cell)) continue;
            work.Close(cell);
            if (cell == goal) return Back(work, cell, into);
            int x = cell % grid.Width, y = cell / grid.Width;
            float guess = Guess(x, y, goalX, goalY);
            if (guess < closestGuess) (closest, closestGuess) = (cell, guess);
            foreach (var (stepX, stepY, cost) in Neighbours)
            {
                int nextX = x + stepX, nextY = y + stepY;
                if (!Walkable(nextX, nextY, radius)) continue;
                if (stepX != 0 && stepY != 0 && (!Walkable(x + stepX, y, radius) || !Walkable(x, y + stepY, radius))) continue;
                int next = nextY * grid.Width + nextX;
                if (work.Closed(next)) continue;
                work.Open(next, work.Cost(cell) + cost, Guess(nextX, nextY, goalX, goalY), cell);
            }
        }
        Back(work, closest, into);
        return false;
    }

    private static bool Back(Search work, int cell, List<int> into)
    {
        for (; cell >= 0 && work.From(cell) >= 0; cell = work.From(cell)) into.Add(cell);
        into.Reverse();
        return true;
    }

    /// <summary>Сколько клеток до цели самое меньшее (прямо и наискосок).</summary>
    private static float Guess(int x, int y, int goalX, int goalY)
    {
        int across = Math.Abs(x - goalX), up = Math.Abs(y - goalY);
        return Math.Max(across, up) + .41421356f * Math.Min(across, up);
    }

    /// <summary>Рабочие массивы поиска: метка «этот поиск» вместо очистки, чтобы не стирать миллионы клеток каждый раз.</summary>
    private sealed class Search
    {
        public readonly PriorityQueue<int, float> Queue = new();
        private int[] seen = [], parents = [];
        private float[] costs = [];
        private bool[] closed = [];
        private int stamp;

        public void Prepare(int cells)
        {
            if (seen.Length < cells) (seen, parents, costs, closed) = (new int[cells], new int[cells], new float[cells], new bool[cells]);
            Queue.Clear();
            if (++stamp == int.MaxValue) (stamp, seen) = (1, new int[seen.Length]);
        }

        public void Open(int cell, float cost, float guess, int parent)
        {
            if (seen[cell] == stamp && costs[cell] <= cost) return;
            (seen[cell], costs[cell], parents[cell], closed[cell]) = (stamp, cost, parent, false);
            Queue.Enqueue(cell, cost + guess);
        }

        public bool Closed(int cell) => seen[cell] == stamp && closed[cell];

        public void Close(int cell) => closed[cell] = true;

        public float Cost(int cell) => costs[cell];

        public int From(int cell) => seen[cell] == stamp ? parents[cell] : -1;
    }
}
