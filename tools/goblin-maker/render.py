"""Renders the model from behind with Blender, which runs inside Python and needs no window."""
import math
import tempfile
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

from finish import FINE, finish
from model import LOW, Goblin
from moves import BREATH, MOVING, ROUND, STILL
from puppet import CANVAS, PIVOT
from shapes import linear

TILE_EDGE = 64 / math.sqrt(2)  # pixels
SAMPLES = 16
BREATHS = (0, 0.9, 0, -0.9)    # how far the body rises, in model units

# The compass on the screen, in degrees clockwise from walking straight at the viewer. Walking left, the sack or the knife
# would hide behind his body. So he is built walking to the other side and then mirrored. The light stays where it is.
BUILT_WALKING = {"nw": 225, "n": 180}

UP = Vector((0, 0, 1))
RIGHT = Vector((1, 1, 0)).normalized()    # of the screen
TOWARD = Vector((1, -1, 0)).normalized()  # the viewer


def scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    new = bpy.context.scene
    new.render.engine = "CYCLES"
    new.cycles.device, new.cycles.samples, new.cycles.use_denoising = "CPU", SAMPLES, False
    new.cycles.max_bounces, new.cycles.filter_width = 3, 0.8
    new.render.film_transparent = True
    new.render.threads_mode, new.render.threads = "FIXED", 1  # one picture per core is faster
    new.render.resolution_x = new.render.resolution_y = CANVAS * FINE
    new.view_settings.view_transform = "Raw"
    new.render.image_settings.media_type = "MULTI_LAYER_IMAGE"
    new.render.image_settings.file_format, new.render.image_settings.color_depth = "OPEN_EXR_MULTILAYER", "16"
    new.view_layers[0].use_pass_object_index = new.view_layers[0].use_pass_z = True

    new.world = bpy.data.worlds.new("world")
    new.world.use_nodes = True
    sky = new.world.node_tree.nodes["Background"]
    sky.inputs[0].default_value, sky.inputs[1].default_value = linear("6f86a0"), 0.5

    sun(-RIGHT * 0.85 + UP * 0.95 + TOWARD * 0.42, "ffe4bf", 6.6, 12)  # warm, from the top left, as the art bible asks
    sun(-RIGHT * 0.2 + UP * 0.3 + TOWARD, "d6dce6", 1.3, 30)
    sun(RIGHT * 0.9 + UP * 0.2 - TOWARD * 0.45, "7fa6d8", 1.6, 20)     # a cool rim from behind
    camera(new)
    return new


def sun(where, colour, strength, wide):
    light = bpy.data.lights.new("sun", "SUN")
    light.energy, light.color, light.angle = strength, linear(colour)[:3], math.radians(wide)
    place(light, where, Vector())


def camera(new):
    a = math.radians(LOW)
    away = TOWARD * math.cos(a) + UP * math.sin(a)
    upward = UP * math.cos(a) - TOWARD * math.sin(a)
    view = bpy.data.cameras.new("camera")
    view.type, view.ortho_scale = "ORTHO", CANVAS / TILE_EDGE
    new.camera = place(view, away, away * 8 + upward * ((PIVOT[1] / CANVAS - 0.5) * CANVAS / TILE_EDGE))


def place(thing, looks_from, where):
    body = bpy.data.objects.new(thing.name, thing)
    bpy.context.collection.objects.link(body)
    body.rotation_euler, body.location = looks_from.to_track_quat("Z", "Y").to_euler(), where
    return body


def picture(brushes, name, view, number):
    """view is nw or n: the way he walks."""
    new = scene()
    walks = math.radians(BUILT_WALKING[view])
    heading = (-math.sin(walks), math.cos(walks))
    if name in MOVING:
        goblin = Goblin(brushes, MOVING[name], number / ROUND, heading)
    else:
        goblin = Goblin(brushes, STILL[name], 0, heading, going=False, breath=BREATHS[number % BREATH])
    goblin.root.rotation_euler = (0, 0, math.pi / 4 - walks)
    bpy.context.view_layer.update()
    mirror = Matrix([[(i == j) - 2 * RIGHT[i] * RIGHT[j] for j in range(3)] for i in range(3)]).to_4x4()
    goblin.root.matrix_world = mirror @ goblin.root.matrix_world

    with tempfile.TemporaryDirectory() as folder:
        path = Path(folder) / "goblin.exr"
        new.render.filepath = str(path)
        bpy.ops.render.render(write_still=True)
        return finish(path, knife_on_left=view == "nw")
