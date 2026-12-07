"""Все инструменты окна сцены. Новый инструмент = класс + место в этом списке."""
from .ground import BrushTool, MeasureTool, ZoneTool
from .handles import MoveTool, RotateTool, ScaleTool
from .select import SelectTool

TOOLS = (SelectTool, MoveTool, RotateTool, ScaleTool, ZoneTool, BrushTool, MeasureTool)
