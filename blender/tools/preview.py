"""
Renders EEVEE previews of a generated vehicle (2 exterior, 3 interior shots) for checking a model without Unity.
    blender --background blender/out/Dolmus.blend --python-exit-code 1 --python blender/tools/preview.py -- <out_prefix>
Writes <out_prefix>_ext_front_right.png, _ext_rear_left.png, _int_driver.png, _int_passenger.png, _int_door.png.
Needs the empties Eye_Driver / Eye_Passenger from make_dolmus.py.
"""
import bpy, sys
from mathutils import Vector
out = sys.argv[sys.argv.index("--") + 1]
sc = bpy.context.scene
for o in sc.objects:
    if o.type == "MESH":
        print("OBJ", o.name, len(o.data.polygons), tuple(round(v, 2) for v in o.matrix_world.translation))
sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE_NEXT"
sc.render.resolution_x, sc.render.resolution_y = 960, 600
world = bpy.data.worlds.new("W"); sc.world = world
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.75, 0.8, 0.86, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 1.6
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN")); sc.collection.objects.link(sun)
sun.data.energy = 2.5; sun.rotation_euler = (0.9, 0.2, 0.6)
ground = bpy.data.meshes.new("G"); ground.from_pydata([(-30, -30, 0), (30, -30, 0), (30, 30, 0), (-30, 30, 0)], [], [(0, 1, 2, 3)])
g = bpy.data.objects.new("Ground", ground); sc.collection.objects.link(g)
gm = bpy.data.materials.new("GroundMat"); gm.diffuse_color = (0.25, 0.25, 0.27, 1); gm.use_nodes = True
gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.12, 0.12, 0.13, 1); g.data.materials.append(gm)

def world_of(name):
    return sc.objects[name].matrix_world.translation.copy()

def shot(name, pos, target, lens=28):
    cam = bpy.data.objects.new("Cam_" + name, bpy.data.cameras.new("Cam_" + name))
    sc.collection.objects.link(cam)
    cam.data.lens = lens; cam.data.clip_start = 0.02
    cam.location = pos
    cam.rotation_euler = (target - pos).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam
    sc.render.filepath = out + "_" + name + ".png"
    bpy.ops.render.render(write_still=True)

# front is +Y, vehicle right (door side) is +X
shot("ext_front_right", Vector((6, 7.5, 2.6)), Vector((0, 0, 1.3)), 35)
shot("ext_rear_left", Vector((-6, -8, 3.2)), Vector((0, 0, 1.3)), 35)
eye = world_of("Eye_Driver")
shot("int_driver", eye, eye + Vector((0, 3, -0.55)), 20)
# what the Unity interior camera sees: CameraRig uses Eye_Driver as is, pitch -10 deg, ~100 deg horizontal FOV
ge = eye
shot("int_driver_game", ge, ge + Vector((0, 3, -0.529)), 15)
if "Needle_Speed" in sc.objects:   # close-up of the instrument cluster
    cl = (world_of("Needle_Speed") + world_of("Needle_Rpm")) / 2
    shot("int_cluster", ge, cl, 45)
# close-ups of the centre stack (radio, climate) and the passenger-side glovebox (Blender coords: x = -JS x)
# follow the cockpit when make_dolmus.py moves it (CAB_DZ): its eye was authored at Blender y 1.1
cdz = eye.y - 1.1
shot("int_stack", Vector((-0.18, 1.3 + cdz, 1.62)), Vector((0, 1.745 + cdz, 1.34)), 40)
shot("int_glovebox", Vector((0.42, 1.15 + cdz, 1.75)), Vector((0.48, 1.745 + cdz, 1.3)), 32)
eyep = world_of("Eye_Passenger")
shot("int_passenger", eyep, eyep + Vector((0, 4, -0.3)), 20)
shot("int_door", Vector((2.6, 0.3, 1.7)), Vector((-0.3, -0.3, 1.0)), 20)
