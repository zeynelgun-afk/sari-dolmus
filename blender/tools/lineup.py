"""
Imports the exported FBX models side by side and renders one EEVEE overview image.
    blender --background --factory-startup --python-exit-code 1 --python blender/tools/lineup.py -- <models_dir> <out.png>
"""
import os
import sys

import bpy
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
models, out = a[0], a[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
x = 0
for name in ("Car", "Tree_Plane", "Tree_Cypress", "Tree_Palm"):
    path = os.path.join(models, name + ".fbx")
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    for o in set(bpy.data.objects) - before:
        if o.parent is None:
            o.location.x += x
    x += 7
sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE_NEXT"
sc.render.resolution_x, sc.render.resolution_y = 1400, 600
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (.75, .8, .86, 1)
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN")); sc.collection.objects.link(sun)
sun.data.energy = 3; sun.rotation_euler = (.8, .3, .9)
g = bpy.data.meshes.new("G"); g.from_pydata([(-20, -20, 0), (40, -20, 0), (40, 20, 0), (-20, 20, 0)], [], [(0, 1, 2, 3)])
sc.collection.objects.link(bpy.data.objects.new("Ground", g))
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam)
cam.location = (10.5, -22, 7); t = Vector((10.5, 0, 3))
cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler(); cam.data.lens = 35
sc.camera = cam; sc.render.filepath = out
bpy.ops.render.render(write_still=True)
