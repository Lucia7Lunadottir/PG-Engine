using System.Numerics;
using Friflo.Engine.ECS;
using PG.Cameras;

namespace PG;

/// <summary>Готовые персонажи от первого и третьего лица.</summary>
public static class Characters
{
    public const string Third = "ThirdPersonMovement", First = "FirstPersonMovement";
    private const float CameraRadius = .2f, ZoomTime = .15f, LensTime = .2f, StartPitch = -.25f;

    public static IReadOnlyList<string> Names { get; } = [Third, First];

    public static void AddTo(GameCode code)
    {
        Add(code, Third, PlayerView.Third);
        Add(code, First, PlayerView.First);
        code.AddSystem<CharacterSystem>();
    }

    private static void Add(GameCode code, string name, PlayerView view) => code.Add(new GameComponent(name, typeof(Character), (entity, values) =>
    {
        entity.AddComponent(Character.Read(values, view));
        if (!entity.HasComponent<CharacterState>()) entity.AddComponent(new CharacterState { Pitch = view == PlayerView.Third ? StartPitch : 0 });      // поправили настройку — герой не сбивается
        if (!entity.HasComponent<CharacterBody>()) entity.AddComponent(new CharacterBody { Feet = -.5f, Height = 1, Radius = .25f });
    }, entity => entity.RemoveComponent<Character>()));

    public static bool Any(World world) => world.Store.Query<Character>().Count > 0;

    public static bool HidesBody(Entity entity) => entity.HasComponent<Character>() && entity.GetComponent<Character>().HideBody;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, ArchetypeQuery<Character, CharacterState, CharacterBody, Transform>> heroes = [];

    /// <summary>Откуда смотрит игрок; null, если персонажа нет.</summary>
    public static HeroCamera? Camera(World world, float delta)
    {
        if (!heroes.TryGetValue(world, out var query)) heroes.Add(world, query = world.Store.Query<Character, CharacterState, CharacterBody, Transform>());
        foreach (var entity in query.Entities)
        {
            ref var state = ref entity.GetComponent<CharacterState>();
            var pose = Look(world, entity, entity.GetComponent<Character>(), ref state, entity.GetComponent<CharacterBody>(), entity.GetComponent<Transform>(), delta);
            return new HeroCamera(pose, 0, 1f);         // любая виртуальная камера с Priority от нуля важнее
        }
        return null;
    }

    /// <summary>Игрок смотрит туда же, куда герой, пока не двинул мышь.</summary>
    internal static void Begin(ref CharacterState state, in CharacterBody body, in Transform transform)
    {
        if (state.Started) return;
        state.Yaw = body.Facing(transform);
        state.Started = true;
    }

    private static CameraPose Look(World world, Entity entity, in Character c, ref CharacterState s, in CharacterBody body, in Transform t, float delta)
    {
        Begin(ref s, body, t);
        var rotation = Quaternion.CreateFromYawPitchRoll(s.Yaw, s.Pitch, 0);
        var eye = t.Position + Vector3.UnitY * (body.Feet + body.Height * c.LookHeight);

        float room = c.Distance;
        var back = Vector3.Transform(Vector3.UnitZ, rotation);
        if (room > 0 && world.Physics?.Sweep(entity, eye, back * room, CameraRadius) is { } wall) room *= wall.Fraction;
        // к стене камера прижимается сразу, а отъезжает плавно
        s.Zoom = s.Zoom <= 0 || room < s.Zoom ? room : s.Zoom + (room - s.Zoom) * Part(delta, ZoomTime);

        bool fast = s.Running && new Vector2(s.Velocity.X, s.Velocity.Z).Length() > c.WalkSpeed;
        float lens = fast ? c.RunFieldOfView : c.FieldOfView;
        s.FieldOfView = s.FieldOfView <= 0 ? lens : s.FieldOfView + (lens - s.FieldOfView) * Part(delta, LensTime);
        return new CameraPose(eye + back * s.Zoom, rotation, s.FieldOfView);
    }

    /// <summary>Доля пути за кадр, не зависящая от частоты кадров.</summary>
    internal static float Part(float delta, float time) => time <= 0 ? 1 : 1 - MathF.Exp(-delta / time);
}
