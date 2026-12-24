#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PLATFORMS="macos-arm64 macos-x64 windows-x64 windows-arm64 ios"
VERSION=""
STAMP=""
SUMMARY=""
MADE=""

usage() {
	cat <<'TEXT'
usage: tools/release.sh <macos-arm64|macos-x64|windows-x64|windows-arm64|ios|all>

Builds the release package of one platform from this checkout: the proof first, then the ./build.sh targets
of that platform in order. It stops at the first step that fails, checks the package and prints its version,
size and sha256. The version is read from the build; this script holds none.

  macos-arm64    proof, sleigh osx-arm64, desktop osx-arm64, mac-app osx-arm64, mac-dmg osx-arm64
                 -> artifacts/platforms/is2l-dev-kit-<version>-osx-arm64.dmg
  macos-x64      the same with osx-x64
                 -> artifacts/platforms/is2l-dev-kit-<version>-osx-x64.dmg
  windows-x64    proof, desktop win-x64, win-zip win-x64
                 -> artifacts/platforms/is2l-dev-kit-<version>-win-x64.zip
  windows-arm64  the same with win-arm64
                 -> artifacts/platforms/is2l-dev-kit-<version>-win-arm64.zip
  ios            proof, ios -> artifacts/ios/Is2l.DevKit.app, zipped as it is to
                 artifacts/platforms/is2l-dev-kit-<version>-ios-arm64-unsigned.zip
  all            the proof once, then every platform above in that order

Needs: the .NET SDK that global.json names and python3 for every platform; a Mac with the Xcode command-line
tools for macos-* (a C++17 compiler and zlib build the decompiler library); for ios a Mac, the .NET maui
workload and the Xcode version the .NET iOS pack names (set DEVELOPER_DIR to <Xcode app>/Contents/Developer
when that is not the selected Xcode). For the Windows packages this script asks for no Mac; they were built on
a Mac, and this text knows of no build of them on another system. They hold the decompiler library only when
native/sleigh/out/windows-<x64|arm64>/is2l_sleigh.dll was built before, and the result says whether it is in
the zip. IS2L_RELEASE_NEED_DECOMPILER=1 makes a Windows package without it a failure.

A run that stops, at a failing step or check or because it was ended by a signal (Ctrl-C, kill, a closed
terminal), renames the package it had written by then to <name>.rejected. A signal is acted on when the step
that is running has ended.

Signing: this script signs nothing itself. ./build.sh mac-app signs the macOS bundle ad hoc unless
IS2L_MAC_SIGN_ID names a Developer ID Application identity; the Windows zips and the iOS app are not signed,
and the iOS app cannot be installed on a device until it is signed.
TEXT
}

say() {
	echo "release: $*"
}

reject() {
	if [ -n "$MADE" ] && [ -f "$MADE" ]; then
		mv -f "$MADE" "$MADE.rejected"
		echo "release: the package this failed run left was renamed to ${MADE#"$ROOT/"}.rejected, so that it is not taken for the result" >&2
	fi
}

die() {
	echo "release: STOPPED: $*" >&2
	reject
	exit 1
}

stopped() {
	echo "release: STOPPED: the run was ended by the signal $1; no later step was run and no package is reported" >&2
	reject
	exit "$2"
}

run() {
	local label="$1" t0 rc=0
	shift
	say "step $label: ${*#"$ROOT/"}"
	t0=$(date +%s)
	"$@" || rc=$?
	if [ "$rc" != 0 ]; then
		echo "release: STOPPED: step $label failed with exit code $rc after $(($(date +%s) - t0)) s; no later step was run and no package is reported" >&2
		reject
		exit "$rc"
	fi
	say "step $label: done in $(($(date +%s) - t0)) s"
}

sha256_of() {
	if command -v shasum >/dev/null 2>&1; then
		shasum -a 256 "$1" | cut -d' ' -f1
	else
		sha256sum "$1" | cut -d' ' -f1
	fi
}

short_of() {
	printf '%s' "$1" | sed -E 's/^([0-9]+(\.[0-9]+){0,2}).*/\1/'
}

ask_version() {
	local exe="$1" home out pid n=0
	home="$(mktemp -d)"
	out="$(mktemp)"
	HOME="$home" ALSOFT_DRIVERS=null "$exe" --version >"$out" 2>/dev/null &
	pid=$!
	while kill -0 "$pid" 2>/dev/null; do
		n=$((n + 1))
		if [ "$n" -gt 60 ]; then
			kill "$pid" 2>/dev/null || true
			break
		fi
		sleep 1
	done
	wait "$pid" 2>/dev/null || true
	sed -n '1s/^.* \([^ :]*\): frame .*$/\1/p' "$out"
	rm -rf "$home" "$out"
}

package() {
	local platform="$1" file="$2" secs="$3" bytes sum line
	shift 3
	[ -f "$file" ] || die "$platform: the steps ended without $file"
	[ -s "$file" ] || die "$platform: $file is empty"
	[ "$file" -nt "$STAMP" ] || die "$platform: $file is older than this run, so this run did not make it"
	case "$(basename "$file")" in
		*"-$VERSION-"*) ;;
		*) die "$platform: the name of $(basename "$file") does not carry $VERSION, the version the build reports" ;;
	esac
	bytes="$(wc -c < "$file" | tr -d ' ')"
	sum="$(sha256_of "$file")"
	[ -n "$sum" ] || die "$platform: no sha256 of $file"
	say "$platform: package ${file#"$ROOT/"}"
	say "$platform:   version $VERSION"
	say "$platform:   size    $bytes bytes"
	say "$platform:   sha256  $sum"
	for line in "$@"; do
		say "$platform:   $line"
	done
	say "$platform:   time    $secs s after the proof"
	MADE=""
	SUMMARY="$SUMMARY$platform  $VERSION  $bytes bytes  sha256 $sum  $(basename "$file")"$'\n'
}

macos() {
	local arch="$1" rid="osx-$1" t0 app dmg exe want have asked machine signature answer
	[ "$(uname -s)" = Darwin ] || die "macos-$arch: the macOS package is made on a Mac; this is $(uname -s)"
	if [ -n "${IS2L_MAC_OUT:-}" ] || [ -n "${IS2L_MAC_PUBLISH_DIR:-}" ]; then
		die "macos-$arch: IS2L_MAC_OUT and IS2L_MAC_PUBLISH_DIR move the bundle away from where a release is checked; unset them"
	fi
	dmg="$ROOT/artifacts/platforms/is2l-dev-kit-$VERSION-$rid.dmg"
	rm -f "$dmg" "$dmg.rejected"
	MADE="$dmg"
	t0=$(date +%s)
	run "sleigh $rid" "$ROOT/build.sh" sleigh "$rid"
	run "desktop $rid" "$ROOT/build.sh" desktop "$rid"
	run "mac-app $rid" "$ROOT/build.sh" mac-app "$rid"
	run "mac-dmg $rid" "$ROOT/build.sh" mac-dmg "$rid"
	app="$ROOT/artifacts/platforms/$rid/IS2L Dev Kit.app"
	exe="$app/Contents/MacOS/is2l-dev-kit"
	[ -x "$exe" ] || die "macos-$arch: no $exe"
	codesign --verify --deep --strict "$app" || die "macos-$arch: the signature of $app does not verify"
	want="$(short_of "$VERSION")"
	have="$(plutil -extract CFBundleShortVersionString raw "$app/Contents/Info.plist")"
	[ "$have" = "$want" ] || die "macos-$arch: the bundle says version $have, the build reports $VERSION ($want)"
	[ -f "$app/Contents/MacOS/libis2l_sleigh.dylib" ] || die "macos-$arch: the bundle holds no decompiler library (libis2l_sleigh.dylib)"
	machine="$(uname -m)"
	[ "$machine" = x86_64 ] && machine=x64
	answer="$(ask_version "$exe")"
	if [ -n "$answer" ]; then
		[ "$answer" = "$VERSION" ] || die "macos-$arch: the program answers version $answer, the build reports $VERSION"
		asked="the program in the bundle answers --version with $answer"
	elif [ "$machine" = "$arch" ]; then
		die "macos-$arch: the program in the bundle gave no answer to --version"
	elif [ "$arch" = x64 ] && arch -x86_64 /usr/bin/true >/dev/null 2>&1; then
		die "macos-$arch: the program in the bundle gave no answer to --version, and this $machine machine runs x64 code (arch -x86_64 /usr/bin/true succeeds)"
	else
		asked="the program was not asked for its version: this $machine machine does not run $arch code"
	fi
	signature="$(codesign -dv --verbose=2 "$app" 2>&1 | grep -E '^(Signature|Authority|TeamIdentifier)=' | tr '\n' ' ' || true)"
	case "$signature" in
		*Signature=adhoc*) signature="ad hoc (good for the Mac that built it; not a release signature, cannot be notarized)" ;;
		"") signature="unknown: codesign names no signature" ;;
	esac
	package "macos-$arch" "$dmg" "$(($(date +%s) - t0))" \
		"bundle  version $have, signature verifies" \
		"signed  $signature" \
		"asked   $asked" \
		"holds   the decompiler library"
}

windows() {
	local arch="$1" rid="win-$1" t0 name zip found count library signed
	name="is2l-dev-kit-$VERSION-$rid"
	zip="$ROOT/artifacts/platforms/$name.zip"
	rm -f "$zip" "$zip.rejected"
	MADE="$zip"
	t0=$(date +%s)
	run "desktop $rid" "$ROOT/build.sh" desktop "$rid"
	run "win-zip $rid" "$ROOT/build.sh" win-zip "$rid"
	[ -f "$zip" ] || die "windows-$arch: the steps ended without $zip"
	found="$(python3 - "$zip" "$name" "$arch" <<'PY'
import struct, sys, zipfile
path, name, arch = sys.argv[1:4]
want = {"x64": 0x8664, "arm64": 0xAA64}[arch]
def machine(data):
    if data[:2] != b"MZ":
        return None
    at = struct.unpack_from("<I", data, 0x3C)[0]
    if data[at:at + 4] != b"PE\0\0":
        return None
    return struct.unpack_from("<H", data, at + 4)[0]
def signature_bytes(data):
    optional = struct.unpack_from("<I", data, 0x3C)[0] + 24
    directories = optional + (112 if struct.unpack_from("<H", data, optional)[0] == 0x20B else 96)
    return struct.unpack_from("<II", data, directories + 32)[1]
with zipfile.ZipFile(path) as z:
    bad = z.testzip()
    if bad is not None:
        sys.exit(f"the zip is damaged at {bad}")
    names = set(z.namelist())
    exe = name + "/is2l-dev-kit.exe"
    if exe not in names:
        sys.exit(f"the zip holds no {exe}")
    program = z.read(exe)
    got = machine(program)
    if got != want:
        sys.exit(f"is2l-dev-kit.exe is built for machine {got!r}, not {want:#x} ({arch})")
    for needed in ("LICENSE", "THIRD_PARTY_NOTICES.md"):
        if name + "/" + needed not in names:
            sys.exit(f"the zip holds no {needed}")
    lib = name + "/is2l_sleigh.dll"
    state = "no"
    if lib in names:
        got = machine(z.read(lib))
        if got != want:
            sys.exit(f"is2l_sleigh.dll is built for machine {got!r}, not {want:#x} ({arch})")
        state = "yes"
    print(f"{len(names)} {state} {signature_bytes(program)}")
PY
)" || die "windows-$arch: the check of $zip failed (see the line above)"
	read -r count library signed <<<"$found"
	if [ "$library" = yes ]; then
		library="holds the decompiler library (is2l_sleigh.dll, built for $arch)"
	else
		[ "${IS2L_RELEASE_NEED_DECOMPILER:-}" != 1 ] || die "windows-$arch: $zip holds no decompiler library and IS2L_RELEASE_NEED_DECOMPILER=1 asks for it; build native/sleigh/out/windows-$arch/is2l_sleigh.dll first"
		library="NO decompiler library in it (no native/sleigh/out/windows-$arch/is2l_sleigh.dll was built; the Decompiler panel says it is missing)"
	fi
	if [ "$signed" = 0 ]; then
		signed="no: is2l-dev-kit.exe carries no signature"
	else
		signed="is2l-dev-kit.exe carries a signature of $signed bytes; this script does not judge it, check it on Windows with signtool verify"
	fi
	package "windows-$arch" "$zip" "$(($(date +%s) - t0))" \
		"zip     reads back whole, is2l-dev-kit.exe is built for $arch, $count files; $library" \
		"signed  $signed" \
		"asked   the program was not asked for its version: a Windows program does not run here; the build stops when the program's version differs from the build's"
}

ios() {
	local t0 app zip want have exe archs signature
	[ "$(uname -s)" = Darwin ] || die "ios: the iOS app is built on a Mac with Xcode; this is $(uname -s)"
	zip="$ROOT/artifacts/platforms/is2l-dev-kit-$VERSION-ios-arm64-unsigned.zip"
	rm -f "$zip" "$zip.rejected"
	MADE="$zip"
	rm -rf "$ROOT/src/iOS/obj"
	say "ios: src/iOS/obj removed first: an app built over the object folder of an earlier build held one file less than one built from a clean checkout"
	t0=$(date +%s)
	run "ios" "$ROOT/build.sh" ios
	app="$ROOT/artifacts/ios/Is2l.DevKit.app"
	[ -f "$app/Info.plist" ] || die "ios: no $app/Info.plist"
	want="$(short_of "$VERSION")"
	have="$(plutil -extract CFBundleShortVersionString raw "$app/Info.plist")"
	[ "$have" = "$want" ] || die "ios: the app says version $have, the build reports $VERSION ($want)"
	exe="$(plutil -extract CFBundleExecutable raw "$app/Info.plist")"
	archs="$(lipo -archs "$app/$exe" 2>/dev/null || echo unknown)"
	[ "$archs" = arm64 ] || die "ios: $app/$exe holds [$archs] code, not arm64"
	if [ -d "$app/_CodeSignature" ] || [ -f "$app/embedded.mobileprovision" ]; then
		signature="$(codesign -dv --verbose=2 "$app" 2>&1 | grep -E '^(Signature|Authority|TeamIdentifier)=' | tr '\n' ' ' || true)"
		signature="${signature:-a signature folder or a profile is in the app, and codesign names no signature}"
	else
		signature="no: the app has no signature folder and no provisioning profile, so no device installs it until it is signed"
	fi
	mkdir -p "$ROOT/artifacts/platforms"
	ditto -c -k --keepParent "$app" "$zip" || die "ios: ditto could not zip $app"
	package "ios" "$zip" "$(($(date +%s) - t0))" \
		"app     version $have, executable $exe with arm64 code, $(find "$app" -type f | wc -l | tr -d ' ') files" \
		"signed  $signature" \
		"asked   the program was not started: a device build runs on a device only"
}

platform() {
	case "$1" in
		macos-arm64) macos arm64 ;;
		macos-x64) macos x64 ;;
		windows-x64) windows x64 ;;
		windows-arm64) windows arm64 ;;
		ios) ios ;;
	esac
}

target="${1:-}"
case "$target" in
	-h|--help|help) usage; exit 0 ;;
esac
if [ $# -ne 1 ]; then
	usage >&2
	exit 2
fi
case " $PLATFORMS all " in
	*" $target "*) ;;
	*) usage >&2; exit 2 ;;
esac
for t in dotnet python3; do
	command -v "$t" >/dev/null 2>&1 || die "$t is not on PATH"
done
command -v shasum >/dev/null 2>&1 || command -v sha256sum >/dev/null 2>&1 || die "neither shasum nor sha256sum is on PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
STAMP="$(mktemp)"
trap 'rm -f "$STAMP"' EXIT
trap 'stopped HUP 129' HUP
trap 'stopped INT 130' INT
trap 'stopped TERM 143' TERM
VERSION="$(dotnet msbuild "$ROOT/src/Desktop/Desktop.csproj" -nologo -getProperty:KitVersion 2>/dev/null | tr -d '[:space:]' || true)"
[ -n "$VERSION" ] || die "the build reports no version (dotnet msbuild src/Desktop/Desktop.csproj -getProperty:KitVersion gave nothing)"
start=$(date +%s)
say "$target at $(git -C "$ROOT" rev-parse --short HEAD 2>/dev/null || echo 'no git commit'), version $VERSION as the build reports it (the KitVersion property)"
if [ -n "$(git -C "$ROOT" status --porcelain 2>/dev/null || true)" ]; then
	say "note: this checkout has changes that are not committed; a release is built from a clean checkout"
fi
sleep 1
run proof "$ROOT/build.sh" proof
if [ "$target" = all ]; then
	for p in $PLATFORMS; do
		platform "$p"
	done
else
	platform "$target"
fi
say "finished in $(($(date +%s) - start)) s; every step ended with exit code 0 and every check held"
printf '%s' "$SUMMARY" | while IFS= read -r line; do
	say "result  $line"
done
