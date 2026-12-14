#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
CONF="${1:-release}"

# Номер сборки — число коммитов. По нему полка понимает, что на GitHub
# вышла версия новее. Одинаковый у локальной сборки и у сборки на GitHub
# с того же коммита.
BUILD="${BUILD_NUMBER:-$(git rev-list --count HEAD 2>/dev/null || echo 0)}"

# UNIVERSAL=1 — сборка и для Apple Silicon, и для Intel (нужен полный Xcode).
if [ "${UNIVERSAL:-0}" = "1" ]; then
  swift build -c "$CONF" --arch arm64 --arch x86_64
  BIN="$(swift build -c "$CONF" --arch arm64 --arch x86_64 --show-bin-path)/Ledge"
else
  swift build -c "$CONF"
  BIN=".build/$CONF/Ledge"
fi

APP="Ledge.app"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN" "$APP/Contents/MacOS/Ledge"
cp Packaging/Info.plist "$APP/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleVersion $BUILD" \
  -c "Set :CFBundleShortVersionString 1.0.$BUILD" "$APP/Contents/Info.plist"
cp Packaging/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"
printf 'APPL????' > "$APP/Contents/PkgInfo"

# Постоянная подпись: иначе macOS считает каждую пересборку новым приложением
# и заново спрашивает разрешения (запись экрана и прочее).
IDENTITY="OpenWeight Dev"
if security find-identity -v -p codesigning 2>/dev/null | grep -q "$IDENTITY"; then
  codesign --force --deep --sign "$IDENTITY" "$APP" >/dev/null 2>&1
else
  echo "нет личности «${IDENTITY}» — подписываю на скорую руку"
  codesign --force --deep --sign - "$APP" >/dev/null 2>&1
fi
touch "$APP"
echo "готово → $(pwd)/$APP (сборка $BUILD)"
