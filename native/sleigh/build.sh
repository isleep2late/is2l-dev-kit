#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
target="${IS2L_SLEIGH_TARGET:-linux}"
out="${1:-$here/out/$target}"
cxx="${CXX:-g++}"
ar="${AR:-ar}"
extra_inc="${IS2L_SLEIGH_ZLIB_INC:+-I$IS2L_SLEIGH_ZLIB_INC}"
extra_lib="${IS2L_SLEIGH_ZLIB_LIB:+-L$IS2L_SLEIGH_ZLIB_LIB}"
flags="-O2 -std=c++17 -fvisibility=hidden -w ${IS2L_SLEIGH_CXXFLAGS:-}"
case "$target" in
  linux|android) flags="$flags -fPIC"; lib=libis2l_sleigh.so; kind=shared ;;
  windows) flags="$flags -D_WINDOWS"; lib=is2l_sleigh.dll; kind=shared ;;
  macos) flags="$flags -fPIC"; lib=libis2l_sleigh.dylib; kind=shared ;;
  ios|ios-sim) flags="$flags -fPIC"; lib=libis2l_sleigh.a; kind=static ;;
  *) echo "sleigh build.sh: IS2L_SLEIGH_TARGET is linux, android, windows, macos, ios or ios-sim, not $target" >&2; exit 2 ;;
esac
mkdir -p "$out/obj"
inc="-I$here/ghidra -I$here/../include $extra_inc"
objs=()
for f in "$here"/ghidra/*.cc "$here"/src/is2l_sleigh.cc; do
  o="$out/obj/$(basename "${f%.cc}").o"
  objs+=("$o")
  [ "$o" -nt "$f" ] || "$cxx" $flags $inc -c "$f" -o "$o" &
done
wait
rm -f "$out/$lib"
case "$target" in
  linux|android) "$cxx" -shared -o "$out/$lib" "${objs[@]}" $extra_lib -lz -s -Wl,--exclude-libs,ALL ;;
  windows) "$cxx" -shared -o "$out/$lib" "${objs[@]}" "$here/is2l_sleigh.def" -Wl,--exclude-all-symbols $extra_lib -static -static-libgcc -static-libstdc++ -lz -lpsapi -s ;;
  macos) "$cxx" ${IS2L_SLEIGH_CXXFLAGS:-} -dynamiclib -o "$out/$lib" "${objs[@]}" -install_name "@rpath/$lib" -lz -Wl,-dead_strip ;;
  ios|ios-sim) "$ar" rcs "$out/$lib" "${objs[@]}" ;;
esac
cp "$here/ghidra/LICENSE" "$out/LICENSE.ghidra"
[ -f "$here/NOTICE" ] && cp "$here/NOTICE" "$out/NOTICE.sleigh"
echo "$kind $target $(ls -l "$out/$lib" | awk '{print $5}') $out/$lib"
