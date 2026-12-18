"""Встроенные компоненты на C# (её решение 14.12): поля «Свойств» — struct с [AddComponentMenu] и атрибутами.
Описание для редактора пишет сборка движка (data/generated/components.json); прежний components.json убран."""
import json
import subprocess
from pathlib import Path

from pg_editor.core import schema
from test_engine import built

ROOT = Path(__file__).resolve().parents[2]
HOST = ROOT / "engine/src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll"
CATALOG = ROOT / "editor/pg_editor/data/generated/components.json"


def field(component, name):
    """Поле компонента из описания редактора."""
    return next(component_field for component_field in schema.COMPONENTS[component] if component_field.name == name)


@built
def test_catalog_matches_the_engine(tmp_path):
    """Описание в репозитории = то, что пишет движок. Поменяла struct и не пересобрала — тест скажет."""
    fresh = tmp_path / "components.json"
    done = subprocess.run(["dotnet", str(HOST), "--components", str(fresh)], capture_output=True, text=True, timeout=120)
    assert done.returncode == 0, done.stderr
    assert json.loads(fresh.read_text()) == json.loads(CATALOG.read_text()), \
        "компоненты в engine/src поменялись: пересобери движок (engine/build.sh)"


def test_engine_struct_attributes_become_fields():
    """AudioSource — struct движка: [Default], [Min]/[Max], [Header], [ShowIf], [Kind] дают те же поля, что раньше."""
    volume = field("AudioSource", "Volume")
    assert (volume.kind, volume.default, volume.min, volume.max, volume.slider) == ("float", 1, 0, 1, False)
    assert field("AudioSource", "Space").kind == "header"
    assert field("AudioSource", "MinDistance").when == {"Spatial": [True]}
    assert field("AudioSource", "Rolloff").options == ["Smooth", "Linear", "Realistic"]       # имена enum AudioRolloff
    assert field("AudioSource", "Clip").kind == "sound"


def test_description_structs_keep_special_fields():
    """Компоненты, которые движок читает по именам (PG.Game/Components): ползунок, кнопка, список, кривая — как были."""
    temperature = field("Light", "Temperature")
    assert temperature.slider and temperature.ramp == "kelvin" and temperature.default == 6570
    bake = field("LightProbes", "Bake")
    assert (bake.kind, bake.do, bake.when) == ("button", "bake_light", {"Mode": ["Baked"]})
    rules = field("Terrain", "Rules")
    assert rules.kind == "list" and [component_field.name for component_field in rules.item][:2] == ["Layer", "MinHeight"]
    assert field("ParticleSystem", "SizeOverLife").default == [[0, 1], [1, 0.25]]
    assert field("MeshRenderer", "Material").keep and field("MeshRenderer", "Materials").unless == {"Model": [""]}
    assert field("Animator", "Movement Clips").when == {"Controller": [""]}


def test_list_of_names_has_its_rows():
    """TurnManager.Teams — string[] в движке: строки с полем Value, по умолчанию Player и Enemy."""
    teams = field("TurnManager", "Teams")
    assert teams.default == [{"Value": "Player"}, {"Value": "Enemy"}]
    assert [(component_field.name, component_field.kind, component_field.default) for component_field in teams.item] == [("Value", "str", "Player")]


def test_every_component_has_a_transform_and_known_kinds():
    """Все прежние компоненты на месте, у каждого поля — вид, который «Свойства» умеют показать."""
    from pg_editor.widgets.fields import EDITORS
    assert len(schema.COMPONENTS) >= 88 and "Transform" in schema.COMPONENTS
    shown = set(EDITORS) | set(schema.STATELESS) | {"hidden"}
    unknown = {(key, field_info.name, field_info.kind) for key, fields in schema.COMPONENTS.items() for field_info in fields if field_info.kind not in shown}
    assert not unknown, unknown


def test_rebuilt_engine_shows_new_field_without_restart(monkeypatch):
    """Дописала поле в struct, редактор сам пересобрал движок — поле сразу в «Свойствах»; компонент проекта не пропал."""
    real = schema._load
    schema.set_project_components({"Bonus": {"Amount": {"kind": "int", "default": 2}}})
    grown = json.loads(CATALOG.read_text())
    grown["DashController"]["OnlyOnGround"] = {"kind": "bool", "default": False}
    monkeypatch.setattr(schema, "_load", lambda name: grown if name == "generated/components.json" else real(name))
    try:
        schema.reload_builtin()
        assert "OnlyOnGround" in [component_field.name for component_field in schema.COMPONENTS["DashController"]]
        assert schema.is_project_component("Bonus") and not schema.is_project_component("DashController")
    finally:
        monkeypatch.setattr(schema, "_load", real)
        schema.reload_builtin()
        schema.set_project_components({})
    assert "OnlyOnGround" not in [component_field.name for component_field in schema.COMPONENTS["DashController"]]


@built
def test_menu_groups_come_from_the_attribute(tmp_path):
    """Группа в «Добавить компонент» — [AddComponentMenu("audio")] у struct; описание в репозитории = то, что пишет движок."""
    from pg_editor.widgets.add_component import group_of
    fresh = tmp_path / "groups.json"
    done = subprocess.run(["dotnet", str(HOST), "--groups", str(fresh)], capture_output=True, text=True, timeout=120)
    assert done.returncode == 0, done.stderr
    assert json.loads(fresh.read_text()) == schema.COMPONENT_GROUPS, "группы в struct поменялись: пересобери движок (engine/build.sh)"
    assert (group_of("AudioSource"), group_of("Light"), group_of("TurnUnit"), group_of("Rig")) == ("audio", "render", "turns", "other")


@built
def test_settings_pages_come_from_csharp(tmp_path):
    """Материал, модель, настройки проекта — struct с [SettingsPage] (её 14.12: всё на C#); описание = то, что пишет движок."""
    fresh = tmp_path / "settings.json"
    done = subprocess.run(["dotnet", str(HOST), "--settings", str(fresh)], capture_output=True, text=True, timeout=120)
    assert done.returncode == 0, done.stderr
    assert json.loads(fresh.read_text()) == schema.PAGES, "страницы настроек поменялись: пересобери движок (engine/build.sh)"
    assert {component_field.name for component_field in schema.MATERIAL} >= {"Shader", "Color", "Texture", "Metallic", "Roughness"}
    assert next(component_field for component_field in schema.MODEL if component_field.name == "Spine").kind == "bones"
    assert set(schema.SETTINGS) == {"Game", "Splash", "Quality", "Input"}
    fur = next(component_field for component_field in schema.MATERIAL if component_field.name == "Fur")
    assert fur.kind == "header" and fur.when == {"Shader": [""], "Style": ["Fur"]}


@built
def test_needs_and_meshes_come_from_the_engine(tmp_path):
    """[RequireComponent] у struct — что добавляется вместе с компонентом; готовые формы и размеры — из Primitives.cs."""
    for flag, known in (("--needs", schema.COMPONENT_NEEDS), ("--meshes", {key: list(value) for key, value in schema.MESHES.items()})):
        fresh = tmp_path / "out.json"
        done = subprocess.run(["dotnet", str(HOST), flag, str(fresh)], capture_output=True, text=True, timeout=120)
        assert done.returncode == 0, done.stderr
        assert json.loads(fresh.read_text()) == known, f"{flag}: пересобери движок (engine/build.sh)"
    assert "CharacterController" in schema.COMPONENT_NEEDS["ThirdPersonMovement"]
    assert schema.MESHES["Plane"] == (10, 0.01, 10)


@built
def test_presets_come_from_csharp(tmp_path):
    """Готовые наборы («Закат», «Огонь») — поля [ComponentPreset] в PG.Game/Components/Presets; описание = то, что пишет движок."""
    fresh = tmp_path / "presets.json"
    done = subprocess.run(["dotnet", str(HOST), "--presets", str(fresh)], capture_output=True, text=True, timeout=120)
    assert done.returncode == 0, done.stderr
    assert json.loads(fresh.read_text()) == schema.COMPONENT_PRESETS, "наборы поменялись: пересобери движок (engine/build.sh)"
    assert list(schema.COMPONENT_PRESETS["Sky"]) == ["day", "sunset", "night", "magic"]
    assert schema.COMPONENT_PRESETS["ParticleSystem"]["fire"]["SizeOverLife"][0] == [0, 0.5]


@built
def test_input_controls_come_from_csharp(tmp_path):
    """Кнопки и оси устройств для «Управления» — список InputControls.cs; описание = то, что пишет движок."""
    from pg_editor.core.input import input_controls
    fresh = tmp_path / "controls.json"
    done = subprocess.run(["dotnet", str(HOST), "--controls", str(fresh)], capture_output=True, text=True, timeout=120)
    assert done.returncode == 0, done.stderr
    assert json.loads(fresh.read_text()) == input_controls.DATA, "список кнопок поменялся: пересобери движок (engine/build.sh)"
    assert [device["name"] for device in input_controls.DATA["devices"]] == ["keyboard", "mouse", "gamepad", "joystick", "touch"]


def test_rebuilt_engine_shows_new_material_field_without_restart(monkeypatch):
    """Дописала поле в MaterialFields.cs, редактор пересобрал движок — поле материала сразу в «Свойствах», без перезапуска."""
    real = schema._load
    grown = json.loads((ROOT / "editor/pg_editor/data/generated/settings.json").read_text())
    grown["material"]["Sparkle"] = {"kind": "float", "default": 0}
    monkeypatch.setattr(schema, "_load", lambda name: grown if name == "generated/settings.json" else real(name))
    held = schema.MATERIAL                                   # так его держат другие модули
    try:
        schema.reload_builtin()
        assert "Sparkle" in [component_field.name for component_field in held]
    finally:
        monkeypatch.setattr(schema, "_load", real)
        schema.reload_builtin()
    assert "Sparkle" not in [component_field.name for component_field in held]
