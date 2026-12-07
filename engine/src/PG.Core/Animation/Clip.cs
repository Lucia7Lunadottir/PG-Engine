using System.Numerics;

namespace PG.Core.Animation;

/// <summary>Как движется одна кость: значения через равные промежутки от начала клипа до конца.</summary>
public sealed record ClipTrack(string Path)
{
    public Quaternion[]? Rotations { get; init; }
    public Vector3[]? Positions { get; init; }
    public Vector3[]? Scales { get; init; }
}

/// <summary>Анимация: «Ходьба», «Прыжок».</summary>
public sealed record Clip(string Name, float Length, bool Loop, IReadOnlyList<ClipTrack> Tracks)
{
    /// <summary>Кадров в секунду в памяти. Между кадрами видеокарта рисует плавно.</summary>
    public const int Rate = 30;

    /// <summary>Клип из Unity: у него своё понятие о корневой кости.</summary>
    public bool FromUnity { get; init; }

    public int Frames => FramesIn(Length);

    public static int FramesIn(float length) => Math.Max(1, (int)MathF.Ceiling(length * Rate)) + 1;

    public static float TimeOf(int frame, float length) => length * frame / (FramesIn(length) - 1);
}
