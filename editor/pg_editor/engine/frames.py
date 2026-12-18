"""Картинка движка без лишних копий: QImage смотрит прямо в общую память."""
import ctypes
import mmap

from PyQt6 import sip
from PyQt6.QtGui import QImage


class FrameImage(QImage):
    """Помнит память, на которую смотрит: пока жива картинка, жива и она."""
    memory = None


class FrameReader:
    def __init__(self, path):
        self.path = path
        self.memory = None
        self.address = 0

    def read(self, width, height, offset):
        """None, если кадра в памяти нет."""
        end = offset + width * height * 4
        if self.memory is None or len(self.memory) < end:
            try:
                with open(self.path, "r+b") as file:
                    memory = mmap.mmap(file.fileno(), 0)
            except (OSError, ValueError):
                return None
            if len(memory) < end:
                return None
            self.memory = memory
            self.address = ctypes.addressof(ctypes.c_char.from_buffer(memory))
        image = FrameImage(sip.voidptr(self.address + offset), width, height, width * 4, QImage.Format.Format_RGBX8888)
        image.memory = self.memory
        return image
