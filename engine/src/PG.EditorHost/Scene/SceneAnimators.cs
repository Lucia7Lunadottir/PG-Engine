using System.Numerics;
using PG.Core;
using PG.Core.Animation;
using PG.Rendering;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using Stride.Engine;

namespace PG.EditorHost;

/// <summary>Выбирает анимации объектов с Animator. Сами кости считает видеокарта.</summary>
public sealed class SceneAnimators(World world, SceneView view, AssetLibrary assets, GameCode? code, FieldAnimation fields)
{
    private const float AirAfter = .12f, DefaultRun = 4.5f, SpeedTime = .08f;      // на кочке герой не успевает «полететь»

    private const int Many = 256;               // с такой толпы выгодно занять несколько ядер

    private sealed class Actor(AnimatorSettings settings)
    {
        public readonly AnimatorSettings Settings = settings;
        public readonly ClipPlayer Player = new();
        public readonly Clip?[] Clips = new Clip?[Enum.GetValues<Activity>().Length];
        public readonly ClipRange[] Ranges = new ClipRange[Enum.GetValues<Activity>().Length];
        public readonly List<(int Shape, float[] Frames)>[] Faces = Enum.GetValues<Activity>().Select(_ => new List<(int, float[])>()).ToArray();
        public readonly List<string> Said = [];
        public bool HasFaces, Attached;
        public SkinPose? Pose;
        public BatchedModel? Model;
        public ControllerActor? Controller;
        public Action<BonePose>? Correct;
        public string Id = "";
        public readonly MixLayer[] Mix = [new()];
        public Matrix4x4[] Bones = [];
        public Friflo.Engine.ECS.Entity Entity;
        public Vector3? Place;
        public float Air, Speed;
        public Activity Activity;
    }

    private static readonly ParallelOptions Threads = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6) };
    private readonly Dictionary<string, Actor> actors = [];
    private readonly List<Actor> ready = [];
    private readonly Rigging rigging = new(world);

    public void Load()
    {
        actors.Clear();
        foreach (var id in view.Records.All.Keys) Update(id);
    }

    /// <summary>Объект изменили в редакторе.</summary>
    public void Update(string id)
    {
        if (view.Records.IsActive(id) && view.Records.All.TryGetValue(id, out var record) && (record.Components.TryGetValue(Animators.Name, out var json) || Springy(record)))
        {
            var c = new ComponentReader(json);
            var controller = assets.Controller(c.Text("Controller", ""));
            actors[id] = new Actor(AnimatorSettings.Read(c)) { Id = id, Controller = controller is null ? null : new ControllerActor(controller, assets) };
        }
        else actors.Remove(id);
        fields.Forget(id);
    }

    /// <summary>Модель без Animator, но с пружинящими костями: цепочка, вывеска.</summary>
    private static bool Springy(EntityRecord record) => RigComponents.Names.Any(record.Components.ContainsKey) && record.Components.TryGetValue("MeshRenderer", out var mesh) && new ComponentReader(mesh).Text("Model", "").Length > 0;

    /// <summary>Для журнала первых кадров (17.12): мс на подключение скриптов контроллеров, подготовку клипов, проигрывание.</summary>
    public static long AttachMs, PrepareMs, PlayMs;

    private readonly ref struct Timed(ref long into, long started)
    {
        private readonly ref long into = ref into;
        public void Dispose() => into += (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    public void Step(float delta)
    {
        ready.Clear();
        rigging.Collect();
        foreach (var (id, actor) in actors)
        {
            if (actor.Model?.Entity is null)
            {
                actor.Model = view.Find(id)?.Get<BatchedModel>();
                actor.Entity = world.Find(id) ?? default;
                if (code is not null && !actor.Attached && !actor.Entity.IsNull && actor.Controller is { } c)
                {
                    actor.Attached = true;
                    long attachStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                    using var _ = new Timed(ref AttachMs, attachStarted);
                    c.Attach(actor.Entity.GetComponent<Animator>().Parameters, new ObjectLink(actor.Entity), code, Missing, (name, e) => Failed?.Invoke(name, e));
                }
            }
            if (actor.Entity.IsNull || id == Held) continue;
            if (!actor.Entity.HasComponent<Animator>()) actor.Entity.AddComponent(new Animator { Parameters = new AnimatorParameters() });       // цепочка без анимаций
            if (actor.Model is not { File.Moves: true, Pose: { } pose })
            {
                MoveObject(actor, delta);
                continue;
            }
            if (actor.Pose?.Bank != pose.Bank) fresh.Add((actor, pose));
            actor.Pose = pose;
            ready.Add(actor);
        }
        if (fresh.Count > 0)
        {
            long prepareStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            PrepareAll();
            PrepareMs += (long)System.Diagnostics.Stopwatch.GetElapsedTime(prepareStarted).TotalMilliseconds;
        }
        long playStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        if (ready.Count < Many)
            foreach (var actor in ready) Play(actor, delta);
        else Parallel.For(0, ready.Count, Threads, i => Play(ready[i], delta));
        PlayMs += (long)System.Diagnostics.Stopwatch.GetElapsedTime(playStarted).TotalMilliseconds;
        foreach (var actor in ready) ShowFields(actor);
        if (!told && missing.Count > 0) Problem?.Invoke("anim.no_script", string.Join(", ", missing.Order()));
        told = true;
        if (delta <= 0) return;
        foreach (var actor in ready)
            foreach (var name in actor.Controller?.Player.Said ?? actor.Said) world.Say(actor.Entity, name);
        foreach (var actor in ready)
            if (!actor.Entity.IsNull) actor.Controller?.Scripts?.Run(actor.Entity.GetComponent<Animator>());
    }

    private readonly List<MotionSample> playing = [];

    /// <summary>Поля, которые меняет клип этого персонажа.</summary>
    private void ShowFields(Actor actor)
    {
        if (actor.Controller is { } controller)
        {
            for (int layer = 0; layer < controller.Player.Controller.Layers.Count; layer++)
            {
                if (layer > 0 && controller.Player.Weights[layer] < .5f) continue;
                controller.Player.Samples(layer, playing);
                foreach (var one in playing)
                    if (one.Weight >= .5f && assets.Clip(one.Clip) is { Fields.Count: > 0 } moving)
                        fields.Apply(actor.Id, moving, one.Part);
            }
            return;
        }
        var range = actor.Ranges[(int)actor.Activity];
        if (actor.Clips[(int)actor.Activity] is { Fields.Count: > 0 } clip)
            fields.Apply(actor.Id, clip, (actor.Player.Frame - range.First) / Math.Max(1, range.Frames - 1));
        if (actor.Clips[(int)actor.Activity] is { Children.Count: > 0 } carried)         // меч в руке, крыло, фонарь: дети в клипе
            ClipMotion.Children(carried, actor.Id, actor.Player.Frame - range.First, fields.Child, world.Find);
    }

    /// <summary>Дверь, лифт, монетка: костей нет, движется сам объект.</summary>
    private void MoveObject(Actor actor, float delta)
    {
        if (takeovers.ContainsKey(actor.Id)) return;         // двигает Timeline
        Choose(actor, actor.Entity, delta);
        if (actor.Settings.ClipFor(actor.Activity) is not { } name || assets.Clip(name) is not { } clip)
            return;
        bool action = actor.Activity >= Activity.Action1;
        var range = new ClipRange(0, clip.Frames, clip.Length, clip.Loop && !action);
        actor.Player.Play(range, 0, restart: action && actor.Player.Clip != range);
        actor.Player.Step(delta, 1);
        Listen(actor, clip);
        foreach (var said in actor.Said) world.Say(actor.Entity, said);
        ref var t = ref actor.Entity.GetComponent<Transform>();
        float at = actor.Player.Frame;
        ClipMotion.Place(clip.Own, ref t, at);
        ClipMotion.Children(clip, actor.Id, at, fields.Child, world.Find);
        fields.Apply(actor.Id, clip, at / Math.Max(1, clip.Frames - 1));
        actor.Place = t.Position;       // своё движение — не повод считать, что объект «идёт»
    }

    /// <summary>За кем следит окно «Аниматор».</summary>
    public ControllerPlayer? Watch(string id) => actors.GetValueOrDefault(id)?.Controller?.Player;

    private readonly Dictionary<string, MixLayer> takeovers = [];

    /// <summary>Timeline ведёт этого персонажа: позу решают клипы его дорожки с весами. null — отпустить.</summary>
    public void Override(string id, MixLayer? layer)
    {
        if (layer is null) takeovers.Remove(id);
        else takeovers[id] = layer;
    }

    /// <summary>
    /// Слой поверх (Override-дорожка Timeline, её 12.12: «нельзя сделать Override анимации»): slot — какая дорожка, по
    /// порядку их имён; null — убрать. Ложится поверх дорожки Timeline, а если её нет — поверх своей анимации объекта.
    /// </summary>
    public void Layer(string id, string slot, MixLayer? layer)
    {
        if (!overs.TryGetValue(id, out var mine))
            overs[id] = mine = new SortedDictionary<string, MixLayer>(StringComparer.Ordinal);
        if (layer is null) mine.Remove(slot);
        else mine[slot] = layer;
        if (mine.Count == 0) overs.Remove(id);
    }

    /// <summary>Кости маски вместе со всеми, кто ниже: выбрала плечо — двигается вся рука. null — у объекта нет скелета.</summary>
    public IReadOnlySet<string>? MaskOf(string id, IReadOnlyList<string> names)
    {
        if (names.Count == 0 || !actors.TryGetValue(id, out var actor) || actor.Pose is null) return null;
        var nodes = actor.Pose.Bank.Rig.Nodes;
        var inside = new bool[nodes.Count];
        var result = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < nodes.Count; i++)          // родитель раньше ребёнка
        {
            inside[i] = names.Contains(nodes[i].Name) || nodes[i].Parent >= 0 && inside[nodes[i].Parent];
            if (inside[i]) result.Add(nodes[i].Name);
        }
        return result;
    }

    private readonly Dictionary<string, SortedDictionary<string, MixLayer>> overs = [];

    private IReadOnlyList<MixLayer>? Overs(string id) => overs.TryGetValue(id, out var mine) ? [.. mine.Values] : null;

    public bool Overridden(string id) => takeovers.ContainsKey(id);

    /// <summary>Чью позу сейчас показывает окно «Анимация»: её аниматор не трогает. Пусто — ничью.</summary>
    public string Held { get; set; } = "";

    /// <summary>С такого суммарного веса клипы дорожки Timeline ведут персонажа целиком: своя анимация под ними уже не видна.</summary>
    private const float WholeWeight = .999f;

    private void Play(Actor actor, float delta)
    {
        var over = Overs(actor.Id);
        if (takeovers.TryGetValue(actor.Id, out var layer) && layer.Clips.Sum(c => c.Weight) < WholeWeight)
        {
            // клип Timeline появляется или уходит (Blend In, Blend Out): под ним — своя анимация объекта, а не поза покоя
            // модели (её 14.12: «Blend работает не в анимацию Animator, а в default позу»). Timeline — слоем поверх неё.
            over = over is null ? [layer] : [layer, .. over];
        }
        else if (layer is not null)
        {
            if (actor.Bones.Length != actor.Pose!.Bank.Bones)
                actor.Bones = new Matrix4x4[actor.Pose.Bank.Bones];
            actor.Pose.Bank.Rig.Mix(over is null ? [layer] : [layer, .. over], actor.Bones, Correction(actor, delta));        // персонажи считаются в нескольких потоках: массив у каждого свой
            actor.Pose.ShowMixed(actor.Bones);
            return;
        }
        if (actor.Controller is { } controller)
        {
            var parameters = actor.Entity.GetComponent<Animator>().Parameters;
            controller.Feed(parameters, actor.Entity, world.Input);
            controller.Step(actor.Model!, parameters, delta, Correction(actor, delta), over);
            return;
        }
        Choose(actor, actor.Entity, delta);
        Show(actor, actor.Pose!, delta);
        var correction = Correction(actor, delta);
        if (correction is not null || over is not null) ShowCorrected(actor, actor.Pose!, correction, over);
    }

    private float frame;

    /// <summary>Тряпичные куклы; только в игре.</summary>
    public SceneRagdolls? Ragdolls { get; set; }

    /// <summary>Что поправить в позе; null — нечего, и позу считает видеокарта.</summary>
    private Action<BonePose>? Correction(Actor actor, float delta)
    {
        var goals = actor.Entity.GetComponent<Animator>().Parameters.Goals;
        if (code is null || !goals.Any && !(actor.Entity.HasComponent<FootIK>() || actor.Entity.HasComponent<CharacterRig>()) && !rigging.Moves(actor.Entity)
            && !(Ragdolls is not null && SceneRagdolls.Wants(actor.Entity)))
            return null;
        frame = delta;
        return actor.Correct ??= pose =>
        {
            goals.Apply(pose, actor.Entity, world.PlaceOf(actor.Entity), world.Physics, frame);
            rigging.Apply(pose, actor.Entity, frame);
            if (Ragdolls is not null && SceneRagdolls.Wants(actor.Entity)) Ragdolls.Apply(actor.Entity, pose);         // кукла — последней: она главнее анимации
        };
    }

    private static void ShowCorrected(Actor actor, SkinPose pose, Action<BonePose>? correct, IReadOnlyList<MixLayer>? over = null)
    {
        var (p, clips) = (actor.Player, actor.Mix[0].Clips);
        clips.Clear();
        void Add(ClipRange range, float frame, float weight)
        {
            int i = Array.IndexOf(actor.Ranges, range);
            if (i >= 0 && weight > 0 && actor.Clips[i] is { } clip)
                clips.Add((clip, (frame - range.First) / Math.Max(1, range.Frames - 1), weight));
        }
        Add(p.Clip, p.Frame, 1 - p.Fade);
        Add(p.Before, p.FrameBefore, p.Fade);
        if (actor.Bones.Length != pose.Bank.Bones) actor.Bones = new Matrix4x4[pose.Bank.Bones];
        pose.Bank.Rig.Mix(over is null ? actor.Mix : [.. actor.Mix, .. over], actor.Bones, correct);
        pose.ShowMixed(actor.Bones);
    }

    private static void Choose(Actor actor, Friflo.Engine.ECS.Entity entity, float delta)
    {
        ref var animator = ref entity.GetComponent<Animator>();
        if (animator.Action is >= 1 and <= 3)
        {
            actor.Activity = Activity.Action1 + animator.Action - 1;
            (animator.Action, animator.Acting) = (0, actor.Settings.ClipFor(actor.Activity) is not null);
            if (animator.Acting) return;
        }
        if (animator.Acting && !actor.Player.Ended) return;
        animator.Acting = false;

        var place = entity.GetComponent<Transform>().Position;
        var way = place - (actor.Place ?? place);
        actor.Place = place;
        float speed = delta > 0 ? new Vector2(way.X, way.Z).Length() / delta : 0, run = DefaultRun;
        bool grounded = true, dashing = false;
        if (entity.HasComponent<Movement>())
        {
            ref readonly var hero = ref entity.GetComponent<Movement>();
            ref readonly var body = ref entity.GetComponent<CharacterController>();
            speed = new Vector2(body.Velocity.X, body.Velocity.Z).Length();
            (grounded, dashing) = (body.IsGrounded, entity.HasComponent<DashController>() && entity.GetComponent<DashController>().IsDashing);
            run = (hero.MoveSpeed + hero.RunSpeed) / 2;
        }
        actor.Speed += (speed - actor.Speed) * (1 - MathF.Exp(-delta / SpeedTime));
        actor.Air = grounded ? 0 : actor.Air + delta;
        actor.Activity = AnimatorSettings.Choose(actor.Speed, run, actor.Air > AirAfter, dashing);
    }

    private static void Show(Actor actor, SkinPose pose, float delta)
    {
        bool action = actor.Activity >= Activity.Action1;
        var range = actor.Ranges[(int)actor.Activity];
        actor.Player.Play(range, actor.Settings.BlendTime, restart: action && actor.Player.Clip != range);
        actor.Player.Step(delta, actor.Settings.Rate(actor.Activity));
        Listen(actor, actor.Clips[(int)actor.Activity]);
        var p = actor.Player;
        pose.Show(p.Frame, p.FrameBefore, p.Fade);
        if (actor.HasFaces && range.Frames > 1)
            actor.Model!.ShowShapes(actor.Faces[(int)actor.Activity], (p.Frame - range.First) / (range.Frames - 1));
    }

    private static void Listen(Actor actor, Clip? clip)
    {
        actor.Said.Clear();
        if (clip is not null)
            ClipEvent.Collect(clip.Events, actor.Player.Passed.From, actor.Player.Passed.To, actor.Player.Clip.Loop, actor.Said);
    }

    /// <summary>Клипы сразу готовятся все, чтобы игра не вздрогнула на первом прыжке. Не подошли — сказать об этом.</summary>
    private readonly List<(Actor Actor, SkinPose Pose)> fresh = [];

    /// <summary>
    /// Подготовить клипы новых персонажей. Сопоставление клипа со скелетом (с переносом со скелета на скелет) — самое долгое и
    /// у разных клипов независимое: считается на всех ядрах (Rig.Known — потокобезопасный кэш). Чтение файлов — по очереди:
    /// кэш файлов не потокобезопасен. При запуске Play её Main это было 1,2 с в один поток (17.12).
    /// </summary>
    private void PrepareAll()
    {
        var pairs = new List<(Rig Rig, Clip Clip)>();
        foreach (var (actor, pose) in fresh)
            foreach (var name in ClipNames(actor))
                if (assets.Clip(name) is { } clip) pairs.Add((pose.Bank.Rig, clip));
        Parallel.ForEach(pairs.DistinctBy(p => (p.Rig, p.Clip)), p => p.Rig.MovesBones(p.Clip));
        foreach (var (actor, pose) in fresh) Prepare(actor, pose);
        fresh.Clear();
    }

    private static IEnumerable<string> ClipNames(Actor actor) =>
        actor.Controller is { } controller ? controller.Player.Controller.Clips : actor.Settings.Clips.Values;

    private void Prepare(Actor actor, SkinPose pose)
    {
        if (actor.Controller is { } controller)
        {
            controller.Prepare(pose.Bank, (key, file) => Problem?.Invoke(key, file));
            return;
        }
        foreach (var name in actor.Settings.Clips.Values)
        {
            if (assets.Clip(name) is not { } clip) Problem?.Invoke("anim.missing", name);
            else if (pose.Bank.Matches(clip) == 0) Problem?.Invoke("anim.other_bones", name);
            else pose.Bank.Get(clip);
        }
        PrepareFaces(actor);
        foreach (var activity in Enum.GetValues<Activity>())
            actor.Clips[(int)activity] = actor.Settings.ClipFor(activity) is { } file ? assets.Clip(file) : null;
        foreach (var activity in Enum.GetValues<Activity>())
            actor.Ranges[(int)activity] = actor.Settings.ClipFor(activity) is { } name && assets.Clip(name) is { } clip
                ? pose.Bank.Get(clip) with { Loop = clip.Loop && activity < Activity.Action1 }
                : new ClipRange(0, 1, 0, true);
    }

    private void PrepareFaces(Actor actor)
    {
        var names = actor.Model!.File.Shapes;
        foreach (var activity in Enum.GetValues<Activity>())
        {
            var list = actor.Faces[(int)activity];
            list.Clear();
            if (actor.Settings.ClipFor(activity) is not { } name || assets.Clip(name) is not { } clip)
                continue;
            for (int n = 0; n < names.Count; n++)
                if (clip.Shapes.TryGetValue(names[n], out var frames)) list.Add((n, frames));
            actor.HasFaces |= list.Count > 0;
        }
    }

    private readonly HashSet<string> missing = [];

    private bool told;

    private void Missing(string script) => told &= !missing.Add(script);

    /// <summary>Сломался скрипт состояния.</summary>
    public event Action<string, Exception>? Failed;

    /// <summary>Ключ сообщения и файл.</summary>
    public event Action<string, string>? Problem;
}
