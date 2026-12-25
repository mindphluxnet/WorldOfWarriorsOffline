# World of Warriors Offline

A fan project that makes **World of Warriors 1.13.1** (Android) playable again after the official servers were shut down.
The server runs inside the game itself: an additional DLL (`WarriorsOffline.dll`) answers all requests locally.

**Players:** download the patcher for your system from [Releases](../../releases) and follow the
[instructions](offline/installer/README.md). You need your own XAPK of version 1.13.1 – this repository contains no game files.

## Layout

| Path | Contents |
|---|---|
| `offline/src/` | Offline server (C# 7, runs on Unity 4.6 / Mono) |
| `offline/patcher/PatchCore.cs` | Cecil patches for `Assembly-CSharp.dll` (hook in `InternalRequest`, IAP → coins, …) |
| `offline/refs/` | Reference assemblies of the game DLLs (signatures only, no code) used for compiling |
| `offline/installer/` | Distributable patcher (.NET 8): patches the player's APK, signs it (v1+v2) and gets it onto the phone over Wi-Fi (QR code) or via adb |
| `offline/launcher/` | Start activity (Java): asks for the OBB or XAPK on the first start, so installing needs no adb |
| `offline/keystore/` | Signing key of the offline APK (public on purpose, so updates install without reinstalling) |

## Building

```bash
offline/build-dll.sh               # WarriorsOffline.dll (needs Mono/mcs)
offline/build-launcher.sh          # launcher.dex (needs a JDK and the Android SDK)
offline/installer/publish.sh       # patcher for win/mac/linux (needs .NET 8 SDK) -> offline/installer/dist
```

Only with your own game files in `xapk/` (unpacked XAPK):

```bash
offline/build.sh                   # finished APK directly -> offline/build/warriors-offline.apk
offline/make-refs.sh               # regenerate offline/refs (only needed when PatchCore.Stub changes)
```

## Releases

Pushing a `v*` tag (e.g. `git tag v1.0.0 && git push --tags`) starts the GitHub Action. It builds the patcher
for all platforms and attaches the ZIPs to a new release.

---

*World of Warriors is a trademark of Mind Candy. This project is not affiliated with Mind Candy
and contains no game files.*
