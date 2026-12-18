using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core;

namespace PG;

/// <summary>Шаг готовых 2D-героев: читает управление и меняет скорость их Rigidbody2D (Velocity).</summary>
public sealed class Movement2DSystem : ISystem
{
    /// <summary>Сила тяжести физики, м/с² (PhysicsWorld.Earth).</summary>
    private const float Earth = 9.81f;
    private const float GroundGap = .08f;

    private World world = null!;
    private ArchetypeQuery<PlatformerMovement2D, Transform, Velocity> platformers = null!;
    private ArchetypeQuery<TopDownMovement2D, Transform, Velocity> walkers = null!;

    public string Name => nameof(Movement2DSystem);
    public int Order => 1000;       // после твоих систем: они успевают поменять настройки

    public void Start(World w)
    {
        world = w;
        platformers = w.Store.Query<PlatformerMovement2D, Transform, Velocity>();
        walkers = w.Store.Query<TopDownMovement2D, Transform, Velocity>();
    }

    public void Run()
    {
        float delta = world.Time.Delta;
        if (delta <= 0) return;
        var move = world.Input.Vector("Move");
        var jump = world.Input.Button("Jump");
        foreach (var hero in platformers.Entities) Platformer(hero, move.X, jump, delta);
        foreach (var hero in walkers.Entities) TopDown(hero, move, delta);
    }

    private void Platformer(Entity hero, float wanted, ButtonControl jump, float delta)
    {
        ref var self = ref hero.GetComponent<PlatformerMovement2D>();
        ref var velocity = ref hero.GetComponent<Velocity>().Linear;
        ref var place = ref hero.GetComponent<Transform>();
        var (half, gravity) = Body(hero, place);
        self.IsGrounded = velocity.Y <= .5f && Physics.SphereCast(place.Position, half.X * .8f, -Vector3.UnitY, out _, half.Y - half.X * .8f + GroundGap, new ObjectLink(hero));
        self.SinceGround = self.IsGrounded ? 0 : self.SinceGround + delta;
        self.SinceJumpPress = jump.Pressed ? 0 : self.SinceJumpPress + delta;
        if (self.IsGrounded) self.Rising = false;

        float control = self.IsGrounded ? 1 : self.AirControl;
        velocity.X = Toward(velocity.X, Math.Clamp(wanted, -1, 1) * self.Speed, self.Acceleration * control * delta);
        if (self.SinceJumpPress <= self.JumpBuffer && self.SinceGround <= self.CoyoteTime && !self.Rising)
        {
            velocity.Y = MathF.Sqrt(2 * Earth * Math.Max(gravity, .01f) * self.JumpHeight);
            (self.Rising, self.SinceGround, self.SinceJumpPress) = (true, self.CoyoteTime + 1, self.JumpBuffer + 1);
        }
        if (self.Rising && !jump.Held && velocity.Y > 0) velocity.Y *= .5f;           // отпустила рано — прыжок ниже
        if (velocity.Y <= 0) self.Rising = false;
        velocity.Y = Math.Max(velocity.Y, -self.MaxFallSpeed);
        velocity.Z = 0;
        self.Facing = Face(ref place, wanted, self.Facing);
        Animate(hero, !self.IsGrounded ? self.JumpRow : MathF.Abs(velocity.X) > .2f ? self.RunRow : self.IdleRow);
    }

    private void TopDown(Entity hero, Vector2 wanted, float delta)
    {
        ref var self = ref hero.GetComponent<TopDownMovement2D>();
        ref var velocity = ref hero.GetComponent<Velocity>().Linear;
        ref var place = ref hero.GetComponent<Transform>();
        if (wanted.LengthSquared() > 1) wanted = Vector2.Normalize(wanted);
        float step = self.Acceleration * delta;
        velocity.X = Toward(velocity.X, wanted.X * self.Speed, step);
        velocity.Y = Toward(velocity.Y, wanted.Y * self.Speed, step);
        velocity.Z = 0;
        self.Facing = Face(ref place, wanted.X, self.Facing);
        Animate(hero, new Vector2(velocity.X, velocity.Y).Length() > .2f ? self.WalkRow : self.IdleRow);
    }

    private static float Toward(float now, float wanted, float most) => now + Math.Clamp(wanted - now, -most, most);

    /// <summary>Повернуться лицом по ходу: зеркало по X (у спрайта картинка с обеих сторон, Collider2D меряет без знака).</summary>
    private static float Face(ref Transform place, float wanted, float facing)
    {
        if (MathF.Abs(wanted) > .1f) facing = MathF.Sign(wanted);
        if (facing == 0) facing = 1;
        place.Scale.X = MathF.Abs(place.Scale.X) * facing;
        return facing;
    }

    private static void Animate(Entity hero, int row)
    {
        if (row < 0 || !hero.HasComponent<SpriteAnimation>()) return;
        hero.GetComponent<SpriteAnimation>().Row = row;
    }

    /// <summary>Половина ширины и высоты тела (Collider2D с масштабом) и доля силы тяжести (Rigidbody2D.GravityScale).</summary>
    private (Vector2 Half, float Gravity) Body(Entity hero, in Transform place)
    {
        var size = Vector2.One;
        float gravity = 1;
        if (world.RecordOf(hero) is { } record)
        {
            if (record.Components.TryGetValue("Collider2D", out var shape)) size = new ComponentReader(shape).Vector2("Size", Vector2.One);
            if (record.Components.TryGetValue("Rigidbody2D", out var body)) gravity = new ComponentReader(body).Float("GravityScale", 1);
        }
        size *= new Vector2(MathF.Abs(place.Scale.X), MathF.Abs(place.Scale.Y));
        return (size / 2, gravity);
    }
}

public static class Movement2DComponents
{
    public static void AddTo(GameCode code)
    {
        code.Add(new GameComponent(nameof(PlatformerMovement2D), typeof(PlatformerMovement2D), (entity, values) =>
        {
            var hero = entity.HasComponent<PlatformerMovement2D>() ? entity.GetComponent<PlatformerMovement2D>() : new PlatformerMovement2D { Facing = 1 };
            hero.Speed = values.Float("Speed", 6);
            hero.Acceleration = values.Float("Acceleration", 60);
            hero.AirControl = values.Float("AirControl", .6f);
            hero.JumpHeight = values.Float("JumpHeight", 2.5f);
            hero.CoyoteTime = values.Float("CoyoteTime", .1f);
            hero.JumpBuffer = values.Float("JumpBuffer", .1f);
            hero.MaxFallSpeed = values.Float("MaxFallSpeed", 20);
            hero.IdleRow = (int)values.Float("IdleRow", 0);
            hero.RunRow = (int)values.Float("RunRow", 1);
            hero.JumpRow = (int)values.Float("JumpRow", 2);
            if (!entity.HasComponent<PlatformerMovement2D>()) (hero.SinceGround, hero.SinceJumpPress) = (1000, 1000);
            entity.AddComponent(hero);
        }, entity => entity.RemoveComponent<PlatformerMovement2D>()));
        code.Add(new GameComponent(nameof(TopDownMovement2D), typeof(TopDownMovement2D), (entity, values) =>
        {
            var hero = entity.HasComponent<TopDownMovement2D>() ? entity.GetComponent<TopDownMovement2D>() : new TopDownMovement2D { Facing = 1 };
            hero.Speed = values.Float("Speed", 5);
            hero.Acceleration = values.Float("Acceleration", 40);
            hero.IdleRow = (int)values.Float("IdleRow", 0);
            hero.WalkRow = (int)values.Float("WalkRow", 1);
            entity.AddComponent(hero);
        }, entity => entity.RemoveComponent<TopDownMovement2D>()));
        code.AddSystem<Movement2DSystem>();
    }
}
