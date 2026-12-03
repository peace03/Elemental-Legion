"""대지 원소 본체: 뭉쳐 굳은 흙덩이 + 박힌 자갈/흙알갱이 + 떠도는 흙부스러기를 LOD0/LOD1 FBX로 만든다.

실행: blender --background --factory-startup --python Tools/Art/element_earth_soil.py -- <출력 폴더>

- EarthDetail.fbx(LOD0, 약 2.4k tris), EarthBattle.fbx(LOD1, 약 620 tris). 같은 시드·같은 형태 함수를 세분화만 달리 샘플링한다.
- 전제: ModelImporter.bakeAxisConversion = true. 이때 Unity = 제작 좌표 (x, y, -z) (붕괴 FBX와 동일한 규약).
- Col(LINEAR): R = 부위(0.20 주 흙덩이, 0.50 박힌 알갱이, 0.85 떠도는 부스러기), G = 조각별 위상(주 흙덩이는 높이 기반 습기),
  B = 틈새/겉흙(0 깊은 틈새·속흙 → 1 바깥 건조 겉흙), A = 1.
- UVMap(TEXCOORD0): 면 법선 축 상자 투영(1.8/m, Repeat).
- UV2(TEXCOORD1): 부스러기 피벗 (px*0.5+0.5, py*0.5+0.5). 흙덩이/알갱이는 (0.5, 0.5).
- UV3(TEXCOORD2): u = pz*0.5+0.5 (Unity 좌표), v = 부유 진폭(흙덩이/알갱이 0, 부스러기 0.6~1.0).
- 크기: 원점 중심, 최대 반경 0.60m.
"""
import math
import random
import sys
from pathlib import Path

import bpy
import bmesh
from mathutils import Matrix, Vector, noise

SEED = 4242
TARGET_RADIUS = 0.60
UNITY_Z = -1.0
CLOD, PEBBLE, CRUMB = 0.20, 0.50, 0.85
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Earth")

# (주 흙덩이 icosphere 세분, 알갱이 세분, 부스러기 세분, 부스러기 개수)
LODS = {"EarthDetail": (4, 2, 2, 7), "EarthBattle": (3, 1, 1, 5)}


def ico(subdiv):
    """단위 icosphere의 (방향 벡터 목록, 삼각형 인덱스 목록)."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    pts = [v.co.copy() for v in bm.verts]
    bm.verts.ensure_lookup_table()
    tris = [[v.index for v in f.verts] for f in bm.faces]
    bm.free()
    return pts, tris


rng = random.Random(SEED)
# 주 흙덩이 형태 파라미터 (LOD 공통)
LUMPS = []
for _ in range(16):
    d = Vector((rng.uniform(-1, 1), rng.uniform(-0.7, 1), rng.uniform(-1, 1))).normalized()
    LUMPS.append((d, rng.uniform(0.10, 0.22), rng.uniform(9.0, 18.0)))
for _ in range(5):  # 뭉침 사이 틈새(음의 덩어리)
    d = Vector((rng.uniform(-1, 1), rng.uniform(-0.5, 1), rng.uniform(-1, 1))).normalized()
    LUMPS.append((d, -rng.uniform(0.05, 0.10), rng.uniform(12.0, 22.0)))
NOISE_OFFSET = Vector((rng.uniform(0, 50), rng.uniform(0, 50), rng.uniform(0, 50)))
BASE = Vector((0.37, 0.30, 0.35))  # 살짝 납작한 타원체 (x, y, z)


def clod_point(d):
    """방향 d의 주 흙덩이 표면점과 틈새/겉흙 값(0~1)."""
    bump = sum(a * math.exp(k * (d.dot(c) - 1.0)) for c, a, k in LUMPS)
    n = 0.5 * noise.noise(d * 3.1 + NOISE_OFFSET) + 0.25 * noise.noise(d * 7.3 + NOISE_OFFSET) \
        + 0.12 * noise.noise(d * 16.0 + NOISE_OFFSET)
    r = 1.0 + bump + 0.16 * n
    p = Vector((d.x * BASE.x, d.y * BASE.y, d.z * BASE.z)) * r
    if d.y < -0.55:  # 바닥은 눌려 납작하게
        p.y *= 0.9
    expose = max(0.0, min(1.0, 0.45 + 2.6 * (bump + 0.16 * n) + 0.18 * d.y))
    return p, expose


def build(lod):
    clod_sub, peb_sub, crumb_sub, crumb_n = LODS[lod]
    r = random.Random(SEED + 1)  # 파편 배치는 LOD와 무관하게 같은 순서로 뽑는다.
    pieces = []  # (part, phase_fn, amplitude, points, tris, pivot, expose_fn)

    dirs, tris = ico(clod_sub)
    pts, ex = [], []
    for d in dirs:
        p, e = clod_point(d)
        pts.append(p)
        ex.append(e)
    top = max(p.y for p in pts) or 1.0
    pieces.append((CLOD, [0.5 + 0.5 * p.y / top for p in pts], 0.0, pts, tris, None, ex))

    # 박힌 자갈/흙알갱이 10개 (LOD0/LOD1 동일 위치)
    for _ in range(10):
        d = Vector((r.uniform(-1, 1), r.uniform(-0.6, 1), r.uniform(-1, 1))).normalized()
        base, _e = clod_point(d)
        size = r.uniform(0.05, 0.085)
        squash = Vector((r.uniform(0.8, 1.2), r.uniform(0.7, 1.0), r.uniform(0.8, 1.2)))
        center = base * 0.93
        phase = r.random()
        pdirs, ptris = ico(peb_sub)
        loc = []
        for q in pdirs:
            w = 1.0 + 0.22 * noise.noise(q * 2.3 + Vector((phase * 9, 1, 2)))
            loc.append(center + Vector((q.x * squash.x, q.y * squash.y, q.z * squash.z)) * size * w)
        pieces.append((PEBBLE, [phase] * len(loc), 0.0, loc, ptris, None, [0.75 + 0.25 * r.random()] * len(loc)))

    # 떠도는 흙부스러기 (LOD1은 앞의 crumb_n개)
    crumbs = []
    for i in range(7):
        d = Vector((r.uniform(-1, 1), r.uniform(-0.5, 0.9), r.uniform(-1, 1))).normalized()
        dist = r.uniform(0.47, 0.54)
        size = r.uniform(0.04, 0.065)
        amp = r.uniform(0.6, 1.0)
        phase = r.random()
        seed_off = Vector((phase * 13, 5, 7))
        crumbs.append((d * dist, size, amp, phase, seed_off))
    for center, size, amp, phase, seed_off in crumbs[:crumb_n]:
        cdirs, ctris = ico(crumb_sub)
        loc = [center + q * size * (1.0 + 0.3 * noise.noise(q * 2.0 + seed_off)) for q in cdirs]
        ex = [0.5 + 0.5 * max(0.0, (p - center).normalized().y) for p in loc]
        pieces.append((CRUMB, [phase] * len(loc), amp, loc, ctris, center, ex))
    return pieces


def to_object(pieces, name, scale):
    to_blender = Matrix.Rotation(math.radians(90), 4, "X")
    verts, faces, corners = [], [], []
    for part, phase, amp, pts, tris, pivot, ex in pieces:
        base = len(verts)
        verts += [to_blender @ (p * scale) for p in pts]
        pv = pivot * scale if pivot is not None else Vector((0, 0, 0))
        uv2 = (pv.x * 0.5 + 0.5, pv.y * 0.5 + 0.5) if pivot is not None else (0.5, 0.5)
        uv3 = (UNITY_Z * pv.z * 0.5 + 0.5, amp)
        for t in tris:
            a, b, c = (pts[i] for i in t)
            n = (b - a).cross(c - a)
            axis = max(range(3), key=lambda k: abs(n[k]))
            ui, vi = ((2, 1), (0, 2), (0, 1))[axis]
            faces.append([base + i for i in t])
            corners.append([((part, phase[i], ex[i], 1.0), (pts[i][ui] * scale * 1.8, pts[i][vi] * scale * 1.8), uv2, uv3)
                            for i in t])
    data = bpy.data.meshes.new(name)
    data.from_pydata(verts, [], faces)
    data.update()
    names = ("UVMap", "UV2", "UV3")
    for n in names:
        data.uv_layers.new(name=n)
    color = data.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    for poly, fc in zip(data.polygons, corners):
        poly.use_smooth = True
        for li, (col, *uvs) in zip(poly.loop_indices, fc):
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
    print(f"EARTH_EXPORT {path.name} tris={tris} max_r={max(v.co.length for v in obj.data.vertices):.3f}")


bpy.ops.wm.read_factory_settings(use_empty=True)
OUT.mkdir(parents=True, exist_ok=True)
built = {k: build(k) for k in LODS}
scale = TARGET_RADIUS / max(p.length for ps in built.values() for pc in ps for p in pc[3])
for name, pieces in built.items():
    export(to_object(pieces, name, scale))
