using Friflo.Engine.ECS;

namespace PG.Cameras;

/// <summary>Камеры для кода игры: CameraControl у каждой виртуальной камеры и компонент ImpulseSource.</summary>
public static class CameraComponents
{
    public static void AddTo(GameCode code)
    {
        foreach (var name in new[] { "VirtualCamera", "CameraManager" })
            code.Add(new GameComponent(name, typeof(CameraControl), (entity, values) => entity.AddComponent(new CameraControl { Priority = (int)values.Float("Priority", 10) }),
                entity => entity.RemoveComponent<CameraControl>()));
        code.Add(new GameComponent(nameof(ImpulseSource), typeof(ImpulseSource), (entity, c) => entity.AddComponent(new ImpulseSource
        {
            Force = c.Float("Force", 1),
            Radius = c.Float("Radius", 30),
            Duration = c.Float("Duration", .5f),
            OnTouch = c.Bool("OnTouch", true),
            OnStart = c.Bool("OnStart", false),
        }), entity => entity.RemoveComponent<ImpulseSource>()));
        code.AddSystem<ImpulseSystem>();
    }
}

public sealed class ImpulseSystem : ISystem
{
    private ArchetypeQuery<ImpulseSource, Transform> sources = null!;

    public string Name => nameof(ImpulseSystem);
    public int Order => 1001;

    public void Start(World world)
    {
        CameraImpulse.Clear();          // толчки прошлой игры
        sources = world.Store.Query<ImpulseSource, Transform>();
    }

    public void Run()
    {
        foreach (var entity in sources.Entities)
        {
            ref var s = ref entity.GetComponent<ImpulseSource>();
            bool fire = (s.OnStart && !s.Done) || (s.OnTouch && entity.HasComponent<Touched>());
            s.Done = true;
            if (fire)
                CameraImpulse.At(entity.GetComponent<Transform>().Position, s.Force, s.Radius, s.Duration);
        }
    }
}
