"""Узлы-вызовы «Логики»: свой метод (Call), метод логики другого объекта (CallOn), интерфейс (SendMessage), Return,
ожидания (Delay, Walk). Примесь к LogicGraph (logic_code.py): там порядок действий, здесь — что пишет каждый такой узел."""
from . import logic_ports
from .logic_names import later_name, name_of, safe


MERGE_INPUTS = ("A", "B", "C", "D")


class Calls:
    def wait(self, node, pad):
        """Delay и Walk: продолжение — свой метод later_name, его зовёт движок (CallLater, Grid.Walk). Хвост — если узел в
        теле цикла по шагам (logic_waits): после ожидания — следующий круг."""
        self.later.append((node, self.tails[-1] if self.tails else None))
        if self.kind(node) == "Walk":
            return [f'{pad}Grid.Walk(self, {self.input(node, "Path")}, {self.input(node, "Speed")}, "{self.owner}.{later_name(node)}");']
        return [f'{pad}self.CallLater("{self.owner}.{later_name(node)}", {self.input(node, "Duration")});']

    def merge(self, node, came, pad):
        """Merge (её 12.12, как AndMerge в её Story Graph): идти дальше, когда пришли все подключённые входы A–D.
        Что пришло — биты в поле pgMerge_<узел>; Reset — забыть. Продолжение — свой метод, как после Delay: собирается
        один раз, а не копией на каждый вход. Место объекта перед вызовом отдаём, после — берём заново."""
        flag = f"pgMerge_{safe(node)}"
        self.fields_extra[flag] = "int"
        if came == "Reset":
            return [f"{pad}{flag} = 0;"]
        wired = sum(1 << i for i, port in enumerate(MERGE_INPUTS) if self.into(node, port))
        if all(n != node for n, _tail in self.later):
            self.later.append((node, None))
        return [f"{pad}{flag} |= {1 << MERGE_INPUTS.index(came)};", f"{pad}if (({flag} & {wired}) == {wired})", f"{pad}{{",
                f"{pad}    {flag} = 0;", f"{pad}    self.Set(transform);", f"{pad}    {later_name(node)}(self);",
                f"{pad}    transform = self.Get<Transform>();", f"{pad}}}"]

    def give_back(self, node, pad):
        """Return: из метода с результатом — значение, иначе просто выйти."""
        value = self.input(node, "Value") if self.into(node, "Value") else None
        if value and not self.returning:
            self.problems.append("Return: метод ничего не возвращает (Returns = none), значение не передать")
        return [f"{pad}return {value};" if value and self.returning else f"{pad}return default;" if self.returning else f"{pad}return;"]

    def _send(self, node, pad):
        """Интерфейс: значение — если к Value подведён провод."""
        v = self.nodes[node].get("values", {})
        value = f", {self.input(node, 'Value')}" if self.into(node, "Value") else ""
        return [f'{pad}{self.input(node, "Target")}.Send("{name_of(v.get("Interface", ""))}", "{name_of(v.get("Method", ""))}"{value});']

    def _call(self, node, pad):
        """Свой метод: все параметры (без провода — пустое значение), результат — в result_<узел>."""
        method = logic_ports.method_of(self.nodes[node], self.nodes)
        name = name_of(self.nodes[node].get("values", {}).get("Name", "Method"))
        if method is None:
            self.problems.append(f"Call {name}: нет узла Method с таким именем")
            return []
        values = method.get("values", {})
        args = ["self", *(self.input(node, p) if self.into(node, p) else "default" for p, _t in logic_ports.params(values))]
        call = f"{name}({', '.join(args)});"
        return [f"{pad}var result_{safe(node)} = {call}" if logic_ports.returns(values) != "none" else f"{pad}{call}"]

    def _call_on(self, node, pad):
        """Метод логики другого объекта: сразу, с результатом. Компонент берётся, зовётся и кладётся обратно — его поля
        меняются по-настоящему. Нет у объекта этой логики — пропускаем, результат пустой."""
        v = self.nodes[node].get("values", {})
        comp = name_of(v.get("Logic", "") or "Logic")
        method = name_of(v.get("Method", "") or "Method")
        found = logic_ports.foreign.get(v.get("Logic", ""), {}).get(v.get("Method", ""))
        if found is None:
            self.problems.append(f"CallOn {comp}.{method}: нет такой логики или метода")
            return []
        args, result = found
        target = self.input(node, "Target")
        values = ", ".join([target, *(self.input(node, p) if self.into(node, p) else "default" for p, _t in args)])
        call = f"part.{method}({values})"
        keep = f"result_{safe(node)} = {call};" if result != "none" else f"{call};"
        head = [f"{pad}{logic_ports.csharp(result)} result_{safe(node)} = default;"] if result != "none" else []
        return [*head, f"{pad}if ({target}.Has<{comp}>()) {{ var part = {target}.Get<{comp}>(); {keep} {target}.Set(part); }}"]


CALLS = {"Call": Calls._call, "CallOn": Calls._call_on, "SendMessage": Calls._send}
