# Draws the black hole's card (Resources/Sky/CardBlackHole.png) the way the game draws the black
# hole itself (Scripts/View/BlackHole.cs): a black ball, a disc of fire seen nearly edge on, and
# the arch of its far side standing over the top, with a smaller one under it.
#
#   python make_hole_card.py <output dir>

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
