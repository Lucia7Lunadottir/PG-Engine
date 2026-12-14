namespace PG;

/// <summary>
/// Скрипт состояния аниматора: пока играет удар, герой только поворачивается.
/// Перенесено из World without Time, MovementEnableBehaviour.cs.
/// </summary>
public sealed class MovementEnableBehaviour : StateMachineBehaviour
{
    /// <summary>С этой доли клипа движение снова свободно. 1 — держать до конца состояния.</summary>
    [SerializeField] private float _releaseTime = 1f;

    public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex) => Hold(animator);

    public override void OnStateUpdate(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        if (stateInfo.NormalizedTime < _releaseTime) Hold(animator);
    }

    public override void OnStateMachineEnter(Animator animator, int layerIndex) => Hold(animator);

    private static void Hold(Animator animator)
    {
        if (animator.Object.Has<Movement>())
            animator.Object.Entity.GetComponent<Movement>().HoldCombatState();
    }
}
