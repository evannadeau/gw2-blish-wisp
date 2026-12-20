#!/usr/bin/env python3
"""Generates src/Wisp/ref/eraser_icon.png: a 64x64 angled rubber eraser (pink end, white sleeve) with a soft shadow.
Pure standard library (no PIL): 4x4 supersampled signed-distance shapes, written as an RGBA PNG.
Run: python3 tools/make_eraser_icon.py [output.png]"""
import math, struct, sys, zlib

N, SS = 64, 4
ANGLE = math.radians(-38)
HALF_L, HALF_W, R = 25.0, 11.5, 4.0
CX, CY = 31.0, 31.0
SPLIT = 4.0  # local x where the pink end meets the white sleeve

def sdf_box(px, py, cx, cy):
    dx, dy = px - cx, py - cy
    c, s = math.cos(-ANGLE), math.sin(-ANGLE)
    lx, ly = dx * c - dy * s, dx * s + dy * c
    qx, qy = abs(lx) - (HALF_L - R), abs(ly) - (HALF_W - R)
    d = math.hypot(max(qx, 0), max(qy, 0)) + min(max(qx, qy), 0) - R
    return d, lx, ly

def over(dst, src):
    sa, da = src[3], dst[3]
    oa = sa + da * (1 - sa)
    if oa <= 0:
        return (0, 0, 0, 0)
    return tuple((src[i] * sa + dst[i] * da * (1 - sa)) / oa for i in range(3)) + (oa,)

def sample(x, y):
    px = [0, 0, 0, 0.0]
    d, _, _ = sdf_box(x, y, CX + 2.0, CY + 3.0)           # shadow
    if d < 1.5:
        px = over(px, (0, 0, 0, 0.35 * min(1.0, max(0.0, (1.5 - d) / 3.0))))
    d, lx, ly = sdf_box(x, y, CX, CY)
    if d < 0:
        if d > -1.6:
            col = (120, 40, 70)                               # outline
        elif lx < SPLIT:
            col = (244, 143, 177) if ly > -HALF_W + 5 else (250, 178, 203)  # pink, lighter top edge
        else:
            col = (250, 250, 252) if ly > -HALF_W + 5 else (255, 255, 255)  # white sleeve
        if abs(lx - SPLIT) < 0.8 and d <= -1.6:
            col = (150, 70, 100)                              # seam
        px = over(px, col + (1.0,))
    return px

rows = []
for j in range(N):
    row = bytearray([0])
    for i in range(N):
        acc = [0.0, 0.0, 0.0, 0.0]
        for sj in range(SS):
            for si in range(SS):
                p = sample(i + (si + 0.5) / SS, j + (sj + 0.5) / SS)
                for k in range(3):
                    acc[k] += p[k] * p[3]
                acc[3] += p[3]
        a = acc[3] / (SS * SS)
        rgb = [0, 0, 0] if acc[3] == 0 else [int(round(acc[k] / acc[3])) for k in range(3)]
        row += bytes(rgb + [int(round(a * 255))])
    rows.append(bytes(row))

def chunk(t, d):
    c = struct.pack(">I", len(d)) + t + d
    return c + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)

png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", N, N, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(b"".join(rows), 9)) + chunk(b"IEND", b"")
out = sys.argv[1] if len(sys.argv) > 1 else "src/Wisp/ref/eraser_icon.png"
open(out, "wb").write(png)
print("wrote", out, len(png), "bytes")
