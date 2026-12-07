#!/bin/sh
# Проверить весь проект. Ничего не показывает на экране.
set -e
cd "$(dirname "$(readlink -f "$0")")"
export PYTHONDONTWRITEBYTECODE=1
timeout 300 python3 -m pytest -q -p no:cacheprovider -W ignore tests
for p in engine/*.sln engine/*.slnx; do
    [ -f "$p" ] && dotnet test "$p" --nologo -v quiet
done
echo "Всё в порядке."
