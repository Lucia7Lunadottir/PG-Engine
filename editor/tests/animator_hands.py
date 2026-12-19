"""Руки для тестов окна «Аниматор» (оно на C#, показано картинкой): где на экране плашка состояния, и мышь по этим местам.
Окно стоит в своей вкладке, как у неё; ничего не делается в обход окна."""
from PyQt6.QtCore import QPointF

from graph_hands import GraphHands
from test_engine import wait

WIDTH, HEIGHT = 180, 42                 # размеры плашки — как в StateLayout.cs


class AnimatorHands(GraphHands):
    def __init__(self, win):
        self.win = win
        self.link = win.animator
        wait(lambda: "builtin:animator" in win.extensions.windows.views, 30000)
        self.view = win.extensions.windows.views["builtin:animator"]

    def settled(self):
        """Картинка нарисована под нынешний размер окна. Пока редактор раскладывает все окна, размер вкладки доходит
        до окон на C# не сразу, и сначала приходит картинка под временный размер: мышь по ней промахнулась бы."""
        draws = self.view.picture.draws
        page = draws[0]["box"] if draws else [0, 0, 0, 0]
        return abs(page[2] - self.view.width()) < 1 and abs(page[3] - self.view.height()) < 1

    def box(self, key):
        """Плашка по id, как её показывает окно."""
        return next(node for node in self.link.panels()["nodes"] if node["id"] == key)

    def view_of_field(self):
        """Сдвиг и масштаб поля: по двум плашкам с разным x, чьи надписи видны."""
        placed = []
        for node_record in self.link.panels()["nodes"]:
            boxes = [draw["box"] for draw in self.view.picture.draws if draw.get("text") == node_record["name"]]
            if len(boxes) == 1:
                placed.append((node_record, boxes[0]))
        node, box_a = placed[0]
        other_node, box_b = next(((placed_node, box) for placed_node, box in placed if placed_node["x"] != node["x"]), placed[0])
        across_a, across_b = box_a[0] + box_a[2] / 2, box_b[0] + box_b[2] / 2      # надпись стоит посередине плашки
        zoom = 1.0 if node is other_node else (across_b - across_a) / (other_node["x"] - node["x"])
        middle = box_a[1] + box_a[3] / 2
        return zoom, across_a - (node["x"] + WIDTH / 2) * zoom, middle - (node["y"] + HEIGHT / 2) * zoom

    def middle(self, key):
        """Середина плашки на экране."""
        node = self.box(key)
        return self.at(node["x"] + WIDTH / 2, node["y"] + HEIGHT / 2)

    def between(self, first_key, second_key):
        """Точка на стрелке от a к b: середина линии, сдвинутой на 7 точек вбок (как StateLayout.Arrow)."""
        one, two = self.box(first_key), self.box(second_key)
        way = QPointF(two["x"] - one["x"], two["y"] - one["y"])
        length = (way.x() ** 2 + way.y() ** 2) ** .5
        side = QPointF(-way.y(), way.x()) / length * 7
        x = (one["x"] + two["x"]) / 2 + WIDTH / 2 + side.x()
        y = (one["y"] + two["y"]) / 2 + HEIGHT / 2 + side.y()
        return self.at(x - way.x() / length * 40, y - way.y() / length * 40)      # чуть в стороне от наконечников

    def choose(self, text):
        """Щёлкнуть по кнопке или слову с такой надписью."""
        wait(lambda: text in self.texts(), 20000)
        self.click(self.middle_of(text))


class Menus:
    """Вместо человека у всплывающих меню окна: они настоящие (QMenu у курсора), как на её экране. pick — какой пункт выбрать
    в следующем меню; shown — что в меню было."""

    def __init__(self, monkeypatch):
        from PyQt6.QtWidgets import QMenu
        from pg_editor.app import remote_menus
        self.pick = ""
        self.shown = []
        monkeypatch.setattr(remote_menus.QApplication, "platformName", staticmethod(lambda: "xcb"))

        def choose(menu, _where):               # функция, а не метод: Qt зовёт её как метод самого меню
            self.shown = [action.text() for action in menu.actions()]
            return next((action for action in menu.actions() if action.text() == self.pick), None)
        monkeypatch.setattr(QMenu, "exec", choose)
