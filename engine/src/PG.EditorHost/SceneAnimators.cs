using System.Numerics;
using PG.Core;
using PG.Core.Animation;
using PG.Rendering;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using Stride.Engine;

namespace PG.EditorHost;

/// <summary>Выбирает анимации объектов с Animator. Сами кости считает видеокарта.</summary>
public sealed class SceneAnimators(World world, SceneView view, AssetLibrary assets)
{
    private const float AirAfter = .12f, DefaultRun = 4.5f, SpeedTime = .08f;      // на кочке герой не успевает «полететь»

    private const int Many = 256;               // с такой толпы выгодно занять несколько ядер

    private sealed class Actor(AnimatorSettings settings)
    {
        public readonly AnimatorSettings Settings = settings;
        public readonly ClipPlayer Player = new();
        public readonly ClipRange[] Ranges = new ClipRange[Enum.GetValues<Activity>().Length];
        public SkinPose? Pose;
        public BatchedModel? Model;
        public Friflo.Engine.ECS.Entity Entity;
        public Vector3? Place;
        public float Air, Speed;
        public Activity Activity;
    }

    private static readonly ParallelOptions Threads = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6) };
    private readonly Dictionary<string, Actor> actors = [];
    private readonly List<Actor> ready = [];

    public void Load()
    {
        actors.Clear();
        foreach (var id in view.Records.All.Keys) Update(id);
    }

    /// <summary>Объект изменили в редакторе.</summary>
    public void Update(string id)
    {
        if (view.Records.IsActive(id) && view.Records.All.TryGetValue(id, out var record) && record.Components.TryGetValue(Animators.Name, out var json))
            actors[id] = new Actor(AnimatorSettings.Read(new ComponentReader(json)));
        else actors.Remove(id);
    }

    public void Step(float delta)
    {
        ready.Clear();
        foreach (var (id, actor) in actors)
        {
            if (actor.Model?.Entity is null)
            {
                actor.Model = view.Find(id)?.Get<BatchedModel>();
                actor.Entity = world.Find(id) ?? default;
            }
            if (actor.Model?.Pose is not { } pose || actor.Entity.IsNull) continue;
            if (actor.Pose?.Bank != pose.Bank) Prepare(actor, pose);
            actor.Pose = pose;
            ready.Add(actor);
        }
        if (ready.Count < Many)
            foreach (var actor in ready) Play(actor, delta);
        else Parallel.For(0, ready.Count, Threads, i => Play(ready[i], delta));
    }

    private static void Play(Actor actor, float delta)
    {
        Choose(actor, actor.Entity, delta);
        Show(actor, actor.Pose!, delta);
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
        if (entity.HasComponent<CharacterState>())
        {
            ref readonly var hero = ref entity.GetComponent<CharacterState>();
            speed = new Vector2(hero.Velocity.X, hero.Velocity.Z).Length();
            (grounded, dashing) = (hero.Grounded, hero.Dashing);
            if (entity.HasComponent<Character>()) run = (entity.GetComponent<Character>().WalkSpeed + entity.GetComponent<Character>().RunSpeed) / 2;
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
        var p = actor.Player;
        (pose.Now, pose.NowLast, pose.Before, pose.BeforeLast, pose.Fade) = (p.Frame, p.Last, p.FrameBefore, p.LastBefore, p.Fade);
    }

    /// <summary>Клипы сразу готовятся все, чтобы игра не вздрогнула на первом прыжке. Не подошли — сказать об этом.</summary>
    private void Prepare(Actor actor, SkinPose pose)
    {
        foreach (var name in actor.Settings.Clips.Values)
        {
            if (assets.Clip(name) is not { } clip) Problem?.Invoke("anim.missing", name);
            else if (pose.Bank.Matches(clip) == 0) Problem?.Invoke("anim.other_bones", name);
            else pose.Bank.Get(clip);
        }
        foreach (var activity in Enum.GetValues<Activity>())
            actor.Ranges[(int)activity] = actor.Settings.ClipFor(activity) is { } name && assets.Clip(name) is { } clip
                ? pose.Bank.Get(clip) with { Loop = clip.Loop && activity < Activity.Action1 }
                : new ClipRange(0, 1, 0, true);
    }

    /// <summary>Ключ сообщения и файл.</summary>
    public event Action<string, string>? Problem;
}
