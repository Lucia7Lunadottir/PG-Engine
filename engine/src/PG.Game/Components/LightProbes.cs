using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент LightProbes в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu("render")]
public struct LightProbes
{
    [Choice("Baked", "Realtime")]
    [Tooltip("Realtime — живой свет: неподвижный мир по кластерам (без шума, сразу), возле движущихся предметов — лучами видеокарты. Baked — запечённый заранее")]
    public string Mode;

    [Default(20f, 6f, 20f)]
    public Vector3 Size;

    [Default(1f)]
    [Min(0.1f)]
    [Max(100f)]
    public float Step;

    [Default(256)]
    [Min(16f)]
    [Max(8192f)]
    [ShowIf("Mode", "Baked")]
    public int Rays;

    [Default(3)]
    [Min(1f)]
    [Max(8f)]
    [ShowIf("Mode", "Baked")]
    public int Bounces;

    [Header("Denoiser")]
    [Default(0.5f)]
    [Range(0f, 1f)]
    [Tooltip("Шумоподавитель: 0 — выключен, 1 — сильнее всего. Смешивает свет точки с соседями, которых она видит: сквозь стены не размывает")]
    public float DenoiseStrength;

    [Default(2)]
    [Min(0f)]
    [Max(4f)]
    [ShowIf("Mode", "Baked", "Realtime")]
    [Tooltip("Сколько раз сглаживать точки (у Plasma сглаживание идёт каждый кадр само)")]
    public int DenoisePasses;

    [InspectorButton("bake_light")]
    [ShowIf("Mode", "Baked")]
    public string Bake;

    [Default(64)]
    [Min(8f)]
    [Max(256f)]
    [ShowIf("Mode", "Realtime")]
    public int LiveRays;

    [Kind("hidden")]
    [Default(512)]
    [Min(64f)]
    [Max(8192f)]
    [ShowIf("Mode", "Realtime")]
    public int PointsPerFrame;

    [Kind("hidden")]
    [Min(0f)]
    [Max(60f)]
    [ShowIf("Mode", "Realtime")]
    public int Lag;

    [Default(true)]
    [ShowIf("Mode", "Realtime")]
    public bool MovingObjects;

    [Default(1f)]
    [Min(0f)]
    public float Power;

    [Kind("hidden")]
    public string Baked;

    [Kind("hidden")]
    public int BakedAt;
}
