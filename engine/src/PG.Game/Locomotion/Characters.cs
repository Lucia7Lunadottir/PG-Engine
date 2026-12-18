using System.Runtime.CompilerServices;
using Friflo.Engine.ECS;
using PG.Cameras;
using PG.Core;

namespace PG;

/// <summary>Часть героя: читает свои настройки из сцены, не теряя того, что с ней сейчас происходит.</summary>
public interface IHeroPart : IComponent
{
    void Read(ComponentReader c);
}

/// <summary>Герой собирается из частей, как в World without Time: ходьба, тяжесть, прыжок, рывок.</summary>
public static class Characters
{
    public const string Third = "ThirdPersonMovement", First = "FirstPersonMovement";

    public static IReadOnlyList<string> Names { get; } = [Third, First];

    /// <summary>У кого тело — стоячая капсула по размеру модели: герои и те, кого водит навигация.</summary>
    public static IReadOnlyList<string> Bodies { get; } = [Third, First, nameof(NavAgent)];

    private static readonly ConditionalWeakTable<World, ArchetypeQuery<HeroView, CharacterBody, Transform>> views = [];

    public static void AddTo(GameCode code)
    {
        AddHero(code, Third, false);
        AddHero(code, First, true);
        Add<CharacterController>(code);
        Add<GravityCharacter>(code);
        Add<JumpController>(code);
        Add<DashController>(code);
        Add<FlyController>(code);
        Add<MovementCameraFOV>(code);
        code.AddComponent(nameof(GroundSurface), GroundSurface.Read);
        code.AddComponent(nameof(RunLimitZone), RunLimitZone.Read);
        code.AddBehaviour<MovementEnableBehaviour>();
        code.AddSystem<LocomotionSystem>();
        code.AddComponent(nameof(CircleMotion), CircleMotion.Read);      // ходить или летать по кругу
        code.AddSystem<CircleMotionSystem>();
    }

    private static void Add<T>(GameCode code) where T : struct, IHeroPart =>
        code.Add(new GameComponent(typeof(T).Name, typeof(T), (entity, values) => Put(entity, values, new T()), entity => entity.RemoveComponent<T>()));

    /// <summary>Поправили настройку во время игры — герой не сбивается.</summary>
    private static void Put<T>(Entity entity, ComponentReader values, T part) where T : struct, IHeroPart
    {
        if (entity.HasComponent<T>()) part = entity.GetComponent<T>();
        part.Read(values);
        entity.AddComponent(part);
    }

    private static void AddHero(GameCode code, string name, bool first) => code.Add(new GameComponent(name, typeof(Movement), (entity, values) =>
    {
        Put(entity, values, new Movement { FirstPerson = first });
        Put(entity, values, new HeroView { FirstPerson = first });
        if (!entity.HasComponent<CharacterBody>())
            entity.AddComponent(new CharacterBody { Feet = -.5f, Height = 1, Radius = .25f });
        Need<CharacterController>(entity);
        Need<GravityCharacter>(entity);
    }, entity =>
    {
        entity.RemoveComponent<Movement>();
        entity.RemoveComponent<HeroView>();
    }));

    /// <summary>Без этой части герой не ходит: не добавили — будет обычная.</summary>
    private static void Need<T>(Entity entity) where T : struct, IHeroPart
    {
        if (!entity.HasComponent<T>()) Put(entity, new ComponentReader(default), new T());
    }

    public static bool Any(World world) => world.Store.Query<Movement>().Count > 0;

    /// <summary>Первый герой; null — его нет.</summary>
    public static Entity? Hero(World world)
    {
        foreach (var entity in world.Store.Query<Movement>().Entities) return entity;
        return null;
    }

    public static bool HidesBody(Entity entity) => entity.HasComponent<HeroView>() && entity.GetComponent<HeroView>().HideBody;

    /// <summary>На сколько градусов герой сейчас расширяет камеру, которая за ним следит.</summary>
    public static float FieldOfViewShift(Entity entity) =>
        !entity.IsNull && entity.HasComponent<MovementCameraFOV>() ? entity.GetComponent<MovementCameraFOV>().Shift : 0;

    /// <summary>Откуда смотрит игрок, если виртуальных камер нет; null, если персонажа нет.</summary>
    public static HeroCamera? Camera(World world, float delta)
    {
        if (!views.TryGetValue(world, out var query))
            views.Add(world, query = world.Store.Query<HeroView, CharacterBody, Transform>());
        foreach (var entity in query.Entities)
        {
            var pose = entity.GetComponent<HeroView>().Pose(world.Physics, entity, entity.GetComponent<CharacterBody>(), entity.GetComponent<Transform>(), delta);
            pose = pose with { FieldOfView = Math.Clamp(pose.FieldOfView + FieldOfViewShift(entity), 1, 179) };
            return new HeroCamera(pose, 0, 1f);         // любая виртуальная камера с Priority от нуля важнее
        }
        return null;
    }
}
