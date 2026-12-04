"""바람 원소 본체(Phase 3 rev3 레이어드 태풍): 코어 깔때기 + 분리된 바깥 나선 띠를 LOD0/LOD1 FBX로 만든다.

실행: blender --background --factory-startup --python Tools/Art/element_wind_vortex.py -- <출력 폴더>

레이어드 토네이도·태풍 VFX 구성(Gabriel Aguiar·RealtimeVFX 사례 분석, 계획서 9.9절)을 따른다.
- 레이어 1 코어 깔때기(층 0): 세로로 솟은 원뿔. 아래 가는 꼭지(r .035)에서 위로 벌어져(r .345) 상단에서 안쪽으로 말려
  내려가며 중심에 어두운 눈 구멍(r ≈ .17)을 남긴다. 위/아래 폭 비 ≥ 2.5.
- 레이어 2 바깥 나선 띠(층 1, rev5): 코어 바깥 반경 + 틈(아래 .055 → 위 .13m)에서 코어 높이 전체를 1.2~1.35바퀴 감는 얇은 리본 3줄.
  위로 갈수록 시계로 감고, 셋이 같은 속도로 반시계 공전해 코어와 함께 돌며 감아 오르는 나사로 읽힌다. 양 끝은 알파 페이드.
- 레이어 2b 바깥 베일 띠(층 .5, rev6): 안쪽 띠 바깥(틈 .16 → .225m)을 같은 방향·같은 속도로 감는 넓고 옅은 수증기 띠 3줄.
- 레이어 3 다층 먼지 입자는 메시가 아니라 ElementalVisuals.BodyParticles.cs의 바람 분기가 그린다.
- WindDetail.fbx(LOD0, ≤ 2,200 tris), WindBattle.fbx(LOD1, ≤ 620 tris). 두 LOD 구성이 같다.
- 아래 좌표는 모두 "Unity 오브젝트 공간"(Y-up)이다. 전제: ModelImporter.bakeAxisConversion = true.
  이때 Unity (x, y, z) = Blender (x, z, y).
- 흐름 방향: +Y에서 내려다보아 반시계(atan2(z, x) 증가)로 돌며 위로 올라간다(띠 공전·코어 플로우맵 모두 반시계).
- 반투명 열린 면이므로 셰이더는 Cull Off가 필요하다. 법선은 축 바깥쪽.
- Col(LINEAR): R = 끝단 알파 페이드, G = 띠마다 다른 위상(띠 식별), B = 폭 중심 가중치(깔때기 0.7), A = 1.
- UVMap(TEXCOORD0): u = 진행 방향, v = 깔때기 하단 0 → 안쪽 립 끝 1 / 띠 폭 0..1.
- UV2(TEXCOORD1): u = 정규화 높이 h, v = 층(0 코어 깔때기, .5 바깥 베일 띠, 1 바깥 나선 띠).
- UV3(TEXCOORD2): u = 길이 진행률, v = 공전 속도 열쇠(셰이더 속도 lerp(1.4, .55, v)). 깔때기는 0(공전 없음).
"""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

TAU = math.tau
Y_MIN, Y_MAX = -0.46, 0.48
MAX_RADIUS = 0.63
OUT = (Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv
       else Path("client/Assets/_Project/Art/Elements/Wind"))


def smooth(edge, x):
    t = min(max(x / edge, 0.0), 1.0)
    return t * t * (3 - 2 * t)


def axis(y):
    """깔때기 중심축의 완만한 S자 휨(수평 오프셋). 상단(덮개)에서는 0으로 모인다."""
    t = min(max((y - Y_MIN) / (Y_MAX - Y_MIN), 0.0), 1.0)
    fade = 1 - smooth(0.25, t - 0.6)
    return 0.035 * math.sin(TAU * t) * fade, 0.02 * math.sin(math.pi * t * 1.5) * fade


def polar(radius, theta, y):
    cx, cz = axis(y)
    return Vector((cx + radius * math.cos(theta), y, cz + radius * math.sin(theta)))


def catmull(points, t):
    """제어점을 지나는 Catmull-Rom 곡선(t = 0..1)."""
    n = len(points) - 1
    i = min(int(t * n), n - 1)
    f = t * n - i
    p0, p1, p2, p3 = (Vector(points[min(max(k, 0), n)]) for k in (i - 1, i, i + 1, i + 2))
    return 0.5 * (2 * p1 + (p2 - p0) * f + (2 * p0 - 5 * p1 + 4 * p2 - p3) * f * f
                  + (3 * p1 - p0 - 3 * p2 + p3) * f ** 3)


# 레이어 1 코어 깔때기 단면(반경, 높이): 아래 가는 꼭지에서 위로 크게 벌어진 원뿔이 상단에서 안쪽으로 말려 내려가
# 중심에 반경 ≈ .17m의 어두운 눈 구멍을 남긴다. 위/아래 폭 비는 ≥ 2.5(설계 약 4.9).
CORE = [(0.035, -0.46), (0.05, -0.36), (0.07, -0.25), (0.095, -0.13), (0.13, -0.01), (0.175, 0.11),
        (0.225, 0.22), (0.28, 0.31), (0.325, 0.38), (0.345, 0.43), (0.325, 0.465), (0.27, 0.475),
        (0.21, 0.45), (0.17, 0.40)]
EYE_RADIUS = 0.17
# 바깥 나선 띠 배치용 코어 바깥 반경(단조 증가 구간만).
CORE_WALL = CORE[:10]


def core_radius(y):
    for (r0, y0), (r1, y1) in zip(CORE_WALL, CORE_WALL[1:]):
        if y <= y1:
            f = min(max((y - y0) / (y1 - y0), 0.0), 1.0)
            return r0 + (r1 - r0) * f
    return CORE_WALL[-1][0]


def funnel(segments, rows):
    """(위치, 코너 데이터) 격자. 가는 꼭지 → 넓은 원뿔 벽 → 안쪽으로 말린 눈 가장자리."""
    samples = [catmull(CORE, i / 200) for i in range(201)]
    length = [0.0]
    for a, b in zip(samples, samples[1:]):
        length.append(length[-1] + (b - a).length)
    grid = []
    for j in range(rows + 1):
        v = j / rows
        r, y = catmull(CORE, v)
        arc = length[round(v * 200)] / length[-1]
        row = []
        for i in range(segments + 1):
            a = i / segments
            theta = a * TAU
            # 나선 골 3줄: 매끈한 원뿔이 아니라 꼬인 공기 기둥으로 읽히게 한다(눈 가장자리에서는 잦아든다).
            groove = 1 + 0.08 * math.sin(3 * theta - 11 * arc) * smooth(0.2, arc) * (1 - smooth(0.2, arc - 0.78))
            row.append((polar(r * groove, theta, y), dict(
                uv=(a + (1 - arc) * 0.75, arc), layer=0.0, progress=arc, mean=0.0,
                fade=smooth(0.12, arc) * smooth(0.06, 1 - arc), phase=0.0, core=0.7)))
        grid.append(row)
    return grid


def ribbon(spine, segments, cross, width, bulge, turns, layer, phase, mean, bank):
    """spine(p) -> (반경, 방위각, 높이). bank = 폭 방향이 수평 바깥에서 위로 든 각(rad)."""
    grid = [[] for _ in range(cross + 1)]
    for i in range(segments + 1):
        p = i / segments
        r, theta, y = spine(p)
        center = polar(r, theta, y)
        r2, theta2, y2 = spine(p + 1e-3)
        tangent = (polar(r2, theta2, y2) - center).normalized()
        radial = Vector((math.cos(theta), 0.0, math.sin(theta)))
        side = radial * math.cos(bank) + Vector((0.0, 1.0, 0.0)) * math.sin(bank)
        side = (side - tangent * side.dot(tangent)).normalized()
        normal = tangent.cross(side).normalized()
        if normal.dot(radial) < 0:
            normal.negate()
        w = width * (0.35 + 0.65 * math.sin(math.pi * (0.06 + 0.88 * p)) ** 0.7)
        for j in range(cross + 1):
            v = j / cross
            s = 2 * v - 1
            pos = center + side * (s * w * 0.5) + normal * (bulge * (1 - s * s))
            grid[j].append((pos, dict(
                uv=(turns * p, v), layer=layer, progress=p, mean=mean,
                fade=smooth(0.16, p) * smooth(0.22, 1 - p), phase=phase, core=1 - abs(s))))
    return grid


# 레이어 2 바깥 나선 띠(rev5): (시작 방위°, 감는 각°, 아래 높이, 위 높이, 아래 틈, 위 틈, 폭, 위상, 공전 속도 열쇠).
# 오너 피드백(2026-12-04): 얇은 띠가 코어 높이 전체를 휘감으며 코어와 함께 돌아야 한다. 그래서 띠 3줄이 모두 코어 꼭지 근처에서
# 눈 가장자리까지 1.2~1.35바퀴 감고, 120° 간격으로 엇갈려 어느 높이에서도 코어를 둘러싼다. 반경은 같은 높이 코어 벽 + 틈
# 아래 .055~.06m → 위 .12~.13m라 깔때기 모양을 따라 위로 벌어지는 원뿔 나선이다.
# 감는 방향은 위로 갈수록 시계(방위 감소)다. 띠가 반시계로 공전하면(셰이더 정점 공전, 코어 흐름과 같은 방향)
# 고정 방위에서 본 띠 높이가 계속 올라가 "돌면서 감아 오르는" 나사로 읽힌다(반대로 감으면 이발소 기둥처럼 내려가 보인다).
# 공전 속도 열쇠는 셋 다 같다(lerp(1.4, .55, .24) ≈ 1.2rad/s, 코어 중단 흐름 속도와 비슷): 띠끼리 엇갈리지 않고 한 몸으로 돈다.
BANDS = [
    (20, 450, -0.40, 0.44, 0.055, 0.120, 0.060, 0.08, 0.24),
    (140, 480, -0.37, 0.45, 0.060, 0.125, 0.055, 0.45, 0.24),
    (260, 420, -0.42, 0.42, 0.060, 0.130, 0.065, 0.78, 0.24),
]
# 레이어 2b 바깥 베일 띠(rev6, 층 .5): 오너 피드백(2026-12-04) "코어는 좋고 바깥이 너무 빈약하다"에 따라 안쪽 띠 3줄 바깥에
# 더 넓고 옅은 수증기 띠 3줄을 한 겹 더 감는다. 안쪽 띠 사이(120° 엇갈림의 가운데)에서 시작하고, 감는 방향·공전 속도 열쇠는
# 안쪽 띠와 같아 두 겹이 한 몸으로 돈다. 반경은 같은 높이 코어 벽 + .16 → .225m(소유 링 반경 .63 안).
VEILS = [
    (80, 410, -0.24, 0.45, 0.160, 0.225, 0.100, 0.22, 0.24),
    (200, 430, -0.22, 0.46, 0.165, 0.220, 0.095, 0.58, 0.24),
    (320, 400, -0.25, 0.44, 0.160, 0.225, 0.105, 0.92, 0.24),
]


def build(detail):
    grids = [funnel(28, 18) if detail else funnel(16, 9)]
    # rev6: 베일 띠를 더하며 삼각형 예산을 지키려 띠 분할 각을 넓혔다(LOD0 10° → 12°, LOD1 20° → 30°).
    # 30° 분할의 현 처짐은 반경 .3m에서 .01m(전투 줌 25px/m에서 .25px)라 보이지 않는다.
    widen = 1.0 if detail else 1.35   # 전투·최소 줌(LOD1)은 띠가 1~2px라 깜빡이지 않게 폭을 조금 넓힌다.
    for specs, layer, step, cross in ((BANDS, 1.0, 12 if detail else 30, 3 if detail else 2),
                                      (VEILS, 0.5, 15 if detail else 36, 2)):
        for start, span, y0, y1, g0, g1, width, phase, mean in specs:
            def spine(p, start=math.radians(start), span=math.radians(span), y0=y0, y1=y1, g0=g0, g1=g1):
                # 위로 갈수록 시계(방위 감소)로 감는 원뿔 나선: 높이에 따른 코어 반경 + 위로 갈수록 조금 벌어지는 틈.
                y = y0 + (y1 - y0) * p
                return core_radius(y) + g0 + (g1 - g0) * p, start - span * p, y
            grids.append(ribbon(spine, max(8, round(span / step)), cross, width * widen, 0.02, span / 360.0,
                                layer, phase, mean, math.radians(50)))
    return grids


def to_object(name, grids, y_map, max_r):
    verts, faces = [], []
    for grid in grids:
        index, ids = [], {}
        for row in grid:
            line = []
            for pos, data in row:
                p = Vector((pos.x, y_map(pos.y), pos.z))
                key = tuple(round(c, 6) for c in p)  # 깔때기 이음새 정점 공유(법선 연속)
                if key not in ids:
                    ids[key] = len(verts)
                    verts.append(p)
                line.append((ids[key], data))
            index.append(line)
        quads = [(index[j][i], index[j][i + 1], index[j + 1][i + 1], index[j + 1][i])
                 for j in range(len(index) - 1) for i in range(len(index[0]) - 1)]
        # 격자 전체를 같은 방향으로 감는다: Blender 좌표에서 법선이 축 바깥을 보게 한다.
        outward = 0.0
        for q in quads:
            a, b, c, d = (Vector((verts[k].x, verts[k].z, verts[k].y)) for k, _ in q)
            mid = (a + b + c + d) / 4
            cx, cz = axis(mid.z)
            outward += (c - a).cross(d - b).dot(Vector((mid.x - cx, mid.y - cz, 0)))
        for a, b, c, d in quads:
            for tri in ((a, b, c), (a, c, d)):
                faces.append(tri if outward > 0 else tri[::-1])

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([(v.x, v.z, v.y) for v in verts], [], [[k for k, _ in f] for f in faces])
    mesh.update()
    for layer_name in ("UVMap", "UV2", "UV3"):
        mesh.uv_layers.new(name=layer_name)
    mesh.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    for poly, face in zip(mesh.polygons, faces):
        poly.use_smooth = True
        for li, (k, d) in zip(poly.loop_indices, face):
            v = verts[k]
            h = min(max((v.y - Y_MIN) / (Y_MAX - Y_MIN), 0.0), 1.0)
            mesh.color_attributes["Col"].data[li].color = (d["fade"], d["phase"], d["core"], 1.0)
            mesh.uv_layers["UVMap"].data[li].uv = d["uv"]
            mesh.uv_layers["UV2"].data[li].uv = (h, d["layer"])
            mesh.uv_layers["UV3"].data[li].uv = (d["progress"], d["mean"])
    obj = bpy.data.objects.new(name, mesh)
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
    co = [v.co for v in obj.data.vertices]
    radius = max(math.hypot(v.x, v.y) for v in co)
    # 실루엣 폭 비율: 아래 20% 높이 띠와 위 20% 높이 띠의 수평 지름(원점 기준 최대 반경의 2배).
    lo_z, hi_z = min(v.z for v in co), max(v.z for v in co)
    band = 0.2 * (hi_z - lo_z)
    bottom = max(math.hypot(v.x, v.y) for v in co if v.z <= lo_z + band)
    top = max(math.hypot(v.x, v.y) for v in co if v.z >= hi_z - band)
    tris = len(obj.data.polygons)
    print(f"WIND_EXPORT {path.name} tris={tris} max_r={radius:.3f} y=[{lo_z:.3f},{hi_z:.3f}] "
          f"width_top={2 * top:.3f} width_bottom={2 * bottom:.3f} ratio={top / bottom:.2f}")
    assert radius <= MAX_RADIUS, radius
    assert top / bottom >= 2.5, top / bottom
    assert tris <= (2200 if "Detail" in obj.name else 620), tris


assert len(BANDS) == 3 == len(VEILS) and all(400 <= band[1] <= 540 for band in BANDS + VEILS)
assert len({band[8] for band in BANDS + VEILS}) == 1  # 두 겹 여섯 줄이 같은 속도로 함께 공전
bpy.ops.wm.read_factory_settings(use_empty=True)
OUT.mkdir(parents=True, exist_ok=True)
lods = {"WindDetail": build(True), "WindBattle": build(False)}
# 높이 정렬과 반경 기준은 LOD0 하나를 두 LOD에 똑같이 적용한다.
detail_points = [p for grid in lods["WindDetail"] for row in grid for p, _ in row]
lo, hi = min(p.y for p in detail_points), max(p.y for p in detail_points)
radius_ref = max(math.hypot(p.x, p.z) for p in detail_points)
for lod_name, lod_grids in lods.items():
    export(to_object(lod_name, lod_grids, lambda y: Y_MIN + (y - lo) / (hi - lo) * (Y_MAX - Y_MIN), radius_ref))
