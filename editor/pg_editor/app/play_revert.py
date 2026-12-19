"""После «Играть» сцена — как до неё (её 19.12: связи «сохранили свои значения при выходе из PlayMode»).

Во время игры «Свойства» правят ту же сцену, что и в редакторе: так правку видно в игре сразу. При выходе из игры всё,
что поменялось в сцене за игру, возвращается одной правкой «Отменить правки из игры». Её Ctrl+Z возвращает правки из
игры, если они нужны. Настройки файлов (картинки, материалы) не откатываются: это не сцена."""
from copy import deepcopy

from ..kit import tr

SECTION = "scene"


class PlayRevert:
    def __init__(self, doc):
        self.doc = doc
        self.before = None              # сцена при «Играть»: {id: запись}
        self.path = None                # её файл: во время игры открыли другую сцену — откатывать нечего

    def remember(self):
        self.before = deepcopy(self.doc.data[SECTION])
        self.path = self.doc.path

    def revert(self):
        """Вернуть сцену к той, что была при «Играть». Возвращает, сколько записей поменялось."""
        before, self.before = self.before, None
        if before is None or self.doc.path != self.path:
            return 0
        now = self.doc.data[SECTION]
        changes = {item_id: deepcopy(record) for item_id, record in before.items() if now.get(item_id) != record}
        changes |= {item_id: None for item_id in now if item_id not in before}
        if changes:
            self.doc.edit(tr("play.revert_edit"), SECTION, changes)
        return len(changes)
