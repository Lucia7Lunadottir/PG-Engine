namespace PG.Core.Animation;

/// <summary>Где среди всех поз модели лежит клип.</summary>
public readonly record struct ClipRange(int First, int Frames, float Length, bool Loop);

/// <summary>Проигрывает клипы и плавно переходит между ними. Кадр — число с долей: видеокарта рисует между кадрами.</summary>
public sealed class ClipPlayer
{
    private ClipRange now = new(0, 1, 0, true), before;
    private float nowTime, beforeTime, nowRate, beforeRate, blend, left;

    public ClipRange Clip => now;
    public ClipRange Before => before;

    /// <summary>Что прошёл клип за последний шаг, в его долях.</summary>
    public (float From, float To) Passed { get; private set; }

    /// <summary>Клип без повтора доиграл.</summary>
    public bool Ended => !now.Loop && nowTime >= now.Length;

    public float Frame => FrameOf(now, nowTime);
    public float Last => now.First + now.Frames - 1;
    public float FrameBefore => FrameOf(before, beforeTime);
    public float LastBefore => before.First + Math.Max(0, before.Frames - 1);

    /// <summary>Вес прежнего клипа: 1 в начале перехода, 0 в конце.</summary>
    public float Fade => left <= 0 || blend <= 0 ? 0 : Smooth(left / blend);

    /// <summary>restart — начать сначала, даже если этот клип уже идёт. Во время перехода новый ждёт: иначе поза бы дёрнулась.</summary>
    public bool Play(ClipRange clip, float blendTime, bool restart = false)
    {
        if (clip == now && !restart) return true;
        if (left > 0 && !restart) return false;
        (before, beforeTime, beforeRate) = (now, nowTime, nowRate);
        // из ходьбы в бег — с той же ноги
        float part = clip.Loop && now.Loop && now.Length > 0 ? nowTime / now.Length : 0;
        (now, nowTime, blend, left) = (clip, part * clip.Length, blendTime, blendTime);
        return true;
    }

    public void Step(float delta, float rate)
    {
        nowRate = rate;
        float part = now.Length > 0 ? nowTime / now.Length : 0;
        Passed = now.Length <= 0 || (!now.Loop && part >= 1) ? default : (part, part + delta * rate / now.Length);
        nowTime = Move(now, nowTime, delta * rate);
        beforeTime = Move(before, beforeTime, delta * beforeRate);
        left = Math.Max(0, left - delta);
    }

    private static float Move(ClipRange clip, float time, float step)
    {
        if (clip.Length <= 0) return 0;
        time += step;
        return clip.Loop ? time - MathF.Floor(time / clip.Length) * clip.Length : Math.Clamp(time, 0, clip.Length);
    }

    private static float FrameOf(ClipRange clip, float time) =>
        clip.Length <= 0 ? clip.First : clip.First + Math.Clamp(time / clip.Length, 0, 1) * (clip.Frames - 1);

    private static float Smooth(float t) => t * t * (3 - 2 * t);
}
