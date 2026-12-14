using System.Numerics;

namespace PG.Core.Animation;

/// <summary>Во что упираются волосы: шар или капсула между двумя точками мира.</summary>
public readonly record struct SpringShape(Vector3 From, Vector3 To, float Radius);

/// <summary>Настройки пружинящих костей. Пары чисел — во сколько раз сильнее у корня и на кончике.</summary>
public sealed record SpringSettings(string Bones, string Exclude, string End, float Stiffness, float Damping, float Gravity, float AngleLimit, float Radius, float Inertia, Vector3 Wind,
    Vector2 StiffnessAlong, Vector2 DampingAlong, Vector2 GravityAlong, Vector2 RadiusAlong);

/// <summary>
/// Пружинящие кости: хвост, грива, одежда, цепочка. Её SpringBone из World without Time: те же числа значат то же самое,
/// но от числа кадров в секунду ничего не зависит. Считает в координатах мира.
/// </summary>
public sealed class SpringChain(SpringSettings s)
{
    private const float Usual = 1f / 60;            // шаг её SpringBone в World without Time (referenceFps 60, subSteps 1): под него подобраны все силы. 1/100 делал хвост вязким и «без веса» (она, 10.12)
    private const float Longest = .1f, Teleport = 3, Breath = .0387f;      // сглаживание скорости тела: при 60 кадрах — её Lerp(…, 0.35) из World without Time
    private const int MostSteps = 6, Tightening = 8;

    /// <summary>Node — сама кость, Child — к какой тянется (меньше нуля — последняя), Above — номер кости над ней в этом списке.</summary>
    private readonly record struct Link(int Node, int Child, int Above, float Along);

    private readonly List<Link> links = [];
    private Vector3[] heads = [], tails = [], tips = [], speeds = [], prevTips = [], dirs = [], lastDirs = [], shown = [];
    private Vector3[] lastHeads = [], lastTails = [], goalHeads = [], goalTails = [];     // где тело было в прошлом кадре и где оно сейчас
    private Quaternion[] turns = [];
    private bool built, placed;
    private Vector3 before, velocity;
    private float lastStep = Usual, pending;       // pending — время, которое ещё не досчитано целым шагом

    /// <summary>Сколько костей нашлось.</summary>
    public int Count => links.Count;

    /// <summary>Где кончики костей на экране: так их рисуют и проверяют.</summary>
    public IReadOnlyList<Vector3> Tips => shown;

    /// <summary>Начать заново с позы анимации: персонажа перенесли.</summary>
    public void Reset() => placed = false;

    /// <summary>place — где модель стоит в мире, end — куда прикреплён второй конец; null — как в анимации.</summary>
    public void Step(BonePose pose, in Matrix4x4 place, float delta, IReadOnlyList<SpringShape> shapes, Vector3? end)
    {
        if (!built) Build(pose);
        if (links.Count == 0 || !Matrix4x4.Decompose(place, out _, out var rotation, out _)) return;
        for (int i = 0; i < links.Count; i++)
        {
            heads[i] = Vector3.Transform(pose.At(links[i].Node), place);
            tails[i] = Vector3.Transform(TailOf(pose, i), place);
        }
        bool tied = s.End.Length > 0;
        var hook = end ?? tails[^1];
        if (!placed || (heads[0] - before).Length() > Teleport) Start();
        delta = Math.Min(delta, Longest);
        if (delta > 0) Simulate(delta, shapes, tied, hook);
        heads.CopyTo(lastHeads, 0);
        tails.CopyTo(lastTails, 0);
        Show(pose, rotation);
    }

    /// <summary>
    /// Шаги ровно по Usual, как в её игре: тогда хвост одинаков при любом числе кадров (шаги другой длины делали его то вялым,
    /// то хлёстким — она, 10.12). Тело на шаге — там, где оно было в этот миг внутри кадра. Между шагами хвост на экране
    /// продолжает последний шаг (Show), поэтому не дёргается, даже когда в кадре шага нет.
    /// </summary>
    private void Simulate(float delta, IReadOnlyList<SpringShape> shapes, bool tied, Vector3 hook)
    {
        heads.CopyTo(goalHeads, 0);
        tails.CopyTo(goalTails, 0);
        pending += delta;
        for (int k = 0; pending >= Usual - 1e-5f && k < MostSteps; k++)
        {
            pending -= Usual;
            float part = Math.Clamp(1 - pending / delta, 0, 1);
            for (int i = 0; i < links.Count; i++)
                (heads[i], tails[i]) = (Vector3.Lerp(lastHeads[i], goalHeads[i], part), Vector3.Lerp(lastTails[i], goalTails[i], part));
            velocity = Vector3.Lerp(velocity, (heads[0] - before) / Usual, 1 - MathF.Exp(-Usual / Breath));
            before = heads[0];
            if (tied) StepTied(Usual, shapes, hook);
            else StepFree(Usual, shapes);
            lastStep = Usual;
            for (int i = 0; i < links.Count; i++)
                (lastDirs[i], dirs[i]) = (dirs[i], tips[i] - (tied && links[i].Above >= 0 ? tips[links[i].Above] : HeadOf(i)));
        }
        pending = Math.Clamp(pending, 0, Usual);            // просадка дольше MostSteps шагов: догонять не будем
        goalHeads.CopyTo(heads, 0);
        goalTails.CopyTo(tails, 0);
    }

    /// <summary>Какие кости качаются, отрезками в координатах модели: так их показывает редактор.</summary>
    public IEnumerable<Vector3> Lines(BonePose pose)
    {
        if (!built) Build(pose);
        for (int i = 0; i < links.Count; i++)
        {
            yield return pose.At(links[i].Node);
            yield return TailOf(pose, i);
        }
    }

    // --- какие кости ------------------------------------------------------------------------------
    private static IEnumerable<string> Names(string text) => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private void Build(BonePose pose)
    {
        built = true;
        var skip = Names(s.Exclude).Select(pose.Find).Where(n => n >= 0).ToHashSet();
        if (s.End.Length > 0) BuildTied(pose);
        else
            foreach (var root in Names(s.Bones).Select(pose.Find).Where(n => n >= 0))
                BuildTree(pose, root, skip);
        (heads, tails, tips, speeds, turns) = (new Vector3[links.Count], new Vector3[links.Count], new Vector3[links.Count], new Vector3[links.Count], new Quaternion[links.Count]);
        (dirs, lastDirs, shown) = (new Vector3[links.Count], new Vector3[links.Count], new Vector3[links.Count]);
        prevTips = new Vector3[links.Count];
        (lastHeads, lastTails, goalHeads, goalTails) = (new Vector3[links.Count], new Vector3[links.Count], new Vector3[links.Count], new Vector3[links.Count]);
    }

    /// <summary>Вся ветка от корня: у гривы бывает много прядей.</summary>
    private void BuildTree(BonePose pose, int root, HashSet<int> skip)
    {
        var found = new List<(int Node, int Above, int Depth)> { (root, -1, 0) };
        for (int i = 0; i < found.Count; i++)
            foreach (int child in pose.Children(found[i].Node))
                if (!skip.Contains(child)) found.Add((child, i, found[i].Depth + 1));
        int first = links.Count, deepest = Math.Max(1, found.Max(f => f.Depth));
        for (int i = 0; i < found.Count; i++)
        {
            int next = found.FindIndex(f => f.Above == i);
            links.Add(new Link(found[i].Node, next < 0 ? -1 : found[next].Node, found[i].Above < 0 ? -1 : first + found[i].Above, (float)found[i].Depth / deepest));
        }
    }

    /// <summary>Дорога от корня до второго закреплённого конца.</summary>
    private void BuildTied(BonePose pose)
    {
        int root = Names(s.Bones).Select(pose.Find).FirstOrDefault(-1), at = pose.Find(s.End);
        var way = new List<int>();
        for (; at >= 0 && at != root; at = pose.ParentOf(at)) way.Insert(0, at);
        if (root < 0 || at != root || way.Count == 0) return;
        way.Insert(0, root);
        for (int i = 0; i + 1 < way.Count; i++)
            links.Add(new Link(way[i], way[i + 1], i - 1, (float)i / Math.Max(1, way.Count - 2)));
    }

    /// <summary>У последней кости ребёнка нет: продолжаем туда же, куда шла предыдущая.</summary>
    private Vector3 TailOf(BonePose pose, int i)
    {
        var link = links[i];
        var at = pose.At(link.Node);
        if (link.Child >= 0) return pose.At(link.Child);
        int above = link.Above >= 0 ? links[link.Above].Node : pose.ParentOf(link.Node);
        var way = above >= 0 ? at - pose.At(above) : Vector3.Zero;
        return at + (way.Length() > 1e-4f ? way : Unit(Vector3.TransformNormal(Vector3.UnitY, pose.PlaceOf(link.Node)), Vector3.UnitY) * .1f);       // кости из Blender смотрят по своей оси Y
    }

    private void Start()
    {
        placed = true;
        tails.CopyTo(tips, 0);
        tails.CopyTo(prevTips, 0);
        heads.CopyTo(lastHeads, 0);
        tails.CopyTo(lastTails, 0);
        Array.Clear(speeds);
        (before, velocity, pending) = (heads[0], Vector3.Zero, 0);
        for (int i = 0; i < links.Count; i++) dirs[i] = lastDirs[i] = tails[i] - heads[i];
    }

    // --- движение -----------------------------------------------------------------------------------
    private static float Along(Vector2 ends, float part) => ends.X + (ends.Y - ends.X) * part;

    /// <summary>Как её толкает: упругость, тяжесть, ветер и собственный бег.</summary>
    /// <summary>
    /// Её формула из World without Time дословно (SpringBoneManager.IntegrateAndApplyJob): скорость — разница прошлых положений кончика,
    /// упругость, тяжесть и ветер с собственным бегом — смещением за шаг. Шаг всегда один (Usual), поэтому от кадров не зависит.
    /// </summary>
    private Vector3 Pushed(int i, Vector3 wanted, float step)
    {
        float part = links[i].Along, d = Math.Clamp(s.Damping * Along(s.DampingAlong, part), 0, .99f);
        // при шаге ровно Usual — её формула как есть; при другом шаге: скорость — с поправкой на прошлый шаг (Верле с переменным шагом),
        // затухание и силы — на долю Usual, чтобы движение за секунду не зависело от того, сколько кадров в ней
        float scale = step / Usual;
        var vel = (tips[i] - prevTips[i]) * (step / lastStep) * Math.Max(0, 1 - d * scale);     // затухание пропорционально шагу: равновесие хвоста от длины шага не зависит
        var force = (wanted - tips[i]) * (s.Stiffness * Along(s.StiffnessAlong, part)) - Vector3.UnitY * (s.Gravity * Along(s.GravityAlong, part))
                  + s.Wind - velocity * (s.Inertia * Along(new(.4f, 1.2f), part));
        return tips[i] + vel + force * (step * scale);
    }

    private void StepFree(float step, IReadOnlyList<SpringShape> shapes)
    {
        for (int i = 0; i < links.Count; i++)
        {
            int above = links[i].Above;
            // кость висит на той, что выше: куда повернулась она, туда и эта
            var turned = above < 0 ? Quaternion.Identity : turns[above];
            var head = above < 0 ? heads[i] : HeadOf(above) + Vector3.Transform(heads[i] - heads[above], turned);
            var rest = Vector3.Transform(tails[i] - heads[i], turned);
            float length = rest.Length();
            if (length < 1e-6f)
            {
                (tips[i], turns[i]) = (head, turned);
                continue;
            }
            var way = Limited(rest / length, Unit(Pushed(i, head + rest, step) - head, rest / length));
            var tip = head + way * length;
            if (shapes.Count > 0) tip = head + Unit(Outside(tip, i, shapes) - head, way) * length;
            speeds[i] = (tip - tips[i]) / step;
            (prevTips[i], tips[i]) = (tips[i], tip);
            turns[i] = Rotations.Between(rest, tip - head) * turned;
        }
    }

    private Vector3 HeadOf(int i) => links[i].Above is var above && above < 0 ? heads[i] : HeadOf(above) + Vector3.Transform(heads[i] - heads[above], turns[above]);

    private Vector3 Limited(Vector3 rest, Vector3 way)
    {
        if (MathF.Acos(Math.Clamp(Vector3.Dot(rest, way), -1, 1)) <= s.AngleLimit) return way;
        var axis = Vector3.Cross(rest, way);
        if (axis.LengthSquared() < 1e-10f)
            axis = Vector3.Cross(rest, MathF.Abs(rest.Y) < .9f ? Vector3.UnitY : Vector3.UnitX);
        return Vector3.Transform(rest, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), s.AngleLimit));
    }

    /// <summary>Оба конца закреплены: цепочка, ремень, мост. Звенья не растягиваются и провисают сами.</summary>
    private void StepTied(float step, IReadOnlyList<SpringShape> shapes, Vector3 hook)
    {
        int last = links.Count - 1;
        Span<Vector3> old = stackalloc Vector3[links.Count];
        tips.CopyTo(old);
        for (int i = 0; i < last; i++)
        {
            tips[i] = Pushed(i, tails[i], step);
            if (shapes.Count > 0) tips[i] = Outside(tips[i], i, shapes);
        }
        for (int n = 0; n < Tightening; n++)
        {
            tips[last] = hook;
            for (int i = last; i > 0; i--)
                tips[i - 1] = tips[i] + Unit(tips[i - 1] - tips[i], -Vector3.UnitY) * Length(i);
            for (int i = 0; i <= last; i++)
            {
                var from = i == 0 ? heads[0] : tips[i - 1];
                tips[i] = from + Unit(tips[i] - from, Vector3.UnitY) * Length(i);
            }
        }
        for (int i = 0; i <= last; i++) (speeds[i], prevTips[i]) = ((tips[i] - old[i]) / step, old[i]);
    }

    private float Length(int i) => (tails[i] - heads[i]).Length();

    private Vector3 Outside(Vector3 point, int i, IReadOnlyList<SpringShape> shapes)
    {
        float own = s.Radius * Along(s.RadiusAlong, links[i].Along);
        for (int n = 0; n < shapes.Count; n++)
        {
            var shape = shapes[n];
            var along = shape.To - shape.From;
            float length = along.LengthSquared(), part = length < 1e-10f ? 0 : Math.Clamp(Vector3.Dot(point - shape.From, along) / length, 0, 1), room = shape.Radius + own;
            var near = shape.From + along * part;
            if ((point - near).LengthSquared() < room * room)
                point = near + Unit(point - near, Vector3.UnitY) * room;
        }
        return point;
    }

    private static Vector3 Unit(Vector3 v, Vector3 otherwise) => v.Length() is var length && length > 1e-6f ? v / length : otherwise;

    // --- показать -----------------------------------------------------------------------------------
    private void Show(BonePose pose, Quaternion rotation)
    {
        bool tied = s.End.Length > 0;
        var back = Quaternion.Conjugate(rotation);
        for (int i = 0; i < links.Count; i++)
        {
            int above = links[i].Above;
            var turned = above < 0 ? Quaternion.Identity : turns[above];
            var head = !tied ? HeadOf(i) : above < 0 ? heads[i] : shown[above];
            // между шагами — дальше тем же ходом, что был за последний шаг: без задержки и без рывков
            var way = dirs[i] + (dirs[i] - lastDirs[i]) * (pending / Usual);
            shown[i] = head + Unit(way, dirs[i]) * dirs[i].Length();
            var now = Rotations.Between(Vector3.Transform(tails[i] - heads[i], turned), shown[i] - head);
            turns[i] = now * turned;
            pose.Turn(links[i].Node, back * now * rotation);
        }
    }
}
