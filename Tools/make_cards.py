# Draws the two cards that are not pictures of a model (Resources/Sky):
#   CardBlackHole.png  the black hole the way the game draws it (Scripts/View/BlackHole.cs): a black
#                      ball, a wide disc of fire seen nearly edge on, the arch of its far side standing
#                      over the top and running out into the disc, and a smaller ring under it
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

# ── The black hole ────────────────────────────────────────────────────
# The same shape and proportions as Scripts/View/BlackHole.cs; lengths are in radii of the black ball.
VOID = (18, 19, 23)
HOT, EMBER, DEEP, DARK = (250, 224, 150), (240, 170, 98), (214, 128, 72), (160, 92, 50)   # Palette.Ember*
TILT = 85.0          # the disc, degrees from face on
FLARE = 9.5          # degrees over which the arch comes down into the disc: the outermost stroke
FLARE_IN = 2.5       # and the innermost
D_IN = 1.2           # the disc's inner edge


def mix(a, b, k):
    k = max(0.0, min(1.0, k))
    return tuple(int(round(a[i] + (b[i] - a[i]) * k)) for i in range(3))


def fire(k):
    if k < 0.2: return mix(HOT, EMBER, k / 0.2)
    if k < 0.65: return mix(EMBER, DEEP, (k - 0.2) / 0.45)
    return mix(DEEP, DARK, (k - 0.65) / 0.35 * 0.75)


def top_of(reach):
    return min(1.9, 1.0 + 0.225 * reach)


def over_point(k, s, reach):
    """Stroke k (0 next to the hole, 1 outermost) of the arch over the top, s from 0 to 1 along it."""
    h = 1.04 + (top_of(reach) - 1.04) * k
    phi = 180.0 * (3 * s * s - 2 * s * s * s)        # closer together where it bends into the disc
    near = min(phi, 180.0 - phi)
    # Every stroke runs out to the tip of the disc: the inner ones turn out sooner and lie lower in the brim.
    rho = h + (reach * 0.97 - h) * math.exp(-near / (FLARE_IN + (FLARE - FLARE_IN) * k))
    a = math.radians(phi)
    return rho * math.cos(a), rho * math.sin(a)


def under_point(k, s):
    a = math.radians(180.0 + 180.0 * s)
    return (1.0 + 0.36 * k) * math.cos(a), (1.02 + 0.55 * k) * math.sin(a)


def to_line(p, line):
    """How far the point is from the line through those points."""
    best = 1e9
    for i in range(len(line) - 1):
        (ax, ay), (bx, by) = line[i], line[i + 1]
        dx, dy = bx - ax, by - ay
        t = max(0.0, min(1.0, ((p[0] - ax) * dx + (p[1] - ay) * dy) / max(1e-9, dx * dx + dy * dy)))
        best = min(best, math.hypot(p[0] - ax - dx * t, p[1] - ay - dy * t))
    return best


def widths(lines, overlap=1.25, least=0.05):
    """For each stroke, a width at each of its points that just closes the gap to its neighbours."""
    out = []
    for i, line in enumerate(lines):
        near = [lines[j] for j in (i - 1, i + 1) if 0 <= j < len(lines)]
        last = len(line) - 1
        out.append([max(least, overlap * max(to_line(p, other) for other in near)) * (0.15 + 0.85 * min(1.0, min(j, last - j) / 5.0))
                    for j, p in enumerate(line)])
    return out


def draw_hole(img, cx, cy, R, reach=4.0, clear_face=False, level=0.0):
    draw = ImageDraw.Draw(img)
    flat = math.cos(math.radians(TILT))

    def at(x, y):
        return (cx + x * R, cy - (y + level) * R)

    def stroke(points, colours, widths):
        for i in range(len(points) - 1):
            w = max(1, int(round(widths[i] * R)))
            a, b = points[i], points[i + 1]
            draw.line([a, b], fill=colours[i] + (255,), width=w)
            rad = w / 2
            draw.ellipse([b[0] - rad, b[1] - rad, b[0] + rad, b[1] + rad], fill=colours[i] + (255,))

    def disc(front):
        rings = 10
        for i in range(rings):
            k = i / (rings - 1)
            radius = D_IN + (reach - D_IN) * k
            colour = fire(0.1 + 0.9 * k)
            pts, cols, wid = [], [], []
            steps = 120
            for j in range(steps + 1):
                t = j / steps
                a = math.radians((180 + 180 * t) if front else (180 * t))
                pts.append(at(radius * math.cos(a), radius * math.sin(a) * flat))
                swirl = math.sin(a + i * 1.9)
                cols.append(mix(colour, HOT, 0.6 * swirl) if swirl > 0 else mix(colour, DARK, -0.5 * swirl))
                wid.append(0.15 - 0.07 * k)
            stroke(pts, cols, wid)

    disc(False)
    n, steps = 9, 256
    lines = [[over_point(i / (n - 1), j / steps, reach) for j in range(steps + 1)] for i in range(n)]
    wide = widths(lines)
    for i in reversed(range(n)):
        k = i / (n - 1)
        colour = fire(0.05 + 0.95 * k)
        if i % 2: colour = mix(colour, HOT, 0.18)     # streaks in the fire
        pts = [at(*q) for q in lines[i]]
        cols = []
        for j in range(steps):
            edge = min(j, steps - j) / steps / 0.3
            cols.append(mix(mix(colour, DARK, 0.45), colour, edge))
        stroke(pts, cols, wide[i])
    n = 5
    for i in reversed(range(n)):
        k = i / (n - 1)
        colour = fire(0.1 + 0.85 * k)
        steps = 60
        pts = [at(*under_point(k, j / steps)) for j in range(steps + 1)]
        stroke(pts, [colour] * steps, [0.55 / (n - 1) * 1.3] * steps)
    c = at(0, 0)
    draw.ellipse([c[0] - R, c[1] - R, c[0] + R, c[1] + R], fill=VOID + (255,))
    if not clear_face:
        r, w = 0.78 * R, max(1, int(0.035 * R))
        draw.arc([c[0] - r, c[1] - r, c[0] + r, c[1] + r], 0, 360, fill=EMBER + (255,), width=w)
    if not clear_face: disc(True)


img = Image.new("RGBA", (SIZE * SS, SIZE * SS), (0, 0, 0, 0))
CX = CY = SIZE * SS / 2
draw_hole(img, CX, CY, 60.0 * SS, reach=4.0, level=-0.17)
img = img.resize((SIZE, SIZE), Image.LANCZOS)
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
