#!/bin/bash
# Baut die Offline-Version von World of Warriors 1.13.1 lokal – mit derselben Pipeline wie der
# verteilte Patcher (offline/installer), nur ohne adb-Installation.
#
#   ./build.sh          -> build/warriors-offline.apk
#
# Voraussetzungen: Mono (mcs), .NET 8 SDK (~/.dotnet oder PATH), JDK + Android SDK, Original-APK unter xapk/.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OFF="$ROOT/offline"
DOTNET="${DOTNET:-$(command -v dotnet || echo "$HOME/.dotnet/dotnet")}"

"$OFF/build-dll.sh"
"$OFF/build-launcher.sh"
"$DOTNET" build "$OFF/installer" -c Release -nologo -v q >/dev/null
"$DOTNET" "$OFF/installer/bin/Release/net8.0/WarriorsOfflinePatcher.dll" \
  "$ROOT/xapk/com.mindcandy.warriors.apk" --apk-only --lang de --out "$OFF/build/warriors-offline.apk" | grep -E "✓|Fehler" || true
[ -f "$OFF/build/warriors-offline.apk" ] && echo "== Fertig: $OFF/build/warriors-offline.apk"
