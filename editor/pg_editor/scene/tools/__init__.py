"""Все инструменты окна сцены. Новый инструмент = класс + место в этом списке."""
from .ground import BrushTool, MeasureTool, ZoneTool
from .handles import RotateTool
from .move_tool import MoveTool
from .scale_tool import ScaleTool
from .select import SelectTool
from .terrain import TerrainTool
from .tiles import TileTool
from .trees import TreeTool

TOOLS = (SelectTool, MoveTool, RotateTool, ScaleTool, ZoneTool, BrushTool, TerrainTool, TreeTool, TileTool, MeasureTool)
