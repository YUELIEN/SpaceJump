# Draws the pencil sketches that sit on the paper behind the stage: stars, sparkles,
# constellations and a comet. One colour (pencil grey); only the alpha changes.
#
#   python make_sky_art.py <output dir>

import math
import os
import random
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
PENCIL = (58, 61, 66)
SS = 3  # draw large, then shrink, for soft edges


class Sheet:
    def __init__(self, size, seed):
        self.size = size
        self.rnd = random.Random(seed)
        self.img = Image.new("L", (size * SS, size * SS), 0)
        self.draw = ImageDraw.Draw(self.img)

    def stroke(self, points, width=2.2, strength=0.8, passes=2, wobble=1.4):
        """A pencil line through the points: drawn twice, never quite on the same path."""
        for p in range(passes):
            pts = []
            phase = self.rnd.uniform(0, 10)
            for i, (x, y) in enumerate(points):
                n = math.sin(i * 0.9 + phase) * wobble + self.rnd.uniform(-0.4, 0.4) * wobble
                m = math.cos(i * 0.7 + phase * 1.7) * wobble + self.rnd.uniform(-0.4, 0.4) * wobble
                pts.append(((x + n) * SS, (y + m) * SS))
            a = int(255 * strength * (1.0 if p == 0 else 0.55))
            self.draw.line(pts, fill=a, width=max(1, int(width * SS * (1.0 if p == 0 else 0.7))), joint="curve")

    def line(self, a, b, overshoot=4.0, **kw):
        """A straight-ish line that runs a little past both ends, the way a quick sketch does."""
        dx, dy = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dy) or 1.0
        ux, uy = dx / length, dy / length
        a = (a[0] - ux * overshoot, a[1] - uy * overshoot)
        b = (b[0] + ux * overshoot, b[1] + uy * overshoot)
        steps = max(2, int(length / 14))
        self.stroke([(a[0] + (b[0] - a[0]) * i / steps, a[1] + (b[1] - a[1]) * i / steps) for i in range(steps + 1)], **kw)

    def circle(self, cx, cy, r, **kw):
        start = self.rnd.uniform(0, 6.28)
        steps = max(14, int(r * 0.9))
        # Goes a little more than once round, so the ends overlap.
        self.stroke([(cx + r * math.cos(start + 6.7 * i / steps), cy + r * math.sin(start + 6.7 * i / steps)) for i in range(steps + 1)], **kw)

    def dot(self, cx, cy, r, strength=0.8):
        a = int(255 * strength)
        self.draw.ellipse([(cx - r) * SS, (cy - r) * SS, (cx + r) * SS, (cy + r) * SS], fill=a)

    def save(self, name):
        small = self.img.resize((self.size, self.size), Image.LANCZOS).filter(ImageFilter.GaussianBlur(0.35))
        alpha = np.asarray(small, dtype=np.float32) / 255.0
        # Graphite grain: the line breaks up a little on the paper's tooth.
        rng = np.random.default_rng(len(name) * 7919 + self.size)
        grain = rng.uniform(0.62, 1.0, alpha.shape).astype(np.float32)
        alpha = np.clip(alpha * grain, 0, 1)
        rgba = np.zeros((self.size, self.size, 4), dtype=np.uint8)
        rgba[..., 0], rgba[..., 1], rgba[..., 2] = PENCIL
        rgba[..., 3] = (alpha * 255).astype(np.uint8)
        Image.fromarray(rgba, "RGBA").save(os.path.join(OUT, name + ".png"))


def star_points(cx, cy, outer, inner, points, turn):
    pts = []
    for i in range(points * 2 + 1):
        r = outer if i % 2 == 0 else inner
        a = turn + math.pi * i / points
        pts.append((cx + r * math.sin(a), cy - r * math.cos(a)))
    return pts


def five_star(name, seed, turn, hatch):
    s = Sheet(256, seed)
    pts = star_points(128, 132, 96, 40, 5, turn)
    for i in range(len(pts) - 1):
        s.line(pts[i], pts[i + 1], overshoot=5, width=2.6, strength=0.85)
    if hatch:
        # A few strokes of shading in the lower right, kept inside the star.
        for k in range(7):
            x = 118 + k * 9
            s.line((x, 150 + k * 2), (x - 26, 176 + k * 2), overshoot=0, width=1.6, strength=0.45, passes=1)
    s.save(name)


def sparkle(name, seed, rays):
    s = Sheet(256, seed)
    c = 128
    for i in range(rays):
        a = math.pi * i / rays
        long = 104 if i % 2 == 0 else 52
        s.line((c - long * math.sin(a), c - long * math.cos(a)), (c + long * math.sin(a), c + long * math.cos(a)),
               overshoot=3, width=2.4 if i % 2 == 0 else 1.8, strength=0.8)
    s.circle(c, c, 20, width=1.8, strength=0.6, passes=1)
    s.save(name)


def dots(name, seed):
    s = Sheet(256, seed)
    for _ in range(11):
        x, y = s.rnd.uniform(30, 226), s.rnd.uniform(30, 226)
        kind = s.rnd.random()
        if kind < 0.5:
            s.dot(x, y, s.rnd.uniform(2.0, 4.2), 0.75)
        elif kind < 0.8:
            r = s.rnd.uniform(6, 11)
            s.line((x - r, y), (x + r, y), overshoot=1, width=1.6, strength=0.7, passes=1)
            s.line((x, y - r), (x, y + r), overshoot=1, width=1.6, strength=0.7, passes=1)
        else:
            s.circle(x, y, s.rnd.uniform(4, 7), width=1.5, strength=0.65, passes=1)
    s.save(name)


def constellation(name, seed, nodes):
    s = Sheet(512, seed)
    for i in range(len(nodes) - 1):
        a, b = nodes[i], nodes[i + 1]
        # Dashed, like a construction line.
        dx, dy = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dy)
        n = int(length / 26)
        for k in range(n):
            t0, t1 = (k + 0.2) / n, (k + 0.75) / n
            s.line((a[0] + dx * t0, a[1] + dy * t0), (a[0] + dx * t1, a[1] + dy * t1), overshoot=0, width=1.8, strength=0.55, passes=1)
    for i, (x, y) in enumerate(nodes):
        if i % 2 == 0:
            pts = star_points(x, y, 22, 9, 4, 0.0)
            for k in range(len(pts) - 1):
                s.line(pts[k], pts[k + 1], overshoot=2, width=2.0, strength=0.85)
        else:
            s.circle(x, y, 9, width=2.0, strength=0.8)
            s.dot(x, y, 3.2, 0.8)
    s.save(name)


def comet(name, seed):
    s = Sheet(512, seed)
    hx, hy = 372, 372
    s.circle(hx, hy, 34, width=2.8, strength=0.85)
    s.circle(hx + 6, hy + 6, 14, width=1.8, strength=0.6, passes=1)
    # The tail streams up and to the left, away from the direction of travel.
    for k in range(9):
        spread = (k - 4) * 9
        length = 300 - abs(k - 4) * 34 + s.rnd.uniform(-18, 18)
        ax, ay = hx - 26 + spread * 0.7, hy - 26 - spread * 0.7
        bx, by = ax - length * 0.707, ay - length * 0.707
        s.line((ax, ay), (bx, by), overshoot=0, width=2.2 if k == 4 else 1.7, strength=0.7 if k % 2 == 0 else 0.5, passes=1)
    s.save(name)


def orbit(name, seed):
    """A dashed ellipse with a small body on it: a planet's path, as a draughtsman would mark it."""
    s = Sheet(512, seed)
    cx, cy, rx, ry = 256, 256, 216, 92
    tilt = math.radians(-18)
    def at(a):
        x, y = rx * math.cos(a), ry * math.sin(a)
        return cx + x * math.cos(tilt) - y * math.sin(tilt), cy + x * math.sin(tilt) + y * math.cos(tilt)
    n = 46
    for k in range(n):
        a0, a1 = 2 * math.pi * (k + 0.15) / n, 2 * math.pi * (k + 0.7) / n
        s.stroke([at(a0 + (a1 - a0) * i / 4) for i in range(5)], width=1.7, strength=0.5, passes=1, wobble=0.8)
    bx, by = at(0.5)
    s.circle(bx, by, 17, width=2.4, strength=0.85)
    s.circle(cx, cy, 30, width=2.2, strength=0.7)
    for k in range(5):
        s.line((cx - 14 + k * 9, cy + 6), (cx - 26 + k * 9, cy + 20), overshoot=0, width=1.4, strength=0.45, passes=1)
    s.save(name)


five_star("Star1", 1, 0.0, True)
five_star("Star2", 2, 0.22, False)
sparkle("Sparkle1", 3, 4)
sparkle("Sparkle2", 4, 2)
dots("Dots1", 5)
dots("Dots2", 6)
constellation("Constellation1", 7, [(70, 400), (170, 300), (150, 170), (290, 120), (410, 200), (450, 90)])
constellation("Constellation2", 8, [(60, 130), (190, 90), (260, 220), (390, 250), (440, 400), (300, 430)])
comet("Comet", 9)
orbit("Orbit", 10)
print("sky art written to", OUT)


def impact(name, seed, points=11):
    """The comic-book burst at the moment a fist lands: a white spiky star with a copper edge."""
    from PIL import ImageDraw
    rnd = random.Random(seed)
    big = 1024
    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    cx = cy = big / 2

    def star(scale):
        pts = []
        state = random.Random(seed)
        for i in range(points * 2):
            a = math.pi * i / points
            r = (0.47 * state.uniform(0.74, 1.0)) if i % 2 == 0 else 0.2 * state.uniform(0.85, 1.15)
            pts.append((cx + math.cos(a) * r * big * scale, cy + math.sin(a) * r * big * scale))
        return pts

    draw.polygon(star(1.0), fill=(201, 116, 58, 255))      # copper edge
    draw.polygon(star(0.86), fill=(255, 255, 255, 255))    # white heart
    draw.polygon(star(0.4), fill=(255, 236, 200, 255))     # warm middle
    img.resize((256, 256), Image.LANCZOS).save(os.path.join(OUT, name + ".png"))


impact("Impact", 5)
print("impact art written")
