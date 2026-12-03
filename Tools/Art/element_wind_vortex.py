"""바람 원소 본체(회오리 A안): 내부 깔때기 + 나선 리본 3줄 + 외곽 아크를 LOD0/LOD1 FBX로 만든다.

실행: blender --background --factory-startup --python Tools/Art/element_wind_vortex.py -- <출력 폴더>

- WindDetail.fbx(LOD0, 약 2.5k tris, 외곽 아크 3), WindBattle.fbx(LOD1, 약 710 tris, 외곽 아크 2).
- 아래 좌표는 모두 "Unity 오브젝트 공간"(Y-up)이다. 전제: ModelImporter.bakeAxisConversion = true.
  이때 Unity (x, y, z) = Blender (x, z, y).
- 흐름 방향: +Y에서 내려다보아 반시계(atan2(z, x) 증가)로 돌며 위로 올라간다.
- 반투명 열린 면이므로 셰이더는 Cull Off가 필요하다. 법선은 축 바깥쪽.
- Col(LINEAR): R = 끝단 알파 페이드, G = 층/리본 위상, B = 폭 중심 가중치(깔때기 0.7), A = 1.
- UVMap(TEXCOORD0): u = 진행 방향(1 = 한 바퀴), v = 깔때기 하단 0 → 안쪽 립 끝 1 / 리본 폭 0..1.
- UV2(TEXCOORD1): u = 정규화 높이 h, v = 층(0 깔때기, 0.5 중간 리본, 1 외곽 아크).
- UV3(TEXCOORD2): u = 길이 진행률(깔때기는 v와 동일), v = 수평 반경 / 최대 수평 반경.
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
    """깔때기 중심축의 완만한 S자 휨(수평 오프셋)."""
    t = min(max((y - Y_MIN) / (Y_MAX - Y_MIN), 0.0), 1.0)
    return 0.045 * math.sin(TAU * t) * (1 - 0.4 * t), 0.025 * math.sin(math.pi * t * 1.5)


def body_radius(y):
    """내부 깔때기 반경: 하단 꼭지 0.05 → 상단 0.45."""
    t = min(max((y + 0.45) / 0.84, 0.0), 1.1)
    return 0.05 + 0.40 * t ** 1.5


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


def funnel(segments, rows):
    """(위치, 코너 데이터) 격자. 상단은 위로 넘어가 안쪽으로 말린 립."""
    profile = [(body_radius(y), y) for y in (-0.45, -0.31, -0.17, -0.03, 0.11, 0.25)]
    profile += [(0.45, 0.375), (0.455, 0.425), (0.40, 0.44), (0.335, 0.405), (0.285, 0.335)]
    samples = [catmull(profile, i / 200) for i in range(201)]
    length = [0.0]
    for a, b in zip(samples, samples[1:]):
        length.append(length[-1] + (b - a).length)
    grid = []
    for j in range(rows + 1):
        v = j / rows
        r, y = catmull(profile, v)
        arc = length[round(v * 200)] / length[-1]
        row = []
        for i in range(segments + 1):
            a = i / segments
            theta = a * TAU
            # 나선 골 3줄: 평평한 원뿔이 아니라 꼬인 공기 덩어리로 읽히게 한다.
            groove = 1 + 0.10 * math.sin(3 * theta - 11 * arc) * smooth(0.2, arc)
            row.append((polar(r * groove, theta, y), dict(
                uv=(a + (1 - arc) * 0.75, arc), layer=0.0, progress=arc,
                fade=smooth(0.14, arc) * smooth(0.17, 1 - arc), phase=0.0, core=0.7)))
        grid.append(row)
    return grid


def ribbon(spine, segments, cross, width, bulge, turns, layer, phase):
    """spine(p) -> (반경, 방위각, 높이). 폭 방향으로 바깥에 부푼 유선형 띠."""
    grid = []
    for j in range(cross + 1):
        grid.append([])
    for i in range(segments + 1):
        p = i / segments
        r, theta, y = spine(p)
        center = polar(r, theta, y)
        r2, theta2, y2 = spine(p + 1e-3)
        tangent = (polar(r2, theta2, y2) - center).normalized()
        # 깔때기 표면의 법선(경사 포함)과 띠 폭 방향
        slope = (body_radius(y + 0.01) - body_radius(y - 0.01)) / 0.02
        normal = Vector((math.cos(theta), -slope, math.sin(theta))).normalized()
        side = tangent.cross(normal).normalized()
        if side.y < 0:
            side.negate()
        w = width * (0.35 + 0.65 * math.sin(math.pi * (0.08 + 0.84 * p)) ** 0.7)
        for j in range(cross + 1):
            v = j / cross
            s = 2 * v - 1
            pos = center + side * (s * w * 0.5) + normal * (bulge * (1 - s * s))
            grid[j].append((pos, dict(
                uv=(turns * p, v), layer=layer, progress=p,
                fade=smooth(0.2, p) * smooth(0.24, 1 - p), phase=phase, core=1 - abs(s))))
    return grid


def build(detail):
    grids = [funnel(28, 14) if detail else funnel(18, 8)]
    # 중간 나선 리본 3줄(120도 간격, 약 1.9바퀴)
    for k in range(3):
        turns = (1.9, 1.82, 1.98)[k]
        start = TAU * k / 3

        def mid(p, start=start, turns=turns):
            y = -0.40 + 0.78 * p ** 0.95
            return body_radius(y) + 0.040 + 0.030 * p, start + TAU * turns * p, y

        grids.append(ribbon(mid, 48 if detail else 26, 4 if detail else 2, 0.165, 0.030,
                            turns, 0.5, (0.12, 0.45, 0.78)[k]))
    # 외곽 고속 아크: (시작각, 바퀴, 시작 y, 끝 y, 시작 반경, 끝 반경, 폭, 위상). LOD1은 앞의 2줄.
    arcs = [(0.9, 0.80, 0.14, 0.38, 0.47, 0.585, 0.15, 0.27),
            (4.0, 0.72, -0.06, 0.20, 0.34, 0.52, 0.14, 0.62),
            (2.5, 0.55, 0.30, 0.41, 0.54, 0.575, 0.14, 0.93)]
    for start, turns, y0, y1, r0, r1, width, phase in arcs[:3 if detail else 2]:
        def outer(p, start=start, turns=turns, y0=y0, y1=y1, r0=r0, r1=r1):
            return r0 + (r1 - r0) * p, start + TAU * turns * p, y0 + (y1 - y0) * p

        grids.append(ribbon(outer, 22 if detail else 14, 4 if detail else 2, width, 0.024,
                            turns, 1.0, phase))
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
            mesh.uv_layers["UV3"].data[li].uv = (d["progress"], min(math.hypot(v.x, v.z) / max_r, 1.0))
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
    print(f"WIND_EXPORT {path.name} tris={len(obj.data.polygons)} max_r={radius:.3f} "
          f"y=[{min(v.z for v in co):.3f},{max(v.z for v in co):.3f}]")
    assert radius <= MAX_RADIUS, radius


bpy.ops.wm.read_factory_settings(use_empty=True)
OUT.mkdir(parents=True, exist_ok=True)
lods = {"WindDetail": build(True), "WindBattle": build(False)}
# 높이 정렬과 반경 기준은 LOD0 하나를 두 LOD에 똑같이 적용한다.
detail_points = [p for grid in lods["WindDetail"] for row in grid for p, _ in row]
lo, hi = min(p.y for p in detail_points), max(p.y for p in detail_points)
radius_ref = max(math.hypot(p.x, p.z) for p in detail_points)
for lod_name, lod_grids in lods.items():
    export(to_object(lod_name, lod_grids, lambda y: Y_MIN + (y - lo) / (hi - lo) * (Y_MAX - Y_MIN), radius_ref))
