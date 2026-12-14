using PG.Core;
using PG.Core.Animation;

namespace PG.EditorHost;

/// <summary>Скрипты состояний одного персонажа (StateMachineBehaviour). Зовутся в главном потоке, после всех поз.</summary>
public sealed class StateScripts
{
    private readonly ControllerPlayer player;
    private readonly Dictionary<(int Layer, int State), List<StateMachineBehaviour>> states = [];
    private readonly Dictionary<(int Layer, int Group), List<StateMachineBehaviour>> groups = [];
    private readonly HashSet<StateMachineBehaviour> broken = [];

    public StateScripts(ControllerPlayer player, IReadOnlyDictionary<string, Type> known, Action<string> missing)
    {
        this.player = player;
        for (int l = 0; l < player.Controller.Layers.Count; l++)
        {
            var layer = player.Controller.Layers[l];
            for (int s = 0; s < layer.States.Count; s++)
                Make(states, (l, s), layer.States[s].Scripts, known, missing);
            for (int g = 0; g < layer.Groups.Count; g++)
                Make(groups, (l, g), layer.Groups[g].Scripts, known, missing);
            for (int s = 0; s < layer.States.Count; s++) Inherit(l, s, layer);
        }
        player.Remember = Any;
    }

    /// <summary>Скрипт группы, слышит и все состояния внутри неё.</summary>
    private void Inherit(int layer, int state, ControllerLayer all)
    {
        for (int g = all.States[state].Group, depth = 0; g >= 0 && g < all.Groups.Count && depth < 100; g = all.Groups[g].Parent, depth++)
            if (groups.TryGetValue((layer, g), out var scripts))
            {
                if (!states.TryGetValue((layer, state), out var own)) states[(layer, state)] = own = [];
                own.AddRange(scripts);
            }
    }

    public bool Any => states.Count + groups.Count > 0;

    /// <summary>Имя скрипта и ошибка. Сломавшийся больше не зовётся.</summary>
    public event Action<string, Exception>? Failed;

    private static void Make(Dictionary<(int, int), List<StateMachineBehaviour>> where, (int, int) key, IReadOnlyList<StateScript> scripts, IReadOnlyDictionary<string, Type> known, Action<string> missing)
    {
        foreach (var script in scripts)
        {
            if (!known.TryGetValue(script.Type, out var type))
            {
                missing(script.Type);
                continue;
            }
            var made = (StateMachineBehaviour)Activator.CreateInstance(type)!;
            ScriptFields.Fill(made, new ComponentReader(script.Values));
            if (!where.TryGetValue(key, out var list)) where[key] = list = [];
            list.Add(made);
        }
    }

    public void Run(Animator animator)
    {
        // скрипт может поменять параметры, но не список событий этого кадра
        foreach (var e in player.TakeEvents())
        {
            if (e.Group >= 0) Call(groups, e.Layer, e.Group, b => Group(b, animator, e.Layer, e.Enter));
            else Call(states, e.Layer, e.State, b => State(b, animator, e));
        }
        for (int l = 0; l < player.Controller.Layers.Count; l++)
        {
            Update(animator, l, player.StateOf(l), player.TimeOf(l, false));
            if (player.NextOf(l) >= 0) Update(animator, l, player.NextOf(l), player.TimeOf(l, true));
        }
    }

    private static void Group(StateMachineBehaviour b, Animator animator, int layer, bool enter)
    {
        if (enter) b.OnStateMachineEnter(animator, layer);
        else b.OnStateMachineExit(animator, layer);
    }

    private void State(StateMachineBehaviour b, Animator animator, StateEvent e)
    {
        var info = Info(e.Layer, e.State, e.Time);
        if (e.Enter) b.OnStateEnter(animator, info, e.Layer);
        else b.OnStateExit(animator, info, e.Layer);
    }

    private void Update(Animator animator, int layer, int state, float time)
    {
        if (state >= 0 && states.ContainsKey((layer, state)))
            Call(states, layer, state, b => b.OnStateUpdate(animator, Info(layer, state, time), layer));
    }

    private AnimatorStateInfo Info(int layer, int state, float time)
    {
        var s = player.Controller.Layers[layer].States[state];
        return new AnimatorStateInfo(s.Name, time, player.LengthOf(s), player.LoopOf(s));
    }

    private void Call(Dictionary<(int, int), List<StateMachineBehaviour>> where, int layer, int key, Action<StateMachineBehaviour> call)
    {
        if (!where.TryGetValue((layer, key), out var list)) return;
        foreach (var b in list)
        {
            if (broken.Contains(b)) continue;
            try
            {
                call(b);
            }
            catch (Exception e)
            {
                broken.Add(b);
                Failed?.Invoke(b.GetType().Name, e);
            }
        }
    }
}
