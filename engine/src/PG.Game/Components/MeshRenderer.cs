using System.Numerics;

namespace PG.Components;

/// <summary>
/// Компонент MeshRenderer в «Свойствах»: поля, их значения по умолчанию и когда они видны.
/// Движок читает этот компонент из сцены по именам полей (своей struct с [AddComponentMenu] у него пока нет).
/// </summary>
[AddComponentMenu]
public struct MeshRenderer
{
    [Choice("Cube", "Sphere", "Capsule", "Cylinder", "Cone", "Torus", "Plane", "Water", "Pony", "Tree")]
    [ShowIf("Model", "")]
    public string Mesh;

    [Asset("glb", "gltf")]
    public string Model;

    [Asset("pgmat")]
    [ShowIf("Model", "")]
    [KeepShown]
    public string Material;

    [Kind("materials")]
    [HideIf("Model", "")]
    public Dictionary<string, string> Materials;

    [Default("#b48ce8")]
    [ShowIf("Material", "")]
    [ShowIf("Model", "")]
    public Color Color;

    [Min(0f)]
    [Max(1f)]
    [ShowIf("Material", "")]
    [ShowIf("Model", "")]
    public float Metallic;

    [Default(0.6f)]
    [Min(0f)]
    [Max(1f)]
    [ShowIf("Material", "")]
    [ShowIf("Model", "")]
    public float Roughness;

    [Default(true)]
    public bool CastShadows;

    [HideIf("Model", "")]
    [Tooltip("вдали рисовать снимком модели, как в лесу: для деревьев, скал, домов; переход к модели — плавный")]
    public bool Impostor;
}
