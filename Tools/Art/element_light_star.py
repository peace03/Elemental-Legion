"""빛 원소 본체: 작은 3D 항성(광구 + 홍염 아치 3개 + 6갈래 회절 스파이크 판)을 LOD0/LOD1 FBX로 만든다
(Phase 2, 계획서 3.6절).

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_light_star.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/Light)>

면 순서: 광구 → 홍염 → 스파이크. 셰이더는 광구 뒤로 지나는 홍염·스파이크를 광구 구와의 교차로 가린다.

정점 자료(element_mesh_kit 규약, Unity 좌표)
- Col R: 0.20 광구 / 0.85 홍염 아치 관 / 0.95 회절 스파이크 판·코로나 판. G: 아치·스파이크별 위상. B: 0 스파이크 / 1 코로나. A 1.
- 광구 UV0: 구면 좌표. 홍염 UV0: (관 위치 0→1, 둘레). 스파이크 UV0: (중심 0 → 끝 1, 폭 0→1). 코로나 판 UV0: 판 좌표(0~1).
- 스파이크 판은 물체 xy 평면(z = 0)에 놓인 2D 좌표다. 셰이더가 물체 회전과 무관하게 화면 평면으로 펼친다(빌보드).
- LOD1 ≤ 650 tris(광구 320), LOD0 ≤ 2,200 tris(광구 1,280).
"""
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import element_mesh_kit as kit  # noqa: E402
from mathutils import Quaternion, Vector  # noqa: E402

PHOTOSPHERE, PROMINENCE, SPIKE = 0.20, 0.85, 0.95
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Light")
# (광구 세분, 아치 분할, 아치 단면 변 수, 스파이크 한쪽 분할)
LODS = {"LightBattle": (3, 10, 4, 2), "LightDetail": (4, 20, 6, 4)}
RADIUS = 0.28
SPIKE_LENGTH = 0.60
SPIKE_WIDTH = 0.022
CORONA_HALF = 0.52
# 홍염 아치: (발 중심 방향, 두 발 사이 각, 아치 높이, 위상)
ARCHES = [(Vector((0.55, 0.75, -0.35)), 0.62, 0.15, 0.17),
          (Vector((-0.80, 0.25, 0.45)), 0.52, 0.12, 0.53),
          (Vector((0.10, -0.55, -0.85)), 0.70, 0.13, 0.86)]


def photosphere(subdiv):
    piece = kit.Piece()
    dirs, tris = kit.ico(subdiv)
    for d in dirs:
        uv = (math.atan2(d.z, d.x) / (2 * math.pi) + 0.5, math.asin(max(-1.0, min(1.0, d.y))) / math.pi + 0.5)
        piece.add(d * RADIUS, (PHOTOSPHERE, 0.5, 0.0, 1.0), uv, normal=d)
    for t in tris:
        piece.tri(*t)
    return piece


def arch(piece, center, spread, height, phase, segments, sides):
    """두 발이 광구에 박힌 자기 고리 모양의 홍염. 발 사이는 대원 호, 높이는 sin 곡선."""
    c = center.normalized()
    axis = c.cross(Vector((0, 1, 0)) if abs(c.y) < 0.9 else Vector((1, 0, 0))).normalized()
    a = Quaternion(axis, spread * 0.5) @ c
    b = Quaternion(axis, -spread * 0.5) @ c

    def path(t):
        d = (a * math.sin((1 - t) * spread) + b * math.sin(t * spread)) / math.sin(spread)
        # 발은 광구 안쪽에서 시작해 이음새가 보이지 않는다.
        return d.normalized() * (RADIUS - 0.012 + height * math.sin(math.pi * t))

    kit.tube(piece, path, lambda t: 0.012 + 0.010 * math.sin(math.pi * t), segments, sides,
             lambda t, k: (PROMINENCE, phase, 0.0, 1.0))


def spikes(piece, half_segments):
    """60°씩 엇갈린 얇은 판 3장 = 6갈래. 끝으로 갈수록 가늘어진다."""
    for i in range(3):
        angle = math.radians(90 + 60 * i)
        direction = Vector((math.cos(angle), math.sin(angle), 0.0))
        side = Vector((-direction.y, direction.x, 0.0))
        rows = []
        for j in range(-half_segments, half_segments + 1):
            s = j / half_segments
            w = SPIKE_WIDTH * (1.0 - 0.75 * abs(s))
            center = direction * (s * SPIKE_LENGTH)
            rows.append([piece.add(center - side * w, (SPIKE, i / 3, 0.0, 1.0), (abs(s), 0.0), normal=(0, 0, -1)),
                         piece.add(center + side * w, (SPIKE, i / 3, 0.0, 1.0), (abs(s), 1.0), normal=(0, 0, -1))])
        for r0, r1 in zip(rows, rows[1:]):
            # 판은 카메라(-z)를 향한다. 셰이더가 양면으로 그린다.
            piece.quad(r0[0], r0[1], r1[1], r1[0])


def corona(piece):
    """광구 뒤로 번지는 코로나를 그릴 정사각 판(스파이크와 같이 화면 평면으로 펼친다)."""
    half = CORONA_HALF
    ids = [piece.add(Vector((x * half, y * half, 0.0)), (SPIKE, 0.0, 1.0, 1.0), (x * .5 + .5, y * .5 + .5), normal=(0, 0, -1))
           for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    piece.quad(ids[0], ids[3], ids[2], ids[1])


def build(lod):
    sub, segments, sides, half = LODS[lod]
    pieces = [photosphere(sub)]
    prominence = kit.Piece()
    for center, spread, height, phase in ARCHES:
        arch(prominence, center, spread, height, phase, segments, sides)
    pieces.append(prominence)
    plate = kit.Piece()
    spikes(plate, half)
    corona(plate)
    pieces.append(plate)
    return pieces


kit.reset()
for name in LODS:
    kit.export(build(name), name, OUT, "LIGHT")
