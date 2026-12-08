"""Значки компонентов и объектов. Новый значок = строка в COMPONENTS."""
from .icons import picture

# компонент -> (значок, цвет темы); у объекта значок первого подходящего сверху
COMPONENTS = {
    "Camera": ("camera", "#5c9ded"), "VirtualCamera": ("camera", "#45b8ac"), "TargetGroup": ("crowd", "#45b8ac"), "CameraManager": ("camera", "#b07ee0"), "CameraPath": ("transform", "#45b8ac"), "ImpulseSource": ("sparkle", "#e8925a"), "Light": ("light", "#e0b030"), "Sky": ("sky", "#5c9ded"),
    "VolumetricFog": ("fog", "subtext"), "PostProcessing": ("sparkle", "#b07ee0"), "Terrain": ("terrain", "#5fb56a"), "ParticleSystem": ("sparkle", "#e8925a"), "LightProbes": ("light", "#f0c94a"), "UiDocument": ("grid", "#b07ee0"), "Grass": ("tree", "#8fc24f"),
    "LightZone": ("zone", "#e0b030"), "Crowd": ("crowd", "#e8925a"), "ThirdPersonMovement": ("hero", "#5fb56a"),
    **{n: ("hero", "#5fb56a") for n in ("FirstPersonMovement", "CharacterController", "GravityCharacter", "JumpController", "DashController", "MovementCameraFOV")},
    "AudioSource": ("audio", "#e8925a"), "MusicZone": ("audio", "#b08ae0"), "ReverbZone": ("audio", "#6fb0d8"), "Animator": ("animation", "#45b8ac"), "FootIK": ("animation", "#45b8ac"),
    "BlendShapes": ("hero", "#b07ee0"), "MeshRenderer": ("cube", "text"), "RigidBody": ("body", "#e5626e"), "Collider": ("collider", "#5fb56a"), "Door": ("collider", "#c9822f"), "Joint": ("body", "#c9822f"),
    "Transform": ("transform", "text"), "ShadowProxy": ("tree", "subtext"), "VatAnimation": ("animation", "#45b8ac"), "Rig": ("hero", "#45b8ac"),
    "Material": ("material", "#b07ee0"), "Model": ("mesh", "#5c9ded"),
}
_MINOR = {"Transform", "Animator", "FootIK", "RigidBody", "Collider", "Rig", "BlendShapes", "ShadowProxy", "VatAnimation"}
_PLAIN = [name for name in COMPONENTS if name not in _MINOR]


def component_icon(name):
    """Свои компоненты из C# — значок скрипта."""
    return picture(*COMPONENTS.get(name, ("script", "#6cbf6c")))


def entity_icon(entity):
    if entity["folder"]:
        return picture("folder", "subtext")
    if "source" in entity:
        return picture("prefab", "#5c9ded")
    return component_icon(next((n for n in _PLAIN if n in entity["components"]), "MeshRenderer"))
