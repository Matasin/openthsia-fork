#!/usr/bin/env bash
# Builds Openthesia.app for macOS (Apple Silicon).
#
# Requirements:
#   brew install dotnet cmake
#   Xcode with the Metal toolchain: xcodebuild -downloadComponent MetalToolchain
#
# Veldrid.SDL2 only ships an x86_64 libsdl2.dylib, so an arm64 SDL2 is built from source and
# staged next to the executable under the exact file name Veldrid probes for.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BUILD_DIR="${BUILD_DIR:-$ROOT/build/macos}"
APP="$BUILD_DIR/Openthesia.app"
PAYLOAD="$APP/Contents/MacOS"
SDL_VERSION="${SDL_VERSION:-2.32.10}"
RID="osx-arm64"

export DOTNET_ROOT="${DOTNET_ROOT:-$(brew --prefix dotnet)/libexec}"
export PATH="$DOTNET_ROOT:$PATH"

VERSION="$(sed -n 's/.*ProgramVersion = "\(.*\)".*/\1/p' "$ROOT/Openthesia/Core/ProgramData.cs" | head -1)"

echo "==> Publishing Openthesia $VERSION ($RID, self-contained)"
rm -rf "$BUILD_DIR"
mkdir -p "$PAYLOAD" "$APP/Contents/Resources"
dotnet publish "$ROOT/Openthesia/Openthesia.csproj" -c Release -r "$RID" --self-contained true -o "$PAYLOAD"

# ---------------------------------------------------------------- SDL2 (arm64)
SDL_CACHE="${SDL_CACHE:-$ROOT/build/sdl2-$SDL_VERSION}"
if [[ ! -f "$SDL_CACHE/lib/libsdl2.dylib" ]]; then
  echo "==> Building SDL2 $SDL_VERSION for arm64"
  work="$(mktemp -d)"
  curl -fsSL "https://github.com/libsdl-org/SDL/releases/download/release-$SDL_VERSION/SDL2-$SDL_VERSION.tar.gz" \
    | tar xz -C "$work"
  cmake -S "$work/SDL2-$SDL_VERSION" -B "$work/b" \
    -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_ARCHITECTURES=arm64 \
    -DSDL_SHARED=ON -DSDL_STATIC=OFF -DSDL_TEST=OFF >/dev/null
  cmake --build "$work/b" -j"$(sysctl -n hw.ncpu)" >/dev/null
  mkdir -p "$SDL_CACHE/lib"
  cp "$work/b/libSDL2-2.0.0.dylib" "$SDL_CACHE/lib/libsdl2.dylib"
  install_name_tool -id "@loader_path/libsdl2.dylib" "$SDL_CACHE/lib/libsdl2.dylib"
  rm -rf "$work"
fi
cp "$SDL_CACHE/lib/libsdl2.dylib" "$PAYLOAD/libsdl2.dylib"

# ---------------------------------------------------------------- soundfonts
# MeltySynth has no sound of its own; anything staged in ./soundfonts ships with the app.
mkdir -p "$PAYLOAD/SoundFonts"
if compgen -G "$ROOT/soundfonts/*.sf2" > /dev/null; then
  cp "$ROOT"/soundfonts/*.sf2 "$PAYLOAD/SoundFonts/"
  echo "==> Bundled $(ls "$ROOT"/soundfonts/*.sf2 | wc -l | tr -d ' ') soundfont(s)"
fi

# ---------------------------------------------------------------- bundle metadata
if [[ -f "$ROOT/Openthesia/logo.ico" ]]; then
  echo "==> Generating icon"
  iconset="$BUILD_DIR/Openthesia.iconset"
  mkdir -p "$iconset"
  sips -s format png "$ROOT/Openthesia/logo.ico" --out "$BUILD_DIR/logo.png" >/dev/null 2>&1 || true
  if [[ -f "$BUILD_DIR/logo.png" ]]; then
    for size in 16 32 64 128 256 512; do
      sips -z $size $size "$BUILD_DIR/logo.png" --out "$iconset/icon_${size}x${size}.png" >/dev/null 2>&1
      sips -z $((size * 2)) $((size * 2)) "$BUILD_DIR/logo.png" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null 2>&1
    done
    iconutil -c icns "$iconset" -o "$APP/Contents/Resources/Openthesia.icns" 2>/dev/null || true
  fi
  rm -rf "$iconset" "$BUILD_DIR/logo.png"
fi

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>Openthesia</string>
    <key>CFBundleDisplayName</key><string>Openthesia</string>
    <key>CFBundleIdentifier</key><string>com.github.imaxel0.openthesia</string>
    <key>CFBundleExecutable</key><string>Openthesia</string>
    <key>CFBundleIconFile</key><string>Openthesia</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>$VERSION</string>
    <key>CFBundleVersion</key><string>$VERSION</string>
    <key>LSMinimumSystemVersion</key><string>12.0</string>
    <key>NSHighResolutionCapable</key><true/>
    <key>NSDocumentsFolderUsageDescription</key><string>Openthesia scans your Documents folder for MIDI files.</string>
    <key>NSDownloadsFolderUsageDescription</key><string>Openthesia scans your Downloads folder for MIDI files.</string>
    <key>NSDesktopFolderUsageDescription</key><string>Openthesia scans folders you add for MIDI files.</string>
</dict>
</plist>
PLIST

printf 'APPL????' > "$APP/Contents/PkgInfo"

# ---------------------------------------------------------------- ad-hoc signing
# A .NET payload puts ~200 assemblies inside Contents/MacOS, which codesign treats as nested
# code, so the bundle has to be signed recursively.
echo "==> Ad-hoc signing"
codesign --force --deep --sign - --timestamp=none "$APP"
codesign --verify --deep --strict "$APP"
codesign -dv "$APP" 2>&1 | sed -n '1,6p'

echo "==> Built $APP"

# Spotlight only lists apps Launch Services knows about, which in practice means /Applications.
if [[ "${1:-}" == "--install" ]]; then
  echo "==> Installing to /Applications"
  rm -rf /Applications/Openthesia.app
  cp -R "$APP" /Applications/
  /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister \
    -f /Applications/Openthesia.app
  echo "==> Installed /Applications/Openthesia.app"
fi
