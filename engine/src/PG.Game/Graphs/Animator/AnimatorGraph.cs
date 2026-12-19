namespace PG;

/// <summary>
/// «Аниматор» на общем API графов: файл .pgcontroller. Слои — <see cref="Layer"/>, параметры — поле графа, состояния и
/// группы (Sub-State Machine) — узлы, переходы — провода с полями <see cref="Transition"/>. Окно — своя вкладка
/// «Аниматор» (поле состояний вместо узлов с кружками). В игре файл читает <c>PG.Core/Animation/Controller.cs</c> —
/// и этот вид, и старый (до 20.12.2026, переводит <c>editor/pg_editor/core/anim/controller_graph.py</c>).
/// </summary>
[GraphKind("Аниматор", File = "pgcontroller", Window = "animator")]
public sealed class AnimatorGraph : NodeGraph
{
    /// <summary>Параметры, по которым срабатывают переходы и смешиваются клипы.</summary>
    public Parameter[] Parameters = [];

    /// <summary>Слой: вес, маска костей и с чего он начинается.</summary>
    public sealed class Layer : GraphLayer
    {
        [Range(0, 1)] public float Weight = 1;

        /// <summary>Двигает только кости из <see cref="Mask"/>; выключено — все кости клипов.</summary>
        public bool Masked;

        [HideInInspector] public string[] Mask = [];

        /// <summary>id состояния или группы, с которых слой начинается.</summary>
        [HideInInspector] public string Default = "";
    }

    /// <summary>Переход: условия и время. ExitTime работает, только если HasExitTime.</summary>
    public sealed class Transition : WireFields
    {
        public Condition[] Conditions = [];
        public bool HasExitTime;
        [Min(0)] public float ExitTime = .9f;
        [Min(0)] public float Duration = .2f;
        public bool Fixed = true;
        public float Offset;

        /// <summary>Только у стрелок из Any State: можно войти в состояние, которое уже играет.</summary>
        public bool ToSelf;
    }

    /// <summary>Состояние: один клип или Blend Tree. Скрипты состояния лежат в записи узла ("behaviours").</summary>
    [Node("Состояние", Label = [nameof(Name)])]
    public sealed class State : GraphNode
    {
        [Input] public Flow In;
        [Output(Many = true)] public Flow Out;
        public string Name = "";
        public Motion[] Motions = [];
        [Choice("Line", "Cartesian", "Directional")] public string Tree = "Line";
        public string Blend = "";
        public string BlendY = "";
        public float Speed = 1;
        public string SpeedParameter = "";
    }

    /// <summary>Группа состояний (Sub-State Machine): вложенный граф. Default — с чего она начинается.</summary>
    [Node("Группа", Look = "group", Label = [nameof(Name)])]
    public sealed class Group : GraphNode
    {
        [Input] public Flow In;
        [Output(Many = true)] public Flow Out;
        public string Name = "";
        [HideInInspector] public string Default = "";
    }

    /// <summary>Вход уровня: стрелки из него — переходы при входе по условию.</summary>
    [Node("Entry")]
    public sealed class Entry : GraphNode
    {
        [Output(Many = true)] public Flow Out;
    }

    /// <summary>Any State слоя: переход из любого состояния.</summary>
    [Node("Any State")]
    public sealed class AnyState : GraphNode
    {
        [Output(Many = true)] public Flow Out;
    }

    /// <summary>Выход из группы: дальше — по стрелкам от самой группы.</summary>
    [Node("Exit")]
    public sealed class Exit : GraphNode
    {
        [Input] public Flow In;
    }

    /// <summary>Параметр: имя, тип (Float, Int, Bool, Trigger) и значение в начале.</summary>
    public struct Parameter
    {
        public string Name;
        [Choice("Float", "Int", "Bool", "Trigger")] public string Type;
        public float Default;
    }

    /// <summary>Условие перехода: параметр, как сравнивать, с чем.</summary>
    public struct Condition
    {
        public string Parameter;
        [Choice("If", "IfNot", "Greater", "Less", "Equals", "NotEqual")] public string Mode;
        public float Value;
    }

    /// <summary>Клип в состоянии: в Blend Tree — со своим порогом и местом на плоскости.</summary>
    public struct Motion
    {
        public AnimationClipLink Clip;
        public float Threshold;
        public float Speed;
        public float X;
        public float Y;
    }
}
