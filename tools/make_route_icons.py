#!/usr/bin/env python3
"""Generates src/Wisp/ref/route_points.png (a map pin) and route_paths.png (a dotted trail): 64x64, white, tinted in code.
Pure standard library, like make_eraser_icon.py. Run: python3 tools/make_route_icons.py [output folder]"""
import math, os, struct, sys, zlib

N, SS = 64, 4

def pin(x, y):
    cx, cy, r, tip = 32.0, 24.0, 18.0, 60.0
    if math.hypot(x - cx, y - cy) < 7.5:
        return False
    if math.hypot(x - cx, y - cy) <= r:
        return True
    # The two tangents from the tip to the circle.
    d = tip - cy
    ty = cy + r * r / d
    half = r * math.sqrt(1 - (r / d) ** 2)
    return ty <= y <= tip and abs(x - cx) <= half * (tip - y) / (tip - ty)

DOTS = [(9, 53), (24, 46), (35, 34), (42, 20), (55, 10)]

def trail(x, y):
    return any(math.hypot(x - a, y - b) <= 6.2 for a, b in DOTS)

def png(path, inside):
    rows = bytearray()
    for y in range(N):
        rows.append(0)
        for x in range(N):
            hits = sum(inside(x + (i + .5) / SS, y + (j + .5) / SS) for i in range(SS) for j in range(SS))
            rows += bytes((255, 255, 255, round(255 * hits / SS ** 2)))
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", N, N, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(bytes(rows), 9)) + chunk(b"IEND", b""))

out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "src", "Wisp", "ref")
png(os.path.join(out, "route_points.png"), pin)
png(os.path.join(out, "route_paths.png"), trail)
