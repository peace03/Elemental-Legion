"""붕괴 원소 본체: 중앙 우라늄 핵 + 갈라진 파쇄암 8조각 + 부유 파편 6개를 LOD0/LOD1 FBX로 만든다.
(Phase 2 반려 수정 8.6절: 시안 "DECAY — Deep Fracture Glow"처럼 두껍고 각진 탄화 현무암 덩어리가 대부분을 차지하고,
깊은 균열 틈으로만 백녹 핵이 보이게 했다. 개방각을 줄이고 조각을 두껍고 거칠게, 파편을 크기·거리 비대칭으로 바꿨다.)

실행: blender --background --factory-startup --python Tools/Art/element_decay_fracture.py -- <출력 폴더>

- DecayDetail.fbx(LOD0, 약 2.3k tris), DecayBattle.fbx(LOD1, 약 575 tris). 같은 조각 다면체를 세분화만 다르게 한다.
- 아래 값의 "Unity 좌표"는 Unity가 가져온 뒤의 오브젝트 공간이다(셰이더에서 축을 뒤집지 않는다).
  전제: ModelImporter.bakeAxisConversion = true(다른 원소 본체 FBX와 동일). 이때 Unity = 제작 좌표 (x, y, -z).
  Unity 6000.6.0f1 가져오기로 확인. false로 두면 방향·피벗의 X/Z가 정점과 반대가 된다.
- 형태: 세계 +Y(위) 축의 방사형 파쇄 정동. 위쪽 네 조각이 바깥 경첩을 중심으로 OPEN_DEG만큼 바깥으로 벌어져
  어떤 yaw에서든 게임 카메라(62.5° 내려다봄)에서 중앙 핵 원판의 25% 이상이 깊은 틈으로 드러난다(실행 끝의 점검 출력).
- Col(LINEAR): R = 부위(0.95 핵, 0.20 주 파쇄암, 0.40 부유 파편), G = 조각별 위상(0~1),
  B = 균열 근접도(핵을 마주보는 면 1, 안쪽 균열벽 0.6~1, 바깥 껍질은 균열 가장자리 0.25 → 멀어질수록 0,
  파편은 핵을 향한 면 ≤ 0.25), A = 1. 셰이더는 바깥 껍질(B < 0.5)에 균열 모서리 반사광만 아주 약하게 준다.
- UVMap(TEXCOORD0): 면 법선 축 상자 투영(타일 배율 1.6/m).
- UV2(TEXCOORD1): 조각 피벗 (px*0.5+0.5, py*0.5+0.5). 핵은 (0.5, 0.5).
- UV3(TEXCOORD2): u = pz*0.5+0.5, v = 모션 진폭(핵 0, 주 조각 0.5~0.8, 파편 1).
- 크기: 원점(핵 중심), 최대 반경 0.63m.
- 삼각형: LOD1 ≤ 600, LOD0 ≤ 2,400.
"""
import math
import random
import sys
from itertools import combinations
from pathlib import Path

import bpy
from mathutils import Matrix, Vector, noise

SEED = 235
TARGET_RADIUS = 0.63
UNITY_Z = -1.0  # bakeAxisConversion=true인 Unity 가져오기는 제작 좌표의 Z를 뒤집는다.
CORE, SHARD, DEBRIS = 0.95, 0.20, 0.40
SHELL_R, INNER_R, CORE_R, HALF_GAP, PUSH = 0.44, 0.15, 0.17, 0.042, 0.070
OPEN_DEG = (15.0, 18.0)   # 위쪽 조각이 바깥으로 벌어지는 각도 범위(예전 17~23°는 녹색 면적이 60%를 넘었다)
HINGE_Y = 0.25            # 경첩 높이(제작 단위). 높을수록 개방부가 좁다.
CRACK_FADE = 0.07         # 바깥 껍질 B가 균열 가장자리 0.25에서 0으로 줄어드는 거리(제작 단위)
OUTER_PLANES = 15         # 바깥 껍질을 깎는 평면 수. 적을수록 면이 크고 각진 파쇄암이 된다(예전 22)
ROUGH = 0.058             # 암석 요철 진폭(예전 .046)
UP = Vector((0, 1, 0))
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Decay")


def fibonacci(count):
    for i in range(count):
        y = 1 - 2 * (i + 0.5) / count
        r = math.sqrt(1 - y * y)
        a = i * 2.39996323
        yield Vector((r * math.cos(a), y, r * math.sin(a)))


def seeds():
    """위 4 + 아래 4 조각. 축은 세계 +Y이고 기울이지 않으므로 4중 대칭에 가깝게 어떤 yaw에서도 같은 개방부가 위를 향한다."""
    rng = random.Random(SEED)
    result = []
    for i in range(8):
        top = i < 4
        a = math.radians(45 + 90 * (i % 4) + (0 if top else 45))
        y = 0.56 if top else -0.56
        r = math.sqrt(1 - y * y)
        s = Vector((r * math.cos(a), y, r * math.sin(a)))
        s += Vector((rng.uniform(-1, 1), rng.uniform(-1, 1) * 0.4, rng.uniform(-1, 1))) * 0.04
        result.append(s.normalized())
    return result


def horizontal(v):
    return Vector((v.x, 0.0, v.z)).normalized()


def convex_cell(planes):
    """반공간 n·x <= d 들의 교집합. [(삼각형 정점 좌표 3개, 평면 번호)]와 정점 목록을 돌려준다."""
    points, member = [], []  # member[i] = 정점 i가 속한 평면 번호들
    for a, b, c in combinations(range(len(planes)), 3):
        (na, da), (nb, db), (nc, dc) = planes[a], planes[b], planes[c]
        det = na.dot(nb.cross(nc))
        if abs(det) < 1e-5:
            continue
        p = (nb.cross(nc) * da + nc.cross(na) * db + na.cross(nb) * dc) / det
        if not all(n.dot(p) <= d + 1e-6 for n, d in planes):
            continue
        # 아주 가까운 꼭짓점은 합치되 평면 소속을 이어받아 면 사이에 틈이 생기지 않게 한다.
        near = next((i for i, q in enumerate(points) if (p - q).length < 0.012), None)
        if near is None:
            near = len(points)
            points.append(p)
            member.append(set())
        member[near].update((a, b, c))
    tris = []
    for pi, (n, d) in enumerate(planes):
        on = [i for i in range(len(member)) if pi in member[i]]
        if len(on) < 3:
            continue
        center = sum((points[i] for i in on), Vector()) / len(on)
        e1 = (points[on[0]] - center).normalized()
        e2 = n.cross(e1)
        on.sort(key=lambda i: math.atan2((points[i] - center).dot(e2), (points[i] - center).dot(e1)))
        ci = len(points)
        points.append(center)
        for k in range(len(on)):
            tris.append(((ci, on[k], on[(k + 1) % len(on)]), pi))
    used = sorted({i for t, _ in tris for i in t})
    remap = {old: new for new, old in enumerate(used)}
    return [points[i] for i in used], [(tuple(remap[i] for i in t), tag) for t, tag in tris]


def refine(points, tris, target):
    """가장 긴 모서리를 반으로 나누는 것을 반복해 삼각형 수를 목표에 맞춘다(닫힌 메시 유지)."""
    points, tris = list(points), list(tris)
    while len(tris) < target:
        a, b = max(((t[i], t[(i + 1) % 3]) for t, _ in tris for i in range(3)),
                   key=lambda e: (points[e[0]] - points[e[1]]).length_squared)
        m = len(points)
        points.append((points[a] + points[b]) * 0.5)
        next_tris = []
        for t, tag in tris:
            if a in t and b in t:
                next_tris.append((tuple(m if i == a else i for i in t), tag))
                next_tris.append((tuple(m if i == b else i for i in t), tag))
            else:
                next_tris.append((t, tag))
        tris = next_tris
    return points, tris


def roughen(p, strength):
    """위치만의 함수인 암석 요철 — LOD가 달라도 같은 표면을 따른다."""
    offset = Vector((3.1, 7.7, 1.3))
    return p + noise.noise_vector(p * 4.5 + offset) * strength + noise.noise_vector(p * 13.0 + offset) * strength * 0.5


def shard_cells():
    """조각별 (씨앗, 정점, [(삼각형, 면 종류)], 균열 평면 목록). 균열 평면은 바깥 껍질 B 마스크 계산에 쓴다."""
    s = seeds()
    rng = random.Random(SEED + 1)
    outer = [(n, SHELL_R * rng.uniform(0.78, 1.22)) for n in fibonacci(OUTER_PLANES)]
    for i, seed in enumerate(s):
        planes = list(outer)
        kinds = ["outer"] * len(outer)
        planes.append((-seed, -INNER_R * 0.80))
        kinds.append("inner")
        for j, other in enumerate(s):
            if i != j:
                planes.append(((other - seed).normalized(), -HALF_GAP))
                kinds.append("wall")
        points, tris = convex_cell(planes)
        cracks = [plane for plane, kind in zip(planes, kinds) if kind == "wall"]
        yield seed, points, [(t, kinds[tag]) for t, tag in tris], cracks


def open_outward(points, seed, angle):
    """위쪽 조각을 바깥 아래 경첩(적도 근처)을 축으로 바깥으로 젖힌다. 안쪽 윗모서리가 바깥·위로 물러난다."""
    radial = horizontal(seed)
    hinge = radial * (SHELL_R * 0.78) + UP * HINGE_Y
    turn = Matrix.Rotation(math.radians(angle), 3, UP.cross(radial))
    return [hinge + turn @ (p - hinge) for p in points]


def build(detail):
    """조각 목록: (부위 R, 위상, 진폭, 정점, [(삼각형, 면 종류)], B 값 함수)."""
    pieces = []
    rng = random.Random(SEED + 2)

    # 중앙 우라늄 핵
    points, tris = [], []
    for k, face in enumerate(ICO_FACES):
        base = len(points)
        points += [ICO_VERTS[i].copy() for i in face]
        tris.append(((base, base + 1, base + 2), "core"))
    points, tris = weld(points, tris)
    for _ in range(2 if detail else 1):  # 20 → 320 / 80 tris
        points, tris = subdivide(points, tris)
        points = [p.normalized() for p in points]
    points = [roughen(p * CORE_R, 0.018) for p in points]
    pieces.append((CORE, 0.0, 0.0, points, tris, lambda p, kind: 1.0))

    # 주 파쇄암 8조각
    for i, (seed, points, tris, cracks) in enumerate(shard_cells()):
        base_count = len(tris)
        points, tris = refine(points, tris, max(base_count, 232 if detail else 54))
        moved = [roughen(p, ROUGH) for p in points]
        if i < 4:
            moved = open_outward(moved, seed, rng.uniform(*OPEN_DEG))
        else:
            rng.uniform(*OPEN_DEG)  # 두 LOD의 난수 순서를 같게 유지한다.
        moved = [p + seed * PUSH for p in moved]
        original = {tuple(m): p for m, p in zip(moved, points)}

        def inner_glow(p, kind, original=original, cracks=cracks):
            source = original[tuple(p)]
            if kind == "outer":
                # 바깥 껍질: 균열 가장자리 0.25 → 멀어질수록 0(발광 없는 암석 면)
                gap = min(abs(n.dot(source) - d) for n, d in cracks)
                return 0.25 * max(0.0, 1.0 - gap / CRACK_FADE)
            if kind == "inner":
                return 1.0
            depth = (SHELL_R - source.length) / (SHELL_R - INNER_R)
            return 0.6 + 0.4 * min(1.0, max(0.0, depth))

        pieces.append((SHARD, (i * 0.618034 + 0.11) % 1.0, rng.uniform(0.5, 0.8), moved, tris, inner_glow))

    # 부유 파편 6개: 크기·거리가 다른 비대칭 배치. 위쪽 균열 개방부를 가리지 않게 옆·아래쪽에 둔다.
    # (방향, 거리, 크기) — 쪼개져 흩어지는 파쇄암 실루엣.
    spots = [((0.88, 0.40, 0.25), 0.60, 0.072), ((-0.93, 0.18, 0.33), 0.53, 0.050), ((-0.50, 0.42, -0.76), 0.58, 0.040),
             ((0.55, -0.60, 0.58), 0.55, 0.062), ((0.30, 0.02, -0.95), 0.61, 0.034), ((-0.62, -0.48, -0.30), 0.50, 0.045)]
    for i, (spot, distance, size) in enumerate(spots):
        center = Vector(spot).normalized() * distance
        rng.uniform(0, 1)
        axes = [Vector((1, 0, 0)), Vector((-1, 0, 0)), Vector((0, 1, 0)), Vector((0, -1, 0)), Vector((0, 0, 1)), Vector((0, 0, -1))]
        points = [center + a * size * rng.uniform(0.55, 1.15) for a in axes]
        tris = [(t, "debris") for t in ((0, 2, 4), (4, 2, 1), (1, 2, 5), (5, 2, 0), (4, 3, 0), (1, 3, 4), (5, 3, 1), (0, 3, 5))]
        if detail:
            points, tris = subdivide(points, tris)
            points = [p + noise.noise_vector(p * 23.0) * 0.012 for p in points]

        def facing(p, kind, center=center):
            return 0.25 * max(0.0, -(p - center).normalized().dot(center.normalized()))

        pieces.append((DEBRIS, (i * 0.618034 + 0.53) % 1.0, 1.0, points, tris, facing))
    return pieces


def weld(points, tris):
    index, unique, remap = {}, [], []
    for p in points:
        key = tuple(round(c, 5) for c in p)
        if key not in index:
            index[key] = len(unique)
            unique.append(p)
        remap.append(index[key])
    return unique, [(tuple(remap[i] for i in t), tag) for t, tag in tris]


def subdivide(points, tris):
    points, mids, result = list(points), {}, []

    def mid(a, b):
        key = (min(a, b), max(a, b))
        if key not in mids:
            mids[key] = len(points)
            points.append((points[a] + points[b]) * 0.5)
        return mids[key]

    for (a, b, c), tag in tris:
        ab, bc, ca = mid(a, b), mid(b, c), mid(c, a)
        result += [((a, ab, ca), tag), ((ab, b, bc), tag), ((ca, bc, c), tag), ((ab, bc, ca), tag)]
    return points, result


PHI = (1 + 5 ** 0.5) / 2
ICO_VERTS = [Vector(v).normalized() for v in (
    (-1, PHI, 0), (1, PHI, 0), (-1, -PHI, 0), (1, -PHI, 0), (0, -1, PHI), (0, 1, PHI),
    (0, -1, -PHI), (0, 1, -PHI), (PHI, 0, -1), (PHI, 0, 1), (-PHI, 0, -1), (-PHI, 0, 1))]
ICO_FACES = [
    (0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
    (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]


def to_object(pieces, name, scale):
    to_blender = Matrix.Rotation(math.radians(90), 4, "X")
    verts, faces, corners = [], [], []
    for part, phase, amplitude, points, tris, glow in pieces:
        base = len(verts)
        verts += [to_blender @ (p * scale) for p in points]
        # 피벗 = 조각 바운딩 중심(핵은 정확히 원점). Unity 좌표로 인코딩한다.
        if part == CORE:
            pivot = Vector((0, 0, 0))
        else:
            pivot = Vector([(min(p[i] for p in points) + max(p[i] for p in points)) * 0.5 * scale for i in range(3)])
        uv2 = (pivot.x * 0.5 + 0.5, pivot.y * 0.5 + 0.5)
        uv3 = (UNITY_Z * pivot.z * 0.5 + 0.5, amplitude)
        for t, kind in tris:
            a, b, c = (points[i] for i in t)
            n = (b - a).cross(c - a)
            axis = max(range(3), key=lambda k: abs(n[k]))
            u_i, v_i = ((2, 1), (0, 2), (0, 1))[axis]
            faces.append([base + i for i in t])
            corners.append([((part, phase, glow(p, kind), 1.0), (p[u_i] * scale * 1.6, p[v_i] * scale * 1.6), uv2, uv3)
                            for p in (a, b, c)])

    data = bpy.data.meshes.new(name)
    data.from_pydata(verts, [], faces)
    data.update()
    names = ("UVMap", "UV2", "UV3")
    for n in names:
        data.uv_layers.new(name=n)
    color = data.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    for poly, face_corners in zip(data.polygons, corners):
        poly.use_smooth = False
        for li, (col, *uvs) in zip(poly.loop_indices, face_corners):
            color.data[li].color = col
            for n, value in zip(names, uvs):
                data.uv_layers[n].data[li].uv = value
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def export(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = OUT / f"{obj.name}.fbx"
    bpy.ops.export_scene.fbx(
        filepath=str(path), use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, use_mesh_modifiers=True,
        mesh_smooth_type="FACE", colors_type="LINEAR", add_leaf_bones=False, bake_anim=False, use_tspace=False,
    )
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    print(f"DECAY_EXPORT {path.name} tris={tris} max_r={max(v.co.length for v in obj.data.vertices):.3f}")


bpy.ops.wm.read_factory_settings(use_empty=True)
# mathutils.noise는 Blender 프로세스마다 다른 시드로 시작해 같은 스크립트도 실행마다 메시가 달라진다. 시드를 고정한다.
noise.seed_set(SEED + 4)   # 이 시드에서 yaw 8방향 핵 노출 27~46%
OUT.mkdir(parents=True, exist_ok=True)
detail_pieces, battle_pieces = build(True), build(False)
# 두 LOD에 같은 배율을 적용해 조각 배치·피벗을 일치시킨다.
scale = TARGET_RADIUS / max(p.length for pieces in (detail_pieces, battle_pieces) for piece in pieces for p in piece[3])
export(to_object(detail_pieces, "DecayDetail", scale))
export(to_object(battle_pieces, "DecayBattle", scale))


def core_exposure(pieces):
    """ElementRealismTests.DecayGeodeShowsItsCoreToTheBattleCameraAtEveryYaw와 같은 점검: 62.5° 카메라 yaw 8방향에서
    핵 원판으로 쏜 광선 중 처음 닿는 면이 핵인 비율. z 거울(Unity 가져오기)은 yaw 45° 집합을 바꾸지 않는다."""
    from mathutils.bvhtree import BVHTree
    verts, polys, is_core = [], [], []
    for part, _phase, _amp, points, tris, _glow in pieces:
        base = len(verts)
        verts += [p * scale for p in points]
        for t, _kind in tris:
            polys.append([base + i for i in t])
            is_core.append(part == CORE)
    tree = BVHTree.FromPolygons(verts, polys)
    core_r = max(p.length * scale for part, *_r, points, _t, _g in pieces if part == CORE for p in points)
    look = Vector((0, -48, 25)).normalized()
    result = []
    for yaw in range(0, 360, 45):
        d = Matrix.Rotation(math.radians(yaw), 3, "Y") @ look
        right = d.cross(UP).normalized()
        up = right.cross(d)
        inside = visible = 0
        for i in range(20):
            for j in range(20):
                x, y = (i + .5) / 10 - 1, (j + .5) / 10 - 1
                if x * x + y * y > 1:
                    continue
                inside += 1
                _loc, _n, index, _dist = tree.ray_cast((right * x + up * y) * core_r - d * 2, d)
                visible += index is not None and is_core[index]
        result.append(visible / inside)
    return result


for label, pieces in (("Detail", detail_pieces), ("Battle", battle_pieces)):
    exposure = core_exposure(pieces)
    print(f"DECAY_CORE {label} min={min(exposure):.3f} max={max(exposure):.3f} " + " ".join(f"{v:.2f}" for v in exposure))
