#!/bin/bash
# Kompiliert WarriorsOffline.dll aus offline/src gegen die Referenz-Assemblies in offline/refs.
# Braucht nur Mono (mcs), keine Spieldateien – laeuft auch in der GitHub Action.
set -euo pipefail

OFF="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$OFF/build"
refs=()
for d in "$OFF"/refs/*.dll; do refs+=("-r:$d"); done
mcs -nologo -target:library -nostdlib -noconfig -langversion:7 -optimize+ \
  -out:"$OFF/build/WarriorsOffline.dll" "${refs[@]}" "$OFF"/src/*.cs
echo "== $OFF/build/WarriorsOffline.dll"
