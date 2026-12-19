namespace PG;

/// <summary>
/// «Поведение» — машина состояний для ИИ (файл .pgbehavior, вкладка «Граф»). Состояние говорит, что делать
/// (бродить, идти за целью, убегать…), переходы между состояниями — когда сменить дело (увидела героиню, прошло время…).
/// Играет компонент <see cref="Behaviour"/>: у каждого объекта своё текущее состояние. Справка — docs/AI.md.
/// </summary>
[GraphKind("Поведение", File = "pgbehavior")]
public sealed class BehaviourGraph : NodeGraph
{
    [Node("Группа", Look = "group", Label = [nameof(Name)], Tip = "Вложенный граф: двойной щелчок — открыть, G — собрать выделенное")]
    public sealed class Group : GraphNode
    {
        public string Name = "";
    }

    [Node("Начало", Tip = "С какого состояния начать")]
    public sealed class Start : GraphNode
    {
        [Output] public Flow Next;
    }

    [Node("Состояние", Tip = "Что делать, пока не сработал переход")]
    public sealed class State : GraphNode
    {
        [Input] public Flow In;

        /// <summary>Переходы из состояния. Проверяются сверху вниз (по месту на поле): первый сработавший уводит.</summary>
        [Output(Many = true)] public Flow Exits;

        /// <summary>Имя состояния: его видит код (<c>behaviour.State</c>) и заголовок на поле.</summary>
        public string Name = "";

        /// <summary>Что делать.</summary>
        public BehaviourAction Do;

        /// <summary>Скорость в этом состоянии, м/с. 0 — скорость из NavAgent.</summary>
        [Min(0f)]
        [Max(100f)]
        public float Speed;

        /// <summary>Бродить — в каком радиусе от дома; убегать — на сколько метров.</summary>
        [Min(0f)]
        [Max(1000f)]
        public float Radius = 6;

        /// <summary>Параметр аниматора, который поставить при входе (например, Talking). Пусто — не трогать.</summary>
        public string Parameter = "";

        /// <summary>Какое значение поставить параметру.</summary>
        public float Value = 1;

        /// <summary>Метод скриптов объекта, который позвать при входе: <c>public void Name(ObjectLink self)</c>. Пусто — никакой.</summary>
        public string OnEnter = "";

        /// <summary>Метод скриптов объекта, который позвать при выходе.</summary>
        public string OnExit = "";
    }

    [Node("Переход", Tip = "Когда перейти в другое состояние", Label = [nameof(Not), nameof(When), nameof(Event)])]
    public sealed class Transition : GraphNode
    {
        [Input] public Flow From;
        [Output] public Flow To;

        /// <summary>Условие.</summary>
        public BehaviourCondition When;

        /// <summary>Наоборот: «не видит», «далеко», «ещё не дошёл».</summary>
        public bool Not;

        /// <summary>Для «Цель близко»: ближе скольких метров.</summary>
        [Min(0f)]
        [Max(1000f)]
        public float Distance = 3;

        /// <summary>Для «Прошло время»: сколько секунд в состоянии.</summary>
        [Min(0f)]
        [Max(100000f)]
        public float Seconds = 3;

        /// <summary>Для «Событие»: его имя (<c>behaviour.Send("Позвали")</c> или узел «Send Behaviour Event» в «Логике»).</summary>
        public string Event = "";
    }
}

/// <summary>Что делает состояние «Поведения».</summary>
public enum BehaviourAction
{
    /// <summary>Стоять на месте.</summary>
    Stand,

    /// <summary>Бродить вокруг дома (места, где объект стоял при запуске), с передышками.</summary>
    Wander,

    /// <summary>Идти за целью.</summary>
    Follow,

    /// <summary>Убегать от цели.</summary>
    Flee,

    /// <summary>Вернуться домой.</summary>
    GoHome,

    /// <summary>Стоять и смотреть на цель.</summary>
    LookAt,

    /// <summary>Заговорить: начать диалог из компонента Talk этого объекта и смотреть на цель.</summary>
    Talk,
}

/// <summary>Когда срабатывает переход «Поведения».</summary>
public enum BehaviourCondition
{
    /// <summary>Сразу.</summary>
    Always,

    /// <summary>В состоянии прошло Seconds секунд.</summary>
    AfterSeconds,

    /// <summary>Видит цель: она в поле зрения, не дальше Sight Range и не за стеной.</summary>
    SeesTarget,

    /// <summary>Цель ближе Distance метров.</summary>
    TargetNear,

    /// <summary>Дошёл, куда шёл.</summary>
    Arrived,

    /// <summary>Пришло событие с именем Event.</summary>
    Event,

    /// <summary>Идёт разговор с этим объектом (Not — разговор кончился или не начинался).</summary>
    Talking,
}
