"""
Orthographic cut-away views (camera clip plane slices the van) to check interior layout:
    blender --background blender/out/Dolmus.blend --python-exit-code 1 --python blender/tools/section.py -- <out_prefix>
Writes <out_prefix>_sec_driver.png (slice at the driver line), _sec_mid.png and _plan.png (roof removed).
"""
import bpy, sys, math
from mathutils import Vector
out = sys.argv[sys.argv.index("--") + 1]
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"
sc.display.shading.light = "STUDIO"
sc.display.shading.color_type = "MATERIAL"
sc.render.resolution_x, sc.render.resolution_y = 1100, 560

def ortho(name, pos, rot, scale, clip):
    cam = bpy.data.objects.new(name, bpy.data.cameras.new(name)); sc.collection.objects.link(cam)
    cam.data.type = "ORTHO"; cam.data.ortho_scale = scale
    cam.data.clip_start = clip; cam.data.clip_end = 100
    cam.location = pos; cam.rotation_euler = rot
    sc.camera = cam
    sc.render.filepath = out + "_" + name + ".png"
    bpy.ops.render.render(write_still=True)

# Blender frame of make_dolmus.py: front +Y, vehicle right +X, so the driver (vehicle left) is at -X.
# section at the driver line (Blender x = -0.5) seen from the vehicle's left side, front to the left of the image
ortho("sec_driver", Vector((-10, 0, 1.4)), (math.pi / 2, 0, -math.pi / 2), 8.2, 9.5)
# section near the centre line seen from the same side
ortho("sec_mid", Vector((-10, 0, 1.4)), (math.pi / 2, 0, -math.pi / 2), 8.2, 10.2)
# plan view with the roof clipped at z = 2.5 (front left, door side at the top)
sc.render.resolution_x, sc.render.resolution_y = 1100, 420
ortho("plan", Vector((0, 0, 10)), (0, 0, -math.pi / 2), 8.2, 7.5)
