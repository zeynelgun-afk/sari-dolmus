#!/usr/bin/env python3
"""
Google Play store art for Sarı Dolmuş, rendered from the game's own models. One command makes everything:

    python3 store/uret.py                 # all: icon, adaptive icon layers, feature graphic
    python3 store/uret.py simge grafik    # only some of: simge (icon), on (adaptive foreground), grafik (feature graphic)
    python3 store/uret.py --taslak        # quick low-sample draft (written to the cache, store/ stays as it is)
    python3 store/uret.py --birlestir     # no Blender: only redo the 2D step (logo, glow, crops) from the last renders

The file plays two parts: plain Python (this machine's python3 + Pillow + numpy) drives everything and does the 2D step;
the same file runs inside Blender for the 3D scenes. The van, the building kit and the street kit are built by
blender/make_*.py into the cache; trees and people come from Resources/Models. Nothing under blender/ or unity/ is written.
Environment: BLENDER (path of the blender binary), SD_STORE_CACHE (intermediate files), SD_THREADS (render threads, 8).
"""
import math
import os
import random
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)
CACHE = os.environ.get("SD_STORE_CACHE", os.path.expanduser("~/.cache/sari-dolmus-scratch/store-art"))
KITS = os.path.join(CACHE, "parca")
MODELS = os.path.join(REPO, "unity/SariDolmus/Assets/Resources/Models")
THREADS = int(os.environ.get("SD_THREADS", "8"))
SHOTS = {"simge": (1024, 1024, 192), "on": (1024, 1024, 160), "grafik": (2048, 1000, 160)}   # width, height, samples

YELLOW, INK = 0xFFC800, 0x1D1F24          # Ui.Yellow, Ui.Ink (UiKit.cs)
PAINT = 0xFABA00                          # between Shop.cs "Klasik dolmuş sarısı" (F2AB00) and Ui.Yellow: under warm light F2AB00 reads orange

try:
    import bpy
except ImportError:
    bpy = None

# =====================================================================================================================
#  3D (inside Blender)
# =====================================================================================================================
if bpy:
    from mathutils import Euler, Matrix, Vector

    def lin(h):
        c = [((h >> s) & 255) / 255.0 for s in (16, 8, 0)]
        return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)

    def material(name, col, rough=.6, metal=0.0, emit=0.0, coat=0.0, emit_col=None):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes["Principled BSDF"]
        b.inputs["Base Color"].default_value = (*lin(col), 1)
        b.inputs["Roughness"].default_value = rough
        b.inputs["Metallic"].default_value = metal
        b.inputs["Coat Weight"].default_value = coat
        if emit:
            b.inputs["Emission Color"].default_value = (*lin(emit_col or col), 1)
            b.inputs["Emission Strength"].default_value = emit
        return m

    def bsdf(m):
        return m.node_tree.nodes["Principled BSDF"]

    def link(o):
        bpy.context.scene.collection.objects.link(o)
        return o

    def boxo(name, size, loc, mat, rot=(0, 0, 0), bevel=0.0):
        x, y, z = (s / 2 for s in size)
        v = [(sx * x, sy * y, sz * z) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
        f = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        me = bpy.data.meshes.new(name)
        me.from_pydata(v, [], f)
        me.materials.append(mat)
        o = link(bpy.data.objects.new(name, me))
        o.location, o.rotation_euler = loc, rot
        if bevel:
            b = o.modifiers.new("b", "BEVEL"); b.width = bevel; b.segments = 3
        return o

    def disc(name, loc, normal, r, depth, mat, segs=40):
        import bmesh
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r, radius2=r, depth=depth)
        me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
        me.materials.append(mat)
        o = link(bpy.data.objects.new(name, me))
        o.matrix_world = Matrix.Translation(loc) @ Vector(normal).to_track_quat("Z", "Y").to_matrix().to_4x4()
        return o

    def append_objects(blend, want=None):
        with bpy.data.libraries.load(blend) as (src, dst):
            dst.objects = [n for n in src.objects if want is None or n in want]
        return {o.name: o for o in dst.objects}

    def import_fbx(name):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=os.path.join(MODELS, name + ".fbx"))
        return [o for o in bpy.data.objects if o not in before]

    def area(name, loc, target, size, power, col, size_y=None, spread=None):
        l = bpy.data.lights.new(name, "AREA")
        l.energy, l.color, l.size = power, col, size
        if size_y:
            l.shape, l.size_y = "RECTANGLE", size_y
        if spread:
            l.spread = math.radians(spread)
        o = link(bpy.data.objects.new(name, l))
        o.location = loc
        o.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        return o

    def only_for(light, objects, shadows_too=False):
        """Light linking: the lamp lights only these objects (and, if asked, only they cast its shadows)."""
        c = bpy.data.collections.new(light.name + "_hedef")
        for o in objects:
            c.objects.link(o)
        light.light_linking.receiver_collection = c
        if shadows_too:
            light.light_linking.blocker_collection = c

    def camera(loc, target, lens, shift=(0, 0)):
        c = bpy.data.cameras.new("Cam")
        c.lens, c.shift_x, c.shift_y = lens, *shift
        o = link(bpy.data.objects.new("Cam", c))
        o.location = loc
        o.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        bpy.context.scene.camera = o
        return o

    # ---------- the van ----------
    def seated(people, kind, x, y, hip, cols, turn=0.0):
        """A passenger seen through the windows: the standing figure lowered so the hips meet the seat, legs cut off."""
        import bmesh
        src = people[kind + "_Idle"]
        me = src.data.copy()
        me.transform(src.matrix_world)
        bm = bmesh.new(); bm.from_mesh(me)
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, .86), plane_no=(0, 0, 1), clear_inner=True)
        bm.to_mesh(me); bm.free()
        o = link(bpy.data.objects.new("Yolcu", me))
        o.location = (x, y, hip - .9)
        o.rotation_euler = (0, 0, turn)
        recolour(o, cols)
        return o

    def recolour(o, cols):
        for s in o.material_slots:
            for role, c in cols.items():
                if s.material and s.material.name.startswith(role):
                    s.link = "OBJECT"
                    s.material = material("P_" + role, c, .8)

    SKIN, HAIR = (0xC99272, 0xB37B5A, 0xD9A684), (0x1A1412, 0x2A1C14, 0x3B2A1E, 0x8A8A88)

    def van(cabin=1.0, lamps=6.0):
        """The J10-class dolmuş from make_dolmus.py in the shop's classic yellow, with the pieces Unity adds at run time
        (wipers, tasselled windscreen fringe, route board, driver, passengers). No lettering anywhere: the route board
        carries the logo's checker band."""
        obs = append_objects(os.path.join(KITS, "dolmus.blend"))
        for o in obs.values():
            link(o)
        mats = {m.name: m for m in bpy.data.materials}
        p = bsdf(mats["Paint"])
        p.inputs["Base Color"].default_value = (*lin(PAINT), 1)
        p.inputs["Metallic"].default_value = 0
        p.inputs["Roughness"].default_value = .34
        p.inputs["Coat Weight"].default_value = 1
        p.inputs["Coat Roughness"].default_value = .06
        # window glass: a thin tinted pane that keeps its reflections (the export material is only alpha blended)
        g = mats["Glass"]; nt = g.node_tree; nt.nodes.clear()
        out, mix = nt.nodes.new("ShaderNodeOutputMaterial"), nt.nodes.new("ShaderNodeMixShader")
        tr, gl, fr = nt.nodes.new("ShaderNodeBsdfTransparent"), nt.nodes.new("ShaderNodeBsdfGlossy"), nt.nodes.new("ShaderNodeFresnel")
        tr.inputs[0].default_value = (.50, .56, .60, 1); gl.inputs["Roughness"].default_value = .02
        # Cycles inverts the IOR on back faces (total reflection: black windows), so hand it the inverse there
        geo, ior = nt.nodes.new("ShaderNodeNewGeometry"), nt.nodes.new("ShaderNodeMapRange")
        ior.inputs["To Min"].default_value, ior.inputs["To Max"].default_value = 1.5, 1 / 1.5
        nt.links.new(geo.outputs["Backfacing"], ior.inputs["Value"]); nt.links.new(ior.outputs[0], fr.inputs[0])
        nt.links.new(fr.outputs[0], mix.inputs[0]); nt.links.new(tr.outputs[0], mix.inputs[1])
        nt.links.new(gl.outputs[0], mix.inputs[2]); nt.links.new(mix.outputs[0], out.inputs[0])
        for n, c, e in (("HeadLight", 0xFFE9BE, lamps), ("Amber", 0xFF5200, .45), ("InteriorLight", 0xFFE2B0, 5 * cabin)):
            b = bsdf(mats[n])
            b.inputs["Emission Color"].default_value = (*lin(c), 1); b.inputs["Emission Strength"].default_value = e
        bsdf(mats["Amber"]).inputs["Base Color"].default_value = (*lin(0xC25A08), 1)
        bsdf(mats["Tyre"]).inputs["Base Color"].default_value = (*lin(0x1E1F22), 1)
        bsdf(mats["Plate"]).inputs["Base Color"].default_value = (*lin(0xD9DADB), 1)

        black, ink = material("Siyah", 0x101114, .45), material("Murekkep", INK, .5)
        velvet, gold = material("Kadife", 0x7A1428, .95), material("Sirma", 0xE0AC2C, .3, .7)
        board_y = material("Tabela", YELLOW, .5, emit=.25 * cabin)
        # wheels: ring of vent holes and a dark lip, so the rims read as steel wheels
        for x, y in ((.88, 2.35), (-.88, 2.35), (.88, -2.05), (-.88, -2.05)):
            s = 1 if x > 0 else -1
            for k in range(10):
                a = k * math.tau / 10
                disc("Delik", (x + s * .1105, y + math.cos(a) * .162, .42 + math.sin(a) * .162), (1, 0, 0), .024, .004, black, 16)
        # cab doors: shut lines
        for s in (-1, 1):
            boxo("Derz", (.006, .012, 1.72), (s * 1.0, 1.36, 1.5), black)
        # windscreen: base point, up and outward directions of the glass (make_dolmus.py WS_*)
        rake = math.atan2(.25, .95)
        up, n = Vector((0, -math.sin(rake), math.cos(rake))), Vector((0, math.cos(rake), math.sin(rake)))
        base = Vector((0, 3.067 - (1.70 - 1.625) * (.25 / .95), 1.70))
        for px, ang in ((-.62, 12), (.12, 12)):
            a = math.radians(ang)
            d = Vector((1, 0, 0)) * math.cos(a) + up * math.sin(a)
            c = base + Vector((px, 0, 0)) + n * .03
            m = Matrix((d, n, d.cross(n))).transposed().to_4x4()
            for ln, w, t, off in ((.62, .022, .016, .0), (.56, .012, .016, .016)):
                o = boxo("Silecek", (ln, t, w), (0, 0, 0), black)
                o.matrix_world = Matrix.Translation(c + d * ln / 2 + n * off) @ m
            disc("SilecekGobek", c + n * .01, n, .03, .04, black, 16)
        # saçak: velvet band with gold-tipped tassels (BusModel.SetFringe), drawn a little bigger to survive small sizes
        fy, fz = 2.775, 2.47
        boxo("Sacak", (1.62, .012, .07), (0, fy, fz + .02), velvet)
        boxo("SacakSirma", (1.62, .016, .012), (0, fy, fz - .015), gold)
        for i in range(27):
            x = -.78 + 1.56 * i / 26
            boxo("Puskul", (.024, .012, .06), (x, fy, fz - .045), velvet)
            disc("PuskulUc", (x, fy, fz - .08), (0, 0, 1), .013, .024, gold, 10)
        # route board behind the screen: yellow with the two-row checker band
        bz, by, tilt = 2.245, 2.80, Euler((rake, 0, 0))
        boxo("GuzergahTabelasi", (1.0, .015, .2), (0, by, bz), board_y, tilt)
        for r in range(2):
            for k in range(16):
                if (r + k) % 2 == 0:
                    off = Vector((-.45 + k * .06, .009, -.03 + r * .06)); off.rotate(tilt)
                    boxo("Dama", (.06, .004, .06), Vector((0, by, bz)) + off, ink, tilt)
        # people: the driver (left seat) and a few passengers
        ppl = {o.name: o for o in import_fbx("People")}
        rnd = random.Random(4)
        seated(ppl, "Man", -.5, 1.66, 1.33, dict(PSkin=SKIN[1], PHair=HAIR[0], PShirt=0xE9E6DC, PPants=0x20242C))
        seats = [(o.location.x, o.location.y) for nme, o in sorted(obs.items()) if nme.startswith("Seat_") and nme != "Seat_Driver"]
        for i, (x, y) in enumerate(seats):
            if i in (1, 4, 6, 7, 9, 12):
                kind = ("Woman", "Man", "WomanCasual", "ManSuit", "WomanDress", "Woman")[(1, 4, 6, 7, 9, 12).index(i)]
                c = rnd.choice((0xB8452E, 0x2F6E8C, 0xD8D2C0, 0x557A46, 0x8C5A7A))
                seated(ppl, kind, x, y, 1.30, dict(PSkin=rnd.choice(SKIN), PHair=rnd.choice(HAIR), PShirt=c, PTop=c, PDress=c))
        # warm cabin light (Unity adds the same kind of soft point light)
        for y in (1.7, -.4, -2.2):
            l = bpy.data.lights.new("Kabin", "POINT"); l.energy = 34 * cabin; l.color = (1, .78, .5); l.shadow_soft_size = .15
            k = link(bpy.data.objects.new("Kabin", l)); k.location = (0, y, 2.5)
            k.visible_camera = k.visible_glossy = k.visible_transmission = False
        for o in ppl.values():
            o.hide_render = True
        parts = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.name not in ppl]
        return ppl, parts

    # ---------- render settings ----------
    def setup(shot, transparent=False, exposure=0.0):
        w, h, smp = SHOTS[shot]
        sc = bpy.context.scene
        sc.render.engine = "CYCLES"
        sc.cycles.device = "CPU"
        draft = "--taslak" in sys.argv
        sc.cycles.samples = 40 if draft else smp
        sc.cycles.use_denoising = True
        sc.cycles.max_bounces = 8
        sc.cycles.transparent_max_bounces = 24
        sc.cycles.sample_clamp_indirect = 6
        sc.cycles.seed = 7
        sc.render.threads_mode, sc.render.threads = "FIXED", THREADS
        sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = w, h, 50 if draft else 100
        sc.render.film_transparent = transparent
        sc.render.image_settings.file_format = "PNG"
        sc.render.image_settings.color_mode = "RGBA" if transparent else "RGB"
        sc.render.image_settings.color_depth = "16"
        sc.view_settings.view_transform = "Khronos PBR Neutral"      # keeps the dolmuş yellow a yellow (AgX turns it to sand)
        sc.view_settings.exposure = exposure
        sc.render.filepath = os.path.join(CACHE, "taslak" if draft else "ham", shot + ".png")

    def world(nodes):
        w = bpy.data.worlds.new("Gok"); bpy.context.scene.world = w; w.use_nodes = True
        nodes(w.node_tree)

    def dusk_sky(strength, sun_dir, band=.22, glow_amount=.85, tones=(0xD9767A, 0x75598F, 0x323F7C)):
        """Evening sky: indigo above, peach and orange along the horizon, hottest where the sun went down."""
        def build(t):
            N, L = t.nodes.new, t.links.new
            bg = t.nodes["Background"]; bg.inputs[1].default_value = strength
            geo = N("ShaderNodeTexCoord"); sep = N("ShaderNodeSeparateXYZ"); L(geo.outputs["Generated"], sep.inputs[0])
            ramp = N("ShaderNodeValToRGB"); L(sep.outputs["Z"], ramp.inputs[0])
            stops = [(0, 0x8A5560), (.004, 0xE98A4E), (band * .35, tones[0]), (band, tones[1]), (band * 1.9, tones[2]), (.85, 0x121A3E)]
            e = ramp.color_ramp.elements
            while len(e) < len(stops):
                e.new(.5)
            for el, (pos, c) in zip(e, stops):
                el.position, el.color = pos, (*lin(c), 1)
            dot = N("ShaderNodeVectorMath"); dot.operation = "DOT_PRODUCT"; L(geo.outputs["Generated"], dot.inputs[0])
            dot.inputs[1].default_value = Vector((*sun_dir, .03)).normalized()
            mr = N("ShaderNodeMapRange"); mr.interpolation_type = "SMOOTHERSTEP"; L(dot.outputs["Value"], mr.inputs["Value"])
            mr.inputs["From Min"].default_value, mr.inputs["From Max"].default_value = .72, 1.0
            glow = N("ShaderNodeMix"); glow.data_type = "RGBA"; glow.blend_type = "ADD"
            sc = N("ShaderNodeMath"); sc.operation = "MULTIPLY"; sc.inputs[1].default_value = glow_amount; L(mr.outputs[0], sc.inputs[0])
            L(sc.outputs[0], glow.inputs["Factor"]); L(ramp.outputs[0], glow.inputs["A"]); glow.inputs["B"].default_value = (*lin(0xFFB347), 1)
            L(glow.outputs["Result"], bg.inputs[0])
        world(build)

    # ---------- scene: icon ----------
    def scene_icon(shot):
        fg = shot == "on"
        _, me = van(cabin=2.0, lamps=7)
        dusk_sky(strength=.8, sun_dir=(-.75, -.66), band=.16, glow_amount=.12, tones=(0xC08A66, 0x5E5A66, 0x2E3B58))      # only seen as reflections in the paint and the glass
        # low, close and a little wide: the nose leads, the row of windows still says "minibus"
        camera((-5.35, 9.2, 1.12), (-.12, 1.0, 1.36), 47 if fg else 60)
        area("Ana", (-5.5, 9.0, 6.5), (0, 1.5, 1.3), 5, 850, (1, .97, .93))                 # key, front left, neutral: keeps the yellow yellow
        nose = area("Burun", (3.0, 9.5, 3.0), (0, 3, 1.4), 3.0, 380, (1, .95, .88))          # nose fill
        nose.visible_glossy = False
        rim = area("SicakKenar", (6.0, 1.0, 4.4), (.6, 2.4, 2.2), 1.6, 1500, (1, .42, .10), 5)   # warm rim on the far edge and roof
        dusk = area("Batan", (-3.4, -9.5, 2.6), (-1, -1.5, 1.7), 1.6, 420, (1, .60, .14), 3)   # sunset skimming the window side
        dusk.visible_glossy = False
        for l in (nose, rim, dusk):
            only_for(l, me)                          # they shape the van and leave the floor calm
        area("Tavan", (-1, 0, 8), (0, 0, 2.8), 3, 200, (.75, .85, 1), 7)
        for x in (-.68, .68):                        # headlight pools on the ground
            h = bpy.data.lights.new("Far", "SPOT"); h.energy = 420; h.color = (1, .78, .45); h.spot_size = 1.5; h.spot_blend = 1; h.shadow_soft_size = .12
            o = link(bpy.data.objects.new("Far", h)); o.location = (x, 3.45, 1.05)
            o.rotation_euler = Vector((x * .25, 1, -.32)).to_track_quat("-Z", "Y").to_euler(); o.visible_glossy = False
        if not fg:
            m = material("Zemin", 0x161A24, .38)
            nt = m.node_tree; b = bsdf(m); b.inputs["Specular IOR Level"].default_value = .22
            # the floor fades out around the van, so the painted background shows without a horizon line
            tc, ln, mr = nt.nodes.new("ShaderNodeNewGeometry"), nt.nodes.new("ShaderNodeVectorMath"), nt.nodes.new("ShaderNodeMapRange")
            ln.operation = "LENGTH"; mr.interpolation_type = "SMOOTHSTEP"
            mr.inputs["From Min"].default_value, mr.inputs["From Max"].default_value = 3.0, 9.5
            mr.inputs["To Min"].default_value, mr.inputs["To Max"].default_value = 1, 0
            nt.links.new(tc.outputs["Position"], ln.inputs[0]); nt.links.new(ln.outputs["Value"], mr.inputs["Value"])
            nt.links.new(mr.outputs[0], b.inputs["Alpha"])
            boxo("Zemin", (400, 400, .02), (0, 0, -.012), m)
        else:                                        # adaptive layer: only the van's own shadow is kept of the ground
            f = boxo("Zemin", (16, 16, .02), (0, 0, -.012), material("Zemin", 0x808080, 1)); f.is_shadow_catcher = True
        setup(shot, transparent=True, exposure=.15)

    # ---------- scene: feature graphic ----------
    def foliage(o):
        """Imported tree: textures as alpha cut-outs, a little light through the leaves."""
        for m in o.data.materials:
            b = bsdf(m)
            img = next((n for n in m.node_tree.nodes if n.type == "TEX_IMAGE"), None)
            b.inputs["Specular IOR Level"].default_value = .15
            b.inputs["Roughness"].default_value = .8
            if img and not m.name.startswith(("Bark", "PalmBark")):
                m.node_tree.links.new(img.outputs["Alpha"], b.inputs["Alpha"])
                b.inputs["Subsurface Weight"].default_value = 0
        return o

    def copy_of(o, loc, rot=0.0, scale=1.0):
        c = link(o.copy())
        c.matrix_world = Matrix.Translation(loc) @ Matrix.Rotation(rot, 4, "Z") @ Matrix.Diagonal((scale, scale, scale, 1)) @ o.matrix_world
        c.hide_render = False
        return c

    WALLS = (0xE8DCC4, 0xE3C9A6, 0xD8D0C4, 0xE9D9C6, 0xCDA98C, 0xDDE0DC)
    SHOPS = (0xB8392B, 0x1F6F63, 0x24538F, 0xC9601F, 0x6A2C52, 0x2D3440)

    def far_block(col):
        """Distant building in the evening haze (no lighting needed): colour fades into the horizon glow, small lit windows."""
        m = material("Siluet", 0x000000, 1, emit=.62)
        N, L, b = m.node_tree.nodes.new, m.node_tree.links.new, bsdf(m)
        b.inputs["Specular IOR Level"].default_value = 0
        geo, sep = N("ShaderNodeNewGeometry"), N("ShaderNodeSeparateXYZ"); L(geo.outputs["Position"], sep.inputs[0])
        hm = N("ShaderNodeMapRange"); L(sep.outputs["Z"], hm.inputs["Value"]); hm.inputs["From Max"].default_value = 32
        haze = N("ShaderNodeMix"); haze.data_type = "RGBA"; L(hm.outputs[0], haze.inputs["Factor"])
        haze.inputs["A"].default_value, haze.inputs["B"].default_value = (*lin(0xB26C72), 1), (*lin(col), 1)
        # window grid 3 m x 3 m: inside the pane, and only the cells a random number picks
        def cell(out, size):
            d, f, fl = N("ShaderNodeMath"), N("ShaderNodeMath"), N("ShaderNodeMath")
            d.operation, f.operation, fl.operation = "DIVIDE", "FRACT", "FLOOR"
            d.inputs[1].default_value = size; L(out, d.inputs[0]); L(d.outputs[0], f.inputs[0]); L(d.outputs[0], fl.inputs[0])
            g = N("ShaderNodeMath"); g.operation = "COMPARE"; g.inputs[1].default_value, g.inputs[2].default_value = .5, .2; L(f.outputs[0], g.inputs[0])
            return g.outputs[0], fl.outputs[0]
        ax, ix = cell(sep.outputs["X"], 2.6); az, iz = cell(sep.outputs["Z"], 3.0)
        cb, wn, gt = N("ShaderNodeCombineXYZ"), N("ShaderNodeTexWhiteNoise"), N("ShaderNodeMath")
        L(ix, cb.inputs[0]); L(iz, cb.inputs[1]); L(cb.outputs[0], wn.inputs["Vector"]); gt.operation = "GREATER_THAN"; gt.inputs[1].default_value = .86; L(wn.outputs["Value"], gt.inputs[0])
        m1, m2 = N("ShaderNodeMath"), N("ShaderNodeMath"); m1.operation = m2.operation = "MULTIPLY"
        L(ax, m1.inputs[0]); L(az, m1.inputs[1]); L(m1.outputs[0], m2.inputs[0]); L(gt.outputs[0], m2.inputs[1])
        mix = N("ShaderNodeMix"); mix.data_type = "RGBA"; L(m2.outputs[0], mix.inputs["Factor"]); L(haze.outputs["Result"], mix.inputs["A"])
        mix.inputs["B"].default_value = (*lin(0xE8A878), 1); L(mix.outputs["Result"], b.inputs["Emission Color"])
        return m

    def shop_window(rnd):
        """Lit shop window: warm light with blurred shelves and goods behind it instead of a flat glow."""
        m = material("Vitrin", 0x2A2118, .08)
        N, L, b = m.node_tree.nodes.new, m.node_tree.links.new, bsdf(m)
        geo, mp, vor, ramp = N("ShaderNodeNewGeometry"), N("ShaderNodeMapping"), N("ShaderNodeTexVoronoi"), N("ShaderNodeValToRGB")
        # goods: soft blocks on shelf rows, kept low in contrast; the glow falls off towards the pavement
        L(geo.outputs["Position"], mp.inputs[0]); mp.inputs["Scale"].default_value = (1, 1.5, 1.5)
        mp.inputs["Location"].default_value = (0, rnd.uniform(0, 50), 0)
        L(mp.outputs[0], vor.inputs["Vector"]); vor.feature = "SMOOTH_F1"; vor.inputs["Smoothness"].default_value = .6
        sep, hm, mul = N("ShaderNodeSeparateXYZ"), N("ShaderNodeMapRange"), N("ShaderNodeMath")
        L(geo.outputs["Position"], sep.inputs[0]); L(sep.outputs["Z"], hm.inputs["Value"])
        hm.inputs["From Min"].default_value, hm.inputs["From Max"].default_value = .1, 2.9
        hm.inputs["To Min"].default_value, hm.inputs["To Max"].default_value = .35, 1.15
        mul.operation = "MULTIPLY_ADD"; mul.inputs[1].default_value = -.22; L(vor.outputs["Distance"], mul.inputs[0]); L(hm.outputs[0], mul.inputs[2])
        L(mul.outputs[0], ramp.inputs[0])
        a, z = ramp.color_ramp.elements
        a.position, a.color, z.position, z.color = .0, (*lin(0x4A2510), 1), .95, (*lin(rnd.choice((0xFFC070, 0xFFD9A0, 0xFFCF90))), 1)
        L(ramp.outputs[0], b.inputs["Emission Color"]); b.inputs["Emission Strength"].default_value = rnd.uniform(.7, 1.2)
        return m

    def apartment(kit, x, y0, bays, floors, side, rnd, shops=True, lit=.30):
        """One apartment block along the street: facade line at x, from y0 towards -y; side +1 looks to +x, -1 to -x."""
        W, GF, FH = 3.4, 3.6, 3.0
        L, H = bays * W, GF + floors * FH
        rot = -math.pi / 2 if side > 0 else math.pi / 2
        wall = material("Duvar", rnd.choice(WALLS), .9)
        stone, shut = material("Tas", 0x8F8A84, .85), material("Panjur", rnd.choice((0xE0DDD5, 0x9A8F7C, 0x6E7F78)), .7)
        warm = [material("Isik", 0x30261A, .1, emit=e, emit_col=c) for e, c in ((.85, 0xFFAE4E), (.6, 0xFFC070), (.42, 0xFF9540))]
        dark = material("KoyuCam", 0x1C2738, .06, .4)
        rail = rnd.choice(("X_RailIron", "X_RailGlass", "X_RailSolid"))

        def put(part, along, z, over=None, sx=1.0, sz=1.0):
            o = link(kit[part].copy())
            o.matrix_world = Matrix.Translation((x, y0 - L / 2 + (-along if side > 0 else along), z)) @ Matrix.Rotation(rot, 4, "Z") @ Matrix.Diagonal((sx, 1, sz, 1))
            roles = {"KWall": wall, "KStone": stone, "KBalPanel": wall, "KShutter": shut, **(over or {})}
            for s in o.material_slots:
                if s.material and s.material.name in roles:
                    m = roles[s.material.name]; s.link = "OBJECT"; s.material = m
            return o

        for i in range(bays):
            a = -L / 2 + W * (i + .5)
            if i == bays // 2:
                put("G_Entrance", a, 0, {"KPane": warm[1]})
            elif shops:
                sign = material("Levha", rnd.choice(SHOPS), .5); bsdf(sign).inputs["Emission Color"].default_value = bsdf(sign).inputs["Base Color"].default_value
                bsdf(sign).inputs["Emission Strength"].default_value = .35
                put("G_Shop", a, 0, {"KShopPane": shop_window(rnd)})
                put("X_Sign", a, 0, {"KSign": sign})
                if rnd.random() < .5:
                    put("X_Awning", a, 0, {"KAwning": material("Tente", rnd.choice(SHOPS), .85)})
            else:
                put("G_Window", a, 0, {"KPane": rnd.choice(warm + [dark] * 3)})
            col_bal = i % 2 == 0
            for f in range(floors):
                z = GF + f * FH
                pane = rnd.choice(warm) if rnd.random() < lit else dark
                put("U_Balcony" if col_bal else "U_Window", a, z, {"KPane": pane})
                if col_bal:
                    put(rail, a, z)
                elif rnd.random() < .3:
                    put("X_Shutter", a, z)
                if not col_bal and rnd.random() < .3:
                    put("X_AC", a, z)
        put("K_Band", 0, GF - .02, sx=L); put("K_Cornice", 0, H, sx=L)
        for e in (-L / 2, L / 2):
            put("C_Pilaster", e, 0, sz=H + .45)
        depth = 11
        boxo("Govde", (depth, L, H + .4), (x - side * depth / 2, y0 - L / 2, (H + .4) / 2), wall)
        for f in range(floors):                     # small windows in the end wall that faces the camera
            for c in range(3):
                zc = GF + f * FH + 1.75
                xc = x - side * (2.2 + c * 3.3)
                boxo("YanCam", (1.1, .05, 1.3), (xc, y0 + .02, zc), rnd.choice(warm) if rnd.random() < lit else dark)
                boxo("YanDenizlik", (1.3, .16, .06), (xc, y0 + .05, zc - .7), stone)
        for k in range(max(1, bays // 2)):          # the roofs of Adana: solar water heaters and tanks
            a = -L / 2 + W * (2 * k + 1)
            o = put(rnd.choice(("R_Solar", "R_Solar", "R_Tank")), a, H + .4)
            o.location.x -= side * rnd.uniform(2, 4)
        o = put("R_Penthouse", 0, H + .4); o.location.x -= side * 6

    def scene_feature(shot):
        rnd = random.Random(23)
        ppl, me = van(cabin=1.6, lamps=9)
        for o in list(bpy.context.scene.objects):          # the van drives in the right-hand lane
            if o.parent is None and o.name not in ppl:
                o.location.x += 1.9
        KERB, FACE = 4.0, 9.2                               # kerb line and facades, either side of the road's centre
        # ground
        asphalt = material("Asfalt", 0x34363C, .62)
        nt = asphalt.node_tree; b = bsdf(asphalt)
        noise = nt.nodes.new("ShaderNodeTexNoise"); noise.inputs["Scale"].default_value = 28; noise.inputs["Detail"].default_value = 6
        tc = nt.nodes.new("ShaderNodeNewGeometry"); nt.links.new(tc.outputs["Position"], noise.inputs["Vector"])
        # washed street: broad patches of damp, shinier asphalt that pick up the lamps and the sky
        damp, dr = nt.nodes.new("ShaderNodeTexNoise"), nt.nodes.new("ShaderNodeMapRange")
        damp.inputs["Scale"].default_value = .45; damp.inputs["Detail"].default_value = 3; nt.links.new(tc.outputs["Position"], damp.inputs["Vector"])
        dr.inputs["From Min"].default_value, dr.inputs["From Max"].default_value = .42, .62
        dr.inputs["To Min"].default_value, dr.inputs["To Max"].default_value = .22, .6
        nt.links.new(damp.outputs["Fac"], dr.inputs["Value"]); nt.links.new(dr.outputs[0], b.inputs["Roughness"])
        bump = nt.nodes.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = .12; bump.inputs["Distance"].default_value = .01
        nt.links.new(noise.outputs["Fac"], bump.inputs["Height"]); nt.links.new(bump.outputs[0], b.inputs["Normal"])
        boxo("Yol", (KERB * 2, 420, .1), (0, -180, -.05), asphalt)
        white, pave, joint = material("Cizgi", 0xD9D8D2, .7), material("Kaldirim", 0xA39B90, .85), material("Derz", 0x6F6860, .9)
        ky, kk = material("BordurSari", 0xE2B11A, .7), material("BordurSiyah", 0x25262A, .7)
        for k in range(26):
            boxo("Serit", (.14, 2.4, .012), (0, 9 - k * 6, .004), white)
        for s in (-1, 1):
            boxo("Kaldirim", (60, 420, .16), (s * (KERB + .18 + 30), -180, .06), pave)
            for k in range(170):                            # painted kerbstones, yellow and black
                boxo("Bordur", (.18, .98, .17), (s * (KERB + .09), 18 - k, .062), ky if k % 2 else kk)
        for k in range(60):
            boxo("Derz", (6, .02, .003), (KERB + 3.2, 16 - k * .8, .1412), joint)
        for k in range(7):
            boxo("Derz", (.02, 60, .003), (KERB + .9 + k * .8, -14, .1412), joint)
        # far side: a row of apartments behind the van
        kit = append_objects(os.path.join(KITS, "building_kit.blend"))
        y = 16.0
        for bays, floors in ((5, 5), (4, 4), (5, 6), (5, 4), (4, 6), (5, 5), (5, 6)):
            apartment(kit, -FACE, y, bays, floors, 1, rnd)
            y -= bays * 3.4 + 1.6
        # near side: open (park and stop) next to the camera, buildings only further down the street
        y = -58.0
        for bays, floors in ((5, 4), (4, 5), (5, 6)):
            apartment(kit, FACE + 1.5, y, bays, floors, -1, rnd)
            y -= bays * 3.4 + 1.6
        # skyline at the end of the street: hazy blocks, paler towards the ground, a few windows already lit
        for k in range(46):
            c = rnd.choice((0x84506E, 0x744C70, 0x925A6C))
            w, h = rnd.uniform(10, 18), rnd.uniform(18, 38)
            boxo("Siluet", (w, 8, h), (-110 + k * 9.5, -190 - rnd.uniform(0, 30), h / 2 - 1), far_block(c))
        # trees: date palms and bitter-orange trees
        trees = {}
        for n in ("Tree_Palm", "Tree_Turunc", "Tree_Plane"):
            obs = import_fbx(n)
            o = next(x for x in obs if x.type == "MESH")
            m = o.matrix_world.copy(); o.parent = None; o.matrix_world = m
            foliage(o); o.hide_render = True
            trees[n] = o
        for x, y, sc in ((6.2, -13, .92), (6.0, -24, 1.0), (5.8, -36, 1.0), (5.6, -50, 1.05), (14.5, -14, .95), (-5.4, -13, 1.0), (-5.4, -27, 1.05), (-5.4, -43, 1.0), (-5.4, -60, 1.1)):
            copy_of(trees["Tree_Palm"], (x, y, .14), rnd.uniform(0, 6), sc)
        for x, y, sc in ((9.6, -3.4, .95), (10.8, -20, .9), (6.0, -31, 1), (5.7, -45, 1), (12.4, -10, 1.05), (-5.4, 7.0, 1), (-5.4, -6, 1), (-5.4, -20, 1), (-5.4, -35, 1)):
            copy_of(trees["Tree_Turunc"], (x, y, .14), rnd.uniform(0, 6), sc)
        for x, y, sc in ((22, -22, 1), (16, -30, 1.0), (24, -38, 1.1), (13, -42, 1), (18, -50, 1.1)):
            copy_of(trees["Tree_Plane"], (x, y, .1), rnd.uniform(0, 6), sc)
        # street lamps
        street = append_objects(os.path.join(KITS, "street_kit.blend"))
        bpy.data.materials["KLampLens"].node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = (*lin(0xFFD08A), 1)
        bpy.data.materials["KLampLens"].node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 9
        for s, ys in ((1, (-31, -55, -79)), (-1, (3, -20, -44, -68, -92))):
            for y in ys:
                copy_of(street["Lamp"], (s * (KERB + .55), y, .14), math.pi / 2 if s > 0 else -math.pi / 2)
                l = bpy.data.lights.new("Lamba", "SPOT"); l.energy = 900; l.color = (1, .72, .40); l.spot_size = 2.4; l.spot_blend = .8; l.shadow_soft_size = .2
                link(bpy.data.objects.new("Lamba", l)).location = (s * (KERB - .7), y, 6.7)
        # passengers waiting at the kerb for the van
        for kind, x, y, turn, c in (("WomanDress_Idle", 4.75, -.9, 118, dict(PSkin=SKIN[2], PHair=HAIR[2], PDress=0xC2402F, PShoes=0x2A2020)),
                                    ("Man_Idle", 5.35, -.1, 100, dict(PSkin=SKIN[0], PHair=HAIR[0], PShirt=0xE6E1D4, PPants=0x2D3A55)),
                                    ("Woman_W0", 6.9, -2.6, 78, dict(PSkin=SKIN[1], PHair=HAIR[1], PShirt=0xE0D8C8, PTop=0x2F7F86, PPants=0x3A3A42))):
            recolour(copy_of(ppl[kind], (x, y, .14), math.radians(turn)), c)
        # light: the sun has just gone down behind the left end of the street
        dusk_sky(strength=1.0, sun_dir=(.36, -1), band=.30, glow_amount=.55)
        sun = bpy.data.lights.new("Gunes", "SUN"); sun.energy = 2.6; sun.color = (1, .55, .25); sun.angle = math.radians(3)
        link(bpy.data.objects.new("Gunes", sun)).rotation_euler = Vector((-1, .55, -.26)).to_track_quat("-Z", "Y").to_euler()
        # two lamps for the van alone: a neutral softbox on the nose, low gold sunlight along the door side
        nose = area("Dolgu", (4.5, 14, 6), (1.9, 2.5, 1.3), 5, 1150, (1, .96, .90)); only_for(nose, me)
        gold = area("Yan", (12, 1.5, 3.4), (2.9, .3, 1.5), 3, 1000, (1, .74, .36), 4); only_for(gold, me, True); gold.visible_glossy = False
        area("Kaldirim", (8.5, 12, 6), (5.6, 0, 1), 4, 260, (1, .80, .60))
        camera((5.9, 12.6, 1.5), (3.32, 0, 1.97), 36)
        setup(shot)

    SCENES = {"simge": scene_icon, "on": scene_icon, "grafik": scene_feature}

    def blender_main():
        shot = sys.argv[sys.argv.index("--") + 1]
        bpy.ops.wm.read_factory_settings(use_empty=True)
        SCENES[shot](shot)
        bpy.ops.render.render(write_still=True)
        print("[uret] rendered", bpy.context.scene.render.filepath)

    blender_main()
    sys.exit(0)

# =====================================================================================================================
#  Driver + 2D step (plain Python)
# =====================================================================================================================
BLENDER = os.environ.get("BLENDER", os.path.expanduser("~/Applications/blender-4.5.15-linux-x64/blender"))


def blender(*args):
    r = subprocess.run(["nice", BLENDER, "-b", "--factory-startup", "--python-exit-code", "1", *args], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
    if r.returncode:
        sys.exit(r.stdout[-3000:])


def kits():
    os.makedirs(KITS, exist_ok=True)
    for k in ("dolmus", "building_kit", "street_kit"):
        src, out = os.path.join(REPO, "blender", f"make_{k}.py"), os.path.join(KITS, k + ".blend")
        if not os.path.exists(out) or os.path.getmtime(out) < os.path.getmtime(src):
            blender("--python", src, "--", "--out", os.path.join(KITS, k + ".fbx"), "--blend", out)


# ---------- 2D: linear-light helpers ----------
def np_():
    import numpy
    return numpy


def rgb(h):
    return tuple((h >> k) & 255 for k in (16, 8, 0))


def to_lin(a):
    np = np_()
    return np.where(a <= .04045, a / 12.92, ((a + .055) / 1.055) ** 2.4)


def to_srgb(a):
    np = np_()
    a = np.clip(a, 0, 1)
    return np.where(a <= .0031308, a * 12.92, 1.055 * a ** (1 / 2.4) - .055)


def load(path):
    """PNG (8 or 16 bit) as float RGBA, straight alpha."""
    import subprocess as sp
    np = np_()
    w, h = map(int, sp.check_output(["magick", "identify", "-format", "%w %h", path], text=True).split())
    raw = sp.check_output(["magick", path, "-alpha", "on", "-depth", "16", "-endian", "LSB", "RGBA:-"])
    return np.frombuffer(raw, "<u2").reshape(h, w, 4).astype("float32") / 65535


def blur(a, r):
    """Gaussian blur of a float image (three box passes), edges extended."""
    np = np_()
    if a.ndim == 2:
        return blur(a[..., None], r)[..., 0]
    k = max(1, int(round(r * 1.2)))
    for axis in (0, 1):
        for _ in range(3):
            pad = [(0, 0)] * 3; pad[axis] = (k + 1, k)
            c = np.cumsum(np.pad(a, pad, "edge").astype("float64"), axis)
            n = a.shape[axis]
            hi = np.take(c, range(2 * k + 1, 2 * k + 1 + n), axis); lo = np.take(c, range(0, n), axis)
            a = ((hi - lo) / (2 * k + 1)).astype("float32")
    return a


def bloom(img, amount, threshold=.80, radii=(.006, .02, .06)):
    """Lens glow around the lamps: the brightest, least yellow parts of the picture bleed a warm halo (linear light)."""
    np = np_()
    key = np.clip((img[..., 2:3] - threshold) / (1 - threshold), 0, 1)      # blue channel: lamps and glass, never the yellow paint
    src = key * np.array([1.0, .74, .38], "float32")
    w = img.shape[1]
    glow = sum(blur(src, w * r) * g for r, g in zip(radii, (.55, .8, 1.2)))
    return 1 - (1 - np.clip(img, 0, 1)) * (1 - np.clip(glow * amount, 0, 1))


def dither_save(lin_img, path, size, alpha=None):
    """Resize in linear light, add half a step of noise (no banding in the dark gradients), save 8 bit."""
    from PIL import Image
    np = np_()
    chans = [lin_img[..., i] * (alpha if alpha is not None else 1) for i in range(3)] + ([alpha] if alpha is not None else [])
    out = np.stack([np.asarray(Image.fromarray(c.astype("float32"), "F").resize(size, Image.LANCZOS)) for c in chans], -1)
    if alpha is not None:
        a = np.clip(out[..., 3:], 0, 1)
        out = np.concatenate([out[..., :3] / np.maximum(a, 1e-4), a], -1)
    noise = np.random.default_rng(1).uniform(-.5, .5, out.shape[:2] + (1,)) / 255
    res = to_srgb(out[..., :3]) + noise
    if alpha is not None:
        res = np.concatenate([res, out[..., 3:]], -1)
    im = Image.fromarray((np.clip(res, 0, 1) * 255 + .5).astype("uint8"), "RGBA" if alpha is not None else "RGB")
    im.save(path, optimize=True)
    print("[uret]", os.path.relpath(path, REPO), im.size, im.mode)
    return im


# ---------- 2D: icon background ----------
def night(n, warm=.62):
    """The panel colour of the game's menus as an evening: ink blue, a warm afterglow low behind the van."""
    np = np_()
    y, x = np.mgrid[0:n, 0:n].astype("float32") / (n - 1)
    c = lambda h: to_lin(np.array(rgb(h), "float32") / 255)
    smooth = lambda a, b, v: (lambda t: t * t * (3 - 2 * t))(np.clip((v - a) / (b - a), 0, 1))[..., None]
    img = c(0x141A2B) * (1 - smooth(0, .66, y)) + c(0x2C3654) * smooth(0, .66, y)
    img = img * (1 - smooth(.66, 1, y)) + c(0x10131C) * smooth(.66, 1, y)
    d = np.sqrt(((x - .54) / .62) ** 2 + ((y - .64) / .30) ** 2)
    glow = np.exp(-(d ** 2) * 1.5)[..., None]
    return (img + glow * c(0xF07A2C) * warm).astype("float32")


def icon(raw):
    np = np_()
    a = load(raw)
    n = a.shape[0]
    base, al = night(n), a[..., 3:]
    img = to_lin(a[..., :3]) * al + base * (1 - al)
    img = bloom(img, .8)
    dither_save(img, os.path.join(HERE, "icon-1024.png"), (1024, 1024))
    dither_save(img, os.path.join(HERE, "icon-512.png"), (512, 512)).convert("RGBA").save(os.path.join(HERE, "icon-512.png"), optimize=True)   # Play: 32-bit PNG, fully opaque


def adaptive(raw):
    """Foreground: the van alone, scaled so every opaque pixel stays inside the 264 px safe circle (66 of 108 dp)."""
    from PIL import Image, ImageDraw
    np = np_()
    a = load(raw)
    ys, xs = np.nonzero(a[..., 3] > .93)      # the van; the soft shadow around it may leave the circle
    # smallest circle around the silhouette (a few steps towards the farthest point are enough here)
    p = np.stack([xs, ys], 1).astype("float64"); p = p[:: max(1, len(p) // 60000)]
    c, step = p.mean(0), .5
    for _ in range(400):
        c += (p[np.argmax(((p - c) ** 2).sum(1))] - c) * step; step *= .97
    r = math.sqrt(((p - c) ** 2).sum(1).max())
    N = 432 * 4
    scale = 130 * 4 / r
    w = int(round(a.shape[1] * scale))
    img = bloom(to_lin(a[..., :3]) * a[..., 3:], .0)
    yy, xx = np.mgrid[0:a.shape[0], 0:a.shape[1]]
    fade = np.clip(1.75 - np.hypot(xx - c[0], yy - c[1]) / r, 0, 1)
    solid = a[..., 3] > .93
    img = np.where(solid[..., None], img, img * fade[..., None])
    pre = np.concatenate([img, np.where(solid, a[..., 3], a[..., 3] * fade)[..., None]], -1).astype("float32")
    big = np.zeros((N, N, 4), "float32")
    res = np.stack([np.asarray(Image.fromarray(pre[..., i], "F").resize((w, w), Image.LANCZOS)) for i in range(4)], -1)
    ox, oy = int(round(N / 2 - c[0] * scale)), int(round(N / 2 - c[1] * scale))
    x0, y0, x1, y1 = max(0, ox), max(0, oy), min(N, ox + w), min(N, oy + w)
    big[y0:y1, x0:x1] = res[y0 - oy:y1 - oy, x0 - ox:x1 - ox]
    big = np.clip(big, 0, 1)
    al = big[..., 3]
    col = big[..., :3] / np.maximum(al, 1e-4)[..., None]
    out = os.path.join(HERE, "android-icon")
    os.makedirs(out, exist_ok=True)
    fg = dither_save(col, os.path.join(out, "foreground.png"), (432, 432), al)
    # background layer: the same evening, a touch darker under the van
    bgl = night(N, .22)
    y, x = np.mgrid[0:N, 0:N].astype("float32") / N
    sh = np.exp(-((((x - .47) / .25) ** 2 + ((y - .645) / .028) ** 2)))[..., None]
    bg = dither_save(bgl * (1 - .35 * sh), os.path.join(out, "background.png"), (432, 432))
    # preview: 108 dp canvas, masks show the middle 72 dp (288 px): circle, rounded square, squircle; then small sizes
    comp = bg.convert("RGBA"); comp.alpha_composite(fg)
    sheet = Image.new("RGB", (4 * 330, 360), (236, 238, 241))
    d = ImageDraw.Draw(sheet)
    crop = comp.crop((72, 72, 360, 360)).resize((1152, 1152), Image.LANCZOS)
    for i, kind in enumerate(("tam", "daire", "yuvarlak", "squircle")):
        if kind == "tam":
            tile = comp.resize((288, 288), Image.LANCZOS); m = Image.new("L", (288, 288), 255)
        else:
            tile, m = crop.resize((288, 288), Image.LANCZOS), Image.new("L", (1152, 1152), 0)
            md = ImageDraw.Draw(m)
            if kind == "daire":
                md.ellipse((0, 0, 1151, 1151), fill=255)
            elif kind == "yuvarlak":
                md.rounded_rectangle((0, 0, 1151, 1151), 230, fill=255)
            else:
                yy, xx = np.mgrid[0:1152, 0:1152] / 575.5 - 1
                m = Image.fromarray(((abs(xx) ** 4 + abs(yy) ** 4 <= 1) * 255).astype("uint8"))
            m = m.resize((288, 288), Image.LANCZOS)
        sheet.paste(tile.convert("RGB"), (21 + i * 330, 36), m)
        if kind == "tam":       # safe circle, for checking
            d.ellipse((21 + 144 - 88, 36 + 144 - 88, 21 + 144 + 88, 36 + 144 + 88), outline=(255, 255, 255))
    sheet.save(os.path.join(out, "onizleme.png"))
    rr = np.hypot(*np.nonzero(np.asarray(fg)[..., 3] > 238)[::-1] - np.array([[215.5], [215.5]])).max()
    print(f"[uret] adaptive: farthest pixel of the van {rr:.1f} px from the centre (safe: 132)")


# ---------- 2D: the "SARI DOLMUŞ" sign ----------
def logo(scale):
    """Menus.cs Logo(): dark-edged yellow plate, 56 px bold text, two-row checker band; same numbers, `scale` times bigger."""
    from PIL import Image, ImageDraw, ImageFont
    np = np_()
    ss = 4
    k = scale * ss
    font = ImageFont.truetype(FONT, 56 * k)
    t = "SARI DOLMUŞ"
    tw = font.getlength(t) / k
    w, h, pad = tw + 84, 114, 12
    W, H = int((w + 2 * pad) * k), int((h + 2 * pad) * k)
    im = Image.new("RGBA", (W, H), (*rgb(INK), 0))
    d = ImageDraw.Draw(im)
    box = lambda x, y, ww, hh: tuple(round(v * k) for v in (pad + x, pad + y, pad + x + ww, pad + y + hh))
    d.rounded_rectangle(box(-5, -5, w + 10, h + 10), 21 * k, fill=(*rgb(INK), 255))
    d.rounded_rectangle(box(0, 0, w, h), 16 * k, fill=(*rgb(YELLOW), 255))
    # gloss on the upper part: white, 30 % fading to nothing at 42 % of the height
    gl = np.zeros((H, W), "float32")
    y0, y1 = (pad + 3) * k, (pad + 3 + h * .42) * k
    yy = np.arange(H)
    ramp = np.where((yy >= y0) & (yy <= y1), .3 * (1 - (yy - y0) / (y1 - y0)), 0)
    gl[:] = ramp[:, None]
    m = Image.new("L", (W, H), 0)
    ImageDraw.Draw(m).rounded_rectangle(box(4, 3, w - 8, h - 6), 13 * k, fill=255)
    white = Image.new("RGBA", (W, H), (255, 255, 255, 0))
    white.putalpha(Image.fromarray((gl * np.asarray(m)).astype("uint8")))
    im.alpha_composite(white)
    d = ImageDraw.Draw(im)
    # text: centred in the 68 px label that starts 10 px below the plate's top (cap height centred like Unity's middle anchor)
    d.text(((pad + w / 2) * k, (pad + 10 + 34) * k), t, font=font, fill=(*rgb(INK), 255), anchor="mm")
    cs = 10
    cols = int((w - 44) // cs)
    x0, yb = w / 2 - cols * cs / 2, h - 30
    for r in range(2):
        for c in range(cols):
            if (r + c) % 2 == 0:
                x, y, x2, y2 = box(x0 + c * cs, yb + r * cs, cs, cs)
                d.rectangle((x, y, x2 - 1, y2 - 1), fill=(*rgb(INK), 255))
    return im.resize((round(W / ss), round(H / ss)), Image.LANCZOS)


FONT = os.environ.get("SD_FONT", "/usr/share/fonts/liberation/LiberationSans-Bold.ttf")   # Arial metrics: Unity's built-in UI font


def feature(raw):
    np = np_()
    img = to_lin(load(raw)[..., :3])
    h, w = img.shape[:2]
    u = w / 1024
    img = bloom(img, .36, .84)
    # calm the picture under the sign and towards the edges
    y, x = np.mgrid[0:h, 0:w].astype("float32"); x /= u; y /= u
    vig = 1 - .38 * np.clip((np.hypot((x - 560) / 640, (y - 270) / 400) - .62) / .7, 0, 1) ** 1.4
    img = img * vig[..., None]
    lw, cx, cy = LOGO
    import PIL.Image as I
    probe = logo(1)
    lg = logo(lw * u / (probe.width - 14))
    la = np.asarray(lg).astype("float32") / 255
    X, Y = round(cx * u - lg.width / 2), round(cy * u - lg.height / 2)
    a = np.zeros((h, w), "float32"); a[Y:Y + lg.height, X:X + lg.width] = la[..., 3]
    # the sign is lit: soft drop shadow first, then a faint yellow spill around it
    sh = blur(np.roll(a, (round(9 * u), round(3 * u)), (0, 1)), 9 * u)[..., None]
    img = img * (1 - .62 * sh)
    img = img + blur(a, 26 * u)[..., None] * to_lin(np.array(rgb(YELLOW), "float32") / 255) * .10
    sub = img[Y:Y + lg.height, X:X + lg.width]
    sub[:] = sub * (1 - la[..., 3:]) + to_lin(la[..., :3]) * la[..., 3:]
    dither_save(img, os.path.join(HERE, "feature-1024x500.png"), (1024, 500))


LOGO = (346, 328, 136)      # width, centre x, centre y in the 1024 x 500 picture


def main():
    args = sys.argv[1:]
    draft = "--taslak" in args
    global HERE
    me = os.path.abspath(__file__)
    shots = [a for a in args if a in SHOTS] or list(SHOTS)
    raw = os.path.join(CACHE, "taslak" if draft else "ham")
    if "--birlestir" not in args:
        kits()
        for s in shots:
            blender("--python", me, "--", s, *(["--taslak"] if draft else []))
            print("[uret] 3D:", s, flush=True)
    if draft:
        HERE = os.path.join(CACHE, "taslak-cikti")
        os.makedirs(HERE, exist_ok=True)
    for s in shots:
        {"simge": icon, "on": adaptive, "grafik": feature}[s](os.path.join(raw, s + ".png"))


if __name__ == "__main__":
    main()
