using System.Numerics;

namespace PG.Core.Animation;

/// <summary>Как движется одна кость: значения через равные промежутки от начала клипа до конца.</summary>
public sealed record ClipTrack(string Path)
{
    public Quaternion[]? Rotations { get; init; }
    /// <summary>Поворот от обычной позы кости, а не вместо неё.</summary>
    public Quaternion[]? Turns { get; init; }
    public Vector3[]? Positions { get; init; }
    public Vector3[]? Scales { get; init; }
    /// <summary>Сдвиг от обычного места кости (дорожка Place окна «Анимация»), а не новое место.</summary>
    public Vector3[]? Moves { get; init; }
}

/// <summary>Событие клипа: в какой его доле (0–1) и как называется. «Шаг», «Удар».</summary>
public readonly record struct ClipEvent(float Part, string Name)
{
    /// <summary>Что случилось, пока клип шёл от from до to. Целая часть — полные круги.</summary>
    public static void Collect(IReadOnlyList<ClipEvent> all, float from, float to, bool loop, List<string> result)
    {
        if (to <= from) return;
        foreach (var e in all)
            if (loop ? MathF.Ceiling(to - e.Part) > MathF.Ceiling(from - e.Part) : from <= e.Part && e.Part < to)
                result.Add(e.Name);
    }
}

/// <summary>Анимация: «Ходьба», «Прыжок».</summary>
public sealed record Clip(string Name, float Length, bool Loop, IReadOnlyList<ClipTrack> Tracks)
{
    /// <summary>Кадров в секунду в памяти. Между кадрами видеокарта рисует плавно.</summary>
    public const int Rate = 30;

    /// <summary>Движение самого объекта: дверь, лифт. Пустое — объект стоит.</summary>
    public ClipTrack Own { get; init; } = new("");

    /// <summary>Движение детей объекта в клипе родителя: путь по именам («Wing/Feather») → место, поворот, размер (свои, как у Transform ребёнка).</summary>
    public IReadOnlyDictionary<string, ClipTrack> Children { get; init; } = new Dictionary<string, ClipTrack>();

    /// <summary>Мимика: название фигуры -> её сила (0–1) через равные промежутки.</summary>
    public IReadOnlyDictionary<string, float[]> Shapes { get; init; } = new Dictionary<string, float[]>();

    /// <summary>Любые поля: «Light.Intensity», «Material.Color» -> значения через равные промежутки. Число лежит в X.</summary>
    public IReadOnlyDictionary<string, Vector3[]> Fields { get; init; } = new Dictionary<string, Vector3[]>();

    /// <summary>Поля-строки: выбор из списка, файл, ссылка на объект -> значение в каждом кадре. Меняются ступенькой.</summary>
    public IReadOnlyDictionary<string, string[]> Texts { get; init; } = new Dictionary<string, string[]>();

    public IReadOnlyList<ClipEvent> Events { get; init; } = [];

    /// <summary>Скелет, для которого клип сделан (модель, из файла которой он взят). Другой скелет играет его через перенос (<see cref="Retarget"/>).</summary>
    public Rig? Source { get; init; }

    /// <summary>Клип из Unity: у него своё понятие о корневой кости.</summary>
    public bool FromUnity { get; init; }

    public int Frames => FramesIn(Length);

    public static int FramesIn(float length) => Math.Max(1, (int)MathF.Ceiling(length * Rate)) + 1;

    public static float TimeOf(int frame, float length) => length * frame / (FramesIn(length) - 1);
}
