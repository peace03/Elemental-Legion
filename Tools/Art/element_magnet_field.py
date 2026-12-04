"""자기장 원소 본체(A안): 크롬 금속 구 코어 + 360° 3D 쌍극자 자력선 케이지를 LOD0/LOD1 FBX로 만든다
(Phase 2 계획서 3.9절·5.5절 결정 4, Phase 3 rev3 9.9절: 2D 나비 날개 → 360° 케이지).

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_magnet_field.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/Magnetism)>

물리 근거: 쌍극자 장선 r = L·cos²λ(λ 자기 위도, 자기축 = 물체 y). 장선마다 방위 φ와 L이 다르고,
코어 표면(반지름 CORE_RADIUS 바로 안)에서 시작해 반대 극으로 들어간다.
rev3: 예전 8개 관은 좌우(φ ≈ 0°, 180° ± 22°) 한 평면에만 있어 옆·이동 중에 종이처럼 납작해졌다. 이제 바깥 쉘
6줄(L .56, φ 0°·60°·…·300°)과 안쪽 쉘 6줄(L .39, φ 30°·90°·…·330°, 위상 30° 엇갈림)이 방위 360°를 고르게 둘러싸
어느 방향에서 봐도 사과 모양 돔(토러스) 볼륨이 남는다. 관은 가늘게(.025m) 해 관 사이로 크롬 코어와 N/S 극관이 보인다.
실제 장선은 높이가 0.385L로 납작해 전장 줌에서 가는 고리로만 읽히므로 높이를 VERTICAL배로 과장한다(표현값).

정점 자료(element_mesh_kit 규약, Unity 좌표)
- Col R: 0.20 코어 / 0.85 자력선 관. G: 관별 위상(i/12). B: 쉘(0 안쪽, 1 바깥). A 1.
- 관 UV0.x = 장선 위치 τ: asinh(tanλ)를 0(N, 위) → 1(S, 아래)로 정규화했다. 일정 속도로 흐르는 펄스가
  극 근처에서 느려지는 쌍극자 흐름이 된다. 관 UV3.y = 그 지점의 관 반경(m): 셰이더가 화면 최소 굵기를 지킬 때 쓴다.
- 코어 UV0는 구면 좌표.
- LOD1 ≤ 680 tris, LOD0 ≤ 2,400 tris. 최대 수평 반경 ≤ 0.62m.
- 관 단면은 LOD1 삼각·LOD0 육각(해석 법선이라 둥글게 보인다).
"""
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import element_mesh_kit as kit  # noqa: E402
from mathutils import Vector  # noqa: E402

CORE, TUBE = 0.20, 0.85
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Magnetism")
# (코어 세분, 바깥 쉘 관 분할, 안쪽 쉘 관 분할, 관 단면 변 수)
LODS = {"MagnetismBattle": (2, 9, 7, 3), "MagnetismDetail": (3, 16, 12, 6)}
CORE_RADIUS = 0.20
# 쉘: (L, 첫 방위°, 줄 수). 바깥 L + 관 반경이 수평 상한 0.62m 안에 든다. 안쪽 쉘은 30° 엇갈려 바깥 관 사이를 채운다.
SHELLS = ((0.56, 0.0, 6), (0.39, 30.0, 6))
LINES = sum(count for _, _, count in SHELLS)
VERTICAL = 1.35
TUBE_RADIUS = 0.025


def core(subdiv):
    piece = kit.Piece()
    dirs, tris = kit.ico(subdiv)
    for d in dirs:
        uv = (math.atan2(d.z, d.x) / (2 * math.pi) + 0.5, math.asin(max(-1.0, min(1.0, d.y))) / math.pi + 0.5)
        piece.add(d * CORE_RADIUS, (CORE, 0.5, 0.0, 1.0), uv, normal=d)
    for t in tris:
        piece.tri(*t)
    return piece


def field_line(piece, index, shell, phi, segments, sides):
    big_l = SHELLS[shell][0]

    def point(la):
        r = big_l * math.cos(la) ** 2
        return Vector((r * math.cos(la) * math.cos(phi), VERTICAL * r * math.sin(la), r * math.cos(la) * math.sin(phi)))

    # 과장한 장선이 코어 표면보다 조금 안(CORE_RADIUS - .015)에서 시작하는 위도를 이분법으로 찾는다. 이음새가 보이지 않는다.
    lo, hi = 0.0, math.pi / 2 - 1e-3
    for _ in range(40):
        mid = (lo + hi) / 2
        lo, hi = (mid, hi) if point(mid).length > CORE_RADIUS - 0.015 else (lo, mid)
    start = lo
    s0 = math.asinh(math.tan(start))

    def lam(t):
        return start * (1 - 2 * t)

    def tau(t):
        return (s0 - math.asinh(math.tan(lam(t)))) / (2 * s0)

    # 관은 적도(가운데)에서 가장 굵고 극으로 들어가며 가늘어진다.
    def radius(t):
        return TUBE_RADIUS * (0.6 + 0.4 * math.sin(math.pi * t))

    first = len(piece.verts)
    rings = kit.tube(piece, lambda t: point(lam(t)), radius, segments, sides,
                     lambda t, k: (TUBE, index / LINES, float(shell == 0), 1.0), uv_x=tau)
    # UV3.y에 관 반경을 넣는다(셰이더의 화면 최소 굵기 보정용).
    for j, ring in enumerate(rings):
        for v in ring:
            p, color, uv, uv2, _uv3, n = piece.verts[v]
            piece.verts[v] = (p, color, uv, uv2, (0.5, radius(j / segments)), n)
    assert len(piece.verts) - first == (segments + 1) * (sides + 1)


def build(lod):
    sub, outer_segments, inner_segments, sides = LODS[lod]
    tubes = kit.Piece()
    index = 0
    for shell, (_big_l, first, count) in enumerate(SHELLS):
        for k in range(count):
            phi = math.radians(first + 360.0 * k / count)
            field_line(tubes, index, shell, phi, outer_segments if shell == 0 else inner_segments, sides)
            index += 1
    return [core(sub), tubes]


kit.reset()
for name in LODS:
    kit.export(build(name), name, OUT, "MAGNET")
