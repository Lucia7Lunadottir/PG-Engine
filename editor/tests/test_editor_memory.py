"""18.12: после перезапуска редактор открывал Main и ставил камеру сцены по умолчанию. Теперь — последняя сцена и её камера
(Library/EditorState.json)."""
from PyQt6.QtGui import QVector3D


def test_last_scene_and_scene_camera_come_back(win, tmp_path):
    workspace = win.workspace
    workspace.make_project(str(tmp_path), like_unity=True)
    project = workspace.project
    other = f"{project}/Scenes/Menu.pgscene"
    workspace.save_to(other)
    camera = win.viewport.camera
    camera.target = QVector3D(5, 2, -3)
    camera.yaw, camera.pitch, camera.distance = 120.0, 40.0, 33.0
    workspace.load(f"{project}/Scenes/Main.pgscene")          # уйти в другую сцену: камера Menu запомнена
    camera.yaw = 10.0
    workspace.load(other)                                      # вернуться: камера Menu на месте
    assert (camera.yaw, camera.pitch, camera.distance) == (120.0, 40.0, 33.0)
    assert camera.target == QVector3D(5, 2, -3)
    camera.yaw = 200.0
    workspace.remember_view()                                  # так делает закрытие окна

    workspace.memory = None
    win.doc.path = None                                        # новый запуск: сцены в окне ещё нет
    camera.yaw = 0.0
    workspace.show_project(str(tmp_path))                     # «перезапуск»: открывается Menu, а не Main, с её камерой
    assert win.doc.path.endswith("Menu.pgscene")
    assert camera.yaw == 200.0
