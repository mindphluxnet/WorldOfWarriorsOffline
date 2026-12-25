#!/bin/bash
# Kompiliert die Start-Activity (offline/launcher) zu build/launcher.dex; der Patcher legt sie als
# classes2.dex in die APK. Braucht JDK und Android SDK (Plattform + Build-Tools), keine Spieldateien.
set -euo pipefail

OFF="$(cd "$(dirname "$0")" && pwd)"
SDK="${ANDROID_HOME:-$HOME/Library/Android/sdk}"
STUDIO_JDK="/Applications/Android Studio.app/Contents/jbr/Contents/Home"
if [ -z "${JAVA_HOME:-}" ] && [ -d "$STUDIO_JDK" ]; then export JAVA_HOME="$STUDIO_JDK"; fi
if [ -n "${JAVA_HOME:-}" ]; then export PATH="$JAVA_HOME/bin:$PATH"; fi

newest() { ls -d "$@" 2>/dev/null | sort -V | tail -1; }
ANDROID_JAR="${ANDROID_JAR:-$(newest "$SDK"/platforms/android-*/android.jar)}"
D8="${D8:-$(newest "$SDK"/build-tools/*/d8)}"
[ -f "$ANDROID_JAR" ] && [ -f "$D8" ] || { echo "Android SDK unvollstaendig: $SDK" >&2; exit 1; }

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
mkdir -p "$OFF/build" "$work/classes"
javac -encoding UTF-8 -source 8 -target 8 -Xlint:-options -nowarn -cp "$ANDROID_JAR" \
  -d "$work/classes" "$OFF"/launcher/src/org/warriorsoffline/*.java
find "$work/classes" -name '*.class' -print0 | xargs -0 "$D8" --release --min-api 21 --lib "$ANDROID_JAR" --output "$work"
cp "$work/classes.dex" "$OFF/build/launcher.dex"
echo "== $OFF/build/launcher.dex"
