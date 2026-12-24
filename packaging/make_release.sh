#!/usr/bin/env bash
# Builds one release package under dist/.
#   bash packaging/make_release.sh <version> <rid>
#   rid: win-x64 | linux-x64 | linux-arm64 | osx-x64 | osx-arm64
# macOS packages must be built on macOS (ad-hoc signing). Works from Git Bash on Windows.
set -euo pipefail

version="${1:?version, e.g. 0.1.0}"
rid="${2:?rid, e.g. win-x64}"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "Version must look like 1.2.3: $version" >&2; exit 1; }
case "$rid" in
  win-x64|linux-x64|linux-arm64) ;;
  osx-x64|osx-arm64) [ "$(uname -s)" = Darwin ] || { echo "$rid must be built on macOS" >&2; exit 1; } ;;
  *) echo "Unknown rid: $rid" >&2; exit 1 ;;
esac

cd "$(dirname "$0")/.."
name="IpMonitorWidget-$version-$rid"
publish="dist/work-$rid/publish"
stage="dist/work-$rid/$name"
rm -rf "dist/work-$rid" "dist/$name.zip" "dist/$name.tar.gz"
mkdir -p "$publish" "$stage"

dotnet publish src/IpMonitor.App -c Release -r "$rid" --self-contained true -o "$publish" \
  -p:Version="$version" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false

# Native packages drop debug symbols next to the output
rm -f "$publish"/*.pdb

exe=IpMonitorWidget
[ "$rid" = win-x64 ] && exe=IpMonitorWidget.exe
# Anything besides the executable would silently be missing from the package
produced="$(ls -A "$publish")"
[ "$produced" = "$exe" ] || { echo "Unexpected publish output:" >&2; echo "$produced" >&2; exit 1; }

cp -r LICENSE NOTICE.md NOTICE.en.md THIRD_PARTY_NOTICES.md licenses "$stage/"

case "$rid" in
  osx-*)
    app="$stage/IP Monitor Widget.app/Contents"
    mkdir -p "$app/MacOS" "$app/Resources"
    cp "$publish/$exe" "$app/MacOS/"
    chmod +x "$app/MacOS/$exe"
    sed "s/@VERSION@/$version/g" packaging/macos/Info.plist > "$app/Info.plist"
    iconset="dist/work-$rid/app.iconset"
    mkdir -p "$iconset"
    for s in 16 32 128 256; do
      sips -z $s $s src/IpMonitor.App/Assets/icon.png --out "$iconset/icon_${s}x${s}.png" >/dev/null
      sips -z $((s * 2)) $((s * 2)) src/IpMonitor.App/Assets/icon.png --out "$iconset/icon_${s}x${s}@2x.png" >/dev/null
    done
    iconutil -c icns "$iconset" -o "$app/Resources/app.icns"
    # Apple silicon refuses unsigned code. Ad-hoc signing is not notarization; Gatekeeper still warns
    codesign --force --sign - "$stage/IP Monitor Widget.app"
    codesign --verify --strict "$stage/IP Monitor Widget.app"
    ;;
  *) cp "$publish/$exe" "$stage/" ;;
esac

if [ "$rid" = win-x64 ]; then
  # bsdtar ships with Windows 10 and later and writes zip files
  (cd "dist/work-$rid" && "$(cygpath -u "$SYSTEMROOT")/System32/tar.exe" -a -cf "../$name.zip" "$name")
  out="dist/$name.zip"
else
  [ "$rid" = "${rid#osx}" ] && chmod +x "$stage/$exe"
  # Do not record the builder's user name in the archive
  if tar --version | grep -q GNU; then opts=(--owner=0 --group=0 --numeric-owner); else opts=(--uid 0 --gid 0 --numeric-owner); fi
  # Windows file systems have no execute bit, so a package built there would not start on Linux
  case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) opts+=(--mode=a+rx) ;; esac
  tar "${opts[@]}" -czf "dist/$name.tar.gz" -C "dist/work-$rid" "$name"
  out="dist/$name.tar.gz"
fi
echo "Created $out"
