#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
EXE=is2l-dev-kit

die() {
	echo "sign: $*" >&2
	exit 1
}

app=${1:-}
[ -n "$app" ] || { echo "usage: packaging/macos/sign.sh <path to IS2L Dev Kit.app>" >&2; exit 2; }
[ "$(uname -s)" = Darwin ] || die "signing runs on a Mac"
[ -d "$app/Contents/MacOS" ] || die "$app is not an app bundle"
command -v codesign >/dev/null 2>&1 || die "codesign is missing; install the Xcode command-line tools: xcode-select --install"
main="$app/Contents/MacOS/$EXE"
[ -f "$main" ] || die "no $main"
ent="$HERE/entitlements.plist"
[ -f "$ent" ] || die "no $ent"

id="${IS2L_MAC_SIGN_ID:--}"
common=(--force --options runtime)
if [ "$id" = "-" ]; then
	common+=(--timestamp=none)
	echo "sign: ad-hoc signature (IS2L_MAC_SIGN_ID is unset): good for this Mac only; Gatekeeper will not trust a download of this app and it cannot be notarized"
else
	common+=(--timestamp)
	echo "sign: identity $id"
fi

xattr -cr "$app"
n=0
m=0
while IFS= read -r -d '' f; do
	[ "$f" = "$main" ] && continue
	case "$f" in
		"$app/Contents/MacOS/"*) ;;
		*) file -b "$f" 2>/dev/null | grep -q 'Mach-O' || continue ;;
	esac
	codesign "${common[@]}" -s "$id" "$f" 2>/dev/null || codesign "${common[@]}" -s "$id" "$f"
	n=$((n + 1))
	if file -b "$f" 2>/dev/null | grep -q 'Mach-O'; then m=$((m + 1)); fi
done < <(find "$app/Contents" -type f -print0)
echo "sign: signed $n file(s), $m of them Mach-O libraries or helpers (the other files in Contents/MacOS carry their signature as an extended attribute)"
codesign "${common[@]}" --entitlements "$ent" -s "$id" "$main"
codesign "${common[@]}" --entitlements "$ent" -s "$id" "$app"
codesign --verify --deep --strict --verbose=2 "$app"
got="$(codesign -d --entitlements - "$main" 2>/dev/null || true)"
case "$got" in
	*allow-jit*) ;;
	*) die "the main executable does not carry the allow-jit entitlement" ;;
esac
if [ "$id" != "-" ] && command -v spctl >/dev/null 2>&1; then
	spctl -a -vv -t exec "$app" || echo "sign: spctl does not accept the app yet; that is expected before notarization"
fi
echo "sign: $app is signed and verified"
