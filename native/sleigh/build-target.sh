#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
target="${1:?usage: build-target.sh linux-x64|linux-arm64|android-arm64-v8a|android-x86_64|windows-x64|ios-arm64-static|iossim-arm64-static [out]}"
out="${2:-$here/out/$target}"
inc="-I$here/ghidra -I$here/../include"
flags="-O2 -std=c++17 -fvisibility=hidden -w"
kind=shared
ext=so
link_extra="-lz"
ar="${AR:-ar}"
case "$target" in
  linux-x64) cxx="${CXX:-g++}"; flags="$flags -fPIC";;
  linux-arm64) cxx="${CXX:-aarch64-linux-gnu-g++}"; flags="$flags -fPIC";;
  android-arm64-v8a|android-x86_64)
    ndk="${ANDROID_NDK_HOME:?set ANDROID_NDK_HOME}"
    abi=aarch64-linux-android; [ "$target" = android-x86_64 ] && abi=x86_64-linux-android
    cxx="$ndk/toolchains/llvm/prebuilt/linux-x86_64/bin/${abi}24-clang++"
    flags="$flags -fPIC"
    link_extra="-lz -static-libstdc++ -Wl,-z,max-page-size=16384";;
  windows-x64)
    cxx="${CXX:-x86_64-w64-mingw32-g++}"; ext=dll
    zlib="${ZLIB_MINGW:-}"
    if [ -z "$zlib" ]; then
      for z in /usr/x86_64-w64-mingw32 /usr/x86_64-w64-mingw32/sys-root/mingw /mingw64 /ucrt64; do
        [ -f "$z/include/zlib.h" ] && { zlib="$z"; break; }
      done
    fi
    [ -n "$zlib" ] || { echo "build-target.sh windows-x64: no mingw zlib found; set ZLIB_MINGW to a prefix holding include/zlib.h and lib/libz.a" >&2; exit 2; }
    [ -f "$zlib/include/zlib.h" ] || { echo "build-target.sh windows-x64: ZLIB_MINGW=$zlib has no include/zlib.h" >&2; exit 2; }
    { [ -f "$zlib/lib/libz.a" ] || [ -f "$zlib/lib/libzlibstatic.a" ]; } || { echo "build-target.sh windows-x64: ZLIB_MINGW=$zlib has no lib/libz.a" >&2; exit 2; }
    inc="$inc -I$zlib/include"
    link_extra="$here/is2l_sleigh.def -Wl,--exclude-all-symbols -L$zlib/lib -Wl,-Bstatic -lz -static-libgcc -static-libstdc++ -Wl,-Bdynamic -lpsapi";;
  ios-arm64-static|iossim-arm64-static)
    sdk=iphoneos; tgt=arm64-apple-ios15.0
    [ "$target" = iossim-arm64-static ] && { sdk=iphonesimulator; tgt=arm64-apple-ios15.0-simulator; }
    cxx="xcrun -sdk $sdk clang++ -target $tgt"; ar="xcrun -sdk $sdk ar"; kind=static; ext=a;;
  *) echo "unknown target $target" >&2; exit 2;;
esac
mkdir -p "$out/obj"
objs=()
for f in "$here"/ghidra/*.cc "$here"/src/is2l_sleigh.cc; do
  o="$out/obj/$(basename "${f%.cc}").o"
  objs+=("$o")
  [ "$o" -nt "$f" ] || $cxx $flags $inc -c "$f" -o "$o" &
  while [ "$(jobs -rp | wc -l)" -ge "${JOBS:-16}" ]; do wait -n; done
done
wait
name=libis2l_sleigh
[ "$ext" = dll ] && name=is2l_sleigh
if [ "$kind" = static ]; then
  rm -f "$out/$name.a"
  $ar rcs "$out/$name.a" "${objs[@]}"
else
  strip=-s
  $cxx -shared -o "$out/$name.$ext" "${objs[@]}" $link_extra $strip -Wl,--exclude-libs,ALL
fi
cp "$here/ghidra/LICENSE" "$out/LICENSE-ghidra.txt"
ls -l "$out/$name.$ext"
