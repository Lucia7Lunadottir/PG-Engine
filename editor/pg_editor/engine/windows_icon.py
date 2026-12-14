"""Значок, автор и версия у программы Windows: их вписывает сам .NET, когда делает крошечную программу с тем же именем."""
import os
from pathlib import Path
import re
import struct
import subprocess
from xml.sax.saxutils import escape

from PyQt6.QtCore import QBuffer, QIODevice, Qt
from PyQt6.QtGui import QImage

SIDE = 256
PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <RuntimeIdentifier>win-x64</RuntimeIdentifier>
    <SelfContained>false</SelfContained>
    <AssemblyName>PG.EditorHost</AssemblyName>
    <Product>{name}</Product>
    <AssemblyTitle>{name}</AssemblyTitle>
    <Company>{company}</Company>
    <Version>{version}</Version>
    {icon}
  </PropertyGroup>
</Project>
"""


def number(version):
    """Windows понимает только числа: «1.2 бета» -> 1.2."""
    found = re.match(r"\d{1,5}(\.\d{1,5}){0,3}", version.strip())
    return found[0] if found else "1.0"


def ico(picture):
    """PNG -> файл значка Windows; None — это не картинка."""
    image = QImage(str(picture))
    if image.isNull():
        return None
    square = image.scaled(SIDE, SIDE, Qt.AspectRatioMode.KeepAspectRatio, Qt.TransformationMode.SmoothTransformation)
    buffer = QBuffer()
    buffer.open(QIODevice.OpenModeFlag.WriteOnly)
    square.convertToFormat(QImage.Format.Format_ARGB32).save(buffer, "PNG")
    data = bytes(buffer.data())
    return struct.pack("<HHHBBBBHHII", 0, 1, 1, square.width() % 256, square.height() % 256, 0, 0, 1, 32, len(data), 22) + data


def launcher(values, icon, folder):
    """Путь к программе; None — не вышло, тогда она будет с обычным значком."""
    folder, picture = Path(folder), ico(icon) if icon else None
    folder.mkdir(parents=True, exist_ok=True)
    if picture:
        (folder / "icon.ico").write_bytes(picture)
    text = PROJECT.format(name=escape(values["name"]), company=escape(values["company"] or values["name"]), version=number(values["version"]), icon="<ApplicationIcon>icon.ico</ApplicationIcon>" if picture else "")
    (folder / "Launcher.csproj").write_text(text, encoding="utf-8")
    (folder / "Program.cs").write_text("return;", encoding="utf-8")
    for name in ("Directory.Build.props", "Directory.Build.targets"):
        (folder / name).write_text("<Project/>")             # чужие настройки из папок выше сюда не относятся
    done = subprocess.run(["dotnet", "build", "Launcher.csproj", "-c", "Release", "-o", "out", "-v", "quiet", "--nologo"], cwd=folder, capture_output=True, env={**os.environ, "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1"})
    made = folder / "out/PG.EditorHost.exe"
    return made if done.returncode == 0 and made.exists() else None
