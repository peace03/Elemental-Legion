"""자기장 원소 본체(A안): 크롬 금속 구 코어 + 3D 쌍극자 자력선 관 8개를 LOD0/LOD1 FBX로 만든다
(Phase 2, 계획서 3.9절·5.5절 결정 4. Phase 2 폴리시: 관 수·두께·높이를 키워 소유 링을 채운다).

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_magnet_field.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/Magnetism)>

물리 근거: 쌍극자 장선 r = L·cos²λ(λ 자기 위도, 자기축 = 물체 y). 장선마다 방위 φ와 L이 다르고,
코어 표면(반지름 CORE_RADIUS 바로 안)에서 시작해 반대 극으로 들어간다. 코어 좌우(φ ≈ 0°, 180°)에 4겹씩 8개가
겹친 사과 모양 고리를 이룬다. 겹마다 방위를 앞뒤로 엇갈려(±12~22°) 관이 서로 앞뒤로 교차하며 깊이가 읽힌다.
실제 장선은 높이가 0.385L로 납작해 전장 줌에서 가는 고리로만 읽히므로 높이를 VERTICAL배로 과장한다(표현값).

정점 자료(element_mesh_kit 규약, Unity 좌표)
- Col R: 0.20 코어 / 0.85 자력선 관. G: 관별 위상(i/8). B: 장선 L 단계(0 가장 안쪽 → 1 가장 바깥). A 1.
- 관 UV0.x = 장선 위치 τ: asinh(tanλ)를 0(N, 위) → 1(S, 아래)로 정규화했다. 일정 속도로 흐르는 펄스가
  극 근처에서 느려지는 쌍극자 흐름이 된다(ElementCosmicRiftField.hlsl의 MagnetismAsinh 흐름을 정점에 구웠다).
- 코어 UV0는 구면 좌표.
- LOD1 ≤ 650 tris, LOD0 ≤ 2,400 tris. 최대 수평 반경 ≤ 0.62m.
- 관 단면은 LOD1 사각·LOD0 육각(해석 법선이라 둥글게 보인다).
"""
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import element_mesh_kit as kit  # noqa: E402
from mathutils import Vector  # noqa: E402

CORE, TUBE = 0.20, 0.85
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Magnetism")
# (코어 세분, 바깥 고리 분할(안쪽 겹일수록 1씩 줄인다), 관 단면 변 수)
LODS = {"MagnetismBattle": (2, 10, 4), "MagnetismDetail": (3, 22, 6)}
CORE_RADIUS = 0.20
# 한쪽 4겹: (L, 방위 엇갈림°). 바깥 L + 관 반경이 수평 상한 0.62m 안에 든다.
SHELLS = ((0.57, 15.0), (0.49, -20.0), (0.41, 22.0), (0.335, -12.0))
LINES = 2 * len(SHELLS)
VERTICAL = 1.35
TUBE_RADIUS = 0.042


def core(subdiv):
    piece = kit.Piece()
    dirs, tris = kit.ico(subdiv)
    for d in dirs:
        uv = (math.atan2(d.z, d.x) / (2 * math.pi) + 0.5, math.asin(max(-1.0, min(1.0, d.y))) / math.pi + 0.5)
        piece.add(d * CORE_RADIUS, (CORE, 0.5, 0.0, 1.0), uv, normal=d)
    for t in tris:
        piece.tri(*t)
    return piece


def field_line(piece, index, segments, sides):
    side, shell = divmod(index, len(SHELLS))
    big_l, offset = SHELLS[shell]
    # 오른쪽(φ 0) 고리와 왼쪽(φ 180°) 고리는 엇갈림을 거울로 둔다.
    phi = math.pi * side + math.radians(offset if side == 0 else -offset)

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
    kit.tube(piece, lambda t: point(lam(t)), lambda t: TUBE_RADIUS * (0.6 + 0.4 * math.sin(math.pi * t)), segments, sides,
             lambda t, k: (TUBE, index / LINES, 1.0 - shell / (len(SHELLS) - 1), 1.0), uv_x=tau)


def build(lod):
    sub, segments, sides = LODS[lod]
    tubes = kit.Piece()
    for i in range(LINES):
        # 안쪽 겹은 짧아 분할을 줄인다(LOD1 1씩, LOD0 2씩).
        field_line(tubes, i, segments - (i % len(SHELLS)) * (1 if segments < 12 else 2), sides)
    return [core(sub), tubes]


kit.reset()
for name in LODS:
    kit.export(build(name), name, OUT, "MAGNET")
