#!/usr/bin/env python3
import hashlib
import json
import os
import base64
import re
import subprocess
import sys
import zipfile

USAGE = ("usage: ./build.sh plugin-pack <folder with plugin.json> [<out.is2lplug>] [--sign <p256 key.pem>]\n"
         "       ./build.sh plugin-pack --trust-line <p256 key.pem> <name>   (prints the public key line for trusted-keys.txt)")


def fail(text):
    print("plugin-pack: " + text, file=sys.stderr)
    sys.exit(2)


def openssl(args, data=None):
    try:
        run = subprocess.run(["openssl"] + args, input=data, capture_output=True, check=False)
    except FileNotFoundError:
        fail("openssl is not installed")
    if run.returncode != 0:
        lines = run.stderr.decode("utf-8", "replace").strip().splitlines()
        fail(f"openssl {args[0]} failed: {lines[-1] if lines else 'no message'}")
    return run.stdout


def public_der(key):
    if not os.path.isfile(key):
        fail(f"{key} is missing")
    text = openssl(["pkey", "-in", key, "-pubout", "-text_pub", "-noout"]).decode("utf-8", "replace")
    if "prime256v1" not in text and "P-256" not in text:
        fail(f"{key} is not a P-256 (prime256v1) EC key")
    return openssl(["pkey", "-in", key, "-pubout", "-outform", "DER"])


def key_id(der):
    return hashlib.sha256(der).hexdigest()[:16]


def signature(manifest_bytes, key):
    der = public_der(key)
    sig = openssl(["dgst", "-sha256", "-sign", key], manifest_bytes)
    return json.dumps({
        "schema": "is2l-plugin-sig/1",
        "alg": "ecdsa-p256-sha256",
        "key": key_id(der),
        "publicKey": base64.b64encode(der).decode("ascii"),
        "sig": base64.b64encode(sig).decode("ascii"),
    }) + "\n", key_id(der)


DEVICE_NAMES = {"con", "prn", "aux", "nul", "conin$", "conout$"} | {f"com{i}" for i in range(10)} | {f"lpt{i}" for i in range(10)}


def device_name(segment):
    return segment.split(".", 1)[0].rstrip(" ").lower() in DEVICE_NAMES


def path_problem(rel):
    if len(rel) > 240:
        return "is longer than 240 characters"
    if "\\" in rel or ":" in rel:
        return "holds a backslash or a colon"
    for part in rel.split("/"):
        if part.endswith(".") or part.endswith(" ") or part.startswith(" "):
            return f"has the part {part!r}, which starts with a space or ends with a dot or a space"
        if device_name(part):
            return f"has the part {part!r}, a reserved device name on Windows"
        if any(ord(c) < 32 or ord(c) == 127 or c in '<>"|?*' for c in part):
            return f"has the part {part!r}, which holds a control character or one of < > \" | ? *"
    if rel.lower() in ("plugin.json", "plugin.sig", ".remove"):
        return "is one of the frame's own names"
    return None


def main(argv):
    if argv[:1] == ["--trust-line"]:
        if len(argv) != 3 or not argv[2].strip():
            fail(USAGE)
        der = public_der(argv[1])
        print(f"{argv[2].strip()} {base64.b64encode(der).decode('ascii')}")
        print(f"key id {key_id(der)}", file=sys.stderr)
        return
    key = None
    if "--sign" in argv:
        i = argv.index("--sign")
        if i + 1 >= len(argv):
            fail(USAGE)
        key = os.path.abspath(argv[i + 1])
        argv = argv[:i] + argv[i + 2:]
    if len(argv) < 1 or len(argv) > 2:
        fail(USAGE)
    folder = os.path.abspath(argv[0])
    manifest_path = os.path.join(folder, "plugin.json")
    if not os.path.isfile(manifest_path):
        fail(f"{manifest_path} is missing")
    with open(manifest_path, encoding="utf-8") as f:
        manifest = json.load(f)
    if manifest.get("schema") != "is2l-plugin/2":
        manifest["schema"] = "is2l-plugin/1"
    pid = manifest.get("id", "")
    if not re.fullmatch(r"[a-z0-9]([a-z0-9._-]{0,78}[a-z0-9])?", pid) or device_name(pid):
        fail(f"id {pid!r} is not 1-80 characters of a-z, 0-9, '-', '.', '_' that start and end with a letter or digit and are not a device name such as con or nul")
    version = str(manifest.get("version", ""))
    if not re.fullmatch(r"\d{1,9}(\.\d{1,9}){1,3}", version):
        fail(f"version {version!r} is not a number like 1.2.3 (digits and dots only)")
    files = []
    for root, dirs, names in os.walk(folder):
        dirs.sort()
        for name in sorted(names):
            full = os.path.join(root, name)
            rel = os.path.relpath(full, folder).replace(os.sep, "/")
            if rel in ("plugin.json", "plugin.sig") or rel.startswith(".") or "/." in rel:
                continue
            problem = path_problem(rel)
            if problem is not None:
                fail(f"the file {rel!r} {problem}; the app refuses a package that lists it. Rename it and pack again")
            with open(full, "rb") as f:
                digest = hashlib.sha256(f.read()).hexdigest()
            files.append({"path": rel, "sha256": digest})
    manifest["files"] = files
    out = os.path.abspath(argv[1]) if len(argv) == 2 else os.getcwd()
    if os.path.isdir(out) or out.endswith(os.sep):
        os.makedirs(out, exist_ok=True)
        out = os.path.join(out, f"{pid}-{version}.is2lplug")
    if out.startswith(folder + os.sep):
        fail(f"{out} is inside the folder being packed")
    if key is not None and os.path.abspath(key).startswith(folder + os.sep):
        fail("the signing key is inside the folder being packed")
    manifest_bytes = (json.dumps(manifest, indent=2, ensure_ascii=False) + "\n").encode("utf-8")
    signed = signature(manifest_bytes, key) if key is not None else None
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("plugin.json", manifest_bytes)
        if signed is not None:
            z.writestr("plugin.sig", signed[0])
        for entry in files:
            z.write(os.path.join(folder, entry["path"].replace("/", os.sep)), entry["path"])
    with open(out, "rb") as f:
        print(f"{out}: {len(files)} file(s), sha256 {hashlib.sha256(f.read()).hexdigest()}" + (f", signed with key {signed[1]}" if signed else ", not signed"))


if __name__ == "__main__":
    main(sys.argv[1:])
