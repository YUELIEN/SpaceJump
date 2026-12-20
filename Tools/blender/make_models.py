# Builds the game's space models and exports each as an FBX for Unity.
#
#   blender --background --factory-startup --python make_models.py -- <fbx output dir> [<preview dir> [<card art dir>]]
# With --hole-only after the three directories, only the black hole's card is drawn.
#
# Units are metres and match Unity one to one. Blender is Z-up; the exporter turns that into Unity's Y-up.
# Material slots are named after the materials in Assets/SpaceJump/Resources/Materials: Unity swaps
# them in by name, so the colours here only matter for the preview renders.

import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Quaternion, Vector, noise

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT_DIR = args[0] if args else os.path.join(os.path.dirname(__file__), "out")
PREVIEW_DIR = args[1] if len(args) > 1 else None
CARD_DIR = args[2] if len(args) > 2 else None
os.makedirs(OUT_DIR, exist_ok=True)

# name: (r, g, b, metallic, roughness, emission)
PREVIEW = {
    "Stone": (0.60, 0.61, 0.63, 0.0, 0.8, 0),
    "StoneDark": (0.39, 0.40, 0.42, 0.0, 0.8, 0),
    "Copper": (0.79, 0.45, 0.23, 0.9, 0.38, 0),
    "CopperDark": (0.54, 0.29, 0.13, 0.9, 0.45, 0),
    "Chrome": (0.83, 0.84, 0.87, 1.0, 0.08, 0),
    "Suit": (0.91, 0.90, 0.88, 0.0, 0.55, 0),
    "Pencil": (0.23, 0.24, 0.26, 0.0, 0.9, 0),
    "Glow": (1.0, 1.0, 1.0, 0.0, 0.5, 4),
    "MeteorRock": (0.50, 0.30, 0.18, 0.1, 0.85, 0),
    "MoonRock": (0.76, 0.76, 0.75, 0.0, 0.9, 0),
    "MoonDark": (0.56, 0.57, 0.58, 0.0, 0.9, 0),
    "EarthOcean": (0.29, 0.35, 0.60, 0.0, 0.45, 0),
    "EarthLand": (0.25, 0.56, 0.54, 0.0, 0.8, 0),
    # Only for the black hole's card: the game paints the disc in these (Palette: Void, Lemon, Rose, LilacDark).
    "Void": (0.006, 0.006, 0.008, 0.0, 1.0, 0),
    "HoleHot": (0.93, 0.72, 0.19, 0.0, 0.6, 0.6),
    "HoleMid": (0.92, 0.37, 0.47, 0.0, 0.6, 0.25),
    "HoleFar": (0.21, 0.12, 0.53, 0.0, 0.6, 0.15),
}


def material(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name)
    r, g, b, metal, rough, emit = PREVIEW.get(name, (0.8, 0.2, 0.8, 0, 0.5, 0))
    m.diffuse_color = (r, g, b, 1)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (r, g, b, 1)
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["Roughness"].default_value = rough
    if emit:
        bsdf.inputs["Emission Color"].default_value = (r, g, b, 1)
        bsdf.inputs["Emission Strength"].default_value = emit
    return m


def T(x=0.0, y=0.0, z=0.0):
    return Matrix.Translation((x, y, z))


def R(axis, degrees):
    return Matrix.Rotation(math.radians(degrees), 4, axis)


class Model:
    """One exported mesh. Parts are added with a material name and a placement matrix."""

    def __init__(self, name, sharp_angle=35.0, flat=False):
        self.name = name
        self.bm = bmesh.new()
        self.materials = []
        self.sharp_angle = sharp_angle
        self.flat = flat

    def slot(self, name):
        if name not in self.materials:
            self.materials.append(name)
        return self.materials.index(name)

    def add(self, verts, faces, mats, matrix=None):
        """mats is one material name, or one name per face."""
        matrix = matrix or Matrix.Identity(4)
        flip = matrix.determinant() < 0
        new = [self.bm.verts.new(matrix @ Vector(v)) for v in verts]
        for i, f in enumerate(faces):
            if len(set(f)) < 3:
                continue
            loop = [new[k] for k in (reversed(f) if flip else f)]
            try:
                face = self.bm.faces.new(loop)
            except ValueError:
                continue
            face.material_index = self.slot(mats if isinstance(mats, str) else mats[i])
            face.smooth = not self.flat

    def add_bmesh(self, part, mats, matrix=None):
        part.verts.index_update()
        verts = [v.co.copy() for v in part.verts]
        faces = [[v.index for v in f.verts] for f in part.faces]
        if not isinstance(mats, str):
            mats = [mats[f.index] for f in part.faces]
        self.add(verts, faces, mats, matrix)
        part.free()

    # ── Parts ────────────────────────────────────────────────────────────

    def box(self, size, mat, matrix=None, bevel=0.02):
        part = bmesh.new()
        bmesh.ops.create_cube(part, size=1.0)
        for v in part.verts:
            v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
        if bevel > 0:
            bmesh.ops.bevel(part, geom=part.edges[:], offset=bevel, segments=1, affect="EDGES", profile=0.5)
        self.add_bmesh(part, mat, matrix)

    def lathe(self, profile, mats, matrix=None, segments=32):
        """
        A surface of revolution around Z. profile is a list of (radius, z); mats is one name or
        one per profile segment. Walk the profile so the solid is on the left (bottom centre,
        out, up the outside, in to the top centre) and the faces point outward.
        """
        verts, faces, face_mats = [], [], []
        rings = []
        for r, z in profile:
            if r <= 1e-6:
                rings.append([len(verts)])
                verts.append((0.0, 0.0, z))
            else:
                start = len(verts)
                for j in range(segments):
                    a = 2 * math.pi * j / segments
                    verts.append((r * math.cos(a), r * math.sin(a), z))
                rings.append(list(range(start, start + segments)))
        for i in range(len(profile) - 1):
            lo, hi = rings[i], rings[i + 1]
            name = mats if isinstance(mats, str) else mats[i]
            if len(lo) == 1 and len(hi) == 1:
                continue
            for j in range(segments):
                k = (j + 1) % segments
                if len(lo) == 1:
                    f = (lo[0], hi[k], hi[j])
                elif len(hi) == 1:
                    f = (lo[j], lo[k], hi[0])
                else:
                    f = (lo[j], lo[k], hi[k], hi[j])
                faces.append(f)
                face_mats.append(name)
        self.add(verts, faces, face_mats, matrix)

    def sphere(self, radius, mat, matrix=None, subdivisions=2):
        part = bmesh.new()
        bmesh.ops.create_icosphere(part, subdivisions=subdivisions, radius=radius)
        self.add_bmesh(part, mat, matrix)

    def torus(self, major, minor, mat, matrix=None, seg_major=28, seg_minor=10):
        verts, faces = [], []
        for i in range(seg_major):
            a = 2 * math.pi * i / seg_major
            for j in range(seg_minor):
                b = 2 * math.pi * j / seg_minor
                r = major + minor * math.cos(b)
                verts.append((r * math.cos(a), r * math.sin(a), minor * math.sin(b)))
        for i in range(seg_major):
            for j in range(seg_minor):
                a0 = i * seg_minor + j
                a1 = ((i + 1) % seg_major) * seg_minor + j
                b0 = i * seg_minor + (j + 1) % seg_minor
                b1 = ((i + 1) % seg_major) * seg_minor + (j + 1) % seg_minor
                faces.append((a0, a1, b1, b0))
        self.add(verts, faces, mat, matrix)

    def prism(self, outline, thickness, mat, matrix=None, bevel=0.012):
        """A flat plate: a convex outline in the XZ plane, given counter-clockwise seen from -Y, thick along Y."""
        part = bmesh.new()
        front = [part.verts.new((x, -thickness / 2, z)) for x, z in outline]
        back = [part.verts.new((x, thickness / 2, z)) for x, z in outline]
        n = len(outline)
        part.faces.new(front)
        part.faces.new(list(reversed(back)))
        for i in range(n):
            k = (i + 1) % n
            part.faces.new((front[k], front[i], back[i], back[k]))
        bmesh.ops.recalc_face_normals(part, faces=part.faces[:])
        if bevel > 0:
            bmesh.ops.bevel(part, geom=part.edges[:], offset=bevel, segments=1, affect="EDGES", profile=0.5)
        self.add_bmesh(part, mat, matrix)

    def arc_solid(self, profile, arc, out, inside, top, cut, matrix=None, segments=48):
        """
        A solid swept only part of the way round Z, like a wall with a section cut out.
        profile is a closed outline of (radius, z); arc is (start, end) in degrees. The four
        materials go on the faces looking outward, inward, up or down, and on the two cut ends.
        """
        part = bmesh.new()
        n = len(profile)
        steps = max(2, int(round(segments * (arc[1] - arc[0]) / 360.0)))
        rings = []
        for i in range(steps + 1):
            a = math.radians(arc[0] + (arc[1] - arc[0]) * i / steps)
            rings.append([part.verts.new((r * math.cos(a), r * math.sin(a), z)) for r, z in profile])
        for i in range(steps):
            for k in range(n):
                k2 = (k + 1) % n
                part.faces.new((rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]))
        part.faces.new(rings[0])
        part.faces.new(list(reversed(rings[-1])))
        bmesh.ops.recalc_face_normals(part, faces=part.faces[:])
        part.normal_update()
        part.faces.index_update()
        mats = []
        for f in part.faces:
            c = f.calc_center_median()
            radial = Vector((c.x, c.y, 0.0))
            d = f.normal.dot(radial.normalized()) if radial.length > 1e-6 else 0.0
            if abs(f.normal.z) > 0.55:
                mats.append(top)
            elif d > 0.3:
                mats.append(out)
            elif d < -0.3:
                mats.append(inside)
            else:
                mats.append(cut)
        self.add_bmesh(part, mats, matrix)

    def cylinder(self, radius, z0, z1, mat, matrix=None, segments=16):
        self.lathe([(0, z0), (radius, z0), (radius, z1), (0, z1)], mat, matrix, segments)

    # ── Output ───────────────────────────────────────────────────────────

    def build(self, origin=(0.0, 0.0, 0.0), parent=None):
        """origin is where the object sits, in its parent's space (or the world's): the mesh is built around it."""
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts[:], dist=1e-5)
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for name in self.materials:
            mesh.materials.append(material(name))
        if not self.flat:
            mesh.set_sharp_from_angle(angle=math.radians(self.sharp_angle))
        mesh.update()
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        obj.location = origin
        if parent is not None:
            obj.parent = parent
        return obj


# ── Models ───────────────────────────────────────────────────────────────

def ogive(radius, z0, z1, steps=9):
    """Points along a rounded nose from (radius, z0) up to the tip (0, z1)."""
    pts = []
    for i in range(1, steps):
        t = i / steps
        pts.append((radius * math.cos(t * math.pi / 2) ** 0.85, z0 + (z1 - z0) * math.sin(t * math.pi / 2)))
    pts.append((0.0, z1))
    return pts


def nose(radius, z0, z1, steps=10):
    """Points along a rocket's pointed nose from (radius, z0) up to the tip (0, z1): two arcs meeting in a point."""
    pts = []
    for i in range(1, steps):
        t = i / steps
        pts.append((radius * (1 - t) ** 0.62, z0 + (z1 - z0) * (1 - (1 - t) ** 1.35)))
    pts.append((0.0, z1))
    return pts


def make_rocket():
    """A booster. The origin is where it bolts to the deck; the nozzle hangs just below."""
    m = Model("Rocket")
    # Engine bell, hollow, with a glowing throat.
    m.lathe([(0, -0.44), (0.15, -0.44), (0.31, -0.78), (0.345, -0.78), (0.27, -0.52), (0.2, -0.3), (0, -0.3)],
            ["Glow", "CopperDark", "CopperDark", "CopperDark", "CopperDark", "CopperDark"])
    m.torus(0.33, 0.03, "Copper", T(0, 0, -0.77), 32, 8)
    # Skirt and body.
    m.lathe([(0, -0.31), (0.36, -0.31), (0.43, -0.1), (0.46, 0.12)], "StoneDark")
    body = [(0, 0.12), (0.46, 0.12), (0.46, 1.62)] + ogive(0.46, 1.62, 2.95)
    m.lathe(body, ["Suit", "Suit"] + ["Copper"] * (len(body) - 3), segments=36)
    # Bands.
    for z, mat in ((0.2, "Copper"), (1.56, "CopperDark"), (0.92, "StoneDark")):
        m.lathe([(0.455, z - 0.05), (0.485, z - 0.04), (0.485, z + 0.04), (0.455, z + 0.05)], mat, segments=36)
    # Nose tip.
    m.sphere(0.07, "Chrome", T(0, 0, 2.95), 2)
    # Four swept fins.
    fin = [(0.40, -0.28), (1.02, -0.66), (1.06, -0.2), (0.44, 0.86)]
    for k in range(4):
        m.prism(fin, 0.07, "Copper", R("Z", 45 + 90 * k), bevel=0.014)
    # Porthole, facing -Y.
    window = R("X", 90)
    m.torus(0.17, 0.04, "Copper", T(0, -0.455, 1.22) @ window, 28, 10)
    m.lathe([(0, 0.0), (0.15, 0.0), (0.1, 0.035), (0, 0.05)], "Glow", T(0, -0.44, 1.22) @ window, 24)
    # A feed pipe up the side, opposite the porthole: something for the eye to follow.
    m.cylinder(0.035, 0.0, 1.3, "Chrome", T(0, 0.48, 0.15), 10)
    m.sphere(0.055, "Copper", T(0, 0.48, 0.15), 1)
    m.sphere(0.055, "Copper", T(0, 0.48, 1.45), 1)
    return m.build()


def make_flame():
    """Engine flame, origin at the nozzle, one unit long, pointing down. Unity stretches it."""
    m = Model("Flame", sharp_angle=80)
    m.lathe([(0, -1.0), (0.07, -0.78), (0.17, -0.48), (0.25, -0.22), (0.24, -0.08), (0.16, 0.0), (0, 0.0)], "Glow", segments=20)
    return m.build()


def rock(model, radius, seed, subdivisions, crater_count, rock_mat, crater_mat, roughness=0.22, squash=(1, 1, 1)):
    rnd = random.Random(seed)
    part = bmesh.new()
    bmesh.ops.create_icosphere(part, subdivisions=subdivisions, radius=1.0)
    offset = Vector((rnd.uniform(-50, 50), rnd.uniform(-50, 50), rnd.uniform(-50, 50)))
    craters = []
    for _ in range(crater_count):
        d = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1)))
        if d.length < 0.2:
            continue
        craters.append((d.normalized(), rnd.uniform(0.22, 0.42)))
    for v in part.verts:
        d = v.co.normalized()
        h = noise.fractal(d * 1.4 + offset, 1.0, 2.0, 4) * roughness
        for c, rc in craters:
            t = (d - c).length / rc
            if t < 1.0:
                h -= 0.32 * rc * (1 - t * t)
            elif t < 1.3:
                h += 0.07 * rc * (1 - (t - 1.0) / 0.3)
        v.co = Vector((d.x * squash[0], d.y * squash[1], d.z * squash[2])) * radius * (1.0 + h)
    mats = []
    for f in part.faces:
        d = f.calc_center_median().normalized()
        inside = any((d - c).length < rc * 0.72 for c, rc in craters)
        mats.append(crater_mat if inside else rock_mat)
    part.faces.index_update()
    model.add_bmesh(part, mats)


def make_meteor(index, seed):
    m = Model("Meteor" + index, flat=True)
    rock(m, 0.36, seed, 3, 6, "MeteorRock", "CopperDark", roughness=0.34, squash=(1.0, 0.86, 0.9))
    return m.build()


def make_satellite():
    """Body at the origin, solar wings along X, dish on the -Y face. Hangs from a rail above."""
    m = Model("Satellite")
    m.box((0.36, 0.36, 0.46), "Copper", bevel=0.04)
    m.box((0.385, 0.385, 0.06), "CopperDark", T(0, 0, 0.12), bevel=0.012)
    m.box((0.385, 0.385, 0.06), "CopperDark", T(0, 0, -0.12), bevel=0.012)
    for side in (-1, 1):
        m.cylinder(0.025, 0.0, 0.2, "Chrome", T(side * 0.17, 0, 0) @ R("Y", 90 * side), 10)
        m.box((0.78, 0.42, 0.03), "Copper", T(side * 0.76, 0, 0), bevel=0.01)
        for i in range(3):
            for j in range(2):
                m.box((0.225, 0.17, 0.044), "StoneDark", T(side * (0.76 + (i - 1) * 0.25), (j - 0.5) * 0.195, 0), bevel=0.006)
    # Dish and feed.
    dish = T(0, -0.2, 0.02) @ R("X", 62)
    m.lathe([(0, 0.02), (0.1, 0.03), (0.21, 0.09), (0.235, 0.12), (0.22, 0.12), (0.1, 0.055), (0, 0.045)], "Chrome", dish, 24)
    m.cylinder(0.014, 0.04, 0.2, "Copper", dish, 8)
    m.sphere(0.04, "Glow", dish @ T(0, 0, 0.21), 1)
    # Whip antennas and a status light.
    for side in (-1, 1):
        m.cylinder(0.01, 0.0, 0.3, "Chrome", T(side * 0.1, 0.12, -0.2) @ R("Y", 180 + side * 18), 6)
    m.sphere(0.05, "Glow", T(0, -0.185, -0.13), 1)
    return m.build()


def make_ufo():
    """A small saucer with an open cockpit. The origin is the middle of the rim."""
    m = Model("Ufo")
    profile = [(0, -0.2), (0.1, -0.2), (0.22, -0.17), (0.5, -0.045), (0.57, 0.0), (0.5, 0.045),
               (0.3, 0.12), (0.25, 0.14), (0.25, 0.21), (0.21, 0.21), (0.21, 0.09), (0, 0.09)]
    mats = ["Glow", "CopperDark", "CopperDark", "Copper", "Copper", "Chrome", "Chrome", "Copper", "Copper", "StoneDark", "StoneDark"]
    m.lathe(profile, mats, segments=36)
    for k in range(8):
        a = 2 * math.pi * k / 8
        m.sphere(0.04, "Glow", T(0.4 * math.cos(a), 0.4 * math.sin(a), -0.075), 1)
    return m.build()


def make_dish():
    """A radar dish for the deck. The origin is the middle of its base."""
    m = Model("Dish")
    m.lathe([(0, 0), (0.3, 0), (0.3, 0.08), (0.22, 0.14), (0, 0.14)], "StoneDark", segments=8)
    m.cylinder(0.07, 0.14, 0.78, "Stone", None, 12)
    m.lathe([(0.06, 0.74), (0.11, 0.76), (0.11, 0.84), (0.06, 0.86)], "Copper", segments=12)
    bowl = T(0, 0, 0.92) @ R("X", 48)
    m.lathe([(0, 0.0), (0.2, 0.02), (0.42, 0.14), (0.47, 0.2), (0.45, 0.21), (0.2, 0.06), (0, 0.04)], "Chrome", bowl, 32)
    m.torus(0.46, 0.022, "Copper", bowl @ T(0, 0, 0.205), 32, 8)
    m.cylinder(0.016, 0.04, 0.36, "Copper", bowl, 8)
    m.sphere(0.05, "Glow", bowl @ T(0, 0, 0.38), 1)
    for k in range(3):
        a = 2 * math.pi * k / 3
        strut = bowl @ T(0.3 * math.cos(a), 0.3 * math.sin(a), 0.085)
        tip = bowl @ Vector((0, 0, 0.36))
        base = strut @ Vector((0, 0, 0))
        add_rod(m, base, tip, 0.008, "Copper")
    return m.build()


def add_rod(model, a, b, radius, mat):
    """A thin cylinder from point a to point b."""
    d = b - a
    rot = Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
    model.cylinder(radius, 0.0, d.length, mat, Matrix.Translation(a) @ rot, 6)


def make_earth():
    m = Model("PlanetEarth", sharp_angle=180)
    part = bmesh.new()
    bmesh.ops.create_icosphere(part, subdivisions=6, radius=1.0)
    offset = Vector((3.1, 7.7, 1.3))
    part.verts.index_update()
    land = {}
    for v in part.verts:
        d = v.co.normalized()
        h = noise.fractal(d * 1.25 + offset, 1.0, 2.0, 5)
        land[v.index] = h
    for v in part.verts:
        if land[v.index] > 0.12:
            v.co = v.co.normalized() * 1.008
    mats = []
    for f in part.faces:
        c = f.calc_center_median().normalized()
        h = sum(land[v.index] for v in f.verts) / len(f.verts)
        ice = abs(c.z) > 0.9 + 0.05 * noise.noise(c * 4.0)
        mats.append("Suit" if ice else ("EarthLand" if h > 0.12 else "EarthOcean"))
    part.faces.index_update()
    m.add_bmesh(part, mats)
    # A few flat clouds sitting just above the surface.
    rnd = random.Random(11)
    for _ in range(26):
        d = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-0.75, 0.75))).normalized()
        rot = Vector((0, 0, 1)).rotation_difference(d).to_matrix().to_4x4()
        spin = R("Z", rnd.uniform(0, 360))
        for k in range(rnd.randint(2, 4)):
            size = rnd.uniform(0.04, 0.075)
            place = rot @ spin @ T(k * 0.07 - 0.09, rnd.uniform(-0.025, 0.025), 1.006) @ Matrix.Diagonal((1.0, 0.62, 0.09, 1.0))
            m.sphere(size, "Suit", place, 2)
    return m.build()


def cratered_planet(name, subdivisions, seed, crater_count, size_range, rock_mat, dark_mat, mare=True, cap_mat=None):
    m = Model(name, sharp_angle=180)
    rnd = random.Random(seed)
    part = bmesh.new()
    bmesh.ops.create_icosphere(part, subdivisions=subdivisions, radius=1.0)
    offset = Vector((rnd.uniform(-20, 20), rnd.uniform(-20, 20), rnd.uniform(-20, 20)))
    craters = []
    while len(craters) < crater_count:
        d = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1)))
        if d.length < 0.2 or d.length > 1.0:
            continue
        craters.append((d.normalized(), rnd.uniform(*size_range) * (0.45 + 0.55 * rnd.random() ** 2)))
    for v in part.verts:
        d = v.co.normalized()
        h = noise.fractal(d * 2.0 + offset, 1.0, 2.0, 4) * 0.012
        for c, rc in craters:
            t = (d - c).length / rc
            if t < 1.0:
                h -= 0.2 * rc * (1 - t * t) ** 1.5
                h += 0.05 * rc * t ** 6
            elif t < 1.35:
                h += 0.05 * rc * (1 - (t - 1.0) / 0.35) ** 2
        v.co = d * (1.0 + h)
    mats = []
    for f in part.faces:
        d = f.calc_center_median().normalized()
        floor = any((d - c).length < rc * 0.8 for c, rc in craters)
        sea = mare and noise.fractal(d * 0.9 + offset * 1.7, 1.0, 2.0, 3) > 0.22
        if cap_mat and abs(d.z) > 0.88 + 0.04 * noise.noise(d * 5.0):
            mats.append(cap_mat)
        else:
            mats.append(dark_mat if (floor or sea) else rock_mat)
    part.faces.index_update()
    m.add_bmesh(part, mats)
    return m.build()


def make_saturn():
    m = Model("PlanetSaturn", sharp_angle=60)
    rings = 26
    profile, mats = [], []
    bands = ["Suit", "Suit", "Stone", "Suit", "Stone", "Stone", "Suit", "MoonDark", "Suit", "Suit", "Stone", "Suit", "Stone"]
    for i in range(rings + 1):
        a = -math.pi / 2 + math.pi * i / rings
        profile.append((max(0.0, math.cos(a)), math.sin(a) * 0.9))
        if i < rings:
            mats.append(bands[(i * len(bands)) // rings])
    profile[0] = (0.0, -0.9)
    profile[-1] = (0.0, 0.9)
    m.lathe(profile, mats, segments=48)
    # The rings: thin washers with gaps between them.
    for inner, outer, mat in ((1.32, 1.58, "Copper"), (1.62, 1.92, "CopperDark"), (1.97, 2.1, "Copper")):
        m.lathe([(inner, -0.012), (outer, -0.012), (outer, 0.012), (inner, 0.012), (inner, -0.012)], mat, segments=64)
    return m.build()


def make_blackhole_disc():
    """The swirl around the black hole monster: flat rings, brightest inside. Radius 1 is the ball."""
    m = Model("BlackHoleDisc", sharp_angle=60)
    for inner, outer, z, mat in ((1.12, 1.3, 0.0, "Glow"), (1.34, 1.62, 0.0, "Copper"), (1.67, 1.95, 0.0, "CopperDark"), (2.02, 2.1, 0.0, "Copper")):
        m.lathe([(inner, z - 0.015), (outer, z - 0.01), (outer, z + 0.01), (inner, z + 0.015), (inner, z - 0.015)], mat, segments=56)
    # Lumps being pulled round, so the spin can be seen.
    rnd = random.Random(5)
    for k in range(9):
        a = 2 * math.pi * k / 9 + rnd.uniform(-0.2, 0.2)
        r = rnd.uniform(1.4, 2.0)
        m.sphere(rnd.uniform(0.05, 0.1), "Glow" if k % 3 == 0 else "Copper", T(r * math.cos(a), r * math.sin(a), 0.03), 1)
    return m.build()


def make_mecha():
    """
    The rocket mecha, as separate parts so the game can move them. Front is -Y.
    Every part is its own object with its origin at its joint; the game puts them in a hierarchy.
    The origin is the middle of the cockpit floor: the torso is a rocket body with a section
    of its wall cut away, so the pilot on the motion pad inside can be seen.
    """
    parts = []

    # ── Torso: the cut-away rocket body ──
    t = Model("Torso")
    kept = (-20.0, 200.0)       # the wall that is left; the gap faces the front
    gap = (200.0, 340.0)
    t.arc_solid([(1.45, 0.0), (1.6, 0.0), (1.6, 2.8), (1.45, 2.8)], kept, "Suit", "Stone", "StoneDark", "Copper")
    t.arc_solid([(1.45, 0.0), (1.6, 0.0), (1.6, 0.3), (1.45, 0.3)], gap, "Suit", "Stone", "Copper", "Copper")
    t.arc_solid([(1.6, 2.38), (1.67, 2.38), (1.67, 2.52), (1.6, 2.52)], kept, "CopperDark", "CopperDark", "CopperDark", "CopperDark")
    t.arc_solid([(1.6, 0.42), (1.67, 0.42), (1.67, 0.56), (1.6, 0.56)], kept, "Copper", "Copper", "Copper", "Copper")
    # Floor, belt, collar.
    t.lathe([(0, -0.2), (1.6, -0.2), (1.6, 0.0), (0, 0.0)], ["StoneDark", "Suit", "Stone"], segments=48)
    t.lathe([(1.6, -0.16), (1.68, -0.14), (1.68, -0.02), (1.6, 0.0)], "Copper", segments=48)
    t.lathe([(0, 2.8), (1.72, 2.8), (1.72, 2.98), (1.2, 3.05), (0, 3.05)], ["Stone", "Copper", "StoneDark", "StoneDark"], segments=48)
    # The motion pad the pilot stands on.
    pad = T(0, -0.3, 0)
    t.lathe([(0, 0.0), (0.8, 0.0), (0.8, 0.05), (0, 0.05)], ["Stone", "CopperDark", "StoneDark"], pad, 32)
    t.torus(0.8, 0.03, "Copper", pad @ T(0, 0, 0.05), 36, 8)
    t.lathe([(0.56, 0.05), (0.63, 0.05), (0.63, 0.062), (0.56, 0.062)], "Glow", pad, 32)
    # A console round the back wall, with lit screens and a row of buttons.
    t.arc_solid([(0.92, 0.0), (1.45, 0.0), (1.45, 0.78), (0.92, 0.5)], (38.0, 142.0), "StoneDark", "StoneDark", "Pencil", "StoneDark")
    for angle, width in ((62.0, 0.34), (90.0, 0.42), (118.0, 0.34)):
        place = R("Z", angle - 90) @ T(0, 1.2, 0.655) @ R("X", 27.5)
        t.box((width, 0.3, 0.03), "Glow", place, bevel=0.008)
    for angle in (48.0, 76.0, 104.0, 132.0):
        place = R("Z", angle - 90) @ T(0, 1.0, 0.56)
        t.sphere(0.04, "Copper", place, 1)
    # Two posts either side of the pad: the cables to the pilot's suit run from their tops.
    for side in (-1, 1):
        t.cylinder(0.045, 0.0, 1.2, "Chrome", T(side * 1.0, 0.45, 0), 10)
        t.sphere(0.09, "Copper", T(side * 1.0, 0.45, 1.22), 2)
        t.lathe([(0, 0), (0.14, 0), (0.1, 0.08), (0, 0.08)], "StoneDark", T(side * 1.0, 0.45, 0), 12)
    # Hips and the main engine.
    t.lathe([(0, -0.95), (1.05, -0.95), (1.6, -0.2)], ["StoneDark", "StoneDark"], segments=48)
    t.lathe([(0, -1.08), (0.15, -1.08), (0.31, -1.42), (0.34, -1.42), (0.28, -1.15), (0.24, -0.94), (0, -0.94)],
            ["Glow", "CopperDark", "CopperDark", "CopperDark", "CopperDark", "CopperDark"], segments=28)
    # Shoulder mounts, and armour plates down the flanks.
    for side in (-1, 1):
        t.box((0.5, 1.1, 0.95), "StoneDark", T(side * 1.72, 0.1, 2.3), bevel=0.08)
        t.box((0.16, 1.5, 1.25), "Suit", T(side * 1.68, 0.25, 1.15), bevel=0.05)
        t.box((0.2, 1.2, 0.16), "Copper", T(side * 1.7, 0.25, 0.48), bevel=0.04)
    # Hip armour: a plate at the front, one on each side, and a block the legs hang from.
    t.box((2.1, 1.15, 0.5), "StoneDark", T(0, 0.02, -0.92), bevel=0.12)
    t.box((0.78, 0.26, 0.74), "Suit", T(0, -1.2, -0.62) @ R("X", -24), bevel=0.07)
    t.box((0.5, 0.3, 0.2), "Copper", T(0, -1.3, -0.4) @ R("X", -24), bevel=0.05)
    for side in (-1, 1):
        t.box((0.26, 1.2, 0.82), "Suit", T(side * 1.38, 0.02, -0.72) @ R("Y", side * 22), bevel=0.07)
        t.box((0.3, 1.24, 0.16), "Copper", T(side * 1.53, 0.02, -1.08) @ R("Y", side * 22), bevel=0.05)
    # Two boosters on the back: small rockets, noses up above the shoulders.
    for side in (-1, 1):
        b = T(side * 1.22, 1.75, 0)
        body = [(0, 0.3), (0.46, 0.3), (0.46, 3.15)] + nose(0.46, 3.15, 4.3)
        t.lathe(body, ["Suit", "Suit"] + ["Copper"] * (len(body) - 3), b, 28)
        t.lathe([(0.455, 0.42), (0.49, 0.43), (0.49, 0.55), (0.455, 0.56)], "Copper", b, 28)
        t.lathe([(0.455, 3.0), (0.49, 3.01), (0.49, 3.13), (0.455, 3.14)], "CopperDark", b, 28)
        t.lathe([(0.455, 2.55), (0.48, 2.56), (0.48, 2.64), (0.455, 2.65)], "StoneDark", b, 28)
        t.lathe([(0, 0.2), (0.14, 0.2), (0.3, -0.15), (0.33, -0.15), (0.26, 0.12), (0.2, 0.32), (0, 0.32)],
                ["Glow", "CopperDark", "CopperDark", "CopperDark", "CopperDark", "CopperDark"], b, 24)
        for turn in (90 - side * 35, 90 + side * 75):
            t.prism([(0.44, 0.35), (0.92, 0.05), (0.94, 0.5), (0.46, 1.25)], 0.06, "Copper", b @ R("Z", turn), bevel=0.012)
        t.box((0.34, 0.5, 0.34), "StoneDark", T(side * 1.1, 1.45, 1.4), bevel=0.04)
        t.box((0.34, 0.5, 0.34), "StoneDark", T(side * 1.1, 1.45, 2.5), bevel=0.04)
    torso = t.build()
    parts.append(torso)

    # ── Lamps along the front sill: the stored energy ──
    for i in range(5):
        lamp = Model("Lamp%d" % i)
        a = 226.0 + i * 22.0
        lamp.box((0.26, 0.14, 0.12), "StoneDark", R("Z", a + 90), bevel=0.02)
        parts.append(lamp.build((1.535 * math.cos(math.radians(a)), 1.535 * math.sin(math.radians(a)), 0.34)))

    # ── Head: the rocket's nose, with a visor and two bright eyes ──
    h = Model("Head")
    dome = [(0, 0.0), (1.15, 0.0), (1.15, 0.3)] + nose(1.15, 0.3, 1.75)
    h.lathe(dome, ["StoneDark", "Copper"] + ["Copper"] * (len(dome) - 3), segments=44)
    h.lathe([(1.145, 0.02), (1.2, 0.03), (1.2, 0.17), (1.145, 0.18)], "CopperDark", segments=44)
    h.arc_solid([(1.0, 0.34), (1.19, 0.34), (1.1, 0.8), (0.9, 0.8)], (222.0, 318.0), "Pencil", "Pencil", "Pencil", "Pencil")
    for angle in (251.0, 289.0):
        h.sphere(0.17, "Glow", R("Z", angle) @ T(1.12, 0, 0.57) @ R("Y", 11) @ Matrix.Diagonal((0.38, 1.0, 1.25, 1.0)), 2)
    h.sphere(0.1, "Glow", T(0, 0, 1.76), 2)
    for side in (-1, 1):
        h.lathe([(0, 0), (0.18, 0), (0.18, 0.12), (0, 0.12)], "CopperDark", T(side * 1.08, 0.1, 0.5) @ R("Y", 90 * side), 14)
    for side in (-1, 1):
        h.box((0.3, 0.62, 0.66), "Suit", R("Z", side * 38) @ T(0, -1.1, 0.4), bevel=0.08)
        h.box((0.34, 0.66, 0.14), "Copper", R("Z", side * 38) @ T(0, -1.1, 0.8), bevel=0.04)
    h.box((0.62, 0.28, 0.26), "Suit", T(0, -1.14, 0.2), bevel=0.07)
    h.prism([(0.0, 0.95), (0.5, 1.1), (0.75, 1.75), (0.0, 1.5)], 0.1, "CopperDark", R("Z", 90), bevel=0.02)
    head = h.build((0, 0, 3.05))
    parts.append(head)

    # ── Arms: armoured shoulder, upper arm; elbow, gauntlet, fist ──
    for name, side in (("L", -1), ("R", 1)):
        u = Model("UpperArm" + name)
        u.sphere(0.44, "StoneDark", None, 3)
        # The pauldron: a block over the joint with a copper plate sloping off the outside.
        u.box((1.0, 1.25, 0.78), "Suit", T(side * 0.12, 0, 0.14), bevel=0.14)
        u.box((1.04, 1.29, 0.14), "Copper", T(side * 0.12, 0, -0.16), bevel=0.04)
        u.box((0.16, 1.05, 0.86), "Copper", T(side * 0.62, 0, 0.02) @ R("Y", side * 16), bevel=0.05)
        u.box((0.5, 0.5, 0.12), "StoneDark", T(side * 0.1, 0, 0.56), bevel=0.04)
        u.lathe([(0, -1.02), (0.27, -1.02), (0.27, -0.3), (0, -0.3)], ["StoneDark", "StoneDark", "StoneDark"], segments=20)
        u.box((0.68, 0.72, 0.5), "Suit", T(0, 0, -0.66), bevel=0.09)
        upper = u.build((side * 2.25, 0.1, 2.3))
        f = Model("Forearm" + name)
        f.sphere(0.38, "StoneDark", None, 3)
        f.box((0.9, 0.96, 0.98), "Suit", T(0, 0, -0.56), bevel=0.11)
        f.box((0.96, 1.02, 0.16), "Copper", T(0, 0, -0.98), bevel=0.04)
        f.box((0.16, 0.74, 0.86), "Copper", T(side * 0.48, 0, -0.5), bevel=0.05)
        f.box((0.5, 0.14, 0.5), "StoneDark", T(0, -0.49, -0.5), bevel=0.04)
        f.box((0.76, 0.76, 0.6), "StoneDark", T(0, 0, -1.34), bevel=0.13)
        f.box((0.22, 0.34, 0.34), "StoneDark", T(-side * 0.44, -0.14, -1.26), bevel=0.07)
        for k in range(3):
            f.box((0.2, 0.08, 0.34), "Pencil", T((k - 1) * 0.24, -0.38, -1.38), bevel=0.02)
        fore = f.build((side * 2.25, 0.1, 1.2))
        parts += [upper, fore]

    # ── Legs: hip, armoured thigh; knee guard, greave; boot. Thigh and shin are the same length, so a squat keeps the feet in place ──
    for name, side in (("L", -1), ("R", 1)):
        g = Model("Thigh" + name)
        g.sphere(0.4, "StoneDark", None, 3)
        g.lathe([(0, -0.78), (0.28, -0.78), (0.28, -0.12), (0, -0.12)], ["StoneDark", "StoneDark", "StoneDark"], segments=20)
        g.box((0.74, 0.8, 0.52), "Suit", T(0, -0.03, -0.42), bevel=0.1)
        g.box((0.5, 0.14, 0.36), "Copper", T(0, -0.42, -0.42), bevel=0.04)
        thigh = g.build((side * 0.8, 0.0, -0.9))
        k = Model("Shin" + name)
        k.sphere(0.36, "StoneDark", None, 3)
        k.box((0.56, 0.3, 0.52), "Copper", T(0, -0.34, 0.04) @ R("X", 12), bevel=0.09)
        k.box((0.72, 0.78, 0.44), "Suit", T(0, 0, -0.3), bevel=0.09)
        k.box((0.92, 1.0, 0.36), "Suit", T(0, 0.02, -0.6), bevel=0.1)
        k.box((0.98, 1.06, 0.12), "Copper", T(0, 0.02, -0.74), bevel=0.04)
        k.box((0.3, 0.16, 0.5), "StoneDark", T(0, 0.5, -0.42), bevel=0.05)
        shin = k.build((side * 0.8, 0.0, -1.7))
        b = Model("Foot" + name)
        b.sphere(0.3, "StoneDark", None, 2)
        b.box((0.94, 1.34, 0.34), "StoneDark", T(0, -0.18, -0.13), bevel=0.1)
        b.box((0.96, 0.36, 0.24), "Copper", T(0, -0.74, -0.17), bevel=0.06)
        b.box((0.66, 0.3, 0.26), "Suit", T(0, 0.5, -0.06), bevel=0.07)
        b.lathe([(0, -0.3), (0.2, -0.3), (0.2, -0.26), (0, -0.26)], "Glow", T(0, -0.1, 0), 14)
        foot = b.build((side * 0.8, 0.0, -2.5))
        parts += [thigh, shin, foot]
    return parts


# ── Export ───────────────────────────────────────────────────────────────

def export(obj):
    for o in bpy.context.scene.objects:
        o.select_set(False)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(OUT_DIR, obj.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        mesh_smooth_type="OFF", use_mesh_modifiers=False, add_leaf_bones=False, bake_anim=False)
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    size = obj.dimensions
    print("EXPORTED %s tris=%d size=(%.2f, %.2f, %.2f) mats=%s" % (
        obj.name, tris, size.x, size.y, size.z, ",".join(m.name for m in obj.data.materials)))


def export_group(name, objects):
    for o in bpy.context.scene.objects:
        o.select_set(False)
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(OUT_DIR, name + ".fbx"), use_selection=True, object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        mesh_smooth_type="OFF", use_mesh_modifiers=False, add_leaf_bones=False, bake_anim=False)
    tris = sum(len(p.vertices) - 2 for o in objects for p in o.data.polygons)
    print("EXPORTED %s parts=%d tris=%d" % (name, len(objects), tris))


def preview(objects, out_dir, size=420, samples=24, transparent=False, sun_power=3.0, ambient=0.9):
    """One Cycles picture of each model, seen from the game's camera direction."""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False
    scene.render.resolution_x = size
    scene.render.resolution_y = size
    scene.render.film_transparent = transparent
    scene.render.image_settings.color_mode = "RGBA" if transparent else "RGB"
    scene.view_settings.view_transform = "Standard"
    for o in list(scene.objects):
        if o.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(o, do_unlink=True)
    world = bpy.data.worlds.new("Paper")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.92, 0.90, 0.86, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = ambient
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = sun_power
    sun.rotation_euler = (math.radians(50), 0, math.radians(-35))
    scene.collection.objects.link(sun)
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    direction = Vector((-1, -1, 0.816)).normalized()  # the eye, as seen from the model
    for obj in objects:
        # An entry is one object, or (name, objects, eye direction) for a model made of several parts.
        group = [obj]
        eye = direction
        if isinstance(obj, tuple):
            name, group, eye = obj
            eye = Vector(eye).normalized()
        else:
            name = obj.name
        for o in scene.objects:
            if o.type == "MESH":
                o.hide_render = o not in group
        bpy.context.view_layer.update()
        corners = [o.matrix_world @ Vector(c) for o in group for c in o.bound_box]
        centre = sum(corners, Vector()) / len(corners)
        radius = max((c - centre).length for c in corners)
        cam.location = centre + eye * 30
        cam.rotation_euler = (-eye).to_track_quat("-Z", "Y").to_euler()
        cam_data.ortho_scale = radius * (2.05 if transparent else 2.3)
        scene.render.filepath = os.path.join(out_dir, name + ".png")
        bpy.ops.render.render(write_still=True)


for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)

models = [
    make_rocket(),
    make_flame(),
    make_meteor("A", 3),
    make_meteor("B", 8),
    make_meteor("C", 21),
    make_satellite(),
    make_ufo(),
    make_dish(),
    make_earth(),
    cratered_planet("PlanetMoon", 6, 4, 46, (0.1, 0.34), "MoonRock", "MoonDark"),
    cratered_planet("PlanetSmall", 5, 9, 16, (0.2, 0.5), "MeteorRock", "CopperDark", mare=False, cap_mat="Suit"),
    make_saturn(),
    make_blackhole_disc(),
]
for model in models:
    export(model)
mecha = make_mecha()
export_group("Mecha", mecha)
if PREVIEW_DIR and "--hole-only" not in args:
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    preview(models, PREVIEW_DIR)
    # The mecha from the front, the way the game's camera sees it, and from behind.
    preview([("MechaFront", mecha, (0, -1, 0.707)), ("MechaBack", mecha, (0.6, 1, 0.5))], PREVIEW_DIR, size=900, samples=32)
if CARD_DIR:
    # Pictures for the planet cards: the planets themselves, on a clear background.
    os.makedirs(CARD_DIR, exist_ok=True)
    for o in mecha:
        o.hide_render = True
    by_name = {o.name: o for o in models}
    # The black hole, as the game draws it (BlackHole.cs): a black ball, a bright rim, and the
    # disc of light seen nearly face on, so that it is not one more ringed planet.
    eye = Vector((-1, -1, 0.816)).normalized()
    face = Vector((0, 0, 1)).rotation_difference(eye)
    across = Vector((0, 0, 1)).cross(eye).normalized()
    core = Model("CardBlackHoleCore", sharp_angle=60)
    core.sphere(1.0, "Void", None, 4)
    core_obj = core.build()
    rim = Model("CardBlackHoleRim", sharp_angle=60)
    rim.lathe([(0.98, -0.01), (1.1, -0.01), (1.1, 0.01), (0.98, 0.01), (0.98, -0.01)], "HoleHot", segments=72)
    rim_obj = rim.build()
    rim_obj.rotation_mode = "QUATERNION"
    rim_obj.rotation_quaternion = face
    disc = Model("CardBlackHoleDisc", sharp_angle=60)
    for inner, outer, mat in ((1.12, 1.3, "HoleHot"), (1.34, 1.62, "HoleMid"), (1.67, 1.95, "HoleFar"), (2.02, 2.1, "HoleMid")):
        disc.lathe([(inner, -0.015), (outer, -0.01), (outer, 0.01), (inner, 0.015), (inner, -0.015)], mat, segments=72)
    rnd = random.Random(5)
    for k in range(9):
        a = 2 * math.pi * k / 9 + rnd.uniform(-0.2, 0.2)
        r = rnd.uniform(1.4, 2.0)
        disc.sphere(rnd.uniform(0.05, 0.1), "HoleHot" if k % 3 == 0 else "HoleMid", T(r * math.cos(a), r * math.sin(a), 0.03), 1)
    disc_obj = disc.build()
    disc_obj.rotation_mode = "QUATERNION"
    turned = [Quaternion(eye, math.radians(-12)) @ Quaternion(across, math.radians(s * 36)) @ face for s in (1, -1)]
    # Of the two ways to tip it, the one that leaves the near half of the disc at the bottom of the picture.
    disc_obj.rotation_quaternion = max(turned, key=lambda q: (q @ Vector((0, 0, 1))).z)
    by_name["PlanetSaturn"].rotation_euler = (math.radians(-12), math.radians(18), 0)
    bpy.context.view_layer.update()
    cards = [("CardBlackHole", [core_obj, rim_obj, disc_obj], tuple(eye))]
    if "--hole-only" not in args:
        cards += [by_name["PlanetMoon"], by_name["PlanetSmall"], by_name["PlanetSaturn"], by_name["PlanetEarth"]]
    preview(cards, CARD_DIR, size=512, samples=48, transparent=True, sun_power=2.0, ambient=0.4)
print("DONE")
