using System.Numerics;

namespace PG.Settings;

/// <summary>
/// Настройки модели (паспорт .meta, «import») в «Свойствах»: размер, LOD, кости.
/// </summary>
[SettingsPage("model")]
public struct ModelFields
{
    [Default(1f)]
    [Min(0.0001f)]
    [Max(10000f)]
    public float Scale;

    public Vector3 Rotation;

    [Choice("None", "Box", "Sphere", "Capsule", "Cylinder", "Mesh")]
    public string Collider;

    [Header("LOD")]
    [Tooltip("Уровни подробности, как LOD Group в Unity: уровень рисуется, пока модель занимает на экране не меньше Screen % высоты. Triangles — сколько треугольников от полной модели (у первого всегда полная; свои сетки _LOD1, _LOD2 в модели берутся вместо упрощения). До четырёх уровней")]
    public LodsRow[] Lods;

    [Default(true)]
    [Tooltip("Ниже последнего уровня — импостор: снимки модели со всех сторон на одном квадрате. Выключено — последний уровень")]
    public bool Impostor;

    [Min(0f)]
    [Max(100f)]
    [Tooltip("Ниже этой доли экрана, %, модель не рисуется вовсе (Culled); 0 — рисуется всегда")]
    public float Cull;

    /// <summary>Строка списка Lods: один уровень подробности.</summary>
    public struct LodsRow
    {
        [Default(25f)]
        [Min(0f)]
        [Max(100f)]
        [Tooltip("Уровень рисуется, пока модель занимает на экране не меньше этой доли высоты, %")]
        public float Screen;

        [Default(50f)]
        [Min(1f)]
        [Max(100f)]
        [Tooltip("Сколько треугольников от полной модели, %")]
        public float Triangles;

        [Kind("parts")]
        [Tooltip("Какие детали модели рисуются на этом уровне, как Renderers у LOD Group в Unity. Ничего не отмечено — по именам: деталь «…_LOD2» — на уровне 2, деталь без _LOD — на всех")]
        public string Parts;
    }

    // до 17.12: прежние настройки LOD; переводятся в Lods (editor/pg_editor/core/assets/model_import.py, lods_from_old)
    [Kind("hidden")]
    public int LodLevels;

    [Kind("hidden")]
    public float LodQuality;

    [Kind("hidden")]
    public string LodMode;

    [Kind("hidden")]
    public float Lod0;

    [Kind("hidden")]
    public float Lod1;

    [Kind("hidden")]
    public float Lod2;

    [Kind("hidden")]
    public float Lod3;

    [Header("Skeleton")]
    [Kind("bones")]
    public string Spine;

    [Kind("bones")]
    public string Neck;

    [Kind("bones")]
    public string Head;

    [Kind("bones")]
    public string Jaw;

    [Kind("bones")]
    public string Tail;

    [Kind("bones")]
    public string Horn;

    [Kind("bones")]
    public string LeftEar;

    [Kind("bones")]
    public string RightEar;

    [Kind("bones")]
    public string LeftEye;

    [Kind("bones")]
    public string RightEye;

    [Kind("bones")]
    public string LeftArm;

    [Kind("bones")]
    public string RightArm;

    [Kind("bones")]
    public string LeftLeg;

    [Kind("bones")]
    public string RightLeg;

    [Kind("bones")]
    public string LeftWing;

    [Kind("bones")]
    public string RightWing;
}
