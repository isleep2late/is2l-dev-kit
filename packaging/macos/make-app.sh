#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
NAME="IS2L Dev Kit"
EXE=is2l-dev-kit

die() {
	echo "make-app: $*" >&2
	exit 1
}

rid=${1:-}
case "$rid" in
	osx-arm64|osx-x64) ;;
	*) echo "usage: packaging/macos/make-app.sh <osx-arm64|osx-x64>" >&2; exit 2 ;;
esac
[ "$(uname -s)" = Darwin ] || die "the app bundle is made on a Mac"
for t in plutil xattr ditto file lipo; do
	command -v "$t" >/dev/null 2>&1 || die "$t is missing; install the Xcode command-line tools: xcode-select --install"
done

src="${IS2L_MAC_PUBLISH_DIR:-$ROOT/artifacts/desktop/$rid}"
[ -x "$src/$EXE" ] || die "no $src/$EXE; build the package first: ./build.sh desktop $rid"
[ -f "$src/$EXE.dll" ] || die "$src holds a single-file publish; the .app needs the folder publish that ./build.sh desktop $rid makes"

version="$(sed -n 's:.*<KitVersion>\([^<]*\)</KitVersion>.*:\1:p' "$ROOT/Directory.Build.props" | head -1)"
[ -n "$version" ] || die "Directory.Build.props has no KitVersion"
short="$(printf '%s' "$version" | sed -E 's/^([0-9]+(\.[0-9]+){0,2}).*/\1/')"
[[ "$short" =~ ^[0-9]+(\.[0-9]+){0,2}$ ]] || die "KitVersion '$version' does not start with a number"
build="${IS2L_MAC_BUILD_NUMBER:-$(git -C "$ROOT" rev-list --count HEAD 2>/dev/null || echo 1)}"
[[ "$build" =~ ^[0-9]+(\.[0-9]+){0,2}$ ]] || die "IS2L_MAC_BUILD_NUMBER '$build' must be one to three numbers joined by dots"

icon="$ROOT/src/Desktop/Assets/icon.icns"
[ -f "$icon" ] || die "no $icon; run ./build.sh icon"
for f in LICENSE THIRD_PARTY_NOTICES.md; do
	[ -f "$ROOT/$f" ] || die "no $ROOT/$f; the bundle carries the licence and the third-party notices"
done

out="${IS2L_MAC_OUT:-$ROOT/artifacts/platforms/$rid}"
app="$out/$NAME.app"
mkdir -p "$out"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources/app"
ditto "$src" "$app/Contents/MacOS"
symbols="$(find "$app/Contents/MacOS" -type f -name '*.pdb' | wc -l | tr -d ' ')"
find "$app/Contents/MacOS" -type f -name '*.pdb' -delete

moved=0
for d in "$app/Contents/MacOS"/*/; do
	d="${d%/}"
	[ -d "$d" ] && [ ! -L "$d" ] || continue
	macho=0
	while IFS= read -r -d '' f; do
		if file -b "$f" 2>/dev/null | grep -q 'Mach-O'; then
			macho=1
			break
		fi
	done < <(find "$d" -type f -print0)
	[ "$macho" = 0 ] || continue
	base="$(basename "$d")"
	mv "$d" "$app/Contents/Resources/app/$base"
	ln -s "../Resources/app/$base" "$d"
	moved=$((moved + 1))
done
broken="$(find "$app/Contents/MacOS" -type l ! -exec test -e {} \; -print | head -5)"
[ -z "$broken" ] || die "broken links after the layout step: $broken"

sed -e "s|@SHORT_VERSION@|$short|g" -e "s|@BUNDLE_VERSION@|$build|g" "$HERE/Info.plist.in" > "$app/Contents/Info.plist"
plutil -lint "$app/Contents/Info.plist" >/dev/null || die "the generated Info.plist does not parse"
cp -f "$icon" "$app/Contents/Resources/icon.icns"
cp -f "$ROOT/LICENSE" "$ROOT/THIRD_PARTY_NOTICES.md" "$app/Contents/Resources/"
printf 'APPL????' > "$app/Contents/PkgInfo"
chmod +x "$app/Contents/MacOS/$EXE"
[ -f "$app/Contents/MacOS/createdump" ] && chmod +x "$app/Contents/MacOS/createdump"
xattr -cr "$app"
want=arm64
[ "$rid" = osx-x64 ] && want=x86_64
arch="$(lipo -archs "$app/Contents/MacOS/$EXE" 2>/dev/null || echo unknown)"
[ "$arch" = "$want" ] || die "the executable is [$arch], not $want; publish it again with ./build.sh desktop $rid"
programs=0
wrong=""
while IFS= read -r -d '' f; do
	file -b "$f" 2>/dev/null | grep -q 'Mach-O' || continue
	programs=$((programs + 1))
	case " $(lipo -archs "$f" 2>/dev/null) " in
		*" $want "*) ;;
		*) wrong="$wrong ${f#"$app"/}" ;;
	esac
done < <(find "$app/Contents" -type f -print0)
[ -z "$wrong" ] || die "these files hold no $want code:$wrong; build them for $rid (the decompiler library with ./build.sh sleigh $rid) and run ./build.sh desktop $rid again"
echo "make-app: $app"
echo "make-app: version $short ($build), executable $arch, $programs program and library file(s) all with $want code, $(find "$app" -type f | wc -l | tr -d ' ') files, $moved data folder(s) in Contents/Resources/app, linked from Contents/MacOS, $symbols debug symbol file(s) (*.pdb) left out, LICENSE and THIRD_PARTY_NOTICES.md in Contents/Resources"
