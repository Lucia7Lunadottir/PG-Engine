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

    /// <summary>Куда тянутся кости.</summary>
    public BoneGoals Goals { get; } = new();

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

    /// <summary>Чей это аниматор.</summary>
    public ObjectLink Object { get; private set; }

    internal float[] Weights { get; private set; } = [];
    internal IReadOnlyList<string> Layers { get; private set; } = [];

    /// <summary>Движок начал играть контроллер.</summary>
    public void Attach(ObjectLink owner, IReadOnlyList<string> layers, float[] weights) => (Object, Layers, Weights) = (owner, layers, weights);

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
    public readonly void SetInteger(string name, int value) => SetInt(name, value);
    public readonly int GetInteger(string name) => (int)GetFloat(name);
    public readonly void ResetTrigger(string name) => Parameters?.Set(name, 0);

    /// <summary>Объект, на котором висит аниматор.</summary>
    public readonly ObjectLink Object => Parameters?.Object ?? default;

    public readonly int LayerCount => Parameters?.Weights.Length ?? 0;

    /// <summary>Номер слоя по имени; −1, если такого нет.</summary>
    public readonly int GetLayerIndex(string name) => Parameters?.Layers.ToList().IndexOf(name) ?? -1;

    public readonly float GetLayerWeight(int layer) => layer >= 0 && layer < LayerCount ? Parameters.Weights[layer] : 0;

    public readonly void SetLayerWeight(int layer, float weight)
    {
        if (layer >= 0 && layer < LayerCount) Parameters.Weights[layer] = Math.Clamp(weight, 0, 1);
    }

    /// <summary>Дотянуться костью (копытом, рукой) до точки мира. Держится, пока не позовёшь Release.</summary>
    public readonly void Reach(string bone, System.Numerics.Vector3 point, float weight = 1) => Parameters?.Goals.Reach(bone, point, weight);

    /// <summary>Повернуть кость (голову) к точке мира, но не дальше limit градусов. Держится, пока не позовёшь Release.</summary>
    public readonly void LookAt(string bone, System.Numerics.Vector3 point, float weight = 1, float limit = 70) => Parameters?.Goals.Look(bone, point, weight, limit);

    /// <summary>Кость снова слушается только анимации.</summary>
    public readonly void Release(string bone) => Parameters?.Goals.Release(bone);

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

    public static void AddTo(GameCode code)
    {
        RigComponents.AddTo(code);
        GroundTracks.AddTo(code);
        code.Add(new GameComponent(Name, typeof(Animator),
        (entity, _) => { if (!entity.HasComponent<Animator>()) entity.AddComponent(new Animator { Parameters = new AnimatorParameters() }); },
            entity => entity.RemoveComponent<Animator>()));
        code.AddCall(Name, "SetTrigger", "str", static (e, a) => { if (e.HasComponent<Animator>()) e.GetComponent<Animator>().SetTrigger(a.Text); });
        code.AddCall(Name, "Play", "int", static (e, a) => { if (e.HasComponent<Animator>()) e.GetComponent<Animator>().Play(a.Int); });
        code.AddCall("Object", "Destroy", "", static (e, _) => World.Current?.Destroy(e));
        code.AddCall("Object", "LoadScene", "asset:Scene", static (_, a) => Scenes.Load(new SceneLink(a.Text)));
        code.Add(new GameComponent("FootIK", typeof(FootIK), (entity, c) => entity.AddComponent(new FootIK
        {
            Feet = c.Text("Feet", ""),
            Hips = c.Text("Hips", ""),
            Weight = Math.Clamp(c.Float("Weight", 1), 0, 1),
            Reach = Math.Max(.01f, c.Float("Reach", .4f)),
        }), entity => entity.RemoveComponent<FootIK>()));
    }
}
