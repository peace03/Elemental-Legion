"""얼음 원소 본체: 파단면이 큰 결정 군집을 근접용(LOD0)·전투용(LOD1) 두 FBX로 만든다.

실행: blender --background --factory-startup --python Tools/Art/element_ice_cluster.py -- <출력 폴더>

- 같은 시드로 두 LOD의 큰 결정 실루엣을 동일하게 만든다. LOD0만 모서리 베벨과 작은 파편을 더한다.
- ElementBody 셰이더 규칙: 정점 색 R=서리·광맥 강조(0~1), G=결정별 위상, B=0, A=1(불투명도 배율).
- 크기: 기존 절차 메시와 같은 가로 반경 약 0.66, 높이 -0.6~0.6(m).
"""
import math
import random
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

SEED = 41
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path(".")


def prism_points(rng, radius, height, sides, taper, tip):
    """한쪽이 얇은 칼날형 기둥과 비대칭 끝. 결정 원소의 곧은 육각 보석과 구분되도록 단면을 납작하고 불규칙하게 둔다.
    Phase 3: 끝 바로 아래 고리를 .93 → .58로 좁히고 끝점을 옆으로 더 치우쳐 칼날 끝이 가늘고 비대칭으로 날카롭다.
    난수 호출 순서는 그대로라 군집 배치·결정별 방향은 바뀌지 않는다."""
    pts = []
    rings = ((0.0, 1.0), (height * 0.55, 0.98), (height * (1.0 - taper), 0.58))
    for y, scale in rings:
        for i in range(sides):
            a = (i + rng.uniform(-0.16, 0.16)) * 2 * math.pi / sides
            r = radius * scale * rng.uniform(0.82, 1.18)
            pts.append(Vector((math.cos(a) * r, y, math.sin(a) * r * 0.72)))
    pts.append(Vector((rng.uniform(-0.75, 0.75) * radius, height * tip, rng.uniform(-0.3, 0.3) * radius)))
    return pts


def fracture(rng, pts, cuts, height):
    """끝 근처를 비스듬히 한 번 깎아 큰 파단면을 만든다. 볼록 껍질을 다시 씌우면 평평한 면이 된다."""
    for _ in range(cuts):
        n = Vector((rng.uniform(-1, 1), rng.uniform(0.35, 0.8), rng.uniform(-1, 1))).normalized()
        d = max(p.dot(n) for p in pts) * rng.uniform(0.86, 0.94)
        pts = [p - n * (p.dot(n) - d) if p.dot(n) > d else p for p in pts]
    # 바닥은 모암에서 떨어져 나온 듯 비스듬히 끊는다.
    n = Vector((rng.uniform(-0.5, 0.5), -1, rng.uniform(-0.5, 0.5))).normalized()
    d = max(p.dot(n) for p in pts) * 0.8
    return [p - n * (p.dot(n) - d) if p.dot(n) > d else p for p in pts]


def hull(bm, pts, transform, accent, phase):
    verts = [bm.verts.new(transform @ p) for p in pts]
    result = bmesh.ops.convex_hull(bm, input=verts, use_existing_faces=False)
    # 껍질 안쪽에 남은 점은 지운다.
    unused = [v for v in result.get("geom_interior", []) if isinstance(v, bmesh.types.BMVert)]
    bmesh.ops.delete(bm, geom=unused, context="VERTS")
    faces = [f for f in result["geom"] if isinstance(f, bmesh.types.BMFace)]
    for f in faces:
        f.smooth = False
        f[bm.faces.layers.int["shard"]] = int(phase * 1000)
    return faces, accent, phase


def build(detail):
    rng = random.Random(SEED)
    bm = bmesh.new()
    bm.faces.layers.int.new("shard")
    shards = []
    # 한 바닥점에서 바깥으로 뻗는 정동 군집. (위치, 반경, 높이, 기울기 X·Z, 강조, 파단 수)
    layout = [
        ((0.00, -0.50, 0.00), 0.155, 1.08, (0.06, -0.08), 0.50, 1),
        ((0.09, -0.48, -0.05), 0.12, 0.84, (-0.30, -0.52), 0.46, 1),
        ((-0.10, -0.49, 0.06), 0.115, 0.78, (0.48, 0.36), 0.58, 0),
        ((0.06, -0.50, 0.11), 0.10, 0.62, (0.62, -0.30), 0.64, 1),
        ((-0.08, -0.50, -0.10), 0.095, 0.58, (-0.58, 0.48), 0.62, 0),
        ((0.12, -0.51, 0.02), 0.08, 0.44, (0.10, -0.85), 0.70, 0),
        ((-0.13, -0.51, -0.01), 0.075, 0.40, (-0.05, 0.86), 0.70, 1),
    ]
    if detail:
        # 근접에서만 보이는 바닥의 잔결정과 떨어진 파편
        for i in range(9):
            a = i * 2.399 + 0.3
            r = 0.16 + 0.07 * (i % 3)
            layout.append(((math.cos(a) * r, -0.52, math.sin(a) * r), 0.03 + 0.01 * (i % 3),
                           0.12 + 0.05 * (i % 4), (math.sin(a) * 0.9, -math.cos(a) * 0.9), 0.9, i % 2))
    for index, (pos, radius, height, (tx, tz), accent, cuts) in enumerate(layout):
        shard_rng = random.Random(SEED * 97 + index)
        pts = fracture(shard_rng, prism_points(shard_rng, radius * 1.15, height, 5, 0.30, 1.0), cuts, height)
        transform = Matrix.Translation(Vector(pos)) @ Matrix.Rotation(tx, 4, "X") @ Matrix.Rotation(tz, 4, "Z") \
            @ Matrix.Rotation(shard_rng.uniform(0, math.pi), 4, "Y")
        shards.append(hull(bm, pts, transform, accent, shard_rng.random()))
        rng.random()

    # 상자 투영 UV: 셰이더가 uv*_SurfaceScale로 미세 노멀을 깐다.
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        n = f.normal
        axis = max(range(3), key=lambda k: abs(n[k]))
        for loop in f.loops:
            p = loop.vert.co
            loop[uv].uv = (p.z, p.y) if axis == 0 else (p.x, p.z) if axis == 1 else (p.x, p.y)

    # 위 계산은 Y가 위. Blender는 Z가 위이므로 돌리고, 높이 중심을 0 근처로 올린다.
    # 기존 절차 메시(가로 반경 약 0.66)와 같은 덩어리감이 되도록 1.3배로 키우고 가로 중심을 맞춘다.
    bmesh.ops.transform(bm, matrix=Matrix.Rotation(math.radians(90), 4, "X") @ Matrix.Scale(1.3, 4)
                        @ Matrix.Translation((-0.03, 0.02, -0.06)), verts=bm.verts)
    bm.normal_update()
    mesh = bpy.data.meshes.new("IceDetail" if detail else "IceBattle")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.scene.collection.objects.link(obj)

    # 정점 색: 결정마다 위상(G)과 강조(R). 모서리 쪽 R을 높여 서리가 모서리에 모이게 한다.
    color = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    shard_layer = mesh.attributes["shard"]
    accents = {int(s[2] * 1000): s[1] for s in shards}
    for poly in mesh.polygons:
        phase_key = shard_layer.data[poly.index].value
        accent = accents.get(phase_key, 0.5)
        for li in poly.loop_indices:
            color.data[li].color = (accent, phase_key / 1000.0, 0.0, 1.0)

    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    if detail:
        bevel = obj.modifiers.new("Bevel", "BEVEL")
        bevel.width = 0.012
        bevel.segments = 2
        bevel.limit_method = "ANGLE"
        bevel.angle_limit = math.radians(28)
        bevel.harden_normals = True
    weighted = obj.modifiers.new("Weighted", "WEIGHTED_NORMAL")
    weighted.keep_sharp = True
    bpy.ops.object.shade_smooth()
    for poly in mesh.polygons:
        poly.use_smooth = detail
    return obj


def export(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    depsgraph = bpy.context.evaluated_depsgraph_get()
    tris = sum(len(p.vertices) - 2 for p in obj.evaluated_get(depsgraph).data.polygons)
    path = OUT / f"{obj.name}.fbx"
    bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type="OFF",
                             colors_type="LINEAR", add_leaf_bones=False, bake_anim=False, use_tspace=False)
    bb = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    print(f"ICE_EXPORT {path.name} tris={tris} min={tuple(round(min(v[i] for v in bb), 3) for i in range(3))} "
          f"max={tuple(round(max(v[i] for v in bb), 3) for i in range(3))}")


bpy.ops.wm.read_factory_settings(use_empty=True)
OUT.mkdir(parents=True, exist_ok=True)
for detailed in (True, False):
    export(build(detailed))
