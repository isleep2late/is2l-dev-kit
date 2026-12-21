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
command -v hdiutil >/dev/null 2>&1 || die "hdiutil is missing"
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
trap 'rm -rf "$stage"' EXIT
ditto "$app" "$stage/$NAME.app"
ln -s /Applications "$stage/Applications"
rm -f "$dmg"
codesign --verify --deep --strict "$stage/$NAME.app" || die "the staged copy of the app lost its signature"
hdiutil create -volname "$NAME $version" -srcfolder "$stage" -fs HFS+ -format UDZO -ov "$dmg" >/dev/null || die "hdiutil could not create $dmg"
hdiutil verify "$dmg" >/dev/null 2>&1 || die "$dmg does not verify"
echo "make-dmg: $dmg ($(wc -c < "$dmg" | tr -d " ") bytes, sha256 $(shasum -a 256 "$dmg" | cut -d' ' -f1))"
