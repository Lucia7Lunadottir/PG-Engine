using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Rig в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu]
public struct Rig
{
    [Choice("Auto", "Pony", "Humanoid", "Quadruped", "Bird", "Generic")]
    [Tooltip("Auto — движок угадывает по костям, как Avatar при импорте")]
    public string Type;

    [Default(true)]
    [Tooltip("Ставить ноги на землю и ступеньки самим: какие — по типу скелета (у пони четыре, у человека две)")]
    public bool FootIK;

    [Default(0.4f)]
    [Min(0.01f)]
    [Max(2f)]
    [ShowIf("FootIK", true)]
    public float Reach;

    [InspectorButton("rig_setup")]
    [Tooltip("Цепочки костей — в настройках модели: по ним анимация любого другого скелета играет на этом сама")]
    public string Setup;
}
