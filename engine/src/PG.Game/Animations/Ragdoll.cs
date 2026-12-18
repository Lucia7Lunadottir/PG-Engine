using PG.Core;

namespace PG;

/// <summary>
/// Тряпичная кукла: персонаж падает, как без сознания. Кости — по скелету: спина, шея, голова, руки, ноги, хвост
/// (у пони передние ноги — как руки). Из кода: <c>ref Ragdoll ragdoll</c>, затем <c>ragdoll.Active = true</c>;
/// <c>false</c> — встал там, где лежал, и снова слушается анимации.
/// </summary>
[AddComponentMenu("physics")]
[RequireComponent("Animator")]
public struct Ragdoll : IComponent
{
    /// <summary>Кукла сейчас: персонаж падает и лежит.</summary>
    public bool Active;

    /// <summary>Масса всего тела, кг.</summary>
    [Default(60f)]
    [Min(1f)]
    public float Mass;

    /// <summary>Толщина капсул костей: 1 — обычная, больше — для пухлых.</summary>
    [Default(1f)]
    [Min(0.2f)]
    [Max(3f)]
    public float Thickness;
}

/// <summary>Кукла среди компонентов движка: из сцены в объект.</summary>
public static class RagdollComponents
{
    public static void AddTo(GameCode code) =>
        code.Add(new GameComponent(nameof(Ragdoll), typeof(Ragdoll), (entity, values) =>
            entity.AddComponent(new Ragdoll
            {
                Active = values.Bool("Active", false),
                Mass = values.Float("Mass", 60),
                Thickness = values.Float("Thickness", 1),
            }), entity => entity.RemoveComponent<Ragdoll>()));
}
