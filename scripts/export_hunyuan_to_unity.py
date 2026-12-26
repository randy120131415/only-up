"""Convert all 32 Hunyuan3D houses + Ancient Colosseum GLBs into upright Unity FBXs + Desktop backups."""
import json
import math
import os
import shutil
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Euler, Vector

HY_HOUSES_DIR = Path(r"C:\Users\user\OneDrive\Desktop\房屋模型3D_Hunyuan")
HY_ARENA_GLB = Path(r"C:\Users\user\.gemini\antigravity-cli\brain\30098959-1499-484c-b034-3a7049eb3284\scratch\hunyuan3d_work\arena_hunyuan\Ancient_Colosseum.glb")

UNITY_HOUSES_DIR = Path(r"C:\Users\user\only up\Assets\Models\Houses")
UNITY_ARENA_DIR = Path(r"C:\Users\user\only up\Assets\Models\Arena")
DESKTOP_ARENA_DIR = Path(r"C:\Users\user\OneDrive\Desktop\決鬥3D\Dueling Ground")


def extract_albedo_image(dst_png: Path) -> bool:
    """Save the largest packed/loaded image from the imported GLB to dst_png."""
    best_img = None
    best_pixels = -1
    for img in bpy.data.images:
        w, h = img.size[0], img.size[1]
        if w * h > best_pixels and w > 0 and h > 0:
            best_pixels = w * h
            best_img = img
    if best_img is None:
        return False
    dst_png.parent.mkdir(parents=True, exist_ok=True)
    best_img.filepath_raw = str(dst_png)
    best_img.file_format = "PNG"
    best_img.save()
    return True


def import_and_join_glb(glb_path: Path, target_name: str):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(glb_path))

    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"No mesh objects in {glb_path}")

    bpy.ops.object.select_all(action="DESELECT")
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()

    obj = bpy.context.view_layer.objects.active
    obj.name = target_name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Clean duplicate vertices & outward normals (NO destructive decimation!)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.remove_doubles(threshold=0.0001)
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    return obj


def normalize_and_ground(obj, target_max_extent: float = 2.0):
    pts = np.array([obj.matrix_world @ v.co for v in obj.data.vertices], dtype=np.float64)
    vmin = pts.min(axis=0)
    vmax = pts.max(axis=0)
    extents = vmax - vmin
    max_ext = float(extents.max())
    scale = target_max_extent / max_ext if max_ext > 1e-6 else 1.0

    cx = 0.5 * float(vmin[0] + vmax[0])
    cy = 0.5 * float(vmin[1] + vmax[1])
    min_z = float(vmin[2])

    for v in obj.data.vertices:
        v.co = Vector(((v.co.x - cx) * scale, (v.co.y - cy) * scale, (v.co.z - min_z) * scale))
    obj.data.update()


def level_colosseum_floor(obj):
    """Fit a plane to the central sandy arena floor and level it to 0.0 deg."""
    pts = np.array([obj.matrix_world @ v.co for v in obj.data.vertices], dtype=np.float64)
    cx = 0.5 * (pts[:, 0].min() + pts[:, 0].max())
    cy = 0.5 * (pts[:, 1].min() + pts[:, 1].max())
    r = np.hypot(pts[:, 0] - cx, pts[:, 1] - cy)
    max_r = float(r.max())
    z_min, z_max = float(pts[:, 2].min()), float(pts[:, 2].max())
    h = z_max - z_min

    mask = (r < max_r * 0.42) & (pts[:, 2] > z_min + h * 0.10) & (pts[:, 2] < z_min + h * 0.65)
    cp = pts[mask]
    if len(cp) >= 50:
        A = np.c_[cp[:, 0], cp[:, 1], np.ones(len(cp))]
        c, _, _, _ = np.linalg.lstsq(A, cp[:, 2], rcond=None)
        slope_x = math.atan(float(c[0]))
        slope_y = math.atan(float(c[1]))
        print(
            f"[Colosseum] Pre-level floor slope: x={math.degrees(slope_x):.2f} deg, y={math.degrees(slope_y):.2f} deg",
            flush=True,
        )
        # Apply leveling only if reasonable tilt (< 25 deg)
        if abs(math.degrees(slope_x)) < 25.0 and abs(math.degrees(slope_y)) < 25.0:
            obj.rotation_euler = Euler((-slope_y, slope_x, 0.0), "XYZ")
            bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)


def export_upright_fbx(obj, fbx_path: Path, tex_dst_png: Path):
    fbx_path.parent.mkdir(parents=True, exist_ok=True)
    # Extract texture into .fbm folder first so FBX references a crisp PNG file
    extract_albedo_image(tex_dst_png)

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    bpy.ops.export_scene.fbx(
        filepath=str(fbx_path),
        use_selection=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        path_mode="COPY",
        embed_textures=False,
    )


def main():
    manifest = json.loads((HY_HOUSES_DIR / "manifest.json").read_text(encoding="utf-8"))
    UNITY_HOUSES_DIR.mkdir(parents=True, exist_ok=True)

    exported_houses = 0
    for idx, item in enumerate(manifest, 1):
        folder = item["output_folder"]
        stem = item["model_name"]
        glb_path = HY_HOUSES_DIR / folder / f"{stem}.glb"
        if not glb_path.exists():
            print(f"[WARN] Missing {glb_path}, skipping", flush=True)
            continue

        obj = import_and_join_glb(glb_path, stem)
        normalize_and_ground(obj, target_max_extent=2.0)

        unity_fbx = UNITY_HOUSES_DIR / f"{folder}.fbx"
        unity_fbm_png = UNITY_HOUSES_DIR / f"{folder}.fbm" / f"{stem}_texture.png"
        # Clean stale textures inside .fbm so BuildTools picks the brand-new 2048px PNG
        if unity_fbm_png.parent.exists():
            for old in unity_fbm_png.parent.glob("*.png"):
                if old.name != unity_fbm_png.name:
                    old.unlink(missing_ok=True)

        export_upright_fbx(obj, unity_fbx, unity_fbm_png)

        # Backup FBX & PNG alongside GLB on Desktop
        backup_dir = HY_HOUSES_DIR / folder
        shutil.copy2(unity_fbx, backup_dir / f"{stem}.fbx")
        if unity_fbm_png.exists():
            shutil.copy2(unity_fbm_png, backup_dir / f"{stem}_texture.png")

        exported_houses += 1
        print(
            f"[{idx:02d}/32] Exported {unity_fbx.name} (polys={len(obj.data.polygons)})",
            flush=True,
        )

    # Export #33 Ancient Colosseum
    if HY_ARENA_GLB.exists():
        obj = import_and_join_glb(HY_ARENA_GLB, "Ancient_Colosseum")
        level_colosseum_floor(obj)
        normalize_and_ground(obj, target_max_extent=2.0)

        # Measure leveled floor height for Unity alignment verification
        pts = np.array([obj.matrix_world @ v.co for v in obj.data.vertices], dtype=np.float64)
        r = np.hypot(pts[:, 0], pts[:, 1])
        cp = pts[(r < 0.42) & (pts[:, 2] > 0.08) & (pts[:, 2] < 0.60)]
        center_z = float(np.median(cp[:, 2])) if len(cp) > 0 else 0.30
        print(
            f"[Colosseum] Normalized size={np.round(pts.max(0)-pts.min(0), 3)}, median_floor_z={center_z:.4f}",
            flush=True,
        )

        unity_arena_fbx = UNITY_ARENA_DIR / "Ancient_Colosseum.fbx"
        unity_arena_png = UNITY_ARENA_DIR / "Ancient_Colosseum.fbm" / "Ancient_Colosseum_texture.png"
        export_upright_fbx(obj, unity_arena_fbx, unity_arena_png)

        DESKTOP_ARENA_DIR.mkdir(parents=True, exist_ok=True)
        shutil.copy2(unity_arena_fbx, DESKTOP_ARENA_DIR / "Ancient_Colosseum.fbx")
        shutil.copy2(HY_ARENA_GLB, DESKTOP_ARENA_DIR / "Ancient_Colosseum_Hunyuan3D2.glb")
        if unity_arena_png.exists():
            (DESKTOP_ARENA_DIR / "Ancient_Colosseum.fbm").mkdir(parents=True, exist_ok=True)
            shutil.copy2(unity_arena_png, DESKTOP_ARENA_DIR / "Ancient_Colosseum_texture.png")
            shutil.copy2(unity_arena_png, DESKTOP_ARENA_DIR / "Ancient_Colosseum.fbm" / "Ancient_Colosseum_texture.png")
        print(f"[Colosseum] Exported upright FBX to Unity + {DESKTOP_ARENA_DIR}", flush=True)

    print(f"\n[Export Complete] Houses exported: {exported_houses}/32 + Colosseum!", flush=True)


if __name__ == "__main__":
    main()
