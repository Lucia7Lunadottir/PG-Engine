"""Ожидание внутри цикла и после касания (её 11.12, «Логика» до production, пункт 5).

Delay и Walk не ждут на месте: продолжение собирается в отдельный метод, его потом зовёт движок (CallLater). Обычный цикл
C# так не умеет — к продолжению он уже прошёл все круги. Поэтому цикл, в теле которого есть Delay или Walk, собирается
«по шагам», как ждут от него: элемент → тело с ожиданием → следующий элемент → … → Completed после последнего. Где он
(массив и номер), хранится в полях компонента, тело — метод PgLoop_<узел>, в конце каждого пути тела — его же вызов
(«хвост», tails). Элемент и номер — выражения по этим полям: они верны и в продолжениях после ожидания.

Круг без ожидания (ветка мимо Delay) зовёт следующий сразу. Чтобы место объекта не затёрлось старой копией, перед
вызовом оно записывается, после — читается заново. Больше 50 кругов подряд без ожидания — следующий через кадр
(CallLater 0): длинный массив не переполнит стек. Break — «хватит»: флаг и круг, который сразу уходит в Completed."""
import re

WAITS = ("Delay", "Walk")
# тип элемента массива по типу переменной → тип C#
ELEMENT = {"float[]": "float", "bool[]": "bool", "Text[]": "string", "Vector3[]": "Vector3", "Object[]": "ObjectLink"}


def loop_name(node):
    return "PgLoop_" + re.sub(r"\W", "_", str(node))


def call_loop(node):
    """Следующий круг сразу: место объекта — записать до и прочитать после (круг его мог подвинуть)."""
    return f"self.Set(transform); {loop_name(node)}(self); transform = self.Get<Transform>();"


class WaitingLoops:
    """Примесь к LogicGraph: циклы по шагам. tails — что дописать в конце пути (вызов следующего круга)."""

    def waits(self, node, port, seen=()):
        """Есть ли Delay или Walk на пути из выхода port (до конца цепочки, внутрь Branch и Sequence)."""
        for target in self.out(node, port):
            if target in seen:
                continue
            if self.kind(target) in WAITS:
                return True
            outs = [p for p, kind in self.ports(target)[1].items() if kind == "flow"]
            if any(self.waits(target, p, (*seen, target)) for p in outs):
                return True
        return False

    def element_type(self, node):
        """Тип C# элемента массива у ForEach; None — не знаем (тогда по шагам не собрать)."""
        source = self.into(node, "Array")
        if source and self.kind(source[0]) == "Variable":
            return ELEMENT.get(self.nodes[source[0]].get("values", {}).get("Type", ""))
        return {"object": "ObjectLink", "vector3": "Vector3"}.get(self.items_of(node)) if source else None

    def stepwise(self, node, pad):
        """Начало цикла по шагам: поля, первый круг. Сами круги — метод (loop_body)."""
        tag = loop_name(node)[7:]
        kind = self.kind(node)
        if kind == "While":
            start = []
        elif kind == "ForEach":
            element = self.element_type(node)
            if element is None:
                self.problems.append("ForEach с Delay: не знаю, что в массиве — подключи переменную-массив")
                return []
            self.fields_extra[f"pgItems_{tag}"] = f"{element}[]"
            start = [f"{pad}pgItems_{tag} = {self.input(node, 'Array')};", f"{pad}pgAt_{tag} = 0;"]
        else:
            self.fields_extra[f"pgEnd_{tag}"] = "int"
            start = [f"{pad}pgAt_{tag} = (int){self.input(node, 'First')};", f"{pad}pgEnd_{tag} = (int){self.input(node, 'Last')};"]
        for field in (f"pgAt_{tag}", f"pgDepth_{tag}"):
            self.fields_extra[field] = "int"
        self.fields_extra[f"pgStop_{tag}"] = "bool"
        self.loops.append((node, self.tails[-1] if self.tails else None))
        return [*start, f"{pad}pgDepth_{tag} = 0;", f"{pad}{call_loop(node)}"]

    def stop_loop(self, pad):
        """Break в теле цикла по шагам: «хватит» и круг, который уйдёт в Completed. None — обычный цикл (break;)."""
        tail = self.tails[-1] if self.tails else None
        if not tail or "PgLoop_" not in tail:
            return None
        tag = tail.split("PgLoop_")[1].split("(")[0]
        return [f"{pad}pgStop_{tag} = true;", f"{pad}{tail}"]

    def stepwise_expr(self, node, port):
        """Элемент и номер цикла по шагам — из полей: верны и после ожидания."""
        tag = loop_name(node)[7:]
        if self.kind(node) == "ForEach":
            return f"pgItems_{tag}[pgAt_{tag} - 1]" if port == "Item" else f"(pgAt_{tag} - 1)"
        return f"(pgAt_{tag} - 1)"

    def loop_body(self, node, tail):
        """Строки метода одного круга: кончились (или Break) — Completed и хвост того, где цикл стоит; иначе — тело, в конце —
        снова круг. Много кругов подряд без ожидания — следующий через кадр."""
        tag = loop_name(node)[7:]
        kind = self.kind(node)
        over = {"ForEach": f"pgAt_{tag} >= pgItems_{tag}.Length", "ForLoop": f"pgAt_{tag} > pgEnd_{tag}"}.get(kind) or f"!({self.input(node, 'If')})"
        self.tails.append(tail)
        finish = self.chain(node, "Completed", 3)
        self.tails.pop()
        self.tails.append(call_loop(node))
        body = self.chain(node, "Body", 2)
        self.tails.pop()
        later = f'self.CallLater("{self.owner}.{loop_name(node)}", 0f);'
        return [f"        if (++pgDepth_{tag} > 50)", "        {", f"            pgDepth_{tag} = 0;", f"            {later}", "            return;", "        }",
                f"        if (pgStop_{tag} || {over})", "        {", f"            pgStop_{tag} = false;", *finish, "            self.Set(transform);",
                "            return;", "        }", f"        pgAt_{tag}++;", *body]
