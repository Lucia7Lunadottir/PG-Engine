using System.Collections.Concurrent;
using System.Numerics;

namespace PG;

/// <summary>Толчок камеры: взрыв, удар, приземление. <c>CameraImpulse.At(place, 1f);</c> — чем дальше камера, тем слабее.</summary>
public static class CameraImpulse
{
    private const float Degrees = MathF.PI / 180f;

    private sealed class Wave(Vector3 place, float force, float radius, float time)
    {
        public readonly Vector3 Place = place;
        public readonly float Force = force, Radius = radius, Time = time;
        public float Age;
    }

    private static readonly ConcurrentQueue<Wave> Fresh = new();        // системы игры работают в нескольких потоках
    private static readonly List<Wave> Waves = [];

    /// <param name="place">Где толчок.</param>
    /// <param name="force">Сила: 1 — заметный удар.</param>
    /// <param name="radius">Дальше этого, в метрах, толчка не видно.</param>
    /// <param name="time">Сколько секунд длится.</param>
    public static void At(Vector3 place, float force, float radius = 30, float time = .5f)
    {
        if (force > 0 && radius > 0 && time > 0) Fresh.Enqueue(new Wave(place, force, radius, time));
    }

    internal static void Clear()
    {
        Fresh.Clear();
        Waves.Clear();
    }

    /// <summary>На сколько сдвинуть и повернуть камеру, которая стоит здесь.</summary>
    internal static (Vector3 Shift, Quaternion Turn) Feel(Vector3 eye, float delta)
    {
        while (Fresh.TryDequeue(out var wave)) Waves.Add(wave);
        float power = 0, time = 0;
        for (int i = Waves.Count - 1; i >= 0; i--)
        {
            var w = Waves[i];
            w.Age += delta;
            if (w.Age >= w.Time)
            {
                Waves.RemoveAt(i);
                continue;
            }
            float near = Math.Clamp(1 - Vector3.Distance(eye, w.Place) / w.Radius, 0, 1), fade = 1 - w.Age / w.Time;
            power += w.Force * near * fade * fade;
            time = Math.Max(time, w.Age);
        }
        if (power <= 1e-4f) return (Vector3.Zero, Quaternion.Identity);
        float t = time * 42f;
        var shift = new Vector3(MathF.Sin(t), MathF.Sin(t * 1.31f + 1), 0) * .12f * power;
        var turn = Quaternion.CreateFromYawPitchRoll(MathF.Sin(t * .9f + 2) * power * Degrees, MathF.Sin(t * 1.17f) * 1.4f * power * Degrees, MathF.Sin(t * .7f + 4) * power * Degrees);
        return (shift, turn);
    }
}

/// <summary>Виртуальная камера в коде игры: <c>void Update(ref CameraControl camera) => camera.Priority = 50;</c></summary>
public struct CameraControl : IComponent
{
    /// <summary>Снимает та камера, у которой больше.</summary>
    public int Priority;

    /// <summary>Снимает сейчас.</summary>
    public bool IsLive;

    /// <summary>Начала снимать именно в этом кадре.</summary>
    public bool JustStarted;

    /// <summary>Сколько клипов дорожки «Камера» в Timeline сейчас велят ей снимать; больше нуля — она главнее любой важности.</summary>
    public int Directed;
}

/// <summary>Толчок камеры без кода: компонент ImpulseSource. Срабатывает, когда объекта коснулись или игра началась.</summary>
public struct ImpulseSource : IComponent
{
    public float Force, Radius, Duration;
    public bool OnTouch, OnStart;
    internal bool Done;
}
