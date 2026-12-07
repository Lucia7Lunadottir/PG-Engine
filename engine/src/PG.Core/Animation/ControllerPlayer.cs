namespace PG.Core.Animation;

/// <summary>Кусочек итоговой позы: клип, где он сейчас (0–1) и сколько весит.</summary>
public readonly record struct MotionSample(string Clip, float Part, float Weight);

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

    public ControllerPlayer(Controller controller, Func<string, (float Length, bool Loop)> clipInfo)
    {
        (Controller, this.clipInfo) = (controller, clipInfo);
        values = controller.Parameters.Select(p => p.Default).ToArray();
        layers = controller.Layers.Select(l => new Layer { State = l.States.Count == 0 ? -1 : l.Start }).ToArray();
        Weights = controller.Layers.Select((l, i) => i == 0 ? 1f : l.Weight).ToArray();
    }

    public Controller Controller { get; }

    /// <summary>Вес каждого слоя; можно менять на ходу.</summary>
    public float[] Weights { get; }

    public IReadOnlyList<float> Values => values;

    public int StateOf(int layer) => layers[layer].State;
    public int NextOf(int layer) => layers[layer].Next;
    public float ProgressOf(int layer) => layers[layer].Next >= 0 ? layers[layer].Progress : layers[layer].Time - MathF.Floor(layers[layer].Time);

    public void Set(int parameter, float value) => values[parameter] = value;

    public void Set(string parameter, float value)
    {
        int i = Controller.Find(parameter);
        if (i >= 0) values[i] = value;
    }

    public void Step(float delta)
    {
        for (int i = 0; i < layers.Length; i++)
            if (layers[i].State >= 0) Step(Controller.Layers[i], layers[i], delta);
    }

    private void Step(ControllerLayer layer, Layer now, float delta)
    {
        float before = now.Time;
        now.Time += Rate(layer.States[now.State]) * delta;
        if (now.Next >= 0)
        {
            now.NextTime += Rate(layer.States[now.Next]) * delta;
            now.Progress += now.Duration <= 0 ? 1 : delta / now.Duration;
            if (now.Progress < 1) return;
            (now.State, now.Time, now.Next) = (now.Next, now.NextTime, -1);
            return;
        }
        foreach (var t in layer.Any)
            if (t.To != now.State && Fires(t, before, now.Time))
            {
                Start(layer, now, t);
                return;
            }
        foreach (var t in layer.States[now.State].Out)
            if (Fires(t, before, now.Time))
            {
                Start(layer, now, t);
                return;
            }
    }

    private void Start(ControllerLayer layer, Layer now, Transition t)
    {
        foreach (var c in t.Conditions)
            if (Controller.Parameters[c.Parameter].Kind == ParameterKind.Trigger) values[c.Parameter] = 0;
        float duration = t.Fixed ? t.Duration : t.Duration * LengthOf(layer.States[now.State]);
        (now.Next, now.NextTime, now.Progress, now.Duration) = (t.To, t.Offset, 0, duration);
        if (duration <= 0) (now.State, now.Time, now.Next) = (t.To, t.Offset, -1);
    }

    private bool Fires(Transition t, float before, float time)
    {
        if (t.Conditions.Count == 0 && t.ExitTime is null) return false;        // такая стрелка никогда не срабатывает, как и в Unity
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

    /// <summary>Доля клипа в Blend Tree: между двумя соседними порогами — плавно.</summary>
    private float Share(ControllerState state, int i)
    {
        var all = state.Motions;
        if (all.Count == 1) return 1;
        float v = state.Blend >= 0 ? values[state.Blend] : all[0].Threshold;
        int high = 0;
        while (high < all.Count && all[high].Threshold < v) high++;
        if (high == 0) return i == 0 ? 1 : 0;
        if (high == all.Count) return i == all.Count - 1 ? 1 : 0;
        float span = all[high].Threshold - all[high - 1].Threshold, t = span > 1e-6f ? (v - all[high - 1].Threshold) / span : 1;
        return i == high ? t : i == high - 1 ? 1 - t : 0;
    }

    private float LengthOf(ControllerState state)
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
