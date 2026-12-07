namespace PG;

/// <summary>Что за состояние играет.</summary>
public readonly struct AnimatorStateInfo(string name, float time, float length, bool loop)
{
    public string Name => name;

    /// <summary>Сколько раз проиграно: 0,5 — половина, 2,3 — третий круг.</summary>
    public float NormalizedTime => time;

    /// <summary>Длина в секундах.</summary>
    public float Length => length;

    public bool Loop => loop;

    public bool IsName(string state) => state == name;
}

/// <summary>
/// Скрипт состояния аниматора, как в Unity. Класс пишут в Scripts, вешают на состояние или группу в окне «Аниматор».
/// У каждого персонажа свой экземпляр. Поля видны справа: public или с пометкой [SerializeField].
/// </summary>
public abstract class StateMachineBehaviour
{
    /// <summary>В состояние начали входить.</summary>
    public virtual void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex) { }

    /// <summary>Каждый кадр, пока состояние играет.</summary>
    public virtual void OnStateUpdate(Animator animator, AnimatorStateInfo stateInfo, int layerIndex) { }

    /// <summary>Из состояния вышли.</summary>
    public virtual void OnStateExit(Animator animator, AnimatorStateInfo stateInfo, int layerIndex) { }

    /// <summary>Вошли в группу, на которой висит скрипт.</summary>
    public virtual void OnStateMachineEnter(Animator animator, int layerIndex) { }

    /// <summary>Вышли из группы.</summary>
    public virtual void OnStateMachineExit(Animator animator, int layerIndex) { }
}
