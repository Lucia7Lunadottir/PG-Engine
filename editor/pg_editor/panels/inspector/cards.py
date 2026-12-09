"""Свои карточки у некоторых компонентов: остальные рисует обычная ComponentCard."""
from .rect_card import RectCard
from .terrain_card import TerrainCard

CARDS = {"RectTransform": RectCard, "Terrain": TerrainCard}
