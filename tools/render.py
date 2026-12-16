"""Run with Blender in background mode after 'dotnet run -c Release -- export'."""
from pathlib import Path
from math import radians
import bpy
from mathutils import Vector

root = Path(__file__).resolve().parents[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = 32
scene.cycles.use_denoising = True
scene.render.resolution_x = 2000
scene.render.resolution_y = 840
scene.render.resolution_percentage = 100
scene.world = bpy.data.worlds.new("Studio")
scene.world.color = (0.20, 0.22, 0.26)
scene.view_settings.view_transform = "AgX"
scene.view_settings.look = "AgX - Medium High Contrast"

def material(name, color, metal, roughness):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*color, 1)
    shader.inputs["Metallic"].default_value = metal
    shader.inputs["Roughness"].default_value = roughness
    return mat

bpy.ops.mesh.primitive_plane_add(size=2000)
bpy.context.object.data.materials.append(material("Paper", (0.72, 0.72, 0.70), 0, 0.74))

for name, x, angle, color, metal in [
    ("fork", -1.32, 20, (0.37, 0.43, 0.47), 0.70),
    ("swirl", 0, 14, (0.88, 0.13, 0.022), 0.33),
    ("crown", 1.32, -10, (0.115, 0.16, 0.20), 0.58),
]:
    bpy.ops.wm.stl_import(filepath=str(root / "out" / (name + ".stl")), global_scale=0.01)
    part = bpy.context.object
    part.location.x = x
    part.rotation_euler.z = radians(angle)
    part.data.materials.append(material(name, color, metal, 0.34))
    bpy.ops.object.shade_smooth()

def aim(obj, point):
    obj.rotation_euler = (Vector(point) - obj.location).to_track_quat("-Z", "Y").to_euler()

for pos, size, power, color in [
    ((-3, -3, 5), 3.8, 460, (1, 0.96, 0.90)),
    ((2, 1.7, 3.5), 2.4, 330, (0.93, 0.97, 1)),
    ((3, -4, 1.5), 2.6, 90, (0.9, 0.94, 1)),
]:
    bpy.ops.object.light_add(type="AREA", location=pos)
    light = bpy.context.object
    light.data.energy = power
    light.data.size = size
    light.data.color = color
    aim(light, (0, 0, 0.4))

bpy.ops.object.camera_add(location=(0, -7, 3.8))
scene.camera = bpy.context.object
scene.camera.data.type = "ORTHO"
scene.camera.data.ortho_scale = 4.12
aim(scene.camera, (0, 0, 0.52))
scene.render.filepath = str(root / "docs" / "manifolds.png")
bpy.ops.render.render(write_still=True)
