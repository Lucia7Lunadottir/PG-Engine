"""Не слать окнам на C# больше, чем они успевают показать.

Мышь шлёт десятки движений в секунду, а окно на каждое может делать долгое дело (Timeline показывает сцену в момент под
бегунком). Раньше движения вставали в очередь, и бегунок «доезжал» после того, как мышь отпустили (её 15.12). Теперь, пока
процесс окон занят, запоминается только последнее движение мыши каждого окна, шаги колеса складываются, лишние такты
пропускаются. Нажатие, отпускание, клавиши и всё остальное идут как шли, по порядку."""


class MessageGate:
    def __init__(self):
        self.held = {}              # окно -> была ли нажата кнопка в прошлом сообщении мыши
        self.late = {}              # окно -> отложенное сообщение: движение мыши или сложенные шаги колеса

    def take(self, message, busy):
        """Что из-за этого сообщения слать сейчас (по порядку). busy — процесс ещё не ответил на прошлое."""
        kind, view = message.get("type"), message.get("view")
        if kind == "tick":
            return [] if busy else [message]        # такт нужен, чтобы окно шло дальше; занято — придёт следующий
        if kind == "mouse":
            same = self.held.get(view) == (message.get("held"), message.get("middle"))
            self.held[view] = (message.get("held"), message.get("middle"))
            if same and busy and self._kind(view) != "wheel":
                self.late[view] = message           # ещё одно движение с той же кнопкой: важно только последнее
                return []
        elif kind == "wheel" and busy and self._same_wheel(view, message):
            self.late[view] = {**message, "notches": self.late[view]["notches"] + message["notches"]}
            return []
        elif kind == "wheel" and busy and view not in self.late:
            self.late[view] = message
            return []
        before = [self.late.pop(view)] if view in self.late else []
        return [*before, message]

    def _kind(self, view):
        return self.late[view].get("type") if view in self.late else None

    def _same_wheel(self, view, message):
        """Колесо в том же месте и с теми же клавишами, что отложенное: шаги можно сложить."""
        late = self.late.get(view)
        return bool(late) and late.get("type") == "wheel" and all(late.get(field) == message.get(field) for field in ("x", "y", "ctrl", "shift", "alt"))

    def idle(self):
        """Процесс освободился: отдать всё отложенное."""
        late, self.late = list(self.late.values()), {}
        return late
