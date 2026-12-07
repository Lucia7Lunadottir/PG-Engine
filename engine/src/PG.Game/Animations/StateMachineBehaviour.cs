using System.Numerics;
using System.Reflection;
using PG.Core;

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

    /// <summary>Поля, которые показывает редактор.</summary>
    public static IEnumerable<FieldInfo> FieldsOf(Type type) => type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
        .Where(f => !f.IsInitOnly && (f.IsPublic || f.GetCustomAttribute<SerializeFieldAttribute>() is not null) && f.GetCustomAttribute<HideInInspectorAttribute>() is null);

    /// <summary>Значения из файла контроллера.</summary>
    public void Fill(ComponentReader r)
    {
        foreach (var f in FieldsOf(GetType()))
        {
            object? value = f.GetValue(this) switch
            {
                float v => r.Float(f.Name, v),
                int v => (int)r.Float(f.Name, v),
                bool v => r.Bool(f.Name, r.Float(f.Name, v ? 1 : 0) > .5f),      // из Unity «да» приходит числом
                Vector3 v => r.Vector(f.Name, v),
                PrefabLink => new PrefabLink(r.Text(f.Name, "")),
                ObjectLink => new ObjectLink(r.Text(f.Name, "")),
                Enum v => Enum.TryParse(f.FieldType, r.Text(f.Name, ""), out var chosen) ? chosen : v,
                var v when f.FieldType == typeof(string) => r.Text(f.Name, v as string ?? ""),
                _ => null,
            };
            if (value is not null) f.SetValue(this, value);
        }
    }
}
