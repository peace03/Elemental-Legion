"""대지 원소 본체: 우주에 뜬 층리 대지섬을 LOD0/LOD1 FBX로 만든다(Phase 2, 계획서 3.3절).

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_earth_island.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/Earth)>

형태: 깨진 외곽 절벽의 윗면 + 그 위 계단식 바위 단구(메사 2단 + 작은 바위 턱 1개) + 계단식 층리 단면 3단
+ 불규칙 역원뿔 뿌리 + 매달린 부유 자갈 3개 + 가장자리 둘레에 뜬 흙·자갈 덩어리 4개.
Phase 2 폴리시: 62.5° 전장 시점에서 윗면이 매끈한 원판(쿠키)으로 보여 단구 절벽과 V자로 깨진 외곽을 더했다.
단구 절벽은 아래로 조금 벌어져(애추) 위에서도 보이고, 층 사이 턱은 안쪽으로 크게 물러나 층리 단차가 위에서 읽힌다.
윗면 가장자리·층 경계·단구 테두리는 정점을 나눠 각진 단을 남기고, 한 단 안은 부드럽게 둔다.

정점 자료(element_mesh_kit 규약, Unity 좌표)
- Col R: 0.20 윗면·단구 윗면 / 0.50 층리면·뿌리·단구 절벽 / 0.85 부유 자갈·덩어리. G: 조각 위상.
  B: 층리 색 램프 열쇠(뿌리 끝 0 → 윗면 1). 바깥 층리면은 높이 그대로, 단구 절벽은 적갈 이암(.63) → 현무암(.48)으로 둔다. A 1.
- UV0: 윗면은 xz 평면 투영, 측면은 원통 투영(1.8/m). 자갈은 xy 투영.
- UV2 = 자갈 피벗 (x, y)×0.5+0.5, UV3 = (피벗 z×0.5+0.5, 부유 진폭 0.6~1.0). 섬 본체는 (0.5, 0.5)/(0.5, 0).
  ElementBody.shader의 대지 자갈 회전(uv3.y > 0.01)과 같은 계약이다.
- 최대 반경 ≤ 0.62m. LOD1 ≤ 650 tris, LOD0 ≤ 2,500 tris.
"""
import math
import random
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import element_mesh_kit as kit  # noqa: E402
from mathutils import Vector, noise  # noqa: E402

SEED = 5150
TOP, BEDDING, PEBBLE = 0.20, 0.50, 0.85
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Earth")

# (둘레 분할, 윗면 고리 수, 층 하나의 세로 고리 수, 뿌리 고리 수, 자갈 icosphere 세분, 단구 둘레 비율, 단구 절벽 띠 수)
LODS = {"EarthBattle": (16, 2, 2, 3, 1, 0.75, 1), "EarthDetail": (30, 3, 4, 6, 2, 0.8, 2)}

TOP_Y, DOME = 0.15, 0.015
TIP_Y = -0.56
# 섬 윤곽(outline)의 최댓값이 이 반경이 되도록 RIM을 맞춘다(층 잡음 6% 포함 수평 0.62m 안).
RIM_MAX = 0.555
# 층: (윗선 y, 아랫선 y, 반경 비율) 위에서 아래로. 아래 층일수록 안쪽으로 크게 물러나 위에서 턱이 보인다.
STRATA = [(0.13, 0.035, 1.0), (0.02, -0.095, 0.90), (-0.11, -0.23, 0.79)]
# 단구: (중심 xz, 반경, 윗면 y, 밑동 y, 둘레 분할 배율, 윤곽 위상)
TERRACES = [((-0.05, 0.04), 0.30, 0.245, 0.135, 1.0, 0.7),
            ((-0.12, 0.09), 0.15, 0.345, 0.225, 0.85, 2.9),
            ((0.25, -0.13), 0.095, 0.235, 0.135, 0.7, 4.4)]
ROOT_TOP_Y = -0.245
rng = random.Random(SEED)
PHASES = [rng.uniform(0, 2 * math.pi) for _ in range(6)]
TIP_SHIFT = Vector((0.06, 0.0, -0.04))
# 매달린 자갈: (중심, 크기, 진폭, 위상)
PEBBLES = [(Vector((0.21, -0.36, 0.06)), 0.062, 0.85, 0.13),
           (Vector((-0.15, -0.44, -0.11)), 0.052, 1.0, 0.57),
           (Vector((0.05, -0.58, 0.09)), 0.044, 0.7, 0.81),
           ]
# 가장자리 둘레에 뜬 흙·자갈 덩어리: (방위각°, 높이 y, 크기, 진폭, 위상). 중심은 아래 rim_chunks가 절벽 바로 바깥에 둔다.
RIM_CHUNKS = [(25.0, -0.06, 0.048, 0.9, 0.29), (160.0, -0.10, 0.044, 0.75, 0.66),
              (250.0, -0.03, 0.040, 1.0, 0.43), (315.0, -0.13, 0.036, 0.65, 0.92)]


def outline(theta, phase=0.0):
    """둘레 각도별 반경 배율. 부드러운 굴곡 + |sin| 꼭짓점이 만드는 V자 깨짐(안쪽으로 파인 홈)."""
    return (1.0 + 0.07 * math.sin(3 * theta + PHASES[0] + phase) + 0.045 * math.sin(5 * theta + PHASES[1] + phase)
            + 0.025 * math.sin(9 * theta + PHASES[2])
            + 0.07 * (abs(math.sin(4 * theta + PHASES[3] + phase)) - 0.64)
            + 0.05 * (abs(math.sin(7 * theta + PHASES[4] + 1.7 * phase)) - 0.64))


RIM = RIM_MAX / max(outline(2 * math.pi * i / 3600) for i in range(3600))


def rim_chunks():
    """덩어리 중심: 그 높이 층의 절벽 반경 바깥으로 덩어리 1.6개만큼 띄우되 수평 0.53m 안."""
    out = []
    for deg, y, size, amplitude, phase in RIM_CHUNKS:
        theta = math.radians(deg)
        scale = next((sc for y0, y1, sc in STRATA if y1 <= y <= y0 + 0.02), STRATA[-1][2])
        r = min(RIM * scale * outline(theta) + size * 1.6, 0.53)
        out.append((Vector((math.cos(theta) * r, y, math.sin(theta) * r)), size, amplitude, phase))
    return out


def height01(y):
    return max(0.0, min(1.0, (y - TIP_Y) / (TOP_Y + DOME - TIP_Y)))


def ring(piece, segments, y, radius, part, jitter=0.0, phase=0.0):
    """y 높이의 둘레 고리. 측면 원통 UV와 층리 높이 B를 넣는다."""
    ids = []
    for k in range(segments + 1):
        theta = 2 * math.pi * k / segments
        rough = 1.0 + jitter * noise.noise(Vector((math.cos(theta) * 2.3, y * 9.0, math.sin(theta) * 2.3)))
        r = radius * outline(theta) * rough
        p = Vector((math.cos(theta) * r, y, math.sin(theta) * r))
        g = 0.5 + 0.5 * math.sin(theta * 3 + phase)
        ids.append(piece.add(p, (part, g, height01(y), 1.0), (theta / (2 * math.pi) * RIM * 2 * math.pi * 1.8, y * 1.8)))
    return ids


def band(piece, upper, lower):
    """위 고리 → 아래 고리 사이 측면(바깥 감김)."""
    for k in range(len(upper) - 1):
        piece.quad(upper[k], upper[k + 1], lower[k + 1], lower[k])


def terrace(piece, segments, center, radius, top_y, base_y, phase, wall_bands):
    """윗면이 평평한 바위 단구 하나. 둘레 절벽은 아래로 12% 벌어져(애추) 62.5° 위에서도 단면이 보인다."""
    cx, cz = center
    peak = piece.add(Vector((cx, top_y + 0.006, cz)), (TOP, 0.5, 1.0, 1.0), (cx * 1.8, cz * 1.8))
    rim = []
    walls = [[] for _ in range(wall_bands + 1)]
    for k in range(segments + 1):
        theta = 2 * math.pi * k / segments
        r = radius * outline(theta, phase)
        c, s_ = math.cos(theta), math.sin(theta)
        y = top_y + 0.008 * noise.noise(Vector((c * 3.0 + phase, 2.1, s_ * 3.0)))
        p = Vector((cx + c * r, y, cz + s_ * r))
        rim.append(piece.add(p, (TOP, 0.5 + 0.4 * noise.noise(p * 7.0), 1.0, 1.0), (p.x * 1.8, p.z * 1.8)))
        for j in range(wall_bands + 1):
            f = j / wall_bands
            wy = top_y - 0.004 + (base_y - top_y + 0.004) * f
            wr = r * (1.0 + 0.12 * f)
            q = Vector((cx + c * wr, wy, cz + s_ * wr))
            # 단구 절벽: 위 적갈 이암 → 밑동 현무암 그늘(층리 램프 열쇠)
            walls[j].append(piece.add(q, (BEDDING, 0.5 + 0.5 * math.sin(theta * 3 + phase), 0.63 - 0.15 * f, 1.0),
                                      (theta / (2 * math.pi) * radius * 2 * math.pi * 1.8, wy * 1.8)))
    for k in range(segments):
        piece.tri(peak, rim[k + 1], rim[k])
    for a, b in zip(walls, walls[1:]):
        band(piece, a, b)


def island(segments, top_rings, strata_rings, root_rings):
    piece = kit.Piece()
    # 윗면: 볼록한 원판. 가운데 한 점에서 가장자리 고리까지 부채꼴로 잇는다.
    center = piece.add(Vector((0, TOP_Y + DOME, 0)), (TOP, 0.5, 1.0, 1.0), (0, 0))
    previous = None
    for i in range(1, top_rings + 1):
        f = i / top_rings
        ids = []
        for k in range(segments + 1):
            theta = 2 * math.pi * k / segments
            r = RIM * outline(theta) * f
            y = TOP_Y + DOME * (1 - f * f) + 0.012 * noise.noise(Vector((math.cos(theta) * r * 6, 1.7, math.sin(theta) * r * 6)))
            p = Vector((math.cos(theta) * r, y, math.sin(theta) * r))
            ids.append(piece.add(p, (TOP, 0.5 + 0.4 * noise.noise(p * 7.0), height01(y), 1.0), (p.x * 1.8, p.z * 1.8)))
        if previous is None:
            for k in range(segments):
                piece.tri(center, ids[k + 1], ids[k])
        else:
            for k in range(segments):
                piece.quad(previous[k], previous[k + 1], ids[k + 1], ids[k])
        previous = ids

    # 층리 단면: 층마다 정점을 따로 둬 경계가 각진 단이 된다. 위 층 아래 테두리와 다음 층 사이에 좁은 턱을 만든다.
    upper_edge = ring(piece, segments, TOP_Y - 0.004, RIM * 1.0, BEDDING, 0.0, 0.0)
    for index, (y0, y1, scale) in enumerate(STRATA):
        rows = [ring(piece, segments, y0 + (y1 - y0) * j / (strata_rings - 1), RIM * scale * (1.0 - 0.025 * j / (strata_rings - 1)),
                     BEDDING, 0.06, index * 1.9) for j in range(strata_rings)]
        band(piece, upper_edge, rows[0])
        for a, b in zip(rows, rows[1:]):
            band(piece, a, b)
        upper_edge = rows[-1]

    # 뿌리: 불규칙한 역원뿔. 끝을 한쪽으로 밀어 비대칭으로 둔다.
    previous = upper_edge
    root_top = RIM * STRATA[-1][2] * 0.97
    for i in range(1, root_rings + 1):
        f = i / (root_rings + 1)
        y = ROOT_TOP_Y + (TIP_Y - ROOT_TOP_Y) * f
        ids = []
        for k in range(segments + 1):
            theta = 2 * math.pi * k / segments
            lump = 1.0 + 0.18 * noise.noise(Vector((math.cos(theta) * 3.1, y * 6.0, math.sin(theta) * 3.1)))
            r = root_top * (1 - f) ** 1.15 * outline(theta) * lump
            p = Vector((math.cos(theta) * r, y, math.sin(theta) * r)) + TIP_SHIFT * f
            ids.append(piece.add(p, (BEDDING, 0.5 + 0.5 * math.sin(theta * 2 + 1.3), height01(y), 1.0),
                                 (theta / (2 * math.pi) * RIM * 2 * math.pi * 1.8, y * 1.8)))
        band(piece, previous, ids)
        previous = ids
    tip = piece.add(Vector((0, TIP_Y, 0)) + TIP_SHIFT, (BEDDING, 0.5, 0.0, 1.0), (0, TIP_Y * 1.8))
    for k in range(segments):
        piece.tri(previous[k], previous[k + 1], tip)
    return piece


def pebble(center, size, amplitude, phase, subdiv):
    piece = kit.Piece()
    dirs, tris = kit.ico(subdiv)
    pivot = center
    uv2 = (pivot.x * 0.5 + 0.5, pivot.y * 0.5 + 0.5)
    uv3 = (pivot.z * 0.5 + 0.5, amplitude)
    seed = Vector((phase * 11, 3.0, 5.0))
    squash = Vector((1.15, 0.8, 1.0))
    for d in dirs:
        w = 1.0 + 0.28 * noise.noise(d * 2.1 + seed)
        p = center + Vector((d.x * squash.x, d.y * squash.y, d.z * squash.z)) * size * w
        piece.add(p, (PEBBLE, phase, height01(p.y), 1.0), (p.x * 1.8, p.y * 1.8), uv2, uv3)
    for t in tris:
        piece.tri(*t)
    return piece


def build(lod):
    segments, top_rings, strata_rings, root_rings, sub, terrace_ratio, wall_bands = LODS[lod]
    body = island(segments, top_rings, strata_rings, root_rings)
    for (center, radius, top_y, base_y, ratio, phase) in TERRACES:
        terrace(body, max(6, round(segments * terrace_ratio * ratio)), center, radius, top_y, base_y, phase, wall_bands)
    pieces = [body]
    pieces += [pebble(c, s, a, ph, sub) for c, s, a, ph in PEBBLES + rim_chunks()]
    return pieces


kit.reset()
for name in LODS:
    kit.export(build(name), name, OUT, "EARTH")
