#!/bin/sh
# Проверить весь проект. Ничего не показывает на экране.
set -e
cd "$(dirname "$(readlink -f "$0")")"
export PYTHONDONTWRITEBYTECODE=1
timeout 900 python3 -m pytest -q -p no:cacheprovider -W ignore editor/tests
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet test engine/tests/PG.Core.Tests -v quiet --nologo
dotnet test engine/tests/PG.Game.Tests -v quiet --nologo
dotnet test engine/tests/PG.Devices.Tests -v quiet --nologo
dotnet test engine/tests/PG.Editor.Tests -v quiet --nologo
dotnet test engine/tests/PG.Physics.Tests -v quiet --nologo
echo "Всё в порядке."
