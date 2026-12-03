"""생명 원소 본체(꽃 A안): 잎받침 5장 + 겹꽃잎(외곽 7 + 내측 6) + 황금 꽃술을 LOD0/LOD1 FBX로 만든다.

실행: blender --background --factory-startup --python Tools/Art/element_life_flower.py -- <출력 폴더>

- LifeDetail.fbx(LOD0, 약 2.1k tris, 수술대 포함), LifeBattle.fbx(LOD1, 약 550 tris). 같은 곡면 함수라 실루엣 동일.
- 아래 값의 "Unity 좌표"는 Unity가 가져온 뒤의 오브젝트 공간이다(셰이더에서 축을 뒤집지 않는다).
  전제: ModelImporter.bakeAxisConversion = true(다른 원소 본체 FBX와 동일). 이때 Unity = 제작 좌표 (x, y, -z).
  Unity 6000.6.0f1 가져오기로 확인. false로 두면 방향·피벗의 X/Z가 정점과 반대가 된다.
- Col(LINEAR): R = 부위(0.15 잎, 0.55 꽃잎, 0.95 꽃술), G = 잎/꽃잎별 위상(0~1),
  B = 꽃심 근접도(1 중심 → 0 끝), A = 1.
- UVMap(TEXCOORD0): u = 폭(0..1), v = 기저(0) → 끝(1). 꽃심 돔은 평면 투영.
- UV2(TEXCOORD1): u = 굽힘 가중치(기저 0 → 끝 1, 꽃심 0), v = atan2(dir.z, dir.x)/2π + 0.5 (부위 단위 값).
- UV3(TEXCOORD2): 부위의 바깥 개화 방향 단위 벡터 (dir.x*0.5+0.5, dir.z*0.5+0.5). 꽃심 돔은 (0.5, 0.5).
- 크기: 원점 중심, 최대 반경 0.64m.
"""
import math
import random
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

SEED = 131
TARGET_RADIUS = 0.64
UNITY_Z = -1.0  # bakeAxisConversion=true인 Unity 가져오기는 제작 좌표의 Z를 뒤집는다.
LEAF, PETAL, CORE = 0.15, 0.55, 0.95
GOLDEN = math.radians(137.50776)
UP = Vector((0.0, 1.0, 0.0))
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Life")


def encode_dir(theta):
    """제작 좌표의 방위각을 Unity 공간 (UV2.v, UV3) 값으로 바꾼다."""
    x, z = math.cos(theta), UNITY_Z * math.sin(theta)
    return math.atan2(z, x) / math.tau + 0.5, (x * 0.5 + 0.5, z * 0.5 + 0.5)


class Mesh:
    """정점 목록과 면(코너별 Col/UV0/UV2/UV3)을 모아 Blender 메시로 만든다."""

    def __init__(self):
        self.verts = []
        self.faces = []  # (정점 번호들, 코너 데이터들, 부드러운 음영 여부)

    def vert(self, p):
        self.verts.append(Vector(p))
        return len(self.verts) - 1

    def face(self, corners, smooth=True):
        self.faces.append(([c[0] for c in corners], [c[1] for c in corners], smooth))


def add_blade(mesh, part, theta, base_r, base_y, length, half_width, elev0, elev1, thick, cup, phase, nu, nv, vein):
    """기저와 가장자리에서 두께가 0으로 닫히는 렌즈형 잎/꽃잎 1장."""
    d = Vector((math.cos(theta), 0.0, math.sin(theta)))
    side = Vector((-math.sin(theta), 0.0, math.cos(theta)))
    angle_v, uv3 = encode_dir(theta)

    def spine(v):
        # 기저→끝으로 고도각이 변하는 곡선을 적분한다(LOD와 무관하게 같은 경로).
        p = d * base_r + UP * base_y
        for i in range(24):
            e = elev0 + (elev1 - elev0) * ((i + 0.5) / 24.0 * v)
            p = p + (d * math.cos(e) + UP * math.sin(e)) * (length * v / 24.0)
        return p, elev0 + (elev1 - elev0) * v

    def point(u, v, sign):
        p, e = spine(v)
        normal = UP * math.cos(e) - d * math.sin(e)
        w = half_width * (math.sin(math.pi * v ** 0.78) ** 0.72 if v < 1 else 0.0) + 0.018 * (1 - v)
        lift = cup * u * u * w
        if part == LEAF:
            lift -= vein * (1 - abs(u)) * math.sin(math.pi * v)  # 중앙 주맥 골
            lift += vein * 0.55 * math.sin(v * 17 - abs(u) * 5.5) * (1 - u * u) * math.sin(math.pi * v)
        else:
            lift += vein * math.cos(u * math.pi * 2.0) * (1 - u * u) * math.sin(math.pi * v)  # 세로 결
        half_t = 0.5 * thick * (1 - u * u) * math.sin(math.pi * v) ** 0.6 if 0 < v < 1 else 0.0
        return p + side * (u * w) + normal * (lift + sign * half_t)

    us = [-1 + 2 * i / nu for i in range(nu + 1)]
    vs = [j / nv for j in range(nv)]
    top = [[mesh.vert(point(u, v, 1)) for u in us] for v in vs]
    # 가장자리와 기저 정점은 위·아래 면이 공유해 닫힌 껍질이 된다.
    bottom = [[top[j][i] if j == 0 or i in (0, nu) else mesh.vert(point(u, v, -1)) for i, u in enumerate(us)]
              for j, v in enumerate(vs)]
    tip = mesh.vert(point(0.0, 1.0, 0))

    def corner(index, u, v):
        return index, ((part, phase, 1.0 - v, 1.0), (u * 0.5 + 0.5, v), (v, angle_v), uv3)

    for grid, flip in ((top, False), (bottom, True)):
        for j in range(nv - 1):
            for i in range(nu):
                quad = [corner(grid[j][i], us[i], vs[j]), corner(grid[j][i + 1], us[i + 1], vs[j]),
                        corner(grid[j + 1][i + 1], us[i + 1], vs[j + 1]), corner(grid[j + 1][i], us[i], vs[j + 1])]
                # 대각선을 명시해 가져온 뒤에도 삼각 분할이 고정되게 한다.
                # 좌우 대칭 대각선: 가장자리+기저 정점만으로 된 삼각형(위·아래 면 중복)이 생기지 않는다.
                a, b, c, e = quad
                for tri in ((a, b, c), (a, c, e)) if i < nu // 2 else ((a, b, e), (b, c, e)):
                    mesh.face(tri[::-1] if flip else tri)
        for i in range(nu):
            tri = (corner(grid[-1][i], us[i], vs[-1]), corner(grid[-1][i + 1], us[i + 1], vs[-1]), corner(tip, 0.0, 1.0))
            mesh.face(tri[::-1] if flip else tri)


def add_core(mesh, segments, rings, radius, height, y0):
    """납작한 돔 모양 발광 꽃심(바닥 포함 닫힌 메시)."""
    def data(p):
        return ((CORE, 0.0, 1.0, 1.0), (p.x / radius * 0.5 + 0.5, p.z / radius * 0.5 + 0.5),
                (0.0, 0.5), (0.5, 0.5))

    def add(p):
        return mesh.vert(p), data(p)

    loops = []
    for k in range(rings):
        a = k / rings * math.pi / 2
        loops.append([add(Vector((math.cos(t) * radius * math.cos(a), y0 + height * math.sin(a), math.sin(t) * radius * math.cos(a))))
                      for t in (math.tau * i / segments for i in range(segments))])
    apex = add(Vector((0, y0 + height, 0)))
    bottom = add(Vector((0, y0 - height * 0.5, 0)))
    for i in range(segments):
        j = (i + 1) % segments
        for k in range(rings - 1):
            a, b, c, d = loops[k][i], loops[k][j], loops[k + 1][j], loops[k + 1][i]
            mesh.face((c, b, a))
            mesh.face((d, c, a))
        mesh.face((apex, loops[-1][j], loops[-1][i]))
        mesh.face((bottom, loops[0][i], loops[0][j]))


def add_stamen(mesh, theta, base, elev, length, phase):
    """삼각 단면 수술대 + 팔면체 꽃밥."""
    d = Vector((math.cos(theta), 0.0, math.sin(theta)))
    axis = d * math.cos(elev) + UP * math.sin(elev)
    side = Vector((-math.sin(theta), 0.0, math.cos(theta)))
    other = axis.cross(side)
    end = base + axis * length
    angle_v, uv3 = encode_dir(theta)

    def corner(index, u, w):
        return index, ((CORE, phase, 1.0, 1.0), (u, w), (0.35 * w, angle_v), uv3)

    rings = []
    for center, r in ((base, 0.007), (end, 0.0045)):
        rings.append([mesh.vert(center + (side * math.cos(t) + other * math.sin(t)) * r) for t in (0.0, math.tau / 3, 2 * math.tau / 3)])
    for i in range(3):
        j = (i + 1) % 3
        a, b = corner(rings[0][i], i / 3, 0), corner(rings[0][j], (i + 1) / 3, 0)
        c, d_ = corner(rings[1][j], (i + 1) / 3, 1), corner(rings[1][i], i / 3, 1)
        mesh.face((a, b, c), False)
        mesh.face((a, c, d_), False)
    r = 0.019
    px, nx, py, ny, pz, nz = [mesh.vert(end + v * r) for v in (side, -side, axis * 1.35, -axis * 1.35, other, -other)]
    for a, b, c in ((px, py, pz), (pz, py, nx), (nx, py, nz), (nz, py, px),
                    (pz, ny, px), (nx, ny, pz), (nz, ny, nx), (px, ny, nz)):
        mesh.face((corner(a, 0, 1), corner(c, 1, 1), corner(b, 0.5, 1)), False)


def build(detail):
    mesh = Mesh()
    rng = random.Random(SEED)  # 두 LOD가 같은 순서로 난수를 써 배치가 일치한다.
    nu, nv = (4, 7) if detail else (2, 4)
    phases = [(i * 0.618034 + 0.07) % 1.0 for i in range(18)]
    part_index = 0

    def blades(part, count, offset, base_r, base_y, length, width, elev0, elev1, thick, cup, vein):
        nonlocal part_index
        for i in range(count):
            theta = offset + math.tau * i / count + rng.uniform(-0.06, 0.06)
            add_blade(mesh, part, theta, base_r, base_y + rng.uniform(-0.006, 0.006), length * rng.uniform(0.95, 1.04),
                      width, math.radians(elev0), math.radians(elev1 + rng.uniform(-4, 4)), thick, cup,
                      phases[part_index], nu, nv, vein)
            part_index += 1

    # 잎받침 5장, 외곽 꽃잎 7장, 내측 꽃잎 6장(황금각만큼 어긋남)
    blades(LEAF, 5, math.radians(54), 0.05, -0.15, 0.62, 0.185, 4, -14, 0.022, 0.20, 0.014)
    blades(PETAL, 7, math.radians(90), 0.06, -0.09, 0.47, 0.145, 6, 46, 0.040, 0.42, 0.007)
    blades(PETAL, 6, math.radians(90) + GOLDEN, 0.055, -0.065, 0.34, 0.100, 34, 68, 0.034, 0.46, 0.006)

    if detail:
        add_core(mesh, 14, 4, 0.115, 0.095, -0.035)
        for i in range(16):
            theta = i * GOLDEN
            ring = 0.035 + 0.05 * ((i % 4) / 3.0)
            base = Vector((math.cos(theta) * ring, 0.015, math.sin(theta) * ring))
            add_stamen(mesh, theta, base, math.radians(80 - 220 * ring), rng.uniform(0.12, 0.17), phases[i % 18])
    else:
        add_core(mesh, 8, 2, 0.125, 0.15, -0.035)  # 수술대 대신 살짝 높은 꽃심
    return mesh


def to_object(mesh, name, center, scale):
    xform = Matrix.Rotation(math.radians(90), 4, "X") @ Matrix.Scale(scale, 4) @ Matrix.Translation(-center)
    data = bpy.data.meshes.new(name)
    data.from_pydata([xform @ v for v in mesh.verts], [], [f[0] for f in mesh.faces])
    data.update()
    uvs = [data.uv_layers.new(name=n) for n in ("UVMap", "UV2", "UV3")]
    color = data.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    for poly, (_, corners, smooth) in zip(data.polygons, mesh.faces):
        poly.use_smooth = smooth
        for li, (col, uv0, uv2, uv3) in zip(poly.loop_indices, corners):
            color.data[li].color = col
            for layer, value in zip(uvs, (uv0, uv2, uv3)):
                data.uv_layers[layer.name].data[li].uv = value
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
    print(f"LIFE_EXPORT {path.name} tris={tris} max_r={max(v.co.length for v in obj.data.vertices):.3f}")


bpy.ops.wm.read_factory_settings(use_empty=True)
OUT.mkdir(parents=True, exist_ok=True)
detail_mesh, battle_mesh = build(True), build(False)
# 정렬·배율은 LOD0 기준 하나를 두 LOD에 똑같이 적용한다.
lo = Vector([min(v[i] for v in detail_mesh.verts) for i in range(3)])
hi = Vector([max(v[i] for v in detail_mesh.verts) for i in range(3)])
center = Vector((0.0, (lo.y + hi.y) * 0.5, 0.0))
scale = TARGET_RADIUS / max((v - center).length for v in detail_mesh.verts + battle_mesh.verts)
export(to_object(detail_mesh, "LifeDetail", center, scale))
export(to_object(battle_mesh, "LifeBattle", center, scale))
