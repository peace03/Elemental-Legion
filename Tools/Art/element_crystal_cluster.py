"""결정 원소 본체: 육각 기둥 + 육각뿔 끝 석영/자수정 군집을 근접용(LOD0)·전투용(LOD1) 두 FBX로 만든다.

실행: blender --background --factory-startup --python Tools/Art/element_crystal_cluster.py -- <출력 폴더>

- 같은 시드로 두 LOD의 모암과 주 육각 기둥 7개의 실루엣을 일치시킨다.
- LOD0(CrystalDetail.fbx): 약 1.8k~2.4k tris. 모서리 베벨과 바닥 잔결정(druzy) 추가.
- LOD1(CrystalBattle.fbx): 약 500~700 tris. 평면 패싯 유지, 동일 실루엣.
- 정점 색(Col, LINEAR):
  - R >= 0.5: 결정 프리즘 (0.65~0.96), R < 0.3: 모암 (0.10~0.20)
  - G: 결정별 고유 위상 (0~1)
  - B: 0.0
  - A: 1.0
- UV 규칙:
  - UVMap(UV0): 결정 측면은 원주(U) × 축 높이(V)로 매핑해 가로 줄무늬(striation) 법선에 대응. 모암은 상자 투영.
  - UV2(Unity TEXCOORD1): U = 결정 기저(0.0)→끝(1.0) 높이 비율(모암은 0.0), V = 반경 비율(중심/꼭짓점 0.0 → 외곽 1.0).
  - UV3(Unity TEXCOORD2): (axis.x * 0.5 + 0.5, axis.z * 0.5 + 0.5) — Unity Y-up 기준 결정 c-축 방향.
- 크기: 가로 반경 ~0.64m, 전체 반경 ~0.675m 이내.
"""
import math
import random
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

SEED = 88
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Crystal")


def add_host_rock(bm, uv0, uv2, uv3, part_layer, phase_layer, detail):
    """결정이 자라나는 작은 다면체 모암을 바닥에 추가한다."""
    rng = random.Random(SEED * 13)
    subdiv = 3
    ret = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=0.34)
    verts = ret["verts"]
    vert_set = set(verts)

    for v in verts:
        p = v.co.copy()
        # 바닥이 납작하고 울퉁불퉁한 자연 암석 형태
        n = p.normalized()
        bump = (
            0.10 * math.sin(n.x * 5.2 + 0.7) * math.cos(n.z * 4.8 - 0.3)
            + 0.07 * math.cos(n.y * 6.1 + n.x * 3.3)
            + rng.uniform(-0.045, 0.045)
        )
        r_scale = 1.0 + bump
        p.x *= r_scale * 1.16
        p.z *= r_scale * 1.08
        if p.y > 0:
            p.y *= 0.62 * r_scale
        else:
            p.y *= 0.52 * r_scale
        p.y -= 0.42
        v.co = p

    faces = [f for f in bm.faces if all(v in vert_set for v in f.verts)]
    for f in faces:
        f.smooth = False
        f[part_layer] = 150  # R = 0.15 (< 0.3, 모암)
        f[phase_layer] = 100
        n = f.normal
        axis = max(range(3), key=lambda k: abs(n[k]))
        for loop in f.loops:
            co = loop.vert.co
            loop[uv0].uv = (co.z * 1.6, co.y * 1.6) if axis == 0 else (co.x * 1.6, co.z * 1.6) if axis == 1 else (co.x * 1.6, co.y * 1.6)
            loop[uv2].uv = (0.0, 0.0)
            loop[uv3].uv = (0.5, 0.5)
    return faces


def add_hex_prism(bm, uv0, uv2, uv3, part_layer, phase_layer, transform, radius, shaft_h, tip_h, accent, phase, rng, rings=1):
    """육각 기둥 + 육각뿔 끝 결정 1개를 생성한다."""
    # 육각 단면 반경에 약간의 자연스러운 비대칭(석영의 m면 크기 차이) 부여
    radii = [radius * rng.uniform(0.90, 1.10) for _ in range(6)]
    angles = [i * (math.pi / 3.0) for i in range(6)]
    total_h = shaft_h + tip_h

    # 결정의 로컬 c-축을 월드(Y-up) 방향으로 변환
    rot_only = transform.to_3x3()
    c_axis = (rot_only @ Vector((0.0, 1.0, 0.0))).normalized()
    uv3_val = (c_axis.x * 0.5 + 0.5, c_axis.z * 0.5 + 0.5)

    # 기둥 링 정점 생성 (바닥 0 .. shaft_h)
    ring_verts = []
    ring_heights = [shaft_h * (k / rings) for k in range(rings + 1)]
    for rk, y in enumerate(ring_heights):
        taper = 1.0 - 0.04 * (rk / max(1, rings))
        rv = []
        for i in range(6):
            r = radii[i] * taper
            local_p = Vector((math.cos(angles[i]) * r, y, math.sin(angles[i]) * r))
            rv.append(bm.verts.new(transform @ local_p))
        ring_verts.append(rv)

    # 끝 꼭짓점 (석영은 살짝 비대칭 첨탑)
    apex_local = Vector((rng.uniform(-0.08, 0.08) * radius, total_h, rng.uniform(-0.08, 0.08) * radius))
    apex = bm.verts.new(transform @ apex_local)

    # 바닥 중심점
    base_center = bm.verts.new(transform @ Vector((0.0, 0.0, 0.0)))

    part_int = int(round(accent * 1000))
    phase_int = int(round(phase * 1000))
    created_faces = []

    # 1) 육각 기둥 측면
    for rk in range(rings):
        h0 = ring_heights[rk] / total_h
        h1 = ring_heights[rk + 1] / total_h
        for i in range(6):
            j = (i + 1) % 6
            v0, v1, v2, v3 = ring_verts[rk][i], ring_verts[rk][j], ring_verts[rk + 1][j], ring_verts[rk + 1][i]
            f = bm.faces.new((v0, v1, v2, v3))
            f.smooth = False
            f[part_layer] = part_int
            f[phase_layer] = phase_int
            u0, u1 = i / 6.0, (i + 1) / 6.0
            uv0_coords = [(u0, h0), (u1, h0), (u1, h1), (u0, h1)]
            uv2_coords = [(h0, 1.0), (h0, 1.0), (h1, 1.0), (h1, 1.0)]
            for loop, c0, c2 in zip(f.loops, uv0_coords, uv2_coords):
                loop[uv0].uv = c0
                loop[uv2].uv = c2
                loop[uv3].uv = uv3_val
            created_faces.append(f)

    # 2) 육각뿔 끝면 (첨탑)
    top_ring = ring_verts[-1]
    h_top = shaft_h / total_h
    for i in range(6):
        j = (i + 1) % 6
        f = bm.faces.new((top_ring[i], top_ring[j], apex))
        f.smooth = False
        f[part_layer] = part_int
        f[phase_layer] = phase_int
        u0, u1 = i / 6.0, (i + 1) / 6.0
        um = 0.5 * (u0 + u1)
        uv0_coords = [(u0, h_top), (u1, h_top), (um, 1.0)]
        uv2_coords = [(h_top, 1.0), (h_top, 1.0), (1.0, 0.0)]
        for loop, c0, c2 in zip(f.loops, uv0_coords, uv2_coords):
            loop[uv0].uv = c0
            loop[uv2].uv = c2
            loop[uv3].uv = uv3_val
        created_faces.append(f)

    # 3) 바닥면 (모암 내부에 묻히지만 닫힌 메시 유지)
    bot_ring = ring_verts[0]
    for i in range(6):
        j = (i + 1) % 6
        f = bm.faces.new((bot_ring[j], bot_ring[i], base_center))
        f.smooth = False
        f[part_layer] = part_int
        f[phase_layer] = phase_int
        for loop, rad in zip(f.loops, (1.0, 1.0, 0.0)):
            loop[uv0].uv = (0.5, 0.0)
            loop[uv2].uv = (0.0, rad)
            loop[uv3].uv = uv3_val
        created_faces.append(f)

    return created_faces


def build(detail):
    bm = bmesh.new()
    part_layer = bm.faces.layers.int.new("part")
    phase_layer = bm.faces.layers.int.new("phase")
    uv0 = bm.loops.layers.uv.new("UVMap")
    uv2 = bm.loops.layers.uv.new("UV2")
    uv3 = bm.loops.layers.uv.new("UV3")

    add_host_rock(bm, uv0, uv2, uv3, part_layer, phase_layer, detail)

    # 주 육각 기둥 7개: (위치, 반경, 기둥 높이, 첨탑 높이, 기울기 X·Z, 정점색 R 강조)
    main_prisms = [
        ((0.00, -0.34, 0.00), 0.145, 0.72, 0.25, (0.04, -0.05), 0.96),
        ((0.11, -0.35, -0.06), 0.115, 0.56, 0.21, (-0.28, -0.44), 0.92),
        ((-0.11, -0.36, 0.07), 0.110, 0.53, 0.20, (0.38, 0.34), 0.93),
        ((0.07, -0.37, 0.12), 0.095, 0.44, 0.17, (0.54, -0.26), 0.88),
        ((-0.09, -0.37, -0.11), 0.092, 0.41, 0.16, (-0.50, 0.42), 0.87),
        ((0.15, -0.39, 0.03), 0.078, 0.34, 0.14, (0.14, -0.74), 0.84),
        ((-0.14, -0.39, -0.02), 0.075, 0.32, 0.13, (-0.10, 0.76), 0.85),
    ]

    prism_list = list(main_prisms)
    if detail:
        # 근접 LOD용 바닥 잔결정(druzy) 12개
        for i in range(12):
            a = i * 2.39996 + 0.45
            rad_pos = 0.18 + 0.075 * (i % 3)
            pos = (math.cos(a) * rad_pos, -0.40, math.sin(a) * rad_pos)
            r = 0.036 + 0.012 * (i % 3)
            sh = 0.13 + 0.055 * (i % 4)
            th = sh * 0.42
            tx = math.sin(a) * (0.68 + 0.12 * (i % 2))
            tz = -math.cos(a) * (0.68 + 0.12 * (i % 2))
            prism_list.append((pos, r, sh, th, (tx, tz), 0.82 + 0.04 * (i % 3)))

    crystal_edges_to_bevel = set()
    for idx, (pos, radius, shaft_h, tip_h, (tx, tz), accent) in enumerate(prism_list):
        prng = random.Random(SEED * 101 + idx)
        transform = (
            Matrix.Translation(Vector(pos))
            @ Matrix.Rotation(tx, 4, "X")
            @ Matrix.Rotation(tz, 4, "Z")
            @ Matrix.Rotation(prng.uniform(0.0, math.pi / 3.0), 4, "Y")
        )
        ring_cnt = (2 if idx < len(main_prisms) else 1) if detail else 2
        faces = add_hex_prism(
            bm, uv0, uv2, uv3, part_layer, phase_layer,
            transform, radius, shaft_h, tip_h, accent, prng.random(), prng, rings=ring_cnt
        )
        if detail and idx < len(main_prisms):
            for f in faces:
                for e in f.edges:
                    crystal_edges_to_bevel.add(e)

    # 법선을 먼저 갱신해야 calc_face_angle이 정확히 계산된다.
    bm.normal_update()

    # 근접 LOD에서는 결정 모서리를 미세 베벨해 패싯 광택 하이라이트를 살린다.
    if detail and crystal_edges_to_bevel:
        sharp_edges = [e for e in crystal_edges_to_bevel if e.is_valid and len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(22)]
        bmesh.ops.bevel(
            bm,
            geom=sharp_edges,
            offset=0.005,
            offset_type="OFFSET",
            segments=2,
            profile=0.5,
            affect="EDGES",
            clamp_overlap=True,
        )

    # 전체 크기를 ~0.65m 반경에 맞게 정규화하고 중심을 원점 근처로 이동
    verts_co = [v.co for v in bm.verts]
    cx = 0.5 * (min(p.x for p in verts_co) + max(p.x for p in verts_co))
    cy = 0.5 * (min(p.y for p in verts_co) + max(p.y for p in verts_co))
    cz = 0.5 * (min(p.z for p in verts_co) + max(p.z for p in verts_co))
    center = Vector((cx, cy, cz))
    max_r = max((p - center).length for p in verts_co)
    target_r = 0.65
    scale = target_r / max_r if max_r > 1e-6 else 1.0

    # Y-up -> Blender Z-up 변환 (+90도 X축 회전)
    xform = Matrix.Rotation(math.radians(90), 4, "X") @ Matrix.Scale(scale, 4) @ Matrix.Translation(-center)
    bmesh.ops.transform(bm, matrix=xform, verts=bm.verts)
    bm.normal_update()

    mesh = bpy.data.meshes.new("CrystalDetail" if detail else "CrystalBattle")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.scene.collection.objects.link(obj)

    # 정점 색 기록 (R=부위 마스크, G=위상, B=0, A=1). FLOAT_COLOR로 선형 값을 그대로 보존한다.
    color = mesh.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    part_attr = mesh.attributes["part"]
    phase_attr = mesh.attributes["phase"]
    for poly in mesh.polygons:
        r_val = max(0.0, min(1.0, part_attr.data[poly.index].value / 1000.0))
        g_val = max(0.0, min(1.0, phase_attr.data[poly.index].value / 1000.0))
        for li in poly.loop_indices:
            color.data[li].color = (r_val, g_val, 0.0, 1.0)

    # 평면 패싯 유지 (결정은 스무딩 금지)
    for poly in mesh.polygons:
        poly.use_smooth = False

    return obj


def export(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    depsgraph = bpy.context.evaluated_depsgraph_get()
    eval_mesh = obj.evaluated_get(depsgraph).data
    tris = sum(len(p.vertices) - 2 for p in eval_mesh.polygons)
    path = OUT / f"{obj.name}.fbx"
    bpy.ops.export_scene.fbx(
        filepath=str(path),
        use_selection=True,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        use_mesh_modifiers=True,
        mesh_smooth_type="OFF",
        colors_type="LINEAR",
        add_leaf_bones=False,
        bake_anim=False,
        use_tspace=False,
    )
    bb = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    max_r = max(v.co.length for v in eval_mesh.vertices)
    print(
        f"CRYSTAL_EXPORT {path.name} tris={tris} max_r={max_r:.3f} "
        f"uvs={[u.name for u in eval_mesh.uv_layers]} "
        f"min={tuple(round(min(v[i] for v in bb), 3) for i in range(3))} "
        f"max={tuple(round(max(v[i] for v in bb), 3) for i in range(3))}"
    )


bpy.ops.wm.read_factory_settings(use_empty=True)
OUT.mkdir(parents=True, exist_ok=True)
for detailed in (True, False):
    export(build(detailed))
