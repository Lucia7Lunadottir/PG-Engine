"""Свои карточки у некоторых компонентов: остальные рисует обычная ComponentCard."""
from .material_shader import MaterialShaderCard
from .rect_card import RectCard
from .rig_card import RigCard
from .terrain_card import TerrainCard

CARDS = {"RectTransform": RectCard, "Terrain": TerrainCard, "Material": MaterialShaderCard, "Rig": RigCard}
