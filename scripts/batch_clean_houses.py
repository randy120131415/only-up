"""Batch clean and export all 3D house OBJ models to Unity-ready FBX."""
import os
import shutil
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
    raise RuntimeError("Expected arguments after '--': <source_root> <output_dir>")


def find_house_objs(source_root):
    items = []
    for entry in sorted(os.listdir(source_root)):
        subdir = os.path.join(source_root, entry)
        if not os.path.isdir(subdir):
            continue
        objs = [f for f in sorted(os.listdir(subdir)) if f.lower().endswith(".obj")]
        if objs:
            items.append((entry, os.path.join(subdir, objs[0])))
    return items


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


def ensure_texture_copied(house_obj, house_fbx):
    house_dir = os.path.dirname(house_obj)
    fbm_dir = os.path.splitext(house_fbx)[0] + ".fbm"
    os.makedirs(fbm_dir, exist_ok=True)
    existing = [f for f in os.listdir(fbm_dir) if f.lower().endswith((".png", ".jpg", ".jpeg"))]
    if existing:
        return
    for fname in sorted(os.listdir(house_dir)):
        if fname.lower().endswith((".png", ".jpg", ".jpeg")):
            shutil.copy2(os.path.join(house_dir, fname), os.path.join(fbm_dir, fname))


def process_one(folder_name, obj_path, output_dir, index, total):
    fix_mtl_if_needed(obj_path)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.wm.obj_import(filepath=obj_path)

    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"No mesh objects imported from {obj_path}")

    total_before = 0
    total_after = 0

    for obj in meshes:
        bpy.ops.object.select_all(action="DESELECT")
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)

        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.remove_doubles(threshold=0.0001)
        bpy.ops.mesh.normals_make_consistent(inside=False)
        bpy.ops.object.mode_set(mode="OBJECT")

        poly_before = len(obj.data.polygons)
        total_before += poly_before
        if poly_before > 80000:
            mod = obj.modifiers.new(name="Decimate", type="DECIMATE")
            mod.ratio = 0.35
            bpy.ops.object.modifier_apply(modifier="Decimate")
        total_after += len(obj.data.polygons)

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

    house_fbx = os.path.join(output_dir, f"{folder_name}.fbx")
    bpy.ops.export_scene.fbx(
        filepath=house_fbx,
        use_selection=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        path_mode="COPY",
        embed_textures=False,
    )
    ensure_texture_copied(obj_path, house_fbx)
    print(f"[{index}/{total}] {folder_name}.fbx (polys: {total_before} -> {total_after})")


def main():
    source_root, output_dir = parse_args()
    os.makedirs(output_dir, exist_ok=True)
    items = find_house_objs(source_root)
    if not items:
        raise RuntimeError(f"No house OBJ models found under {source_root}")

    total = len(items)
    print(f"[BatchHouses] Found {total} house models in {source_root}")
    for idx, (folder_name, obj_path) in enumerate(items, start=1):
        process_one(folder_name, obj_path, output_dir, idx, total)
    print(f"[BatchHouses] Completed {total}/{total} exports to {output_dir}")


if __name__ == "__main__":
    main()
