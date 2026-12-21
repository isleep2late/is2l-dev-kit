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
       ./build.sh example                          build the hello-panel and host-probe examples, pack them and the hello-scripts example to artifacts/plugins
       ./build.sh sleigh [<target>]                build the Dev Kit Decompiler library from native/sleigh (linux, windows, macos, android, ios, ios-sim;
                                                   default linux; needs a C++17 compiler and zlib) to native/sleigh/out/<target>
       ./build.sh plugin-pack <folder> [<out.is2lplug>] [--sign <p256 key.pem>]
       ./build.sh plugin-pack --trust-line <p256 key.pem> <name>
       ./build.sh icon                             regenerate src/Desktop/Assets/icon.png, icon.ico and icon.icns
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
}

sleigh_target() {
	case "$1" in
		linux-*) echo linux ;;
		win-*) echo windows ;;
		osx-*) echo macos ;;
		*) echo "" ;;
	esac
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
		target="$(sleigh_target "$rid")"
		lib=""
		[ -n "$target" ] && for f in "$ROOT/native/sleigh/out/$target"/libis2l_sleigh.so "$ROOT/native/sleigh/out/$target"/is2l_sleigh.dll "$ROOT/native/sleigh/out/$target"/libis2l_sleigh.dylib; do
			[ -f "$f" ] && lib="$f"
		done
		if [ -n "$lib" ]; then
			cp "$lib" "$ROOT/native/sleigh/ghidra/LICENSE" "$out/"
			mv "$out/LICENSE" "$out/LICENSE.ghidra"
			echo "desktop: decompiler library $(basename "$lib") included"
		else
			echo "desktop: no decompiler library in native/sleigh/out/${target:-?}; run ./build.sh sleigh ${target:-<target>} first to include it (the Decompiler panel says it is missing otherwise)"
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
		if [ "${1:-linux}" = macos ]; then export MACOSX_DEPLOYMENT_TARGET="${MACOSX_DEPLOYMENT_TARGET:-12.0}"; fi
		IS2L_SLEIGH_TARGET="${1:-linux}" bash "$ROOT/native/sleigh/build.sh"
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
	icon)
		python3 "$ROOT/tools/icon/make_icon.py"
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
