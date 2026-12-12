"""Проверки графа «Логики» при сборке: то, что раньше молча не работало или ломало C# всего проекта (её 12.12).
Примесь к LogicGraph (logic_code.py) и проверка после сборки компонента."""


class Checks:
    def _typeless(self, node):
        """Make, Split, FromJson, EnumValue без выбранного (или с пропавшим) типом: ошибка на узле и пустое значение,
        а не «new Value { }», который ломал сборку всего проекта (её 12.12)."""
        field = self.spec(node).get("fields", {}).get("Type", {})
        if field.get("source") not in ("structs", "enums"):
            return None
        from .logic_types import known
        chosen = self.nodes[node].get("values", {}).get("Type", "")
        if chosen in known:
            return None
        self.problems.append(f"{self.kind(node)}: не выбран тип" if not chosen else f"{self.kind(node)}: типа «{chosen}» нет в проекте")
        return "default"


def unwired(g):
    """Действие без белого провода в Do не выполнится никогда (её 12.12: Branch → Log не срабатывал, потому что
    от OnTriggerEnter к Branch не было провода, а сборка молчала)."""
    for node in g.nodes:
        if g.ports(node)[0].get("Do") == "flow" and not g.into(node, "Do"):
            g.problems.append(f"{g.kind(node)}: к входу Do не подходит белый провод — узел не сработает")
