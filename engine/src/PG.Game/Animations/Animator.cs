using PG.Core;

namespace PG;

/// <summary>Чем занят персонаж: по этому выбирается анимация.</summary>
public enum Activity { Idle, Walk, Run, Air, Dash, Action1, Action2, Action3 }

/// <summary>Параметры контроллера одного персонажа.</summary>
public sealed class AnimatorParameters
{
    private readonly Dictionary<string, float> changed = [];

    /// <summary>Текущие значения: их обновляет движок.</summary>
    internal Dictionary<string, float> Now { get; } = [];

    /// <summary>Состояние основного слоя.</summary>
    public string State { get; set; } = "";

    public void Set(string name, float value) => changed[name] = Now[name] = value;

    public float Get(string name) => Now.GetValueOrDefault(name);

    /// <summary>Что код игры поменял с прошлого раза.</summary>
    public void Take(Action<string, float> use)
    {
        foreach (var (name, value) in changed) use(name, value);
        changed.Clear();
    }

    public void Remember(string name, float value) => Now[name] = value;
}

/// <summary>Анимация объекта. В своей системе: <c>ref Animator animator</c>, затем <c>animator.Play(1)</c>.</summary>
public struct Animator : IComponent
{
    /// <summary>Какое действие (1, 2 или 3) проиграть один раз. 0 — никакого; движок обнулит, когда начнёт.</summary>
    public int Action;

    /// <summary>Параметры контроллера. Есть у каждого объекта с Animator.</summary>
    public AnimatorParameters Parameters;

    public readonly void SetFloat(string name, float value) => Parameters?.Set(name, value);
    public readonly void SetInt(string name, int value) => Parameters?.Set(name, value);
    public readonly void SetBool(string name, bool value) => Parameters?.Set(name, value ? 1 : 0);
    public readonly void SetTrigger(string name) => Parameters?.Set(name, 1);
    public readonly float GetFloat(string name) => Parameters?.Get(name) ?? 0;
    public readonly bool GetBool(string name) => GetFloat(name) > .5f;

    /// <summary>Название состояния основного слоя: «Idle», «Run».</summary>
    public readonly string State => Parameters?.State ?? "";

    /// <summary>Сейчас проигрывается действие.</summary>
    public bool Acting;

    /// <summary>Сыграть Action1, Action2 или Action3: удар, взмах, приветствие.</summary>
    public void Play(int action) => Action = action;
}

/// <summary>Настройки компонента Animator: какой файл для какого занятия.</summary>
public sealed record AnimatorSettings(IReadOnlyDictionary<Activity, string> Clips, float BlendTime, float WalkRate, float RunRate)
{
    private const float Standing = .15f;        // медленнее этого, м/с, — стоит

    public static AnimatorSettings Read(ComponentReader c) => new(
        Enum.GetValues<Activity>().Select(m => (m, c.Text(m.ToString(), ""))).Where(p => p.Item2.Length > 0).ToDictionary(p => p.m, p => p.Item2),
        Math.Max(0, c.Float("BlendTime", .2f)), c.Float("WalkRate", 1), c.Float("RunRate", 1));

    public float Rate(Activity activity) => activity switch { Activity.Walk => WalkRate, Activity.Run => RunRate, _ => 1 };

    /// <summary>Клипа для занятия нет — берём похожий.</summary>
    public string? ClipFor(Activity activity)
    {
        for (Activity? m = activity; m is { } now; m = Instead(now))
            if (Clips.TryGetValue(now, out var clip)) return clip;
        return null;
    }

    /// <summary>Чем занят объект, который движется с такой скоростью (м/с по земле).</summary>
    public static Activity Choose(float speed, float runFrom, bool inAir, bool dashing) =>
        dashing ? Activity.Dash : inAir ? Activity.Air : speed < Standing ? Activity.Idle : speed < runFrom ? Activity.Walk : Activity.Run;

    private static Activity? Instead(Activity activity) => activity switch
    {
        Activity.Dash => Activity.Run, Activity.Run => Activity.Walk, Activity.Walk or Activity.Air => Activity.Idle, _ => null,
    };
}

public static class Animators
{
    public const string Name = "Animator";

    public static void AddTo(GameCode code) => code.Add(new GameComponent(Name, typeof(Animator),
        (entity, _) => { if (!entity.HasComponent<Animator>()) entity.AddComponent(new Animator { Parameters = new AnimatorParameters() }); },
        entity => entity.RemoveComponent<Animator>()));
}
