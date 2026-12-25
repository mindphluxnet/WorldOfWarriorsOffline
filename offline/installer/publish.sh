#!/bin/bash
# Baut den verteilbaren Patcher.
#
#   ./publish.sh                      -> alle Plattformen
#   ./publish.sh osx-x64 linux-x64    -> nur diese
#
#   VERSION=1.2.3   ueberschreibt die Version aus der .csproj
#   NO_DLL=1        WarriorsOffline.dll und launcher.dex nicht neu bauen (liegen schon in offline/build)
#
# Ergebnis: dist/WarriorsOfflinePatcher-<version>-<rid>.zip – nur eigener Code, keine Spieldateien.
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
DOTNET="${DOTNET:-$(command -v dotnet || echo "$HOME/.dotnet/dotnet")}"
VERSION="${VERSION:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$HERE/WarriorsOfflinePatcher.csproj")}"
RIDS=("$@")
[ ${#RIDS[@]} -eq 0 ] && RIDS=(win-x64 osx-arm64 osx-x64 linux-x64)

if [ "${NO_DLL:-0}" != "1" ]; then "$HERE/../build-dll.sh"; "$HERE/../build-launcher.sh"; fi
for f in WarriorsOffline.dll launcher.dex; do
  [ -f "$HERE/../build/$f" ] || { echo "offline/build/$f fehlt" >&2; exit 1; }
done

mkdir -p "$HERE/dist"
for rid in "${RIDS[@]}"; do
  echo "== $rid ($VERSION)"
  out="$HERE/bin/publish/$rid"
  rm -rf "$out"
  # Ausgabe sichtbar lassen (MSBuild schreibt Fehler nach stdout); ein Wiederholversuch
  # faengt sporadische NuGet-/Runner-Probleme ab.
  for attempt in 1 2; do
    if "$DOTNET" publish "$HERE/WarriorsOfflinePatcher.csproj" -c Release -r "$rid" --self-contained true \
        -p:Version="$VERSION" -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
        -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o "$out" -nologo -v minimal; then
      break
    fi
    [ $attempt = 2 ] && exit 1
    echo "== publish fehlgeschlagen, neuer Versuch ..."
  done
  cp "$HERE/README.md" "$out/README.md"
  rm -f "$HERE/dist/WarriorsOfflinePatcher-$VERSION-$rid.zip"
  ( cd "$out" && zip -q -r "$HERE/dist/WarriorsOfflinePatcher-$VERSION-$rid.zip" . )
done
ls -lh "$HERE/dist"
