#!/bin/bash
# Erzeugt offline/refs/: Referenz-Assemblies (nur Signaturen, kein Spielcode) der Spiel-DLLs,
# gegen die WarriorsOffline.dll kompiliert wird. Braucht die entpackte Original-APK (xapk/apk)
# und muss nur neu laufen, wenn sich PatchCore.Stub() aendert.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OFF="$ROOT/offline"
MANAGED="$ROOT/xapk/apk/assets/bin/Data/Managed"
CECIL=/Library/Frameworks/Mono.framework/Versions/Current/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

csc -nologo -out:"$TMP/Patcher.exe" -r:"$CECIL" "$OFF/patcher/Patcher.cs" "$OFF/patcher/PatchCore.cs"
cp "$CECIL" "$TMP/"

mkdir -p "$OFF/refs"
mono "$TMP/Patcher.exe" stub "$MANAGED/Assembly-CSharp.dll" "$TMP/Assembly-CSharp.dll" >/dev/null
for d in mscorlib System System.Core UnityEngine; do cp "$MANAGED/$d.dll" "$TMP/"; done
for d in mscorlib System System.Core UnityEngine Assembly-CSharp; do
  mono "$TMP/Patcher.exe" refasm "$TMP/$d.dll" "$OFF/refs/$d.dll"
done
