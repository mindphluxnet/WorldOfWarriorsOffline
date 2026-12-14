#!/bin/bash
# Baut die Offline-Version von World of Warriors 1.13.1.
#
#   ./build.sh          -> build/warriors-offline.apk
#
# Voraussetzungen: Mono (mcs, csc), Android SDK build-tools, Java aus Android Studio.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OFF="$ROOT/offline"
BUILD="$OFF/build"
ORIG_APK="$ROOT/xapk/com.mindcandy.warriors.apk"
MANAGED="$ROOT/xapk/apk/assets/bin/Data/Managed"
BT="$HOME/Library/Android/sdk/build-tools/36.0.0"
export JAVA_HOME="/Applications/Android Studio.app/Contents/jbr/Contents/Home"
export PATH="$JAVA_HOME/bin:$PATH"
CECIL=/Library/Frameworks/Mono.framework/Versions/Current/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll

mkdir -p "$BUILD"

echo "== Patcher bauen"
csc -nologo -out:"$BUILD/Patcher.exe" -r:"$CECIL" "$OFF/patcher/Patcher.cs" "$OFF/patcher/PatchCore.cs"
cp "$CECIL" "$BUILD/"

echo "== Stub-DLL erzeugen"
rm -f "$BUILD/Assembly-CSharp.stub.dll"
mono "$BUILD/Patcher.exe" stub "$MANAGED/Assembly-CSharp.dll" "$BUILD/Assembly-CSharp.stub.dll"

echo "== WarriorsOffline.dll kompilieren"
"$OFF/build-dll.sh"

echo "== Assembly-CSharp.dll patchen"
rm -f "$BUILD/Assembly-CSharp.dll"
mono "$BUILD/Patcher.exe" full "$BUILD/Assembly-CSharp.stub.dll" "$BUILD/WarriorsOffline.dll" "$BUILD/Assembly-CSharp.dll"

echo "== APK zusammenbauen"
STAGE="$BUILD/apk-stage"
rm -rf "$STAGE" && mkdir -p "$STAGE/assets/bin/Data/Managed"
cp "$BUILD/Assembly-CSharp.dll" "$BUILD/WarriorsOffline.dll" "$STAGE/assets/bin/Data/Managed/"
cp "$ORIG_APK" "$BUILD/unsigned.apk"
# alte Signatur entfernen, neue DLLs einsetzen (DLLs unkomprimiert lassen wie im Original? -> Original pruefen)
zip -q -d "$BUILD/unsigned.apk" 'META-INF/*'
( cd "$STAGE" && zip -q -0 "$BUILD/unsigned.apk" assets/bin/Data/Managed/Assembly-CSharp.dll assets/bin/Data/Managed/WarriorsOffline.dll )

echo "== zipalign + signieren"
KEY="$OFF/keystore/warriors-offline.jks"
if [ ! -f "$KEY" ]; then
  mkdir -p "$(dirname "$KEY")"
  keytool -genkeypair -keystore "$KEY" -storepass warriors -keypass warriors -alias offline \
    -keyalg RSA -keysize 2048 -validity 36500 -dname "CN=World of Warriors Offline" >/dev/null 2>&1
fi
rm -f "$BUILD/aligned.apk" "$BUILD/warriors-offline.apk"
"$BT/zipalign" -p 4 "$BUILD/unsigned.apk" "$BUILD/aligned.apk"
"$BT/apksigner" sign --ks "$KEY" --ks-pass pass:warriors --key-pass pass:warriors \
  --v1-signing-enabled true --v2-signing-enabled true --v3-signing-enabled true \
  --out "$BUILD/warriors-offline.apk" "$BUILD/aligned.apk"
"$BT/apksigner" verify "$BUILD/warriors-offline.apk"
rm -f "$BUILD/unsigned.apk" "$BUILD/aligned.apk"
echo "== Fertig: $BUILD/warriors-offline.apk"
