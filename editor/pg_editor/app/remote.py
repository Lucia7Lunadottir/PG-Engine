"""Пульт для агентов: локальный сокет, доступный только этому пользователю. По строке JSON туда и обратно.

Запрос: {"do": "create", "with": {"preset": "cube"}}   Ответ: {"ok": true, "result": …} или {"ok": false, "error": "…"}
"""
import json
import os
from pathlib import Path
import sys

from PyQt6.QtCore import QObject
from PyQt6.QtNetwork import QLocalServer, QLocalSocket

from ..panels.console.panel import log
from .remote_base import RemoteError
from .remote_commands import RemoteCommands, announce, describe

MAX_REQUEST = 1 << 20


def socket_path():
    if sys.platform == "win32":
        return "pg-engine"                      # именованный канал: Qt сам делает его личным
    return str(Path(os.environ.get("XDG_RUNTIME_DIR") or f"/tmp/pg-engine-{os.getuid()}") / "pg-engine.sock")


class Remote(QObject):
    def __init__(self, window, path=None):
        super().__init__(window)
        self.commands = RemoteCommands(window)
        self.path = path or socket_path()
        self.server = QLocalServer(self)
        self.server.setSocketOptions(QLocalServer.SocketOption.UserAccessOption)
        self.server.newConnection.connect(self._accept)

    def start(self):
        probe = QLocalSocket()
        probe.connectToServer(self.path)
        if probe.waitForConnected(200):
            return False                        # уже слушает другое окно редактора
        QLocalServer.removeServer(self.path)    # сокет остался от упавшего редактора
        return self.server.listen(self.path)

    def stop(self):
        self.server.close()

    def _accept(self):
        while socket := self.server.nextPendingConnection():
            socket.readyRead.connect(lambda s=socket: self._read(s))
            socket.disconnected.connect(socket.deleteLater)

    def _read(self, socket):
        while socket.canReadLine():
            socket.write(json.dumps(self._answer(bytes(socket.readLine(MAX_REQUEST))), ensure_ascii=False).encode() + b"\n")
            socket.flush()

    def _answer(self, line):
        try:
            request = json.loads(line)
            name = request["do"]
            arguments = request.get("with", {})
            if name == "help":
                return {"ok": True, "result": describe()}
            result = self.commands.run(name, dict(arguments))
            announce(name, arguments)
            return {"ok": True, "result": result}
        except RemoteError as error:
            return {"ok": False, "error": str(error)}
        except (ValueError, KeyError, TypeError) as error:
            return {"ok": False, "error": f"bad request: {error!r}"}
        except Exception as error:              # ошибка команды не должна ронять редактор
            log.exception("agent command failed")
            return {"ok": False, "error": repr(error)}
