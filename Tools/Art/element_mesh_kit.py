"""Phase 2 원소 메시(흙·물·빛·암흑물질·중력·자기장)가 함께 쓰는 Blender FBX 출력 도구.

각 element_*.py가 sys.path에 이 폴더를 넣고 import한다. Blender 밖에서는 쓰지 않는다.

좌표 규약
- 스크립트는 점·법선·피벗을 모두 **Unity 물체 좌표**(y 위, z 앞)로 만든다.
- ModelImporter.bakeAxisConversion = 1이면 Unity = 제작 좌표 (x, y, -z)이므로 출력할 때 z를 뒤집는다.
  거울 변환이라 삼각형 감김도 뒤집어 법선이 바깥을 향하게 유지한다(붕괴·대지 FBX와 같은 결과).
- 삼각형은 Unity 좌표에서 (b - a) × (c - a)가 바깥(보이는 쪽)을 향하도록 넘긴다.

정점 자료(Piece.add의 인자)
- color: Col(LINEAR) (R 부위, G 조각 위상, B 마스크, A 1)
- uv: TEXCOORD0, uv2: TEXCOORD1, uv3: TEXCOORD2
- normal: 해석적 법선(있으면 사용자 지정 법선으로 넣는다. 이음매·저다각에서도 둥글게 보인다)
면 순서는 FBX에 그대로 남는다. 그리기 순서가 중요한 메시는 .meta의 meshOptimizationFlags를 0으로 둔다.
"""
import math

import bmesh
import bpy
from mathutils import Matrix, Vector

TO_BLENDER = Matrix.Rotation(math.radians(90), 4, "X")


def ico(subdiv):
    """단위 icosphere의 (방향 목록, 삼각형 목록). 삼각형은 바깥 감김이다.
    Blender 세분 단계는 1이 정이십면체(20 tris)이고 한 단계마다 4배(2 → 80, 3 → 320, 4 → 1,280)다."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    bm.verts.ensure_lookup_table()
    pts = [v.co.copy() for v in bm.verts]
    tris = [[v.index for v in f.verts] for f in bm.faces]
    bm.free()
    # bmesh 좌표(오른손)의 바깥 감김을 Unity 좌표 규약의 바깥 감김으로 맞춘다.
    return pts, [orient(t, pts) for t in tris]


def orient(tri, pts, center=Vector((0, 0, 0))):
    """삼각형이 center에서 바깥을 향하도록 감김을 고친다(볼록에 가까운 닫힌 면 전용)."""
    a, b, c = (pts[i] for i in tri)
    n = (b - a).cross(c - a)
    return list(tri) if n.dot((a + b + c) / 3 - center) >= 0 else [tri[0], tri[2], tri[1]]


def frame(tangent):
    """관 단면용 직교 기저(접선에 수직인 두 축)."""
    helper = Vector((0, 1, 0)) if abs(tangent.y) < 0.95 else Vector((1, 0, 0))
    side = tangent.cross(helper).normalized()
    return side, tangent.cross(side).normalized()


class Piece:
    """한 부품의 정점·삼각형. Mesh.add_piece로 합친다."""

    def __init__(self):
        self.verts = []
        self.tris = []

    def add(self, p, color, uv=(0.0, 0.0), uv2=(0.5, 0.5), uv3=(0.5, 0.0), normal=None):
        self.verts.append((Vector(p), tuple(color), tuple(uv), tuple(uv2), tuple(uv3),
                           None if normal is None else Vector(normal).normalized()))
        return len(self.verts) - 1

    def tri(self, a, b, c):
        self.tris.append((a, b, c))

    def quad(self, a, b, c, d):
        """a-b-c-d 반시계(바깥에서 볼 때) 사각형."""
        self.tris.append((a, b, c))
        self.tris.append((a, c, d))

    @property
    def triangle_count(self):
        return len(self.tris)


def tube(piece, path, radius, segments, sides, color_fn, uv_x=None, closed_ends=False):
    """path(t)를 따라가는 관. radius(t), color_fn(t, k) → Col, uv.x = uv_x(t)(기본 t), uv.y = 둘레 비율.
    해석적 법선은 단면 중심에서 바깥이다."""
    rings = []
    for j in range(segments + 1):
        t = j / segments
        c = path(t)
        tangent = (path(min(1.0, t + 1e-3)) - path(max(0.0, t - 1e-3))).normalized()
        side, other = frame(tangent)
        ring = []
        for k in range(sides + 1):
            a = 2 * math.pi * k / sides
            n = side * math.cos(a) + other * math.sin(a)
            ring.append(piece.add(c + n * radius(t), color_fn(t, k / sides),
                                  ((uv_x or (lambda s: s))(t), k / sides), normal=n))
        rings.append(ring)
    for j in range(segments):
        for k in range(sides):
            a, b = rings[j][k], rings[j][k + 1]
            c, d = rings[j + 1][k + 1], rings[j + 1][k]
            # (side, other, 접선)은 오른손 기저라 둘레 방향 × 진행 방향이 바깥 법선이 된다.
            piece.quad(a, b, c, d)
    return rings


def export(pieces, name, out_dir, tag):
    """Unity 좌표의 부품들을 한 메시로 합쳐 FBX로 쓴다. 삼각형 수와 최대 반경을 출력한다."""
    verts, faces, corners, normals = [], [], [], []
    for piece in pieces:
        base = len(verts)
        for p, *_rest in piece.verts:
            verts.append(TO_BLENDER @ Vector((p.x, p.y, -p.z)))
        for a, b, c in piece.tris:
            # z 거울로 바뀐 감김을 되돌린다.
            faces.append([base + a, base + c, base + b])
            corners.append([piece.verts[i] for i in (a, c, b)])
        for v in piece.verts:
            n = v[5]
            normals.append(None if n is None else TO_BLENDER @ Vector((n.x, n.y, -n.z)))
    data = bpy.data.meshes.new(name)
    data.from_pydata([tuple(v) for v in verts], [], faces)
    data.update()
    layers = ("UVMap", "UV2", "UV3")
    for layer in layers:
        data.uv_layers.new(name=layer)
    color = data.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    for poly, fc in zip(data.polygons, corners):
        poly.use_smooth = True
        for li, (_p, col, uv, uv2, uv3, _n) in zip(poly.loop_indices, fc):
            color.data[li].color = col
            for layer, value in zip(layers, (uv, uv2, uv3)):
                data.uv_layers[layer].data[li].uv = value
    if all(n is not None for n in normals):
        data.normals_split_custom_set_from_vertices([tuple(n) for n in normals])
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    out_dir.mkdir(parents=True, exist_ok=True)
    path = out_dir / f"{name}.fbx"
    bpy.ops.export_scene.fbx(
        filepath=str(path), use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, use_mesh_modifiers=True,
        mesh_smooth_type="FACE", colors_type="LINEAR", add_leaf_bones=False, bake_anim=False, use_tspace=False,
    )
    tris = sum(len(p.vertices) - 2 for p in data.polygons)
    max_r = max(v.length for v in verts)
    max_h = max(math.hypot(v.x, v.y) for v in verts)  # 제작 좌표 xy = Unity xz
    print(f"{tag}_EXPORT {path.name} tris={tris} max_r={max_r:.3f} max_horizontal={max_h:.3f}")
    bpy.data.objects.remove(obj)
    return tris


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
