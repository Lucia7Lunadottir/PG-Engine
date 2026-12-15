using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент Trees в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct Trees
{
    [Tooltip("Виды деревьев: модель или префаб (берётся его MeshRenderer). Кисть сажает их вперемешку по весу")]
    public KindsRow[] Kinds;

    [Kind("hidden")]
    public ModelLink Model;

    [Kind("hidden")]
    public MaterialAssetLink Material;

    [Kind("hidden")]
    public Dictionary<string, string> Materials;

    [Default(true)]
    public bool Shadows;

    [Default(true)]
    [Tooltip("Самые дальние — снимками модели (impostor): лес до горизонта дёшево. Запекается сам")]
    public bool Impostor;

    [Header("Planting")]
    [Default(0.8f)]
    [Min(0.01f)]
    [Max(100f)]
    public float MinScale;

    [Default(1.2f)]
    [Min(0.01f)]
    [Max(100f)]
    public float MaxScale;

    [Min(-10f)]
    [Max(10f)]
    public float Sink;

    [Header("Trunk")]
    [Default(true)]
    public bool Collider;

    [Default(0.25f)]
    [Min(0.02f)]
    [Max(50f)]
    [ShowIf("Collider", true)]
    public float TrunkRadius;

    [Default(3f)]
    [Min(0.1f)]
    [Max(200f)]
    [ShowIf("Collider", true)]
    public float TrunkHeight;

    [Kind("hidden")]
    public string Places;

    /// <summary>Строка списка Kinds: один вид дерева.</summary>
    public struct KindsRow
    {
        [Tooltip("Модель или префаб: у префаба берётся его MeshRenderer — модель и материалы")]
        public ModelOrPrefabLink Model;

        [Tooltip("Материал на всё дерево; пусто — как у модели или префаба")]
        public MaterialAssetLink Material;

        [Kind("materials")]
        [HideIf("Model", "")]
        [Tooltip("Материалы по частям модели (хвоя, ствол), как у MeshRenderer")]
        public Dictionary<string, string> Materials;

        [Default(1f)]
        [Min(0f)]
        [Max(100f)]
        [Tooltip("Как часто кисть сажает этот вид среди остальных")]
        public float Weight;
    }
}
