"""Значки компонентов и объектов. Новый значок = строка в COMPONENTS."""
from .icons import picture

# компонент -> (значок, цвет темы); у объекта значок первого подходящего сверху
COMPONENTS = {
    "Camera": ("camera", "#5c9ded"), "VirtualCamera": ("camera", "#45b8ac"), "TargetGroup": ("crowd", "#45b8ac"), "CameraManager": ("camera", "#b07ee0"), "CameraPath": ("transform", "#45b8ac"), "ImpulseSource": ("sparkle", "#e8925a"), "Light": ("light", "#e0b030"), "Sky": ("sky", "#5c9ded"),
    "VolumetricFog": ("fog", "subtext"), "PostProcessing": ("sparkle", "#b07ee0"), "Terrain": ("terrain", "#5fb56a"), "ParticleSystem": ("sparkle", "#e8925a"), "VisualEffect": ("sparkle", "#b07ee0"), "LightProbes": ("light", "#f0c94a"), "ReflectionProbe": ("sparkle", "#9fd8f0"), "Decal": ("terrain", "#f0a35a"), "UiDocument": ("grid", "#b07ee0"), "NavMesh": ("grid", "#5cb0f0"), "NavAgent": ("hero", "#5cb0f0"), "NavObstacle": ("zone", "#5cb0f0"), "Grass": ("tree", "#8fc24f"), "Trees": ("tree", "#5fa36a"), "Scatter": ("tree", "#9a8f6a"), "TerrainSpline": ("terrain", "#c9a46a"), "Water": ("fog", "#4fb3d9"), "GroundTracks": ("terrain", "#c9b48a"),
    "LightZone": ("zone", "#e0b030"), "Crowd": ("crowd", "#e8925a"), "ThirdPersonMovement": ("hero", "#5fb56a"),
    **{component_name: ("hero", "#5fb56a") for component_name in ("FirstPersonMovement", "CharacterController", "GravityCharacter", "JumpController", "DashController", "FlyController", "MovementCameraFOV")},
    "Canvas": ("scene", "#8bd5ca"), "Button": ("select", "#f0b45a"), "Slider": ("scale", "#f0b45a"), "Toggle": ("select", "#f0b45a"), "InputField": ("key", "#f0b45a"), "Dropdown": ("list", "#f0b45a"), "ScrollRect": ("list", "#f0b45a"), "HorizontalLayoutGroup": ("align", "#8bd5ca"), "VerticalLayoutGroup": ("list", "#8bd5ca"), "GridLayoutGroup": ("grid", "#8bd5ca"), "Image": ("image", "#7fb0f0"), "Text": ("script", "#e6e0d0"), "RectTransform": ("transform", "#8bd5ca"), "AudioSource": ("audio", "#e8925a"), "MusicZone": ("audio", "#b08ae0"), "ReverbZone": ("audio", "#6fb0d8"), "Animator": ("animation", "#45b8ac"), "FootIK": ("animation", "#45b8ac"),
    "BlendShapes": ("hero", "#b07ee0"), "MeshRenderer": ("cube", "text"), "RigidBody": ("body", "#e5626e"), "Collider": ("collider", "#5fb56a"), "Door": ("collider", "#c9822f"), "Joint": ("body", "#c9822f"), "WheelCollider": ("collider", "#8fd18f"), "Ragdoll": ("body", "#d08fb8"), "Storyboard": ("camera", "#91d7e3"), "SpriteRenderer": ("image", "#f5a97f"), "Collider2D": ("collider", "#a6da95"), "Rigidbody2D": ("body", "#a6da95"), "SpriteAnimation": ("animation", "#f5a97f"), "Tilemap": ("tiles", "#f5a97f"), "PlatformerMovement2D": ("hero", "#8aadf4"), "TopDownMovement2D": ("hero", "#8aadf4"), "NavAgent2D": ("hero", "#ed8796"), "Light2D": ("light", "#eed49f"), "Bone2D": ("body", "#f5a97f"), "SpriteSkin": ("image", "#f5a97f"), "Edge": ("edge", "#cad3f5"),
    "Transform": ("transform", "text"), "ShadowProxy": ("tree", "subtext"), "VatAnimation": ("animation", "#45b8ac"), "Rig": ("hero", "#45b8ac"), "BoneAttach": ("hero", "#45b8ac"),
    "Material": ("material", "#b07ee0"), "Model": ("mesh", "#5c9ded"),
}
_MINOR = {"Transform", "Animator", "FootIK", "TwoBoneIK", "ChainIK", "AimIK", "SpringBone", "SpringCollider", "RigidBody", "Collider", "Rig", "BoneAttach", "BlendShapes", "ShadowProxy", "VatAnimation"}
_PLAIN = [name for name in COMPONENTS if name not in _MINOR]


def component_icon(name):
    """Свои компоненты из C# — значок скрипта."""
    return picture(*COMPONENTS.get(name, ("script", "#6cbf6c")))


def entity_icon(entity):
    if entity["folder"]:
        return picture("folder", "subtext")
    if "source" in entity:
        return picture("prefab", "#5c9ded")
    return component_icon(next((component_name for component_name in _PLAIN if component_name in entity["components"]), "MeshRenderer"))
