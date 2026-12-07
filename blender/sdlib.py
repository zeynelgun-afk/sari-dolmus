"""
Shared helpers for the Blender generators (make_trees.py, make_car.py). make_dolmus.py predates this file.

Axis convention (verified in Unity with AutoShot): Blender +Y = Unity forward (+Z), Blender +X = Unity right,
Blender +Z = up. Author models facing +Y. All sizes in metres.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector


def args():
    return sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []


def arg(name, default=None):
    a = args()
    return a[a.index(name) + 1] if name in a else default


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    return bpy.context.scene


def srgb(h):
    c = [((h >> s) & 255) / 255.0 for s in (16, 8, 0)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def mat(name, hexcol, rough=0.5, metal=0.0, emit=None, emit_strength=0.0, alpha=1.0, image=None):
    m = bpy.data.materials.new(name)
    rgb = srgb(hexcol)
    m.diffuse_color = (*rgb, alpha)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if emit is not None:
        key = "Emission Color" if "Emission Color" in b.inputs else "Emission"
        b.inputs[key].default_value = (*srgb(emit), 1.0)
        b.inputs["Emission Strength"].default_value = emit_strength
    if image is not None:
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = image
        nt.links.new(tex.outputs["Color"], b.inputs["Base Color"])
        nt.links.new(tex.outputs["Alpha"], b.inputs["Alpha"])
        if hasattr(m, "surface_render_method"):
            m.surface_render_method = "DITHERED"
    elif alpha < 1.0:
        b.inputs["Alpha"].default_value = alpha
    return m


def link(name, me):
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def box(name, size, loc, material, bevel=0.0, rot=(0, 0, 0)):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    bm.to_mesh(me); bm.free()
    o = link(name, me)
    o.location = loc
    o.rotation_euler = rot
    o.data.materials.append(material)
    if bevel > 0:
        md = o.modifiers.new("Bevel", "BEVEL"); md.width = bevel; md.segments = 3; md.limit_method = "ANGLE"
    return o


def tube(name, a, b, r0, r1, material, segs=10, smooth=True):
    """Tapered cylinder from point a to point b (Blender space)."""
    a, b = Vector(a), Vector(b)
    axis = (b - a)
    L = axis.length
    d = axis.normalized()
    u = d.orthogonal().normalized(); v = d.cross(u)
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    r0v, r1v = [], []
    for i in range(segs):
        t = 2 * math.pi * i / segs
        off = u * math.cos(t) + v * math.sin(t)
        r0v.append(bm.verts.new(a + off * r0))
        r1v.append(bm.verts.new(b + off * r1))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((r0v[i], r0v[j], r1v[j], r1v[i]))
    bm.faces.new(list(reversed(r0v))); bm.faces.new(r1v)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    o = link(name, me)
    o.data.materials.append(material)
    return o


def apply_mods(o):
    with bpy.context.temp_override(active_object=o, object=o, selected_objects=[o], selected_editable_objects=[o]):
        for md in list(o.modifiers):
            bpy.ops.object.modifier_apply(modifier=md.name)


def join(name, objs):
    objs = [o for o in objs if o is not None]
    for o in objs:
        if o.modifiers:
            apply_mods(o)
    with bpy.context.temp_override(active_object=objs[0], selected_editable_objects=objs, selected_objects=objs):
        bpy.ops.object.join()
    o = objs[0]
    o.name = name; o.data.name = name
    return o


def set_origin(o, p):
    p = Vector(p)
    o.data.transform(Matrix.Translation(-p))
    o.location = p


def image(name, w, h, pixel_fn, path):
    """Create an RGBA image from pixel_fn(x, y) -> (r, g, b, a) in sRGB 0..1 and save it as PNG."""
    img = bpy.data.images.new(name, w, h, alpha=True)
    px = [0.0] * (w * h * 4)
    for y in range(h):
        for x in range(w):
            r, g, b, a = pixel_fn(x, y)
            k = (y * w + x) * 4
            px[k:k + 4] = (r, g, b, a)
    img.pixels = px
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    return img


class KitMesh:
    """
    Low-poly mesh built face by face for the modular kits (make_building_kit.py, make_street_kit.py): only the faces
    that can be seen are emitted (no hidden backs), flat shaded, one material slot per role used. UVs are planar
    projections in metres / `uv_m` along the face's dominant axis, so a texture keeps its size on every module.
    Faces are given counter-clockwise as seen from their front (Blender's right-hand rule = outward normal).
    """

    def __init__(self, roles, uv_m=3.6):
        self.roles = roles          # role name -> bpy material
        self.uv_m = uv_m
        self.v, self.f, self.fm = [], [], []
        self.used = []

    def _mi(self, role):
        if role not in self.used:
            self.used.append(role)
        return self.used.index(role)

    def face(self, pts, role, n=None):
        """Polygon; with `n` (the wanted outward direction) the winding is fixed up to match it."""
        pts = [Vector(p) for p in pts]
        if n is not None:
            nn = Vector((0, 0, 0))
            for i in range(len(pts)):
                a, b = pts[i], pts[(i + 1) % len(pts)]
                nn += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
            if nn.dot(Vector(n)) < 0:
                pts.reverse()
        base = len(self.v)
        self.v.extend(pts)
        self.f.append(tuple(range(base, base + len(pts))))
        self.fm.append(self._mi(role))

    def quad(self, a, b, c, d, role, n=None):
        self.face((a, b, c, d), role, n)

    def rect_y(self, x0, x1, z0, z1, y, role, back=False):
        """Upright rectangle in the x-z plane at depth y, facing +y (or -y with back=True)."""
        self.quad((x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1), role, (0, -1 if back else 1, 0))

    def box(self, x0, x1, y0, y1, z0, z1, role, skip=""):
        """Axis-aligned box; `skip` lists faces to leave out: any of 'x-', 'x+', 'y-', 'y+', 'z-', 'z+'."""
        if "y+" not in skip: self.quad((x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1), role, (0, 1, 0))
        if "y-" not in skip: self.quad((x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1), role, (0, -1, 0))
        if "x+" not in skip: self.quad((x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1), role, (1, 0, 0))
        if "x-" not in skip: self.quad((x0, y0, z0), (x0, y1, z0), (x0, y1, z1), (x0, y0, z1), role, (-1, 0, 0))
        if "z+" not in skip: self.quad((x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1), role, (0, 0, 1))
        if "z-" not in skip: self.quad((x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), role, (0, 0, -1))

    def wall_with_holes(self, x0, x1, z0, z1, y, holes, role, reveal=0.0, reveal_role=None):
        """
        Wall face at depth y over [x0,x1]x[z0,z1] (facing +y) with rectangular holes (hx0, hx1, hz0, hz1); each hole
        gets inward reveals `reveal` deep. The face is cut on the grid of all hole edges, cells inside a hole skipped.
        """
        xs = sorted(set([x0, x1] + [h[0] for h in holes] + [h[1] for h in holes]))
        zs = sorted(set([z0, z1] + [h[2] for h in holes] + [h[3] for h in holes]))
        inside = lambda cx, cz: any(h[0] <= cx <= h[1] and h[2] <= cz <= h[3] for h in holes)
        # merge runs of cells along x per z row to keep the face count low
        for j in range(len(zs) - 1):
            za, zb = zs[j], zs[j + 1]
            run = None
            for i in range(len(xs) - 1):
                xa, xb = xs[i], xs[i + 1]
                solid = not inside((xa + xb) / 2, (za + zb) / 2)
                if solid and run is None:
                    run = xa
                if not solid and run is not None:
                    self.rect_y(run, xa, za, zb, y, role); run = None
            if run is not None:
                self.rect_y(run, xs[-1], za, zb, y, role)
        if reveal > 0:
            rr = reveal_role or role
            yb = y - reveal
            for hx0, hx1, hz0, hz1 in holes:
                self.quad((hx0, yb, hz0), (hx0, y, hz0), (hx0, y, hz1), (hx0, yb, hz1), rr, (1, 0, 0))     # left side
                self.quad((hx1, y, hz0), (hx1, yb, hz0), (hx1, yb, hz1), (hx1, y, hz1), rr, (-1, 0, 0))    # right side
                if hz0 > z0 + 1e-4:
                    self.quad((hx0, yb, hz0), (hx1, yb, hz0), (hx1, y, hz0), (hx0, y, hz0), rr, (0, 0, 1))  # sill floor
                self.quad((hx0, y, hz1), (hx1, y, hz1), (hx1, yb, hz1), (hx0, yb, hz1), rr, (0, 0, -1))    # head

    def frame(self, x0, x1, z0, z1, y, w, role, mullions=(), transoms=()):
        """Flat window frame (front faces only) of width w inside [x0,x1]x[z0,z1] at depth y, plus bars."""
        self.rect_y(x0, x1, z0, z0 + w, y, role)
        self.rect_y(x0, x1, z1 - w, z1, y, role)
        self.rect_y(x0, x0 + w, z0 + w, z1 - w, y, role)
        self.rect_y(x1 - w, x1, z0 + w, z1 - w, y, role)
        for mx in mullions:
            self.rect_y(mx - w / 2, mx + w / 2, z0 + w, z1 - w, y, role)
        for tz in transoms:
            self.rect_y(x0 + w, x1 - w, tz - w / 2, tz + w / 2, y, role)

    def prism(self, c, axis, r, h, segs, role, caps=(True, True), phase=0.0, r1=None):
        """Regular prism (or tapered with r1) from c along +axis ('x', 'y' or 'z') for h metres."""
        c = Vector(c)
        r1 = r if r1 is None else r1
        idx = {"x": 0, "y": 1, "z": 2}[axis]
        u_i, v_i = [(1, 2), (2, 0), (0, 1)][idx]
        def pt(k, rad, top):
            a = phase + 2 * math.pi * k / segs
            p = c.copy()
            p[u_i] += math.cos(a) * rad; p[v_i] += math.sin(a) * rad
            if top:
                p[idx] += h
            return p
        ax = Vector((0, 0, 0)); ax[idx] = 1
        for k in range(segs):
            q = [pt(k, r, False), pt(k + 1, r, False), pt(k + 1, r1, True), pt(k, r1, True)]
            mid = sum(q, Vector()) / 4
            out = mid - c; out[idx] = 0
            self.quad(*q, role, out)
        if caps[1]:
            self.face([pt(k, r1, True) for k in range(segs)], role, ax)
        if caps[0]:
            self.face([pt(k, r, False) for k in range(segs)], role, -ax)

    def build(self, name):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(p) for p in self.v], [], self.f)
        me.update(calc_edges=True)
        for poly, mi in zip(me.polygons, self.fm):
            poly.material_index = mi
            poly.use_smooth = False
        uv = me.uv_layers.new(name="UV")
        for poly in me.polygons:
            n = poly.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            for li in poly.loop_indices:
                p = me.vertices[me.loops[li].vertex_index].co
                if ax == 1:
                    u, v = (p.x if n.y > 0 else -p.x), p.z
                elif ax == 0:
                    u, v = (-p.y if n.x > 0 else p.y), p.z
                else:
                    u, v = p.x, p.y
                uv.data[li].uv = (u / self.uv_m, v / self.uv_m)
        o = link(name, me)
        for r in self.used:
            o.data.materials.append(self.roles[r])
        # recalc normals check: faces were authored CCW from the front; nothing to flip
        return o

    def tris(self):
        return sum(len(f) - 2 for f in self.f)


def export_fbx(path, objects_root=None):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=False,
        object_types={"MESH", "EMPTY"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        path_mode="RELATIVE",
    )
    print("[sdlib] exported", path)
