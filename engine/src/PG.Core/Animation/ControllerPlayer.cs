using System.Numerics;

namespace PG.Core.Animation;

/// <summary>Кусочек итоговой позы: клип, где он сейчас (0–1) и сколько весит.</summary>
public readonly record struct MotionSample(string Clip, float Part, float Weight);

/// <summary>Вошли в состояние или группу или вышли. Group — −1, если это состояние.</summary>
public readonly record struct StateEvent(int Layer, int State, int Group, bool Enter, float Time);

/// <summary>Проигрывает контроллер одного персонажа. Про кости и файлы не знает: длину клипа спрашивает.</summary>
public sealed class ControllerPlayer
{
    private sealed class Layer
    {
        public int State, Next = -1;
        public float Time, NextTime, Progress, Duration;
    }

    private readonly Func<string, (float Length, bool Loop)> clipInfo;
    private readonly float[] values;
    private readonly Layer[] layers;
    private readonly Router router;
    private readonly List<StateEvent> events = [];
    private bool started;

    public ControllerPlayer(Controller controller, Func<string, (float Length, bool Loop)> clipInfo)
    {
        (Controller, this.clipInfo) = (controller, clipInfo);
        values = controller.Parameters.Select(p => p.Default).ToArray();
        router = new Router(Holds);
        layers = controller.Layers.Select(l => new Layer { State = l.States.Count == 0 ? -1 : Math.Max(0, router.Enter(l, 0)) }).ToArray();
        Weights = controller.Layers.Select((l, i) => i == 0 ? 1f : l.Weight).ToArray();
    }

    public Controller Controller { get; }

    /// <summary>Вес каждого слоя; можно менять на ходу.</summary>
    public float[] Weights { get; }

    public IReadOnlyList<float> Values => values;

    public int StateOf(int layer) => layers[layer].State;
    public int NextOf(int layer) => layers[layer].Next;
    public float ProgressOf(int layer) => layers[layer].Next >= 0 ? layers[layer].Progress : layers[layer].Time - MathF.Floor(layers[layer].Time);

    /// <summary>Запоминать ли входы и выходы: нужны, только если есть скрипты состояний.</summary>
    public bool Remember { get; set; }

    /// <summary>Откуда узнать события клипа. null — они не нужны.</summary>
    public Func<string, IReadOnlyList<ClipEvent>>? EventsOf { get; set; }

    /// <summary>События клипов за последний шаг.</summary>
    public List<string> Said { get; } = [];

    /// <summary>Что случилось с прошлого раза.</summary>
    public IReadOnlyList<StateEvent> TakeEvents()
    {
        var list = events.ToArray();
        events.Clear();
        return list;
    }

    /// <summary>Сколько раз проиграно состояние слоя: целая часть — полные круги.</summary>
    public float TimeOf(int layer, bool next) => next ? layers[layer].NextTime : layers[layer].Time;

    public void Set(int parameter, float value) => values[parameter] = value;

    public void Set(string parameter, float value)
    {
        int i = Controller.Find(parameter);
        if (i >= 0) values[i] = value;
    }

    public void Step(float delta)
    {
        Said.Clear();
        if (!started)
        {
            started = true;
            for (int i = 0; i < layers.Length; i++)
                if (layers[i].State >= 0) Say(i, -1, layers[i].State, 0, true);
        }
        for (int i = 0; i < layers.Length; i++)
            if (layers[i].State >= 0) Step(i, layers[i], delta);
    }

    /// <summary>Вошли (enter) в state, придя из other, или вышли из state, уйдя в other. Заодно — в группы и из групп.</summary>
    private void Say(int layer, int other, int state, float time, bool enter)
    {
        if (!Remember) return;
        var all = Controller.Layers[layer];
        var around = other >= 0 ? Router.Around(all, all.States[other].Group) : [];
        var changed = Router.Around(all, all.States[state].Group).Where(g => !around.Contains(g));
        if (!enter) events.Add(new StateEvent(layer, state, -1, false, time));
        foreach (int g in enter ? changed.Reverse() : changed)
            events.Add(new StateEvent(layer, state, g, enter, time));
        if (enter) events.Add(new StateEvent(layer, state, -1, true, time));
    }

    private void Step(int index, Layer now, float delta)
    {
        var layer = Controller.Layers[index];
        float before = now.Time;
        now.Time += Rate(layer.States[now.State]) * delta;
        Listen(index, layer.States[now.State], before, now.Time);
        if (now.Next >= 0)
        {
            float nextBefore = now.NextTime;
            now.NextTime += Rate(layer.States[now.Next]) * delta;
            Listen(index, layer.States[now.Next], nextBefore, now.NextTime);
            now.Progress += now.Duration <= 0 ? 1 : delta / now.Duration;
            if (now.Progress < 1) return;
            Say(index, now.Next, now.State, now.Time, false);
            (now.State, now.Time, now.Next) = (now.Next, now.NextTime, -1);
            return;
        }
        foreach (var t in layer.Any)
            if (Fires(t, before, now.Time) && router.Find(layer, t.To, 0) is var to && to >= 0 && (to != now.State || t.ToSelf))
            {
                Start(index, now, t, to);
                return;
            }
        foreach (var t in layer.States[now.State].Out)
            if (Fires(t, before, now.Time) && router.Find(layer, t.To, layer.States[now.State].Group) is var to && to >= 0)
            {
                Start(index, now, t, to);
                return;
            }
    }

    /// <summary>События клипа. В Blend Tree говорит только самый громкий: иначе шаг звучал бы дважды.</summary>
    private void Listen(int layer, ControllerState state, float from, float to)
    {
        if (EventsOf is null || Weights[layer] <= 0 || state.Motions.Count == 0) return;
        int loudest = 0;
        for (int i = 1; i < state.Motions.Count; i++)
            if (Share(state, i) > Share(state, loudest)) loudest = i;
        var clip = state.Motions[loudest].Clip;
        if (clip.Length > 0 && EventsOf(clip) is { Count: > 0 } all)
            ClipEvent.Collect(all, from, to, LoopOf(state), Said);
    }

    private void Start(int index, Layer now, Transition t, int to)
    {
        var layer = Controller.Layers[index];
        // по дороге через группы тоже могли сработать условия
        foreach (var c in t.Conditions.Concat(router.Passed))
            if (Controller.Parameters[c.Parameter].Kind == ParameterKind.Trigger) values[c.Parameter] = 0;
        Say(index, now.State, to, t.Offset, true);
        float duration = t.Fixed ? t.Duration : t.Duration * LengthOf(layer.States[now.State]);
        (now.Next, now.NextTime, now.Progress, now.Duration) = (to, t.Offset, 0, duration);
        if (duration > 0) return;
        Say(index, to, now.State, now.Time, false);
        (now.State, now.Time, now.Next) = (to, t.Offset, -1);
    }

    private bool Fires(Transition t, float before, float time)
    {
        if (t.Conditions.Count == 0 && t.ExitTime is null) return false;        // такая стрелка никогда не срабатывает
        if (t.ExitTime is { } exit)
        {
            // доля меньше единицы проверяется на каждом круге
            bool passed = exit >= 1 ? time >= exit : MathF.Floor(time - exit) > MathF.Floor(before - exit);
            if (!passed) return false;
        }
        foreach (var c in t.Conditions)
            if (!Holds(c)) return false;
        return true;
    }

    private bool Holds(Condition c)
    {
        float v = values[c.Parameter];
        return c.Mode switch
        {
            ConditionMode.If => v > .5f,
            ConditionMode.IfNot => v <= .5f,
            ConditionMode.Greater => v > c.Value,
            ConditionMode.Less => v < c.Value,
            ConditionMode.Equals => MathF.Abs(v - c.Value) < .001f,
            _ => MathF.Abs(v - c.Value) >= .001f,
        };
    }

    // --- что показать ----------------------------------------------------------------------------
    /// <summary>Куски позы слоя. Веса в сумме не больше единицы: у пустого состояния кусков нет.</summary>
    public void Samples(int layer, List<MotionSample> result)
    {
        result.Clear();
        var now = layers[layer];
        if (now.State < 0) return;
        float next = now.Next >= 0 ? Smooth(Math.Clamp(now.Progress, 0, 1)) : 0;
        var states = Controller.Layers[layer].States;
        Add(states[now.State], now.Time, 1 - next, result);
        if (now.Next >= 0) Add(states[now.Next], now.NextTime, next, result);
    }

    private void Add(ControllerState state, float time, float weight, List<MotionSample> result)
    {
        if (weight <= 0) return;
        for (int i = 0; i < state.Motions.Count; i++)
        {
            float own = weight * Share(state, i);
            var clip = state.Motions[i].Clip;
            if (own <= 0 || clip.Length == 0) continue;
            float part = clipInfo(clip).Loop || state.Motions.Count > 1 ? time - MathF.Floor(time) : Math.Clamp(time, 0, 1);
            result.Add(new MotionSample(clip, part, own));
        }
    }

    /// <summary>Доля клипа в Blend Tree.</summary>
    private float Share(ControllerState state, int i)
    {
        var all = state.Motions;
        if (all.Count == 1) return 1;
        if (state.Tree == TreeKind.Line)
            return BlendTree.Line(all, i, state.Blend >= 0 ? values[state.Blend] : all[0].Threshold);
        var at = new Vector2(state.Blend >= 0 ? values[state.Blend] : 0, state.BlendY >= 0 ? values[state.BlendY] : 0);
        return BlendTree.Plane(all, i, at, state.Tree == TreeKind.Directional);
    }

    public bool LoopOf(ControllerState state) => state.Motions.Count > 1 || (state.Motions.Count == 1 && state.Motions[0].Clip.Length > 0 && clipInfo(state.Motions[0].Clip).Loop);

    public float LengthOf(ControllerState state)
    {
        float length = 0, weight = 0;
        for (int i = 0; i < state.Motions.Count; i++)
        {
            float share = Share(state, i);
            if (share <= 0 || state.Motions[i].Clip.Length == 0) continue;
            length += share * clipInfo(state.Motions[i].Clip).Length / Math.Max(.01f, MathF.Abs(state.Motions[i].Speed));
            weight += share;
        }
        return weight > 0 && length > 0 ? length / weight : 1;
    }

    private float Rate(ControllerState state) => state.Speed * (state.SpeedParameter >= 0 ? values[state.SpeedParameter] : 1) / LengthOf(state);

    private static float Smooth(float t) => t * t * (3 - 2 * t);
}
