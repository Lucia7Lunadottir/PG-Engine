"""Компоненты Unity -> наши, по одному классу на вид. Новый вид = новый класс в PARTS; чего тут нет, переводчик называет потерянным."""
from abc import ABC, abstractmethod
import re

from PyQt6.QtGui import QColor

from .. import schema
from . import unity_fileids, unity_lods, unity_particles as particles
from .unity_yaml import link, number, vector

BUILT_IN = {"10202": "Cube", "10207": "Sphere", "10208": "Capsule", "10206": "Cylinder", "10209": "Plane", "10210": "Plane"}


def color(value, names="rgba"):
    """Цвет Unity {r, g, b, a} → «#rrggbb» (прозрачность отбрасывается, каналы — в пределах 0…1)."""
    r, g, b, _a = vector(value, names, 1.0)
    return QColor.fromRgbF(*(min(max(c, 0.0), 1.0) for c in (r, g, b))).name()


class Part(ABC):
    """Перевод одного вида компонента. ctx — Context из unity_scene: файлы, потерянное, соседние компоненты."""
    kinds = ()                  # виды записей Unity (20 — камера, 108 — свет…)
    scripts = ()                # или имена скриптов (MonoBehaviour)

    @abstractmethod
    def put(self, ctx, parts, data):
        """parts — наши компоненты объекта: дописать свои."""


class CameraPart(Part):
    """Camera (вид 20): угол обзора, ближняя и дальняя граница."""
    kinds = ("20",)

    def put(self, ctx, parts, data):
        parts["Camera"] = {"FieldOfView": number(data.get("field of view"), 60), "Near": number(data.get("near clip plane"), .3), "Far": number(data.get("far clip plane"), 1000)}


class LightPart(Part):
    """Light (вид 108): вид света, цвет, сила, дальность, угол прожектора, тени."""
    kinds = ("108",)
    TYPES = {"0": "Spot", "1": "Directional", "2": "Point"}

    def put(self, ctx, parts, data):
        kind = self.TYPES.get(str(data.get("m_Type")), "Point")
        shadows = (data.get("m_Shadows") or {}).get("m_Type", "0") if isinstance(data.get("m_Shadows"), dict) else "0"
        parts["Light"] = {"Type": kind, "Color": color(data.get("m_Color")), "Intensity": number(data.get("m_Intensity"), 1), "Range": number(data.get("m_Range"), 10),
                          "Angle": number(data.get("m_SpotAngle"), 30), "CastShadows": str(shadows) != "0",
                          # «Filter and Temperature» в Unity: цвет — фильтр поверх температуры
                          "Appearance": "Temperature" if number(data.get("m_UseColorTemperature")) > .5 else "Color",
                          "Temperature": number(data.get("m_ColorTemperature"), 6570)}


class AudioPart(Part):
    """AudioSource (вид 82): звук (файл переносится в проект), громкость, петля, 3D и кривая затухания."""
    kinds = ("82",)

    def put(self, ctx, parts, data):
        clip = ctx.bring(link(data.get("m_audioClip"))[1])
        curve = (data.get("panLevelCustomCurve") or {}).get("m_Curve") if isinstance(data.get("panLevelCustomCurve"), dict) else None
        blend = number(curve[0].get("value"), 0) if isinstance(curve, list) and curve and isinstance(curve[0], dict) else 0
        parts["AudioSource"] = {"Clip": clip, "Volume": number(data.get("m_Volume"), 1), "Pitch": number(data.get("m_Pitch"), 1), "Loop": number(data.get("Loop")) > .5,
                                "PlayOnStart": number(data.get("m_PlayOnAwake"), 1) > .5, "Spatial": blend > .5, "Group": "Music" if number(data.get("Loop")) > .5 and blend <= .5 else "Effects",
                                "MinDistance": number(data.get("MinDistance"), 1), "MaxDistance": number(data.get("MaxDistance"), 500)}


class ModelPart(Part):
    """Вставленная модель (FBX): у нас — MeshRenderer с моделью .glb."""
    kinds = ("model",)

    def put(self, ctx, parts, data):
        model = ctx.bring(data.get("guid", ""))
        if model:
            materials = {**ctx.materials.of_model(data.get("guid", "")), **self._parts(ctx, model, data.get("part_materials") or {})}
            parts["MeshRenderer"] = {"Model": model, "Color": "#ffffff", "Materials": materials}
        else:
            ctx.lose("FBX → .glb (нет Blender?)")


    @staticmethod
    def _parts(ctx, model, chosen):
        """Материалы частей по узлам модели: номер рисовальщика Unity → узел (unity_fileids). У своих уровней (_LOD0, _LOD1…)
        ключ — имя без уровня: движок так называет часть со всеми её уровнями. Пока — первый слот части."""
        try:
            nodes = unity_fileids.renderers(ctx.converter.project / model)
        except (OSError, ValueError, KeyError, IndexError):
            return {}
        result = {}
        for number, slots in chosen.items():
            node = nodes.get(int(number))
            if node and 0 in slots and (made := ctx.materials.make(link(slots[0])[1])):
                result[re.sub(r"[_ ]?LOD\d+$", "", node, flags=re.I)] = made
        return result


class MeshPart(Part):
    """MeshRenderer + MeshFilter: готовая форма Unity или модель целиком."""
    kinds = ("23",)

    def put(self, ctx, parts, data):
        mesh = ctx.sibling("33")
        file_id, guid = link((mesh or {}).get("m_Mesh"))
        if number(data.get("m_Enabled"), 1) < .5 or ctx.has_script("VolumetricFog"):
            return                              # выключенный рисовальщик; у объёма тумана куб — только его границы
        materials = data.get("m_Materials") if isinstance(data.get("m_Materials"), list) else []
        material = ctx.materials.make(link(materials[0])[1]) if materials else ""
        if guid == "0000000000000000e000000000000000" and file_id in BUILT_IN:
            parts["MeshRenderer"] = {"Mesh": BUILT_IN[file_id], "Material": material, "Color": "#ffffff", "CastShadows": number(data.get("m_CastShadows"), 1) > .5}
        elif guid and (model := ctx.bring(guid)):
            parts["MeshRenderer"] = {"Model": model, "Material": material, "Color": "#ffffff", "CastShadows": number(data.get("m_CastShadows"), 1) > .5}
        else:
            ctx.lose("MeshRenderer без своей формы")


class ParticlesPart(Part):
    """ParticleSystem (вид 198) вместе с его ParticleSystemRenderer (199) — particles.py; чего нет у нас — в «потерянное»."""
    kinds = ("198",)

    def put(self, ctx, parts, data):
        renderer = ctx.sibling("199") or {}
        values, _place = particles.convert(data, renderer, ctx.look.of(renderer), ctx.lost_names)       # частицы пишут потерянное в set
        parts["ParticleSystem"] = schema.fill(values, schema.COMPONENTS["ParticleSystem"])


class VolumePart(Part):
    """URP Volume: постобработка. Сами настройки лежат в профиле: переводятся позже, пока — что Volume есть."""
    scripts = ("Volume",)

    def put(self, ctx, parts, data):
        parts["PostProcessing"] = {}


class FogPart(Part):
    """Volumetric Fog 2 — наш VolumetricFog, лучи в нём включены."""
    scripts = ("VolumetricFog",)

    def put(self, ctx, parts, data):
        parts["VolumetricFog"] = {"Density": .02, "LightRays": True}


class VirtualCameraPart(Part):
    """CinemachineCamera (скрипт) → VirtualCamera: приоритет и объектив."""
    scripts = ("CinemachineCamera",)

    def put(self, ctx, parts, data):
        lens = data.get("Lens") if isinstance(data.get("Lens"), dict) else {}
        parts["VirtualCamera"] = {"Priority": number((data.get("Priority") or {}).get("m_Value") if isinstance(data.get("Priority"), dict) else data.get("Priority"), 10),
                                  "FieldOfView": number(lens.get("FieldOfView"), 60)}


# не нужны у нас вовсе: служебное Unity и URP
QUIET_KINDS = {"4", "224", "222", "33", "199", "81"}
QUIET_SCRIPTS = {"UniversalAdditionalLightData", "UniversalAdditionalCameraData", "HierarchyFolderTransform", "SeparatorNameChanger", "ProbeVolumePerSceneData",
                 "ProbeVolume", "EventSystem", "InputSystemUIInputModule", "StandaloneInputModule", "CinemachineBrain", "GraphicRaycaster",
                 "CanvasScaler"}             # CanvasScaler читает перевод Canvas

class ColliderPart(Part):
    """BoxCollider, SphereCollider, CapsuleCollider (её деревья WWT 10.12: капсула ствола) — наш Collider с Fit = Custom:
    центр и размер в метрах, как у Unity. Ось Z — наоборот, как у места объекта. Капсула у нас стоит вдоль Y: лежащая
    (вдоль X или Z) становится коробкой той же длины."""
    kinds = ("65", "135", "136")

    def put(self, ctx, parts, data):
        if number(data.get("m_Enabled"), 1) < .5 or "Collider" in parts:
            return
        cx, cy, cz = vector(data.get("m_Center"))
        radius = number(data.get("m_Radius"), .5)
        height = number(data.get("m_Height"), 1)
        axis = int(number(data.get("m_Direction"), 1))
        if "m_Size" in data:
            shape = "Box"
            size = list(vector(data.get("m_Size"), default=1.0))
        elif "m_Height" in data:
            size = [2 * radius, 2 * radius, 2 * radius]
            size[axis] = max(height, 2 * radius)
            shape = "Capsule" if axis == 1 else "Box"
        else:
            shape, size = "Sphere", [2 * radius] * 3
        parts["Collider"] = {**schema.defaults(schema.COMPONENTS["Collider"]), "Shape": shape, "Fit": "Custom", "Center": [cx, cy, -cz],
                             "Size": size, "IsTrigger": number(data.get("m_IsTrigger")) > .5}


class LodGroupPart(Part):
    """LODGroup: пороги уровней. Чья модель — станет ясно, когда будет всё дерево объектов (unity_scene.Converter._lods)."""
    kinds = ("205",)

    def put(self, ctx, parts, data):
        ctx.lod_groups.append((parts, unity_lods.from_lod_group(data)))


PARTS = [CameraPart(), LightPart(), AudioPart(), ModelPart(), MeshPart(), ParticlesPart(), VolumePart(), FogPart(), VirtualCameraPart(), ColliderPart(), LodGroupPart()]
