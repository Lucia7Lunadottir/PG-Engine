using Friflo.Engine.ECS;

namespace PG;

/// <summary>
/// Каждый кадр по очереди зовёт части героя: прыжок, рывок, ходьба, тяжесть — а потом один раз сдвигает его.
/// Действия управления: Move, Look, Jump, Sprint, Dash; у пегаса ещё Glide, FlyUp, FlyDown (FlyController). Каких-то нет — просто не работают.
/// </summary>
public sealed class LocomotionSystem : ISystem
{
    private World world = null!;
    private ArchetypeQuery<Transform, Movement, CharacterController, CharacterBody> heroes = null!;
    private ArchetypeQuery<RunLimitZone> zones = null!;

    public string Name => nameof(LocomotionSystem);
    public int Order => 1000;       // после твоих систем

    public void Start(World w)
    {
        world = w;
        heroes = w.Store.Query<Transform, Movement, CharacterController, CharacterBody>();
        zones = w.Store.Query<RunLimitZone>();
    }

    public void Run()
    {
        if (world.Physics is not { } physics || world.Time.Delta <= 0) return;
        foreach (var hero in heroes.Entities) Step(hero, physics, world.Time.Delta);
    }

    private void Step(Entity hero, IPhysics physics, float delta)
    {
        var input = world.Input;
        ref var t = ref hero.GetComponent<Transform>();
        ref var movement = ref hero.GetComponent<Movement>();
        ref var controller = ref hero.GetComponent<CharacterController>();
        ref readonly var body = ref hero.GetComponent<CharacterBody>();
        ref var view = ref hero.GetComponent<HeroView>();
        bool heavy = hero.HasComponent<GravityCharacter>();

        view.Turn(input, world.ViewYaw, body, t, delta);
        if (heavy && hero.HasComponent<JumpController>())
            hero.GetComponent<JumpController>().Update(input.Button("Jump"), body, t, ref movement, ref hero.GetComponent<GravityCharacter>(), ref controller, delta);
        else movement.Paused = false;
        if (hero.HasComponent<DashController>())
            hero.GetComponent<DashController>().Update(input.Button("Dash"), body, t, ref controller, delta);
        if (heavy && hero.HasComponent<FlyController>())
            hero.GetComponent<FlyController>().Update(input, view.Yaw, world.ViewPitch ?? view.Pitch, body, ref t, ref movement, ref hero.GetComponent<GravityCharacter>(), ref controller, delta);
        movement.RunLimit = RunLimit(hero, physics, movement.MoveSpeed);
        movement.Update(input, view.Yaw, Under(controller.Ground), body, ref t, ref controller, delta);
        if (heavy) hero.GetComponent<GravityCharacter>().Update(ref controller, delta);
        controller.Fly(delta);
        controller.Apply(physics, hero, body, ref t, delta);
        if (heavy) hero.GetComponent<GravityCharacter>().Bump(controller.Velocity.Y);
        if (hero.HasComponent<MovementCameraFOV>())
            hero.GetComponent<MovementCameraFOV>().Update(movement, delta);
    }

    private static GroundSurface Under(Entity ground) =>
        !ground.IsNull && ground.HasComponent<GroundSurface>() ? ground.GetComponent<GroundSurface>() : GroundSurface.Usual;

    private float RunLimit(Entity hero, IPhysics physics, float walk)
    {
        float limit = float.MaxValue;
        if (zones.Count == 0) return limit;
        foreach (var touch in physics.Contacts(ContactKind.Stay, true))
            if (touch.Self == hero && !touch.Other.IsNull && touch.Other.HasComponent<RunLimitZone>())
                limit = Math.Min(limit, walk * touch.Other.GetComponent<RunLimitZone>().RunOfWalk);
        return limit;
    }
}
