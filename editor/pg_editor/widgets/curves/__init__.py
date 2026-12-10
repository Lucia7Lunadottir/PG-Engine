"""Кривые клипа, как Graph Editor в Blender (docs/ANIMATION.md, «Кривые»).

space.py — где на экране какое время и значение; selection.py — какие ключи выделены; painter.py — рисование;
view.py — мышь и клавиши."""
from .space import CurveSpace, parts
from .view import CurveView

__all__ = ["CurveSpace", "CurveView", "parts"]
