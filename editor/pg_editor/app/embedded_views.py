"""Ещё один вид встроенного окна на C# — на чужой странице: «Управление» в «Настройках». Показывает то же, что вкладка
(что выбрано, помнит связка окна), и закрывается вместе со страницей."""
from PyQt6 import sip


class EmbeddedViews:
    def __init__(self, windows):
        """windows — ExtensionWindows: он делает виды и говорит с процессом окон."""
        self.windows = windows
        self.names = {}                     # вид -> имя окна

    def add(self, name, place):
        """Поставить ещё один вид окна name на место place (place.take(вид)). Возвращает имя вида."""
        windows = self.windows
        windows.number += 1
        view = f"builtin:{name}#{windows.number}"
        place.take(windows.new_view(view, name))
        self.names[view] = name
        place.destroyed.connect(lambda: sip.isdeleted(windows) or self._forget(view))     # редактор закрывают целиком — говорить уже некому
        windows.said.emit({"type": "open", "name": name, "view": view})
        windows.views[view].start()
        return view

    def _forget(self, view):
        """Страницу закрыли: вид больше не нужен."""
        if self.names.pop(view, None) is not None:
            self.windows.views.pop(view, None)
            self.windows.said.emit({"type": "close", "view": view})
