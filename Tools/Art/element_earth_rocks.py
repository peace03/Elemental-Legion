"""대지 원소 본체: Poly Haven CC0 달 암석(moon_rock_01_1k.fbx)을 원점 중심·반경 ~0.65m로 정규화해
근접용(EarthDetail.fbx, ~6k~8k tris)·전투용(EarthBattle.fbx, ~1.5k tris) 두 FBX로 내보낸다.

실행: blender --background --factory-startup --python Tools/Art/element_earth_rocks.py -- <입력 FBX> <출력 폴더>
"""
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
SRC_FBX = Path(argv[0]) if len(argv) >= 1 else Path("client/Assets/_Project/Art/Elements/Earth/moon_rock_01_1k.fbx")
OUT_DIR = Path(argv[1]) if len(argv) >= 2 else Path("client/Assets/_Project/Art/Elements/Earth")

TARGET_RADIUS = 0.65  # 유닛 표시 반경 0.675m 이내
LOD_SPECS = [
    ("EarthDetail", 7000),  # LOD0: 6k~8k tris
    ("EarthBattle", 1500),  # LOD1: ~1.5k tris
]


def import_and_normalize(fbx_path: Path):
    """원본 FBX를 불러와 모든 변환을 적용하고, 원점 중심·목표 반경으로 정규화한다."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(fbx_path))

    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"메시를 찾을 수 없음: {fbx_path}")

    # 첫 번째 메시(또는 가장 삼각형이 많은 메시) 선택
    obj = max(meshes, key=lambda o: len(o.data.polygons))
    for o in list(bpy.data.objects):
        if o != obj:
            bpy.data.objects.remove(o, do_unlink=True)

    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # 재질 제거 (Unity에서 대지 원소 머티리얼을 직접 연결)
    obj.data.materials.clear()

    # 바운딩 박스 중심으로 원점 정렬 후 최대 정점 반경을 TARGET_RADIUS로 스케일
    verts = obj.data.vertices
    min_co = Vector((min(v.co.x for v in verts), min(v.co.y for v in verts), min(v.co.z for v in verts)))
    max_co = Vector((max(v.co.x for v in verts), max(v.co.y for v in verts), max(v.co.z for v in verts)))
    center = 0.5 * (min_co + max_co)
    obj.data.transform(Matrix.Translation(-center))

    max_r = max(v.co.length for v in obj.data.vertices)
    scale = TARGET_RADIUS / max_r if max_r > 1e-6 else 1.0
    obj.data.transform(Matrix.Scale(scale, 4))
    obj.data.update()

    # 부드러운 암석 음영 유지 (법선 맵으로 미세 디테일 표현)
    for poly in obj.data.polygons:
        poly.use_smooth = True

    return obj


def export_lod(base_obj, name: str, target_tris: int):
    """UV를 보존하면서 목표 삼각형 수로 감축해 FBX로 내보낸다."""
    obj = base_obj.copy()
    obj.data = base_obj.data.copy()
    obj.name = name
    obj.data.name = name
    bpy.context.scene.collection.objects.link(obj)

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    src_tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    if src_tris > target_tris:
        dec = obj.modifiers.new("Decimate", "DECIMATE")
        dec.decimate_type = "COLLAPSE"
        dec.ratio = max(0.05, min(1.0, target_tris / float(src_tris)))
        dec.use_collapse_triangulate = True

    depsgraph = bpy.context.evaluated_depsgraph_get()
    eval_mesh = obj.evaluated_get(depsgraph).data
    tris = sum(len(p.vertices) - 2 for p in eval_mesh.polygons)
    max_r = max(v.co.length for v in eval_mesh.vertices)

    out_path = OUT_DIR / f"{name}.fbx"
    bpy.ops.export_scene.fbx(
        filepath=str(out_path),
        use_selection=True,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        colors_type="LINEAR",
        add_leaf_bones=False,
        bake_anim=False,
        use_tspace=False,
    )
    bb = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    print(
        f"EARTH_EXPORT {out_path.name} tris={tris} max_r={max_r:.3f} "
        f"uvs={[u.name for u in eval_mesh.uv_layers]} "
        f"min={tuple(round(min(v[i] for v in bb), 3) for i in range(3))} "
        f"max={tuple(round(max(v[i] for v in bb), 3) for i in range(3))}"
    )

    bpy.data.objects.remove(obj, do_unlink=True)


OUT_DIR.mkdir(parents=True, exist_ok=True)
base = import_and_normalize(SRC_FBX)
for lod_name, lod_tris in LOD_SPECS:
    export_lod(base, lod_name, lod_tris)
