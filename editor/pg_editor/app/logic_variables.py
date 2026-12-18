"""Переменные открытого графа «Логики» — как My Blueprint в Unreal (её 10.12: «переменные ставить непонятно как»).

Переменная — узел Variable в графе: у компонента она становится полем в «Свойствах» объекта. Список и кнопку
«＋ Переменная» показывает окно на C# (engine/src/PG.Editor/LogicPage/VariableList.cs); здесь — что в списке и что
делают его кнопки. Тип «Объект» — ссылка на другой объект сцены: его выбирают в «Свойствах» объекта с этой логикой."""


class LogicVariables:
    def __init__(self, doc, editor):
        """editor — связка графа «Логики» (app/graph_link.py): какой файл открыт и где середина поля."""
        self.doc = doc
        self.editor = editor

    def variables(self):
        """Узлы Variable открытого графа: {id: запись}."""
        nodes = self.doc.data["logic"]
        file = self.editor.file
        return {node_key: node for node_key, node in nodes.items() if node.get("type") == "Variable" and node.get("file", "") == file}

    def state(self):
        """Строки списка по алфавиту: id, имя, тип и выделена ли."""
        chosen = self.doc.selection["logic"]
        found = sorted(self.variables().items(), key=lambda pair: pair[1]["values"].get("Name", ""))
        rows = []
        for item_id, node in found:
            values = node["values"]
            rows.append({"id": item_id, "name": values.get("Name", "?"), "type": values.get("Type", "float"), "on": item_id in chosen})
        return rows

    def free_name(self):
        """Variable, Variable1, Variable2… — первое незанятое."""
        taken = {variable["values"].get("Name") for variable in self.variables().values()}
        names = ("Variable" if step == 0 else f"Variable{step}" for step in range(1000))
        return next(name for name in names if name not in taken)

    def add(self):
        """Новая переменная с незанятым именем — посередине видимой части графа, сразу выделена. Возвращает её id."""
        name = self.free_name()
        item = self.editor.add_here("Variable")
        node = self.doc.data["logic"][item]
        values = {**node["values"], "Name": name}
        self.doc.edit("edit.change", "logic", {item: {**node, "values": values}})
        self.doc.select("logic", [item])
        return item

    def pick(self, item_id):
        """Щёлкнули строку: переменная выделена (её имя, тип и значение — в «Свойствах»). False — такой нет."""
        if item_id not in self.variables():
            return False
        self.doc.select("logic", [item_id])
        return True
