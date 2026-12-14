"""Окошко «Добавить компонент» с поиском и группами."""
from PyQt6.QtCore import QEvent, QSize, Qt, pyqtSignal
from PyQt6.QtWidgets import QFrame, QLineEdit, QTreeWidget, QTreeWidgetItem, QVBoxLayout

from ...core import schema
from ...kit import tr
from ...widgets.component_icons import component_icon

NAME = Qt.ItemDataRole.UserRole
WORDS = Qt.ItemDataRole.UserRole + 1          # ещё по чему искать: категория, подписи на всех языках
GROUPS = {
    "render": ("MeshRenderer", "Camera", "VirtualCamera", "CameraManager", "CameraPath", "TargetGroup", "ImpulseSource", "Light", "LightProbes", "Sky", "VolumetricFog", "PostProcessing", "LightZone", "ShadowProxy", "Terrain", "Grass", "Trees", "Scatter", "TerrainSpline", "Water", "GroundTracks", "ParticleSystem", "VisualEffect"),
    "physics": ("RigidBody", "Collider", "Door", "Joint", "GroundSurface", "RunLimitZone"),
    "hero": ("ThirdPersonMovement", "FirstPersonMovement", "CharacterController", "GravityCharacter", "JumpController", "DashController", "FlyController", "MovementCameraFOV", "Animator", "FootIK", "TwoBoneIK", "ChainIK", "AimIK", "SpringBone", "SpringCollider", "BlendShapes", "BoneAttach", "NavAgent", "NavObstacle", "NavMesh"),
    "crowd": ("Crowd", "VatAnimation"),
    "audio": ("AudioSource", "MusicZone", "ReverbZone"),
    "timeline": ("Director",),
    "turns": ("TurnManager", "TurnUnit", "GridMap", "GridBlocker", "GridCost"),
    "interface": ("UiDocument", "Canvas", "CanvasGroup", "Image", "Text", "Button", "TabBar", "Slider", "Toggle", "InputField", "Dropdown", "ScrollRect", "Mask", "HorizontalLayoutGroup", "VerticalLayoutGroup", "GridLayoutGroup", "ContentSizeFitter", "LayoutElement", "Shadow", "Outline", "RectTransform", "LocalizeText", "LocalizeImage", "LanguageList", "LanguageOnly"),
}


def group_of(name):
    if schema.is_project_component(name):
        return "scripts"
    return next((g for g, names in GROUPS.items() if name in names), "other")


class AddComponentPopup(QFrame):
    chosen = pyqtSignal(str)

    present = pyqtSignal(str)           # выбрали то, что уже есть: показать его

    def __init__(self, parent, names, owned=()):
        super().__init__(parent, Qt.WindowType.Popup)
        self.setObjectName("popup")
        self.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        self.search = QLineEdit()
        self.tree = QTreeWidget()
        self.search.setPlaceholderText(str(tr("hierarchy.search")))
        self.search.textChanged.connect(self._filter)
        self.search.installEventFilter(self)
        self.tree.setHeaderHidden(True)
        self.tree.setIconSize(QSize(18, 18))
        self.tree.itemActivated.connect(self._pick)
        self.tree.itemClicked.connect(self._clicked)
        self.owned = set(owned)
        self._fill(names)
        column = QVBoxLayout(self)
        column.setContentsMargins(8, 8, 8, 8)
        column.addWidget(self.search)
        column.addWidget(self.tree)
        self.resize(300, 380)
        self.search.setFocus()

    def _fill(self, names):
        for group in ("scripts", *GROUPS, "other"):
            inside = [n for n in names if group_of(n) == group]
            if inside:
                top = QTreeWidgetItem(self.tree, [str(tr(f"component.group_{group}"))])
                top.setFlags(Qt.ItemFlag.ItemIsEnabled)
                for name in sorted(inside):
                    item = QTreeWidgetItem(top, [f"{schema.label(name)}   ✓ {tr('component.owned')}" if name in self.owned else schema.label(name)])
                    item.setIcon(0, component_icon(name))
                    item.setData(0, NAME, name)

    def leaves(self):
        """Компоненты, которые сейчас видно."""
        for i in range(self.tree.topLevelItemCount()):
            top = self.tree.topLevelItem(i)
            yield from (top.child(k) for k in range(top.childCount()) if not top.child(k).isHidden())

    def _filter(self, text):
        text = text.strip().casefold()
        for i in range(self.tree.topLevelItemCount()):
            top = self.tree.topLevelItem(i)
            shown = 0
            for k in range(top.childCount()):
                leaf = top.child(k)
                fits = text in f"{leaf.text(0)} {leaf.data(0, NAME)} {leaf.data(0, WORDS) or ''}".casefold()
                top.child(k).setHidden(not fits)
                shown += fits
            top.setHidden(not shown)
            top.setExpanded(bool(text))
        if text and (first := next(self.leaves(), None)):
            self.tree.setCurrentItem(first)

    def eventFilter(self, watched, event):
        """Набирая текст, можно сразу ходить стрелками и жать Enter."""
        if event.type() == QEvent.Type.KeyPress:
            if event.key() in (Qt.Key.Key_Return, Qt.Key.Key_Enter):
                self._pick(self.tree.currentItem())
                return True
            if event.key() in (Qt.Key.Key_Down, Qt.Key.Key_Up):
                self.tree.keyPressEvent(event)
                return True
        return super().eventFilter(watched, event)

    def _clicked(self, item):
        if item.data(0, NAME):
            self._pick(item)
        else:
            item.setExpanded(not item.isExpanded())

    def _pick(self, item, _column=0):
        if item and (name := item.data(0, NAME)):
            self.close()
            (self.present if name in self.owned else self.chosen).emit(name)
