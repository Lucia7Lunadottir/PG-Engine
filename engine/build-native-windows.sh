#!/bin/sh
# Физика и звук для Windows. Нужен mingw-w64.
set -e
cd "$(dirname "$(readlink -f "$0")")"
cmake -S native -B native/build-win -DCMAKE_SYSTEM_NAME=Windows -DCMAKE_C_COMPILER=x86_64-w64-mingw32-gcc -DCMAKE_CXX_COMPILER=x86_64-w64-mingw32-g++ >/dev/null
cmake --build native/build-win >/dev/null
