"""A small modelling kit on top of Blender. x is to the goblin's left, -y is ahead and z is up."""
import math

import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

from puppet import HEIGHT, WIDTH


def linear(colour):
    parts = [int(colour[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return (*(v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in parts), 1)


def circle(count):
    """Angles all the way round, with the first one again at the end."""
    return [2 * math.pi * i / count for i in range(count + 1)]


# ---- materials

def plain(name, dark, light, scale, rough=0.85, glow=0):
    """Blotches between two colours."""
    material, nodes, link, surface = new_material(name)
    noise = nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = scale
    noise.inputs["Detail"].default_value = 3
    link(nodes.new("ShaderNodeTexCoord").outputs["Object"], noise.inputs["Vector"])
    ramp = nodes.new("ShaderNodeValToRGB")
    for stop, position, colour in zip(ramp.color_ramp.elements, (0.36, 0.64), (dark, light)):
        stop.position, stop.color = position, linear(colour)
    link(noise.outputs[0], ramp.inputs[0])
    finish_surface(link, surface, ramp.outputs[0], rough, glow)
    return material


def painted(name, picture, across, up, side=35, above=15, rough=0.8, glow=0, gain=1.0, saturation=1.0):
    """Brushwork laid on from one side, side degrees to the front and above degrees up.

    across and up: from, to, and the pixels of the painting that belong there.
    """
    material, nodes, link, surface = new_material(name)
    p, e = math.radians(side), math.radians(above)
    axis_u = Vector((math.cos(p), math.sin(p), 0))
    axis_v = Vector((-math.sin(p) * math.sin(e), math.cos(p) * math.sin(e), math.cos(e)))
    scale_u = (across[3] - across[2]) / (across[1] - across[0])
    scale_v = (up[3] - up[2]) / (up[1] - up[0])
    start_u, start_v = across[2] - scale_u * across[0], up[2] - scale_v * up[0]

    place = nodes.new("ShaderNodeCombineXYZ")
    here = nodes.new("ShaderNodeTexCoord").outputs["Object"]
    for i, (axis, start) in enumerate(((axis_u * scale_u / WIDTH, start_u / WIDTH), (axis_v * -scale_v / HEIGHT, 1 - start_v / HEIGHT))):
        dot = nodes.new("ShaderNodeVectorMath")
        dot.operation = "DOT_PRODUCT"
        link(here, dot.inputs[0])
        dot.inputs[1].default_value = axis
        plus = nodes.new("ShaderNodeMath")
        plus.inputs[1].default_value = start
        link(dot.outputs["Value"], plus.inputs[0])
        link(plus.outputs[0], place.inputs[i])

    image = nodes.new("ShaderNodeTexImage")
    image.image = bpy.data.images.load(str(picture), check_existing=True)
    image.extension = "EXTEND"
    link(place.outputs[0], image.inputs[0])
    tint = nodes.new("ShaderNodeHueSaturation")
    tint.inputs["Saturation"].default_value = saturation
    tint.inputs["Value"].default_value = gain
    link(image.outputs[0], tint.inputs["Color"])
    surface.inputs["Specular IOR Level"].default_value = 0.2
    finish_surface(link, surface, tint.outputs[0], rough, glow)
    return material


def new_material(name):
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    tree = material.node_tree
    return material, tree.nodes, tree.links.new, tree.nodes["Principled BSDF"]


def finish_surface(link, surface, colour, rough, glow):
    link(colour, surface.inputs["Base Color"])
    surface.inputs["Roughness"].default_value = rough
    if glow:
        link(colour, surface.inputs["Emission Color"])
        surface.inputs["Emission Strength"].default_value = glow


# ---- frames: where a part is and how it is turned. Its brushwork sticks to its frame while the body moves.

def at(place):
    return Matrix.Translation(Vector(place))


def frame(origin, u, v):
    """x runs along u, and y runs along v as well as it can."""
    u, v = Vector(u).normalized(), Vector(v)
    v = (v - u * v.dot(u)).normalized()
    return turned(origin, u, v, u.cross(v))


def along(start, end):
    """A limb's frame: it begins at the end and z runs back up to the start."""
    start, end = Vector(start), Vector(end)
    z = (start - end).normalized()
    x = Vector((1, 0, 0))
    x = (x - z * x.dot(z)).normalized()
    return turned(end, x, z.cross(x), z)


def turned(origin, x, y, z):
    matrix = Matrix((x, y, z)).transposed().to_4x4()
    matrix.translation = Vector(origin)
    return matrix


# ---- shapes

class Shape:
    """Points and faces. Every method adds something and returns the shape."""

    def __init__(self):
        self.points, self.faces = [], []

    def add(self, points, faces):
        first = len(self.points)
        self.points += [tuple(p) for p in points]
        self.faces += [tuple(i + first for i in face) for face in faces]
        return self

    def ball(self, middle, radius, turn=(0, 0, 0), around=20, down=12, keep=None):
        """keep: leaves out the faces whose middle, seen from the ball's middle, does not pass."""
        radius = (radius,) * 3 if np.isscalar(radius) else radius
        rotation, middle = Euler([math.radians(a) for a in turn]).to_matrix(), Vector(middle)
        points, faces = [], []
        for i in range(down + 1):
            t = math.pi * i / down
            for j in range(around):
                p = 2 * math.pi * j / around
                spot = Vector((radius[0] * math.sin(t) * math.cos(p), radius[1] * math.sin(t) * math.sin(p), radius[2] * math.cos(t)))
                points.append(rotation @ spot + middle)
        for i in range(down):
            for j in range(around):
                right = (j + 1) % around
                face = (i * around + j, (i + 1) * around + j, (i + 1) * around + right, i * around + right)
                if keep is None or keep(rotation.transposed() @ (sum((points[k] for k in face), Vector()) / 4 - middle)):
                    faces.append(face)
        return self.add(points, faces)

    def tube(self, path, radius, around=14, flat=1.0, caps=True):
        """flat squashes it to one side."""
        path = [Vector(p) for p in path]
        radius = [radius] * len(path) if np.isscalar(radius) else radius
        points, faces = [], []
        for i, p in enumerate(path):
            way = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
            a = way.cross(Vector((0, 1, 0)) if abs(way.y) < 0.9 else Vector((1, 0, 0))).normalized()
            b = way.cross(a)
            for t in circle(around)[:-1]:
                points.append(p + a * math.cos(t) * radius[i] + b * math.sin(t) * radius[i] * flat)
        for i in range(len(path) - 1):
            for j in range(around):
                right = (j + 1) % around
                faces.append((i * around + j, i * around + right, (i + 1) * around + right, (i + 1) * around + j))
        if caps:
            last = (len(path) - 1) * around
            faces += [tuple(range(around))[::-1], tuple(last + j for j in range(around))]
        return self.add(points, faces)

    def limb(self, start, end, thick, thin, around=14):
        self.ball(start, thick, around=around, down=8)
        self.ball(end, thin, around=around, down=8)
        return self.tube([start, end], [thick, thin], around)

    def plate(self, outline, thick, where):
        """A flat shape in a frame."""
        n = len(outline)
        points = [where @ Vector((u, v, z)) for z in (-thick / 2, thick / 2) for u, v in outline]
        sides = [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
        return self.add(points, [tuple(range(n))[::-1], tuple(range(n, 2 * n)), *sides])

    def cloth(self, rows):
        high, wide = len(rows), len(rows[0])
        faces = [(i * wide + j, i * wide + j + 1, (i + 1) * wide + j + 1, (i + 1) * wide + j)
                 for i in range(high - 1) for j in range(wide - 1)]
        return self.add([p for row in rows for p in row], faces)

    def build(self, parent, number, material, where=None, thick=0, melt=0, relax=0, smooth=True):
        """Makes the Blender object. number tells finish.py what it is.

        thick: gives cloth a thickness. melt: melts the pieces together, in lumps of this size. relax: rounds off that often.
        """
        if where is not None:
            back = where.inverted()
            self.points = [tuple(back @ Vector(p)) for p in self.points]
        mesh = bpy.data.meshes.new(material.name)
        mesh.from_pydata(self.points, [], self.faces)
        mesh.update()
        mesh.materials.append(material)
        body = bpy.data.objects.new(material.name, mesh)
        bpy.context.collection.objects.link(body)
        if thick:
            solidify = body.modifiers.new("thick", "SOLIDIFY")
            solidify.thickness, solidify.offset = thick, 0
        if melt:
            remesh = body.modifiers.new("melt", "REMESH")
            remesh.mode, remesh.voxel_size, remesh.use_smooth_shade = "VOXEL", melt, smooth
        if relax:
            soften = body.modifiers.new("relax", "SMOOTH")
            soften.iterations, soften.factor = relax, 0.5
        if smooth:
            mesh.shade_smooth()
        body.pass_index, body.parent = number, parent
        if where is not None:
            body.matrix_local = where
        return body
