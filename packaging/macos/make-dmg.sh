#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
NAME="IS2L Dev Kit"

die() {
	echo "make-dmg: $*" >&2
	exit 1
}

rid=${1:-}
case "$rid" in
	osx-arm64|osx-x64) ;;
	*) echo "usage: packaging/macos/make-dmg.sh <osx-arm64|osx-x64>" >&2; exit 2 ;;
esac
[ "$(uname -s)" = Darwin ] || die "the disk image is made on a Mac"
tool="${IS2L_MAC_DMG_TOOL:-}"
case "$tool" in
	""|hdiutil|diskutil) ;;
	*) die "IS2L_MAC_DMG_TOOL is hdiutil or diskutil, not $tool" ;;
esac
old=0
if command -v hdiutil >/dev/null 2>&1; then old=1; fi
new=0
if diskutil image create from --help >/dev/null 2>&1; then new=1; fi
if [ "$tool" = hdiutil ] && [ "$old" = 0 ]; then die "hdiutil is missing"; fi
if [ "$tool" = diskutil ] && [ "$new" = 0 ]; then die "this macOS has no 'diskutil image create from'"; fi
if [ "$old" = 0 ] && [ "$new" = 0 ]; then die "this Mac has neither hdiutil nor 'diskutil image create from'"; fi
out="${IS2L_MAC_OUT:-$ROOT/artifacts/platforms/$rid}"
app="$out/$NAME.app"
[ -d "$app" ] || die "no $app; run ./build.sh mac-app $rid first"
codesign --verify --deep --strict "$app" || die "$app is not signed; run ./build.sh mac-app $rid"
version="$(sed -n 's:.*<KitVersion>\([^<]*\)</KitVersion>.*:\1:p' "$ROOT/Directory.Build.props" | head -1)"
[ -n "$version" ] || die "Directory.Build.props has no KitVersion"
short="$(printf '%s' "$version" | sed -E 's/^([0-9]+(\.[0-9]+){0,2}).*/\1/')"
have="$(plutil -extract CFBundleShortVersionString raw "$app/Contents/Info.plist")"
[ "$have" = "$short" ] || die "$app is version $have, not $short; run ./build.sh desktop $rid and ./build.sh mac-app $rid again"
dmg="$ROOT/artifacts/platforms/is2l-dev-kit-$version-$rid.dmg"
mkdir -p "$(dirname "$dmg")"
stage="$(mktemp -d)"
said="$(mktemp)"
trap 'rm -rf "$stage" "$said"' EXIT
ditto "$app" "$stage/$NAME.app"
ln -s /Applications "$stage/Applications"
rm -f "$dmg"
codesign --verify --deep --strict "$stage/$NAME.app" || die "the staged copy of the app lost its signature"
made=""
if [ "$tool" != diskutil ] && [ "$old" = 1 ]; then
	if hdiutil create -volname "$NAME $version" -srcfolder "$stage" -fs HFS+ -format UDZO -ov "$dmg" >/dev/null; then
		made="HFS+ image made by hdiutil"
	elif [ "$tool" = hdiutil ] || [ "$new" = 0 ]; then
		die "hdiutil could not create $dmg"
	else
		echo "make-dmg: hdiutil could not create the image; using diskutil image create from" >&2
		rm -f "$dmg"
	fi
fi
if [ -z "$made" ]; then
	if ! diskutil image create from --format UDZO --volumeName "$NAME $version" "$stage" "$dmg" >"$said" 2>&1; then
		tr '\r' '\n' < "$said" | tail -3 >&2
		rm -f "$dmg"
		die "diskutil could not create $dmg"
	fi
	made="APFS image made by diskutil"
fi
if [ "$old" = 1 ]; then
	hdiutil verify "$dmg" >/dev/null 2>&1 || die "$dmg does not verify"
else
	diskutil image info "$dmg" >/dev/null 2>&1 || die "$dmg cannot be read back"
fi
echo "make-dmg: $dmg ($(wc -c < "$dmg" | tr -d " ") bytes, sha256 $(shasum -a 256 "$dmg" | cut -d' ' -f1), $made)"
