#!/bin/bash
# Builds the iPhone version on a Mac and, given a phone, installs it. From anywhere:
#   tools/build-ios.sh                         Xcode project only (Builds/iOS/Unity-iPhone.xcodeproj)
#   TEAM=ABCDE12345 tools/build-ios.sh --dev   development build, signed with your Apple team
#   TEAM=... DEVICE=<udid> tools/build-ios.sh --dev   also builds with Xcode and installs on that phone
# Needs: Unity 6000.6.11f1 with "iOS Build Support" (Unity Hub > Installs > Add modules), Xcode, and for signing an
# Apple ID added in Xcode > Settings > Accounts (a free account works for your own phone; the app then lasts 7 days).
# The phone's id is its UDID: Xcode > Window > Devices and Simulators, or xcrun xctrace list devices
# (plug it in, unlock it, trust this Mac, turn on Developer Mode).
# The bundle id is still the placeholder in EditorSetup.cs; a free Apple account may need it changed to something unique.
# Unity must not have this project open. Logs: Logs/build-ios.log and Logs/xcode-ios.log.
set -u
ROOT=$(cd "$(dirname "$0")/.." && pwd)
VERSION=$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")
[ "$(uname)" = "Darwin" ] || { echo "The iPhone build needs a Mac with Xcode."; exit 2; }
if [ -z "${UNITY:-}" ]; then
  c="/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity"
  [ -x "$c" ] && UNITY=$c
fi
[ -n "${UNITY:-}" ] && [ -x "$UNITY" ] || { echo "Unity $VERSION not found; set UNITY to the editor binary."; exit 2; }

DEV=""
[ "${1:-}" = "--dev" ] && DEV="-rts-dev"
TEAMARG=()
[ -n "${TEAM:-}" ] && TEAMARG=(-rts-team "$TEAM")
OUT=$ROOT/Builds/iOS
LOG=$ROOT/Logs/build-ios.log
rm -rf "$OUT"; mkdir -p "$ROOT/Logs"

echo "== writing the Xcode project with $UNITY"
"$UNITY" -batchmode -nographics -projectPath "$ROOT" -quit -logFile "$LOG" \
  -buildTarget iOS -executeMethod RTS.EditorTools.BuildTools.BuildIOS -rts-out "$OUT" $DEV "${TEAMARG[@]}"
code=$?
if ! grep -q "RTS build: Succeeded" "$LOG" || [ $code != 0 ]; then
  echo "FAILED (unity exit $code). See $LOG"
  grep -E "error CS|RTS build:|not installed" "$LOG" | sort -u | head -20
  exit 1
fi
echo "Xcode project: $OUT/Unity-iPhone.xcodeproj"

if [ -z "${DEVICE:-}" ]; then
  echo "To put it on your phone: open that project in Xcode, pick your team under Signing & Capabilities, choose your iPhone and press Run."
  echo "Or run again with TEAM=<team id> DEVICE=<phone id> to do it from here."
  exit 0
fi
[ -n "${TEAM:-}" ] || { echo "DEVICE needs TEAM too (your Apple team id, in Xcode > Settings > Accounts)."; exit 2; }

XLOG=$ROOT/Logs/xcode-ios.log
echo "== building with Xcode for device $DEVICE"
xcodebuild -project "$OUT/Unity-iPhone.xcodeproj" -scheme Unity-iPhone -configuration Debug \
  -destination "id=$DEVICE" -derivedDataPath "$ROOT/Builds/iOS-derived" -allowProvisioningUpdates -allowProvisioningDeviceRegistration \
  DEVELOPMENT_TEAM="$TEAM" CODE_SIGN_STYLE=Automatic build > "$XLOG" 2>&1 \
  || { echo "Xcode build FAILED. See $XLOG"; grep -E "error:" "$XLOG" | sort -u | head -20; exit 1; }
APP=$(find "$ROOT/Builds/iOS-derived/Build/Products" -maxdepth 2 -name "*.app" -type d | head -1)
[ -n "$APP" ] || { echo "No .app found after the Xcode build. See $XLOG"; exit 1; }
echo "== installing $APP"
xcrun devicectl device install app --device "$DEVICE" "$APP" || { echo "Install FAILED (is the phone unlocked and in Developer Mode?)"; exit 1; }
echo "Installed. On the phone, if it says 'Untrusted Developer': Settings > General > VPN & Device Management > trust your Apple ID."
