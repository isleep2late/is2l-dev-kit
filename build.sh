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
       ./build.sh example                          build the hello-panel example and pack it to artifacts/plugins
       ./build.sh plugin-pack <folder> [<out.is2lplug>] [--sign <p256 key.pem>]
       ./build.sh plugin-pack --trust-line <p256 key.pem> <name>
       ./build.sh icon                             regenerate src/Desktop/Assets/icon.png and icon.ico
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
}

cmd="${1:-}"
[ $# -gt 0 ] && shift

case "$cmd" in
	desktop)
		rid="${1:-$(host_rid)}"
		out="$ROOT/artifacts/desktop/$rid"
		rm -rf "$out"
		dotnet publish "$ROOT/src/Desktop/Desktop.csproj" -c Release -r "$rid" --self-contained true -o "$out"
		echo "desktop: $out"
		;;
	proof)
		dotnet build "$ROOT/tools/FrameProof/FrameProof.csproj" -c Release
		if [ "${1:-}" = "--" ]; then
			shift
			dotnet "$ROOT/tools/FrameProof/bin/Release/net10.0/FrameProof.dll" "$@"
		else
			pack_example
			dotnet "$ROOT/tools/FrameProof/bin/Release/net10.0/FrameProof.dll" --example "$ROOT/artifacts/plugins/example.hello-panel-1.0.0.is2lplug"
		fi
		;;
	example)
		pack_example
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
		dotnet build "$ROOT/src/Android/Android.csproj" -c Release -f net10.0-android -p:AndroidSdkDirectory="$sdk"
		cp "$ROOT/src/Android/bin/Release/net10.0-android/com.isleep2late.devkit-Signed.apk" "$out/is2l-dev-kit.apk"
		echo "android: $out/is2l-dev-kit.apk (signed with this machine's Android debug key, not a release key)"
		;;
	icon)
		python3 "$ROOT/tools/icon/make_icon.py"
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
