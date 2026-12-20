# Draws the two cards that are not pictures of a model (Resources/Sky):
#   CardBlackHole.png  the black hole the way the game draws it (Scripts/View/BlackHole.cs): a black
#                      ball, a disc of fire seen nearly edge on, and the arch of its far side standing
#                      over the top, with a smaller one under it
#   CardEndless.png    the endless trip: a path that never ends, with a few of the places on it
#
#   python make_cards.py <output dir>

import math
import os
import sys

from PIL import Image, ImageDraw

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
SIZE, SS = 512, 4
R = 84.0            # the ball's radius in the finished picture
REACH = 2.85        # how far out the disc goes, in radii (shorter than in the game, to keep the ball large on a small card)
FLAT = math.cos(math.radians(84))

VOID = (18, 19, 23)
HOT, EMBER, DEEP, DARK = (255, 194, 71), (255, 122, 31), (224, 66, 27), (154, 42, 20)


def mix(a, b, k):
    k = max(0.0, min(1.0, k))
    return tuple(int(round(a[i] + (b[i] - a[i]) * k)) for i in range(3))


def fire(k):
    return mix(HOT, EMBER, k * 2) if k < 0.5 else mix(EMBER, DEEP, k * 2 - 1)


img = Image.new("RGBA", (SIZE * SS, SIZE * SS), (0, 0, 0, 0))
draw = ImageDraw.Draw(img)
CX = CY = SIZE * SS / 2


def stroke(points, colours, widths):
    """A line through the points, each piece in its own colour and width (radii)."""
    for i in range(len(points) - 1):
        w = max(1, int(round(widths[i] * R * SS)))
        a, b = points[i], points[i + 1]
        draw.line([a, b], fill=colours[i] + (255,), width=w)
        rad = w / 2
        draw.ellipse([b[0] - rad, b[1] - rad, b[0] + rad, b[1] + rad], fill=colours[i] + (255,))


def at(x, y):
    return (CX + x * R * SS, CY - y * R * SS)


def arch(radius, start, end, colour, width, steps=60):
    pts, cols, wid = [], [], []
    for i in range(steps + 1):
        t = i / steps
        a = math.radians(start + (end - start) * t)
        pts.append(at(radius * math.cos(a), radius * math.sin(a)))
        edge = min(t, 1 - t) / 0.25           # darker where it comes down into the disc
        cols.append(mix(mix(colour, DARK, 0.55), colour, edge))
        wid.append(width * (0.85 + 0.15 * min(1.0, edge)))
    stroke(pts, cols, wid)


def disc(front):
    rings = 10
    for i in range(rings):
        k = i / (rings - 1)
        radius = 1.28 + (REACH - 1.28) * k
        colour = fire(0.1 + 0.9 * k)
        pts, cols, wid = [], [], []
        steps = 90
        for j in range(steps + 1):
            t = j / steps
            a = math.radians((180 + 180 * t) if front else (180 * t))
            pts.append(at(radius * math.cos(a), radius * math.sin(a) * FLAT))
            swirl = math.sin(a * 1.0 + i * 1.9)   # a bright streak and a dark one in every ring
            cols.append(mix(colour, HOT, 0.6 * swirl) if swirl > 0 else mix(colour, DARK, -0.5 * swirl))
            wid.append(0.17 - 0.07 * k)
        stroke(pts, cols, wid)


disc(front=False)
for i in range(7):
    k = i / 6
    arch(1.15 + (1.86 - 1.15) * k, 0, 180, fire(0.05 + 0.9 * k), 0.15)
for i in range(4):
    k = i / 3
    arch(1.13 + (1.5 - 1.13) * k, 180, 360, fire(0.15 + 0.75 * k), 0.13)
rim = 1.07 * R * SS
draw.ellipse([CX - rim, CY - rim, CX + rim, CY + rim], fill=HOT + (255,))
core = R * SS
draw.ellipse([CX - core, CY - core, CX + core, CY + core], fill=VOID + (255,))
disc(front=True)

img = img.rotate(3, resample=Image.BICUBIC).resize((SIZE, SIZE), Image.LANCZOS)
img.save(os.path.join(OUT, "CardBlackHole.png"))
print("CardBlackHole.png", img.size)


# ── The endless trip ──────────────────────────────────────────────────
PENCIL, COPPER = (58, 61, 66), (201, 116, 58)
LEMON, ROSE, LILAC, MINT = (247, 220, 122), (246, 163, 182), (201, 178, 242), (143, 224, 196)

img = Image.new("RGBA", (SIZE * SS, SIZE * SS), (0, 0, 0, 0))
draw = ImageDraw.Draw(img)
A = 205.0   # half the width of the figure of eight


def eight(t):
    """A point on the figure of eight (a lemniscate), t once round from 0 to 1."""
    a = 2 * math.pi * t
    d = 1 + math.sin(a) ** 2
    return (CX + A * math.cos(a) / d * SS, CY - A * 1.55 * math.sin(a) * math.cos(a) / d * SS)


steps = 400
for i in range(steps):
    # The path is drawn in dashes, like a course plotted on a chart, and goes under itself at the crossing.
    if i % 10 >= 7:
        continue
    a, b = eight(i / steps), eight((i + 1) / steps)
    w = int(9 * SS)
    draw.line([a, b], fill=COPPER + (255,), width=w)
    draw.ellipse([b[0] - w / 2, b[1] - w / 2, b[0] + w / 2, b[1] + w / 2], fill=COPPER + (255,))


def ball(t, radius, colour, ring=None):
    x, y = eight(t)
    r = radius * SS
    draw.ellipse([x - r - 4 * SS, y - r - 4 * SS, x + r + 4 * SS, y + r + 4 * SS], fill=PENCIL + (255,))
    draw.ellipse([x - r, y - r, x + r, y + r], fill=colour + (255,))
    draw.ellipse([x - r * 0.55, y - r * 0.6, x - r * 0.05, y - r * 0.1], fill=mix(colour, (255, 255, 255), 0.55) + (255,))
    if ring:
        draw.line([(x - r * 1.7, y + r * 0.35), (x + r * 1.7, y - r * 0.35)], fill=ring + (255,), width=int(7 * SS))


ball(0.02, 40, MINT)
ball(0.15, 26, ROSE)
ball(0.52, 34, LILAC, ring=LEMON)
ball(0.64, 22, LEMON)


def star(x, y, r, colour):
    pts = []
    for k in range(8):
        a = math.pi / 4 * k - math.pi / 2
        rr = r if k % 2 == 0 else r * 0.38
        pts.append((CX + (x + rr * math.cos(a)) * SS, CY + (y + rr * math.sin(a)) * SS))
    draw.polygon(pts, fill=colour + (255,))


star(0, -150, 22, COPPER)
star(-150, 150, 14, PENCIL)
star(160, 160, 12, PENCIL)
star(0, 165, 10, COPPER)

img = img.resize((SIZE, SIZE), Image.LANCZOS)
img.save(os.path.join(OUT, "CardEndless.png"))
print("CardEndless.png", img.size)
