#!/usr/bin/env python3
"""Generates src/Wisp/ref/support_tab_icon.png: a speech bubble with an exclamation mark, 64x64, in the colour and size of the other tab
icons. Pure standard library, like make_route_icons.py. Run: python3 tools/make_support_icon.py [output folder]"""
import math, os, struct, sys, zlib

N, SS = 64, 4
COLOUR = (196, 192, 184)

def inside(x, y):
    # A rounded box, its tail at the bottom left, and the mark cut out of it.
    dx, dy = max(23 - x, x - 41, 0), max(24 - y, y - 34, 0)
    bubble = math.hypot(dx, dy) <= 8
    tail = 40 <= y <= 50 and 21 <= x <= 21 + (50 - y)
    mark = abs(x - 32) <= 2 and (20 <= y <= 31 or 34 <= y <= 38)
    return (bubble or tail) and not mark

rows = bytearray()
for y in range(N):
    rows.append(0)
    for x in range(N):
        hits = sum(inside(x + (i + .5) / SS, y + (j + .5) / SS) for i in range(SS) for j in range(SS))
        rows += bytes(COLOUR + (round(255 * hits / SS ** 2),))

def chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "src", "Wisp", "ref")
with open(os.path.join(out, "support_tab_icon.png"), "wb") as f:
    f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", N, N, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(bytes(rows), 9)) + chunk(b"IEND", b""))
