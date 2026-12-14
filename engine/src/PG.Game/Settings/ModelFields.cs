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

    [Default(3)]
    [Min(0f)]
    [Max(5f)]
    public int LodLevels;

    [Default(0.5f)]
    [Min(0.1f)]
    [Max(0.9f)]
    public float LodQuality;

    [Choice("Auto", "Screen")]
    [Tooltip("Auto — уровни по числу треугольников. Screen — как LOD Group в Unity: пороги доли высоты экрана")]
    public string LodMode;

    [Default(25f)]
    [Min(0f)]
    [Max(100f)]
    [ShowIf("LodMode", "Screen")]
    [Tooltip("LOD0 — пока модель выше этой доли экрана, %")]
    public float Lod0;

    [Default(12.5f)]
    [Min(0f)]
    [Max(100f)]
    [ShowIf("LodMode", "Screen")]
    public float Lod1;

    [Default(1f)]
    [Min(0f)]
    [Max(100f)]
    [ShowIf("LodMode", "Screen")]
    [Tooltip("ниже последнего порога модель не рисуется (Culled); 0 — порога нет")]
    public float Lod2;

    [Min(0f)]
    [Max(100f)]
    [ShowIf("LodMode", "Screen")]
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
