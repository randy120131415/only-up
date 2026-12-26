"""Generate 8 standard modular kit FBX assets for Only Up in Blender."""
import math
import os
import sys
import bpy
import bmesh
from mathutils import Matrix, Vector


def parse_output_dir():
    argv = sys.argv
    if "--" in argv:
        idx = argv.index("--")
        if idx + 1 < len(argv):
            return argv[idx + 1]
    raise RuntimeError("Missing output directory argument after '--'")


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_material(name, rgba):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf is not None:
            bsdf.inputs["Base Color"].default_value = rgba
    return mat


def create_mesh_object(name, bm, material):
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(material)
    return obj


def add_box(bm, center, size, rot_euler=(0.0, 0.0, 0.0)):
    sx, sy, sz = size
    mat = (
        Matrix.Translation(Vector(center))
        @ Matrix.Rotation(rot_euler[2], 4, "Z")
        @ Matrix.Rotation(rot_euler[1], 4, "Y")
        @ Matrix.Rotation(rot_euler[0], 4, "X")
        @ Matrix.Diagonal((sx, sy, sz, 1.0))
    )
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def add_cylinder(bm, center, radius, depth, segments=16, rot_euler=(0.0, 0.0, 0.0)):
    mat = (
        Matrix.Translation(Vector(center))
        @ Matrix.Rotation(rot_euler[2], 4, "Z")
        @ Matrix.Rotation(rot_euler[1], 4, "Y")
        @ Matrix.Rotation(rot_euler[0], 4, "X")
    )
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=radius,
        radius2=radius,
        depth=depth,
        matrix=mat,
    )


def add_bar_between(bm, p1, p2, radius=0.035, segments=8):
    v1 = Vector(p1)
    v2 = Vector(p2)
    diff = v2 - v1
    length = diff.length
    if length < 1e-5:
        return
    mid = (v1 + v2) * 0.5
    quat = Vector((0.0, 0.0, 1.0)).rotation_difference(diff.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=radius,
        radius2=radius,
        depth=length,
        matrix=mat,
    )


def export_selected_fbx(filepath, objects):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        path_mode="AUTO",
        embed_textures=False,
    )


def build_scaffold(out_dir):
    """Mod_Scaffold_2x3m: 2m x 2m footprint, 3m height steel scaffolding frame."""
    reset_scene()
    mat_steel = get_or_create_material("Mat_RustSteel", (0.45, 0.24, 0.16, 1.0))
    bm = bmesh.new()

    half = 1.0
    h = 3.0
    r_post = 0.045
    corners = [(-half, -half), (half, -half), (half, half), (-half, half)]

    # 4 vertical posts
    for x, y in corners:
        add_cylinder(bm, (x, y, h * 0.5), r_post, h, segments=10)

    # Horizontal rails at bottom, mid, top
    for z in (0.15, 1.5, h - 0.05):
        for i in range(4):
            x1, y1 = corners[i]
            x2, y2 = corners[(i + 1) % 4]
            add_bar_between(bm, (x1, y1, z), (x2, y2, z), radius=0.03)

    # Cross braces on two opposite sides
    add_bar_between(bm, (-half, -half, 0.15), (half, -half, h - 0.05), radius=0.025)
    add_bar_between(bm, (half, -half, 0.15), (-half, -half, h - 0.05), radius=0.025)
    add_bar_between(bm, (-half, half, 0.15), (half, half, h - 0.05), radius=0.025)
    add_bar_between(bm, (half, half, 0.15), (-half, half, h - 0.05), radius=0.025)

    obj = create_mesh_object("Mod_Scaffold_2x3m", bm, mat_steel)
    export_selected_fbx(os.path.join(out_dir, "Mod_Scaffold_2x3m.fbx"), [obj])


def build_platform(out_dir):
    """Mod_Platform_4x4: 4m x 4m wood deck with steel frame."""
    reset_scene()
    mat_wood = get_or_create_material("Mat_Wood", (0.55, 0.37, 0.22, 1.0))
    mat_steel = get_or_create_material("Mat_RustSteel", (0.45, 0.24, 0.16, 1.0))

    bm_wood = bmesh.new()
    # 8 wooden planks spanning 4m x 4m
    plank_count = 8
    plank_w = 4.0 / plank_count - 0.02
    for i in range(plank_count):
        y = -2.0 + (i + 0.5) * (4.0 / plank_count)
        add_box(bm_wood, (0.0, y, 0.16), (3.92, plank_w, 0.08))
    obj_wood = create_mesh_object("Mod_Platform_4x4_Deck", bm_wood, mat_wood)

    bm_steel = bmesh.new()
    # Perimeter frame and under-beams
    add_box(bm_steel, (0.0, -1.94, 0.06), (4.0, 0.12, 0.12))
    add_box(bm_steel, (0.0, 1.94, 0.06), (4.0, 0.12, 0.12))
    add_box(bm_steel, (-1.94, 0.0, 0.06), (0.12, 3.76, 0.12))
    add_box(bm_steel, (1.94, 0.0, 0.06), (0.12, 3.76, 0.12))
    add_box(bm_steel, (-0.7, 0.0, 0.06), (0.1, 3.76, 0.12))
    add_box(bm_steel, (0.7, 0.0, 0.06), (0.1, 3.76, 0.12))
    obj_steel = create_mesh_object("Mod_Platform_4x4_Frame", bm_steel, mat_steel)

    export_selected_fbx(os.path.join(out_dir, "Mod_Platform_4x4.fbx"), [obj_wood, obj_steel])


def build_stairs(out_dir):
    """Mod_Stairs_3m: 3m rise staircase positioned at side of scaffold for spiral stacking."""
    reset_scene()
    mat_wood = get_or_create_material("Mat_Wood", (0.55, 0.37, 0.22, 1.0))
    mat_steel = get_or_create_material("Mat_RustSteel", (0.45, 0.24, 0.16, 1.0))

    steps = 12
    total_h = 3.0
    total_run = 3.2
    width = 1.1
    x_offset = 1.65  # sits cleanly outside the 2x2m scaffold
    y_start = -total_run * 0.5
    step_h = total_h / steps
    step_d = total_run / steps

    bm_wood = bmesh.new()
    for i in range(steps):
        z = (i + 1) * step_h - 0.03
        y = y_start + (i + 0.5) * step_d
        add_box(bm_wood, (x_offset, y, z), (width, step_d * 1.05, 0.06))
    obj_wood = create_mesh_object("Mod_Stairs_3m_Treads", bm_wood, mat_wood)

    bm_steel = bmesh.new()
    # Two diagonal stringers + handrail posts
    for side in (-width * 0.5, width * 0.5):
        x = x_offset + side
        add_bar_between(bm_steel, (x, y_start, 0.05), (x, y_start + total_run, total_h), radius=0.055)
        # Outer handrail
        if side > 0:
            add_bar_between(bm_steel, (x, y_start, 0.95), (x, y_start + total_run, total_h + 0.9), radius=0.03)
            for frac in (0.0, 0.5, 1.0):
                py = y_start + frac * total_run
                pz = frac * total_h
                add_bar_between(bm_steel, (x, py, pz), (x, py, pz + 0.95), radius=0.025)
    obj_steel = create_mesh_object("Mod_Stairs_3m_Stringers", bm_steel, mat_steel)

    export_selected_fbx(os.path.join(out_dir, "Mod_Stairs_3m.fbx"), [obj_wood, obj_steel])


def build_container(out_dir):
    """Mod_Container_6m: 6m x 2.4m x 2.6m corrugated shipping container."""
    reset_scene()
    mat_cont = get_or_create_material("Mat_Container", (0.22, 0.45, 0.62, 1.0))
    mat_steel = get_or_create_material("Mat_RustSteel", (0.45, 0.24, 0.16, 1.0))

    L, W, H = 6.0, 2.4, 2.6
    bm_body = bmesh.new()
    add_box(bm_body, (0.0, 0.0, H * 0.5), (L - 0.16, W - 0.12, H - 0.12))

    # Side corrugation ribs
    rib_count = 14
    for i in range(rib_count):
        x = -L * 0.44 + i * (L * 0.88 / (rib_count - 1))
        add_box(bm_body, (x, W * 0.5 - 0.03, H * 0.5), (0.12, 0.06, H - 0.24))
        add_box(bm_body, (x, -W * 0.5 + 0.03, H * 0.5), (0.12, 0.06, H - 0.24))
        add_box(bm_body, (x, 0.0, H - 0.03), (0.12, W - 0.24, 0.06))
    obj_body = create_mesh_object("Mod_Container_6m_Body", bm_body, mat_cont)

    bm_frame = bmesh.new()
    # Corner posts and top/bottom rails
    for sx in (-1, 1):
        for sy in (-1, 1):
            add_box(bm_frame, (sx * (L * 0.5 - 0.08), sy * (W * 0.5 - 0.08), H * 0.5), (0.16, 0.16, H))
    for sz in (0.08, H - 0.08):
        add_box(bm_frame, (0.0, W * 0.5 - 0.08, sz), (L, 0.16, 0.16))
        add_box(bm_frame, (0.0, -W * 0.5 + 0.08, sz), (L, 0.16, 0.16))
        add_box(bm_frame, (L * 0.5 - 0.08, 0.0, sz), (0.16, W, 0.16))
        add_box(bm_frame, (-L * 0.5 + 0.08, 0.0, sz), (0.16, W, 0.16))
    obj_frame = create_mesh_object("Mod_Container_6m_Frame", bm_frame, mat_steel)

    export_selected_fbx(os.path.join(out_dir, "Mod_Container_6m.fbx"), [obj_body, obj_frame])


def build_gear(out_dir):
    """Mod_Gear_3m: 3m outer diameter horizontal industrial gear platform."""
    reset_scene()
    mat_gear = get_or_create_material("Mat_Gear", (0.68, 0.56, 0.28, 1.0))

    bm = bmesh.new()
    thickness = 0.32
    z_mid = thickness * 0.5
    outer_r = 1.32
    tooth_count = 16

    # Main wheel disc
    add_cylinder(bm, (0.0, 0.0, z_mid), outer_r, thickness * 0.78, segments=32)
    # Raised outer rim ring & center hub
    add_cylinder(bm, (0.0, 0.0, z_mid), 0.42, thickness * 1.15, segments=16)

    # Gear teeth around perimeter
    for i in range(tooth_count):
        ang = (2.0 * math.pi * i) / tooth_count
        tx = math.cos(ang) * (outer_r + 0.14)
        ty = math.sin(ang) * (outer_r + 0.14)
        add_box(bm, (tx, ty, z_mid), (0.28, 0.22, thickness), rot_euler=(0.0, 0.0, ang))

    # Decorative spokes on top/bottom
    for i in range(6):
        ang = (2.0 * math.pi * i) / 6.0
        sx = math.cos(ang) * 0.75
        sy = math.sin(ang) * 0.75
        add_box(bm, (sx, sy, z_mid), (0.9, 0.16, thickness), rot_euler=(0.0, 0.0, ang))

    obj = create_mesh_object("Mod_Gear_3m", bm, mat_gear)
    export_selected_fbx(os.path.join(out_dir, "Mod_Gear_3m.fbx"), [obj])


def build_pipe(out_dir):
    """Mod_Pipe_4m: 4m horizontal industrial pipe with flanged joints."""
    reset_scene()
    mat_steel = get_or_create_material("Mat_RustSteel", (0.45, 0.24, 0.16, 1.0))

    bm = bmesh.new()
    radius = 0.26
    length = 4.0
    z_mid = radius + 0.08

    # Main pipe along X axis
    add_cylinder(bm, (0.0, 0.0, z_mid), radius, length, segments=20, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Flanges at ends and center
    for x in (-length * 0.5 + 0.05, 0.0, length * 0.5 - 0.05):
        add_cylinder(bm, (x, 0.0, z_mid), radius + 0.08, 0.1, segments=20, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Support cradles touching Z=0
    for x in (-1.4, 1.4):
        add_box(bm, (x, 0.0, z_mid * 0.5), (0.18, radius * 1.8, z_mid))

    obj = create_mesh_object("Mod_Pipe_4m", bm, mat_steel)
    export_selected_fbx(os.path.join(out_dir, "Mod_Pipe_4m.fbx"), [obj])


def build_beam(out_dir):
    """Mod_Beam_4m: 4m steel I-beam girder."""
    reset_scene()
    mat_steel = get_or_create_material("Mat_RustSteel", (0.45, 0.24, 0.16, 1.0))

    bm = bmesh.new()
    length = 4.0
    width = 0.45
    height = 0.42

    # Bottom flange, top flange, center web
    add_box(bm, (0.0, 0.0, 0.04), (length, width, 0.08))
    add_box(bm, (0.0, 0.0, height - 0.04), (length, width, 0.08))
    add_box(bm, (0.0, 0.0, height * 0.5), (length, 0.10, height - 0.16))

    # Stiffener ribs along web
    for x in (-1.5, -0.5, 0.5, 1.5):
        add_box(bm, (x, 0.0, height * 0.5), (0.06, width - 0.06, height - 0.16))

    obj = create_mesh_object("Mod_Beam_4m", bm, mat_steel)
    export_selected_fbx(os.path.join(out_dir, "Mod_Beam_4m.fbx"), [obj])


def build_wood_plank(out_dir):
    """Mod_WoodPlank_3m: 3m wooden catwalk plank bridge with cross cleats."""
    reset_scene()
    mat_wood = get_or_create_material("Mat_Wood", (0.55, 0.37, 0.22, 1.0))

    bm = bmesh.new()
    length = 3.0
    # Two parallel wide boards
    add_box(bm, (0.0, -0.22, 0.09), (length, 0.40, 0.08))
    add_box(bm, (0.0, 0.22, 0.09), (length, 0.40, 0.08))
    # Under-cleats touching Z=0
    for x in (-1.2, 0.0, 1.2):
        add_box(bm, (x, 0.0, 0.025), (0.14, 0.84, 0.05))

    obj = create_mesh_object("Mod_WoodPlank_3m", bm, mat_wood)
    export_selected_fbx(os.path.join(out_dir, "Mod_WoodPlank_3m.fbx"), [obj])


def main():
    out_dir = parse_output_dir()
    os.makedirs(out_dir, exist_ok=True)

    builders = [
        build_scaffold,
        build_platform,
        build_stairs,
        build_container,
        build_gear,
        build_pipe,
        build_beam,
        build_wood_plank,
    ]
    for fn in builders:
        fn(out_dir)
        print(f"[ModularKit] Exported via {fn.__name__}")


if __name__ == "__main__":
    main()
