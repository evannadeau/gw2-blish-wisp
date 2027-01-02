#!/usr/bin/env python3
"""Generates src/Wisp/ref/badge_mastery.png (a star), badge_title.png (a crown) and badge_item.png (a sword): white, tinted in code.
Drawn on a 16 px grid, which is the size they're shown at, and saved at 32 px: halved, every pixel stays sharp.
Pure standard library, like make_route_icons.py. Run: python3 tools/make_badge_icons.py [output folder]"""
import math, os, struct, sys, zlib

GRID, N, SS = 16, 32, 8

def polygon(*points):
    def inside(x, y):
        hit = False
        for (x1, y1), (x2, y2) in zip(points, points[1:] + points[:1]):
            if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1) + x1:
                hit = not hit
        return hit
    return inside

def any_of(*shapes):
    return lambda x, y: any(s(x, y) for s in shapes)

def bar(x1, y1, x2, y2, width):
    d = math.hypot(x2 - x1, y2 - y1)
    nx, ny = (y1 - y2) / d * width / 2, (x2 - x1) / d * width / 2
    return polygon((x1 + nx, y1 + ny), (x2 + nx, y2 + ny), (x2 - nx, y2 - ny), (x1 - nx, y1 - ny))

def dot(cx, cy, r):
    return lambda x, y: math.hypot(x - cx, y - cy) <= r

def star(cx, cy, outer, inner):
    return polygon(*[(cx + math.sin(i * math.pi / 5) * (inner if i % 2 else outer), cy - math.cos(i * math.pi / 5) * (inner if i % 2 else outer)) for i in range(10)])

MASTERY = star(8, 8.7, 8.3, 3.7)

TITLE = any_of(
    polygon((1, 4), (4.7, 7.4), (8, 1.6), (11.3, 7.4), (15, 4), (13.6, 11), (2.4, 11)),
    polygon((2.4, 12), (13.6, 12), (13.6, 14), (2.4, 14)))

# Blade with its point, guard, grip, pommel.
ITEM = any_of(
    polygon((15.2, 0.8), (14.9, 3.5), (7.3, 11.1), (4.9, 8.7), (12.5, 1.1)),
    bar(2.7, 7.3, 8.7, 13.3, 1.9),
    bar(5.5, 10.5, 2.6, 13.4, 2.0),
    dot(2.3, 13.7, 1.6))

def png(path, inside):
    rows = bytearray()
    for y in range(N):
        rows.append(0)
        for x in range(N):
            hits = sum(inside((x + (i + .5) / SS) * GRID / N, (y + (j + .5) / SS) * GRID / N) for i in range(SS) for j in range(SS))
            rows += bytes((255, 255, 255, round(255 * hits / SS ** 2)))
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", N, N, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(bytes(rows), 9)) + chunk(b"IEND", b""))

out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "src", "Wisp", "ref")
png(os.path.join(out, "badge_mastery.png"), MASTERY)
png(os.path.join(out, "badge_title.png"), TITLE)
png(os.path.join(out, "badge_item.png"), ITEM)
