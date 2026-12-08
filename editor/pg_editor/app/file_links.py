"""Связывает новые и переименованные файлы с остальным редактором."""
from PyQt6.QtCore import QObject


class FileLinks(QObject):
    def __init__(self, window):
        super().__init__(window)
        window.files.material_requested.connect(window.assets.new_material)
        window.files.data_requested.connect(window.assets.new_data)
        window.assets.made.connect(window.files.rename)         # новый файл сразу ждёт имени
        window.shaders.made.connect(window.files.rename)
        window.renames.moved_file.connect(window.shaders.renamed)
