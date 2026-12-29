#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CALLER_PWD="$PWD"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

usage() {
	cat <<'TEXT'
usage: ./build.sh desktop [<rid>]                  publish the desktop frame to artifacts/desktop/<rid> (default: this machine)
       ./build.sh proof [-- <FrameProof options>]  build and run tools/FrameProof with the packed example (exit 0 only when every check holds)
       ./build.sh android                          build the Android frame to artifacts/android (debug-signed APK; needs the .NET maui-android
                                                   workload, a JDK and the Android SDK: set ANDROID_HOME, or have it at ~/Android/Sdk)
       ./build.sh ios-sim [<msbuild options>]      on a Mac: build the iOS frame for the simulator to artifacts/ios-sim (Debug, arm64, ad-hoc signature only,
                                                   with the described-panel example built in; needs the .NET maui workload and the Xcode version the
                                                   .NET iOS pack names: set DEVELOPER_DIR)
       ./build.sh ios [<msbuild options>]          on a Mac: compile the iOS frame for devices to artifacts/ios (Release, arm64, unsigned: it cannot be
                                                   installed until it is signed; same needs as ios-sim; -p:KitCompiledInExample=true builds the
                                                   described-panel example in, which a device build leaves out)
       ./build.sh example                          build the hello-panel, host-probe and described-panel examples, pack them and the hello-scripts example to artifacts/plugins
       ./build.sh sleigh [<target>|<rid>]          build the Dev Kit Decompiler library from native/sleigh (linux, windows, macos, android, ios, ios-sim;
                                                   default linux; needs a C++17 compiler and zlib) to native/sleigh/out/<target>. With osx-arm64,
                                                   osx-x64, win-x64 or win-arm64 it goes to native/sleigh/out/macos-<arch> or windows-<arch>, the
                                                   folder desktop <rid> takes it from first (on a Mac the compiler is told the architecture)
       ./build.sh plugin-pack <folder> [<out.is2lplug>] [--sign <p256 key.pem>]
       ./build.sh plugin-pack --trust-line <p256 key.pem> <name>
       ./build.sh icon                             regenerate src/Desktop/Assets/icon.png, icon.ico and icon.icns
       ./build.sh win-zip [<rid>]                  after desktop <rid>: zip artifacts/desktop/<rid> (default win-x64) to
                                                   artifacts/platforms/is2l-dev-kit-<version>-<rid>.zip (unsigned; works on any system with python3)
       ./build.sh mac-app [<rid>]                  on a Mac, after desktop: make and sign artifacts/platforms/<rid>/IS2L Dev Kit.app (ad-hoc
                                                   signature unless IS2L_MAC_SIGN_ID names a Developer ID Application identity)
       ./build.sh mac-dmg [<rid>]                  on a Mac, after mac-app: make artifacts/platforms/is2l-dev-kit-<version>-<rid>.dmg
       ./build.sh clean
TEXT
}

host_rid() {
	local os arch
	case "$(uname -s)" in
		Linux) os=linux ;;
		Darwin) os=osx ;;
		MINGW*|MSYS*|CYGWIN*) os=win ;;
		*) echo "build.sh: unknown system $(uname -s); pass a runtime id such as linux-x64" >&2; exit 2 ;;
	esac
	case "$(uname -m)" in
		x86_64|amd64) arch=x64 ;;
		aarch64|arm64) arch=arm64 ;;
		*) echo "build.sh: unknown machine $(uname -m); pass a runtime id such as linux-x64" >&2; exit 2 ;;
	esac
	echo "$os-$arch"
}

pack_example() {
	local stage="$ROOT/artifacts/plugins/hello-panel"
	dotnet build "$ROOT/plugins/examples/hello-panel/HelloPanel.csproj" -c Release
	rm -rf "$stage"
	mkdir -p "$stage"
	cp "$ROOT/plugins/examples/hello-panel/bin/Release/net10.0/HelloPanel.dll" "$stage/"
	cp "$ROOT/plugins/examples/hello-panel/plugin.json" "$stage/"
	python3 "$ROOT/tools/plugins/pack.py" "$stage" "$ROOT/artifacts/plugins/"
	python3 "$ROOT/tools/plugins/pack.py" "$ROOT/plugins/examples/hello-scripts" "$ROOT/artifacts/plugins/"
	local probe="$ROOT/artifacts/plugins/host-probe"
	dotnet build "$ROOT/plugins/examples/host-probe/HostProbe.csproj" -c Release
	rm -rf "$probe"
	mkdir -p "$probe"
	cp "$ROOT/plugins/examples/host-probe/bin/Release/net10.0/HostProbe.dll" "$ROOT/plugins/examples/host-probe/plugin.json" "$probe/"
	python3 "$ROOT/tools/plugins/pack.py" "$probe" "$ROOT/artifacts/plugins/"
	local described="$ROOT/artifacts/plugins/described-panel"
	dotnet build "$ROOT/plugins/examples/described-panel/DescribedPanel.csproj" -c Release
	rm -rf "$described"
	mkdir -p "$described"
	cp "$ROOT/plugins/examples/described-panel/bin/Release/net10.0/DescribedPanel.dll" "$ROOT/plugins/examples/described-panel/plugin.json" "$described/"
	cp -r "$ROOT/plugins/examples/described-panel/pictures" "$described/"
	python3 "$ROOT/tools/plugins/pack.py" "$described" "$ROOT/artifacts/plugins/"
}

sleigh_folders() {
	case "$1" in
		linux-*) echo linux ;;
		win-x64) echo windows-x64 windows ;;
		win-*) echo "windows-${1#win-}" ;;
		osx-*) echo "macos-${1#osx-}" macos ;;
		*) echo "" ;;
	esac
}

sleigh_fits() {
	local want
	case "$2" in
		osx-arm64) want=arm64 ;;
		osx-x64) want=x86_64 ;;
		*) return 0 ;;
	esac
	command -v lipo >/dev/null 2>&1 || return 0
	case " $(lipo -archs "$1" 2>/dev/null) " in
		*" $want "*) return 0 ;;
	esac
	return 1
}

ios_build() {
	local name="$1" config="$2" rid="$3"
	shift 3
	[ "$(uname -s)" = Darwin ] || { echo "build.sh $name: the iOS frame is built on a Mac with Xcode; this is $(uname -s)" >&2; exit 2; }
	local dev version app out="$ROOT/artifacts/$name"
	dev="${DEVELOPER_DIR:-$(xcode-select -p 2>/dev/null || true)}"
	version="$(DEVELOPER_DIR="$dev" xcodebuild -version 2>/dev/null | head -1 || true)"
	[ -n "$version" ] || { echo "build.sh $name: no Xcode at ${dev:-?}; install Xcode, or set DEVELOPER_DIR to <Xcode app>/Contents/Developer" >&2; exit 2; }
	echo "$name: using $version at $dev; the .NET iOS pack names the Xcode version it needs, set DEVELOPER_DIR to use another one"
	rm -rf "$out" "$ROOT/src/iOS/bin/$config/net10.0-ios/$rid"
	mkdir -p "$out"
	DEVELOPER_DIR="$dev" dotnet build "$ROOT/src/iOS/iOS.csproj" -f net10.0-ios -c "$config" -p:RuntimeIdentifier="$rid" "$@"
	app="$ROOT/src/iOS/bin/$config/net10.0-ios/$rid/Is2l.DevKit.app"
	[ -d "$app" ] || { echo "build.sh $name: the build made no $app" >&2; exit 1; }
	ditto "$app" "$out/Is2l.DevKit.app"
}

cmd="${1:-}"
[ $# -gt 0 ] && shift

case "$cmd" in
	desktop)
		rid="${1:-$(host_rid)}"
		out="$ROOT/artifacts/desktop/$rid"
		rm -rf "$out"
		dotnet publish "$ROOT/src/Desktop/Desktop.csproj" -c Release -r "$rid" --self-contained true -o "$out"
		cp -r "$ROOT/plugins/samples/sleigh-languages" "$out/sleigh-languages"
		folders="$(sleigh_folders "$rid")"
		lib=""
		unfit=""
		for d in $folders; do
			for f in "$ROOT/native/sleigh/out/$d"/libis2l_sleigh.so "$ROOT/native/sleigh/out/$d"/is2l_sleigh.dll "$ROOT/native/sleigh/out/$d"/libis2l_sleigh.dylib; do
				[ -z "$lib" ] && [ -f "$f" ] || continue
				if sleigh_fits "$f" "$rid"; then lib="$f"; else unfit="$f"; fi
			done
		done
		[ -z "$unfit" ] || echo "desktop: native/sleigh/out/$(basename "$(dirname "$unfit")")/$(basename "$unfit") is not built for $rid and is left out"
		if [ -n "$lib" ]; then
			cp "$lib" "$ROOT/native/sleigh/ghidra/LICENSE" "$out/"
			mv "$out/LICENSE" "$out/LICENSE.ghidra"
			echo "desktop: decompiler library $(basename "$lib") included from native/sleigh/out/$(basename "$(dirname "$lib")")"
		else
			hint="$rid"
			case "$rid" in linux-*) hint=linux ;; esac
			[ -n "$folders" ] || hint="<target>"
			looked="${folders// /, }"
			echo "desktop: no decompiler library for $rid in native/sleigh/out (looked in: ${looked:-no folder, the platform is not known}); run ./build.sh sleigh $hint first to include it (the Decompiler panel says it is missing otherwise)"
		fi
		echo "desktop: $out"
		;;
	proof)
		dotnet build "$ROOT/tools/FrameProof/FrameProof.csproj" -c Release
		if [ "${1:-}" = "--" ]; then
			shift
			dotnet "$ROOT/tools/FrameProof/bin/Release/net10.0/FrameProof.dll" "$@"
		else
			pack_example
			dotnet "$ROOT/tools/FrameProof/bin/Release/net10.0/FrameProof.dll" --example "$ROOT/artifacts/plugins/example.hello-panel-1.0.0.is2lplug" --probe "$ROOT/artifacts/plugins/example.host-probe-1.0.1.is2lplug"
		fi
		;;
	example)
		pack_example
		;;
	sleigh)
		target="${1:-linux}"
		dir=""
		case "$target" in
			osx-arm64) dir=macos-arm64; target=macos; export IS2L_SLEIGH_CXXFLAGS="-arch arm64 ${IS2L_SLEIGH_CXXFLAGS:-}" ;;
			osx-x64) dir=macos-x64; target=macos; export IS2L_SLEIGH_CXXFLAGS="-arch x86_64 ${IS2L_SLEIGH_CXXFLAGS:-}" ;;
			win-x64|win-arm64) dir="windows-${target#win-}"; target=windows ;;
		esac
		if [ "$target" = macos ]; then export MACOSX_DEPLOYMENT_TARGET="${MACOSX_DEPLOYMENT_TARGET:-12.0}"; fi
		IS2L_SLEIGH_TARGET="$target" bash "$ROOT/native/sleigh/build.sh" ${dir:+"$ROOT/native/sleigh/out/$dir"}
		;;
	plugin-pack)
		(cd "$CALLER_PWD" && python3 "$ROOT/tools/plugins/pack.py" "$@")
		;;
	android)
		sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}}"
		[ -d "$sdk" ] || { echo "build.sh android: no Android SDK at $sdk; set ANDROID_HOME" >&2; exit 2; }
		command -v java >/dev/null 2>&1 || { echo "build.sh android: no java on PATH; the Android build needs a JDK" >&2; exit 2; }
		[ -n "${JAVA_HOME:-}" ] || export JAVA_HOME="$(dirname "$(dirname "$(readlink -f "$(command -v java)")")")"
		out="$ROOT/artifacts/android"
		rm -rf "$out"
		mkdir -p "$out"
		if ! dotnet build "$ROOT/src/Android/Android.csproj" -c Release -f net10.0-android -p:AndroidSdkDirectory="$sdk"; then
			echo "build.sh android: the build failed. If it says Build FAILED with 0 errors right after the C# compile, the per-ABI inner build could not write" >&2
			echo "  its state (the Android tooling writes under \$HOME/.local/share and the temp folder); run it where \$HOME and \$TMPDIR are writable." >&2
			exit 1
		fi
		cp "$ROOT/src/Android/bin/Release/net10.0-android/com.isleep2late.devkit-Signed.apk" "$out/is2l-dev-kit.apk"
		echo "android: $out/is2l-dev-kit.apk (signed with this machine's Android debug key, not a release key)"
		;;
	ios-sim)
		ios_build ios-sim Debug iossimulator-arm64 -p:KitCompiledInExample=true "$@"
		sim_app="$ROOT/artifacts/ios-sim/Is2l.DevKit.app"
		while IFS= read -r -d '' f; do
			codesign --force --sign - --timestamp=none "$f" 2>/dev/null || { echo "ios-sim: codesign could not sign $f" >&2; exit 1; }
		done < <(find "$sim_app" -type f \( -name '*.dylib' -o -path '*.framework/*' \) ! -name '*.plist' -print0)
		codesign --force --sign - --timestamp=none "$sim_app" 2>/dev/null || { echo "ios-sim: codesign could not sign $sim_app" >&2; exit 1; }
		codesign --verify --strict "$sim_app" || { echo "ios-sim: $sim_app does not verify after ad-hoc signing" >&2; exit 1; }
		echo "ios-sim: $ROOT/artifacts/ios-sim/Is2l.DevKit.app (for the simulator only)"
		;;
	ios)
		ios_build ios Release ios-arm64 -p:EnableCodeSigning=false -p:CodesignRequireProvisioningProfile=false "$@"
		echo "ios: $ROOT/artifacts/ios/Is2l.DevKit.app (unsigned: it cannot be installed on a device until it is signed)"
		;;
	icon)
		python3 "$ROOT/tools/icon/make_icon.py"
		;;
	win-zip)
		rid="${1:-win-x64}"
		case "$rid" in win-*) ;; *) echo "win-zip: the platform is win-x64 or win-arm64, not $rid" >&2; exit 2 ;; esac
		src="$ROOT/artifacts/desktop/$rid"
		[ -f "$src/is2l-dev-kit.exe" ] || { echo "win-zip: no $src/is2l-dev-kit.exe; run ./build.sh desktop $rid first" >&2; exit 2; }
		version="$(sed -n 's:.*<KitVersion>\(.*\)</KitVersion>.*:\1:p' "$ROOT/Directory.Build.props" | head -1)"
		[ -n "$version" ] || { echo "win-zip: no KitVersion in Directory.Build.props" >&2; exit 1; }
		name="is2l-dev-kit-$version-$rid"
		mkdir -p "$ROOT/artifacts/platforms"
		rm -f "$ROOT/artifacts/platforms/$name.zip"
		for f in LICENSE THIRD_PARTY_NOTICES.md; do
			[ -f "$ROOT/$f" ] || { echo "win-zip: no $ROOT/$f; the zip carries the licence and the third-party notices" >&2; exit 1; }
		done
		python3 - "$src" "$ROOT/artifacts/platforms/$name.zip" "$name" "$ROOT/LICENSE" "$ROOT/THIRD_PARTY_NOTICES.md" <<'PY'
import os, sys, zipfile
src, out, name = sys.argv[1:4]
notices = sys.argv[4:]
symbols = 0
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for folder, dirs, files in os.walk(src):
        dirs.sort()
        for f in sorted(files):
            if f.lower().endswith(".pdb"):
                symbols += 1
                continue
            full = os.path.join(folder, f)
            z.write(full, name + "/" + os.path.relpath(full, src).replace(os.sep, "/"))
    for full in notices:
        if not os.path.exists(os.path.join(src, os.path.basename(full))):
            z.write(full, name + "/" + os.path.basename(full))
print(f"win-zip: {out} ({os.path.getsize(out)} bytes, unsigned, not run by this command; {symbols} debug symbol file(s) (*.pdb) left out; LICENSE and THIRD_PARTY_NOTICES.md beside the program)")
PY
		;;
	mac-app)
		rid="${1:-$(host_rid)}"
		bash "$ROOT/packaging/macos/make-app.sh" "$rid"
		bash "$ROOT/packaging/macos/sign.sh" "${IS2L_MAC_OUT:-$ROOT/artifacts/platforms/$rid}/IS2L Dev Kit.app"
		;;
	mac-dmg)
		rid="${1:-$(host_rid)}"
		bash "$ROOT/packaging/macos/make-dmg.sh" "$rid"
		;;
	clean)
		rm -rf "$ROOT/artifacts"
		find "$ROOT" -type d \( -name bin -o -name obj \) -not -path "$ROOT/.git/*" -prune -exec rm -rf {} +
		;;
	""|-h|--help|help)
		usage
		;;
	*)
		usage >&2
		exit 2
		;;
esac
