#!/usr/bin/env python3
import os
import struct
import sys
import zlib

NAVY = (17, 26, 44)
ORANGE = (228, 87, 46)
INK = (234, 240, 250)
GREEN = (47, 163, 107)


def rounded(x, y, x0, y0, x1, y1, r):
    if x < x0 or x >= x1 or y < y0 or y >= y1:
        return False
    cx = min(max(x, x0 + r), x1 - r)
    cy = min(max(y, y0 + r), y1 - r)
    return (x - cx) ** 2 + (y - cy) ** 2 <= r * r


def colour(u, v):
    if not rounded(u, v, 0.02, 0.02, 0.98, 0.98, 0.18):
        return None
    if rounded(u, v, 0.14, 0.14, 0.86, 0.86, 0.10) and not rounded(u, v, 0.21, 0.21, 0.79, 0.79, 0.05):
        return ORANGE
    if rounded(u, v, 0.29, 0.29, 0.48, 0.48, 0.03):
        return INK
    if rounded(u, v, 0.52, 0.29, 0.71, 0.48, 0.03):
        return INK
    if rounded(u, v, 0.29, 0.52, 0.48, 0.71, 0.03):
        return INK
    if rounded(u, v, 0.56, 0.56, 0.79, 0.79, 0.03):
        return GREEN
    return NAVY


def pixels(size, samples=4):
    rows = []
    for y in range(size):
        row = bytearray()
        for x in range(size):
            acc = [0, 0, 0, 0]
            for sy in range(samples):
                for sx in range(samples):
                    c = colour((x + (sx + 0.5) / samples) / size, (y + (sy + 0.5) / samples) / size)
                    if c is not None:
                        acc[0] += c[0]
                        acc[1] += c[1]
                        acc[2] += c[2]
                        acc[3] += 1
            n = samples * samples
            if acc[3] == 0:
                row += bytes((0, 0, 0, 0))
            else:
                row += bytes((acc[0] // acc[3], acc[1] // acc[3], acc[2] // acc[3], 255 * acc[3] // n))
        rows.append(bytes(row))
    return rows


def png(size):
    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)
    raw = b"".join(b"\x00" + row for row in pixels(size))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def ico(sizes):
    images = [png(s) for s in sizes]
    head = struct.pack("<HHH", 0, 1, len(images))
    offset = 6 + 16 * len(images)
    entries = b""
    for size, image in zip(sizes, images):
        entries += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(image), offset)
        offset += len(image)
    return head + entries + b"".join(images)


def icns(kinds):
    body = b""
    for kind, size in kinds:
        image = png(size)
        body += kind + struct.pack(">I", len(image) + 8) + image
    return b"icns" + struct.pack(">I", len(body) + 8) + body


def main(argv):
    out = argv[0] if argv else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "Desktop", "Assets")
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, "icon.png"), "wb") as f:
        f.write(png(256))
    with open(os.path.join(out, "icon.ico"), "wb") as f:
        f.write(ico([16, 32, 48, 256]))
    with open(os.path.join(out, "icon.icns"), "wb") as f:
        f.write(icns([(b"ic07", 128), (b"ic08", 256), (b"ic09", 512), (b"ic10", 1024),
                      (b"ic11", 32), (b"ic12", 64), (b"ic13", 256), (b"ic14", 512)]))
    print(f"wrote icon.png, icon.ico and icon.icns to {os.path.normpath(out)}")


if __name__ == "__main__":
    main(sys.argv[1:])
