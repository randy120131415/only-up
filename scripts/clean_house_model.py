"""Clean House_019c85d9 OBJ and export Unity-ready FBX."""
import os
import sys
import bpy
from mathutils import Vector


def parse_args():
    argv = sys.argv
    if "--" in argv:
        idx = argv.index("--")
        args = argv[idx + 1 :]
        if len(args) >= 2:
            return args[0], args[1]
    raise RuntimeError("Expected arguments after '--': <house_obj> <house_fbx>")


def fix_mtl_if_needed(house_obj):
    house_dir = os.path.dirname(house_obj)
    stem = os.path.splitext(os.path.basename(house_obj))[0]
    mtl_path = os.path.join(house_dir, f"{stem}.mtl")
    jpg_path = os.path.join(house_dir, f"{stem}_texture.jpg")
    png_path = os.path.join(house_dir, f"{stem}_texture.png")

    if os.path.exists(jpg_path) and not os.path.exists(png_path) and os.path.exists(mtl_path):
        with open(mtl_path, "r", encoding="utf-8") as f:
            text = f.read()
        updated = text.replace(f"{stem}_texture.png", f"{stem}_texture.jpg")
        if updated != text:
            with open(mtl_path, "w", encoding="utf-8") as f:
                f.write(updated)
            print(f"[HouseClean] Updated MTL texture reference in {mtl_path}")


def main():
    house_obj, house_fbx = parse_args()
    fix_mtl_if_needed(house_obj)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.wm.obj_import(filepath=house_obj)

    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"No mesh objects imported from {house_obj}")

    for obj in meshes:
        bpy.ops.object.select_all(action="DESELECT")
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)

        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.remove_doubles(threshold=0.0001)
        bpy.ops.mesh.normals_make_consistent(inside=False)
        bpy.ops.object.mode_set(mode="OBJECT")

        poly_count = len(obj.data.polygons)
        print(f"[HouseClean] Mesh '{obj.name}' polygons before decimate: {poly_count}")
        if poly_count > 80000:
            mod = obj.modifiers.new(name="Decimate", type="DECIMATE")
            mod.ratio = 0.35
            bpy.ops.object.modifier_apply(modifier="Decimate")
            print(f"[HouseClean] Mesh '{obj.name}' polygons after decimate: {len(obj.data.polygons)}")

        bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
        bpy.context.view_layer.update()
        bbox = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
        min_z = min(v.z for v in bbox)
        for v in obj.data.vertices:
            v.co.z -= min_z
        obj.data.update()

    bpy.ops.object.select_all(action="DESELECT")
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]

    os.makedirs(os.path.dirname(house_fbx), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=house_fbx,
        use_selection=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        path_mode="COPY",
        embed_textures=False,
    )
    print(f"[HouseClean] Exported {house_fbx}")


if __name__ == "__main__":
    main()
