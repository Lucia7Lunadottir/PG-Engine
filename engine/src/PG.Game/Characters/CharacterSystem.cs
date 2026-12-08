using System.Numerics;
using Friflo.Engine.ECS;

namespace PG;

/// <summary>
/// Ходьба, бег, прыжок и рывок. Правила взяты из World without Time: Movement, GravityCharacter, JumpController, DashController.
/// Действия управления: Move, Look, Jump, Sprint, Dash. Каких-то нет — просто не работают.
/// </summary>
public sealed class CharacterSystem : ISystem
{
    private const float Degrees = MathF.PI / 180f, StickSpeed = 180f;   // стик отклонён до конца — градусов в секунду
    private const float JumpMemory = .12f;      // нажали чуть раньше приземления — всё равно прыгнет

    private World world = null!;
    private ArchetypeQuery<Transform, Character, CharacterState, CharacterBody> heroes = null!;

    public string Name => nameof(CharacterSystem);
    public int Order => 1000;       // после твоих систем

    public void Start(World w)
    {
        world = w;
        heroes = w.Store.Query<Transform, Character, CharacterState, CharacterBody>();
    }

    public void Run()
    {
        if (world.Physics is not { } physics || world.Time.Delta <= 0) return;
        float delta = world.Time.Delta;
        var motor = new CharacterMotor(physics);
        foreach (var entity in heroes.Entities)
        {
            ref var t = ref entity.GetComponent<Transform>();
            ref var s = ref entity.GetComponent<CharacterState>();
            ref readonly var c = ref entity.GetComponent<Character>();
            ref readonly var body = ref entity.GetComponent<CharacterBody>();
            Characters.Begin(ref s, body, t);
            Look(c, ref s, delta);
            var wish = Wish(ref s);
            Walk(c, ref s, wish, delta);
            Dash(c, ref s, Vector3.Transform(-Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, body.Facing(t))), wish, delta);
            Jump(c, ref s, delta);
            motor.Move(entity, c, body, ref t, ref s, delta);
            Turn(c, ref s, body, ref t, wish, delta);
        }
    }

    private void Look(in Character c, ref CharacterState s, float delta)
    {
        // мышь сообщает, на сколько сдвинулась, а стик — как сильно отклонён
        var look = world.Input.Vector("Look") * c.LookSpeed * (world.Input.Now.Device == DeviceKind.Keyboard ? 1f : StickSpeed * delta);
        s.Yaw = MathF.IEEERemainder(s.Yaw - look.X * Degrees, MathF.Tau);
        s.Pitch = Math.Clamp(s.Pitch + look.Y * Degrees, Math.Min(c.MinPitch, c.MaxPitch) * Degrees, c.MaxPitch * Degrees);
    }

    /// <summary>Куда хочет игрок, относительно взгляда.</summary>
    private Vector3 Wish(ref CharacterState s)
    {
        var move = world.Input.Vector("Move");
        var sprint = world.Input.Button("Sprint");
        // на клавиатуре бег держат, на геймпаде переключают; остановилась — сбросился
        if (world.Input.Now.Device == DeviceKind.Keyboard) s.RunToggled = false;
        else if (sprint.Pressed) s.RunToggled = !s.RunToggled;
        if (move.LengthSquared() < .01f) s.RunToggled = false;
        s.Running = world.Input.Now.Device == DeviceKind.Keyboard ? sprint.Held : s.RunToggled;
        if (world.ViewYaw is { } view) s.Yaw = view;
        var (sin, cos) = MathF.SinCos(s.Yaw);
        var wish = new Vector3(cos, 0, -sin) * move.X + new Vector3(-sin, 0, -cos) * move.Y;
        return wish.LengthSquared() > 1 ? Vector3.Normalize(wish) : wish;
    }

    private static void Walk(in Character c, ref CharacterState s, Vector3 wish, float delta)
    {
        var flat = new Vector3(s.Velocity.X, 0, s.Velocity.Z);
        var way = wish * (s.Running ? c.RunSpeed : c.WalkSpeed) - flat;
        float step = c.Acceleration * (s.Grounded ? 1f : c.AirControl) * delta, length = way.Length();
        flat = length <= step ? flat + way : flat + way / length * step;
        s.Velocity = new Vector3(flat.X, s.Velocity.Y, flat.Z);
    }

    private void Dash(in Character c, ref CharacterState s, Vector3 forward, Vector3 wish, float delta)
    {
        s.DashWait -= delta;
        s.DashLeft -= delta;
        if (world.Input.Button("Dash").Performed && s.DashWait <= 0)
        {
            s.DashWay = Vector3.Normalize(wish.LengthSquared() > .01f ? wish : forward);
            (s.DashLeft, s.DashWait) = (c.DashTime, c.DashCooldown);
        }
        bool before = s.Dashing;
        s.Dashing = s.DashLeft > 0;
        if (s.Dashing) s.Velocity = s.DashWay * c.DashSpeed + Vector3.UnitY * s.Velocity.Y;
        else if (before) s.Velocity = wish * c.WalkSpeed + Vector3.UnitY * s.Velocity.Y;      // не улетает по инерции
    }

    private void Jump(in Character c, ref CharacterState s, float delta)
    {
        s.JumpWait = world.Input.Button("Jump").Performed ? JumpMemory : s.JumpWait - delta;
        s.AirTime = s.Grounded ? 0 : s.AirTime + delta;
        if (!s.Grounded) s.Velocity.Y -= c.Gravity * delta;
        if (s.JumpWait <= 0 || s.AirTime > c.CoyoteTime) return;
        s.Velocity.Y = MathF.Sqrt(2 * Math.Max(0, c.Gravity * c.JumpHeight));
        (s.JumpWait, s.AirTime, s.Grounded) = (0, float.MaxValue, false);       // второй раз с воздуха не прыгнуть
    }

    private static void Turn(in Character c, ref CharacterState s, in CharacterBody body, ref Transform t, Vector3 wish, float delta)
    {
        float now = body.Facing(t), goal;
        if (c.View == PlayerView.First) goal = s.Yaw;
        else if (wish.LengthSquared() <= .01f && MathF.Abs(s.TurnSpeed) < .02f) return;
        else goal = now + Smooth(wish.LengthSquared() > .01f ? MathF.IEEERemainder(MathF.Atan2(-wish.X, -wish.Z) - now, MathF.Tau) : 0, ref s.TurnSpeed, c.TurnTime, delta);
        t.Rotation = body.Face(goal);
    }

    /// <summary>
    /// Плавный поворот: разгоняется и тормозит, а не дёргается с места (критически затухающая пружина).
    /// left — сколько осталось довернуть; возвращает, на сколько повернуть сейчас.
    /// </summary>
    private static float Smooth(float left, ref float speed, float time, float delta)
    {
        if (time <= 0)
        {
            speed = 0;
            return left;
        }
        float omega = 2 / time, fade = MathF.Exp(-omega * delta);
        float push = (speed - omega * left) * delta;
        speed = (speed - omega * push) * fade;
        return left - (left - push) * fade;
    }
}
