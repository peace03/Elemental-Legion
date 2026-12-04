"""대지 원소 본체: 우주에 뜬 풍화 암석·토양 섬을 LOD0/LOD1 FBX로 만든다(Phase 2 계획서 3.3절, Phase 3 rev3 9.9절).

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_earth_island.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/Earth)>

rev3: 각진 원통 고리를 쌓고 윗면을 평면 부채꼴로 덮던 "케이크 단" 구조를 없앴다. 섬 전체를 하나의 연속 표면으로 만든다:
윗면 중심 → 둥근 가장자리 → 풍화된 층리 턱 3단 → 뿌리 끝까지 이어지는 단면을 축 둘레로 돌린 격자 위에
① 윤곽 굴곡(V자 깨짐) ② 윗면 메사 2단 + 바위 턱(부드러운 고원 높이장) ③ 다옥타브 3D 암석 변위(Perlin fBm + ridged)를
얹고, 위치가 같은 정점끼리 면적 가중 평균 법선(smooth normals)을 넣는다. 그래서 이음매·층 경계에 각진 음영이 없다.
매달린 부유 자갈 3개 + 가장자리 둘레에 뜬 흙·자갈 덩어리 4개는 그대로 두고 법선만 부드럽게 넣는다.

정점 자료(element_mesh_kit 규약, Unity 좌표)
- Col R: 0.20 윗면·메사 윗면 / 0.50 층리면·뿌리·메사 절벽 / 0.85 부유 자갈·덩어리. G: 조각 위상.
  B: 층리 색 램프 열쇠(뿌리 끝 0 → 윗면 1). 메사 절벽은 적갈 이암(.63) → 현무암(.48)으로 둔다. A 1.
- UV0: 윗면은 xz 평면 투영, 측면은 원통 투영(1.8/m). 자갈은 xy 투영(셰이더는 물체 공간 트라이플래너를 쓴다).
- UV2 = 자갈 피벗 (x, y)×0.5+0.5, UV3 = (피벗 z×0.5+0.5, 부유 진폭 0.6~1.0). 섬 본체는 (0.5, 0.5)/(0.5, 0).
  ElementBody.shader의 대지 자갈 회전(uv3.y > 0.01)과 같은 계약이다.
- 최대 반경 ≤ 0.62m. LOD1 ≤ 650 tris, LOD0 ≤ 2,500 tris(본체 + 자갈로 2,200~2,480 사용).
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

# (둘레 분할, 단면 행 수, 자갈 icosphere 세분)
LODS = {"EarthBattle": (18, 14, 1), "EarthDetail": (36, 27, 2)}

TIP_Y = -0.56
TOP_Y = 0.165
# 섬 윤곽(outline)의 최댓값이 이 반경이 되도록 RIM을 맞춘다(암석 변위 포함 수평 0.62m 안).
RIM_MAX = 0.545
# 단면(정규 반경, 높이, 밀도 가중치): 윗면 중심 → 둥근 가장자리 → 풍화된 층리 턱 3단 → 뿌리 끝. 반경은 RIM·윤곽을 곱한다.
# 밀도 가중치가 클수록 그 구간에 단면 행이 촘촘하다(메사가 놓인 윗면과 가장자리 턱).
PROFILE = [(0.00, 0.165, 1.5), (0.13, 0.163, 1.5), (0.26, 0.158, 1.5), (0.38, 0.150, 1.5), (0.47, 0.140, 1.5),
           (0.53, 0.122, 1.6), (0.565, 0.095, 1.6), (0.575, 0.060, 1.4), (0.562, 0.036, 1.4), (0.528, 0.024, 1.3),
           (0.51, 0.000, 1.0), (0.507, -0.060, 1.0), (0.494, -0.090, 1.2), (0.462, -0.106, 1.2), (0.447, -0.128, 1.0),
           (0.443, -0.200, 1.0), (0.425, -0.234, 1.2), (0.385, -0.258, 1.0), (0.305, -0.318, .8), (0.205, -0.400, .8),
           (0.110, -0.480, .8), (0.0, -0.56, .8)]
RIM_PROFILE = 0.47       # 이 정규 반경 안쪽(그리고 위)이 윗면이다
# 메사·바위 턱 높이장: (중심 xz, 반경, 높이, 윤곽 위상). 1단 윗면 .245, 2단 .345, 바위 턱 .235(셰이더 단구 명도 계단과 같다).
MESAS = [((-0.05, 0.04), 0.30, 0.090, 0.7), ((-0.12, 0.09), 0.15, 0.100, 2.9), ((0.25, -0.13), 0.095, 0.080, 4.4)]
MESA_EDGE = 0.20         # 고원 가장자리 경사 폭(반경 비율). 아래로 벌어진 애추 절벽이 된다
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


RIM = RIM_MAX / max(outline(2 * math.pi * i / 3600) for i in range(3600)) / max(r for r, _, _ in PROFILE)


def side_radius(y):
    """옆면(가장자리 아래) 단면의 정규 반경 × RIM. 덩어리 배치용."""
    side = [(r, py) for r, py, _ in PROFILE if py <= 0.06]
    for (r0, y0), (r1, y1) in zip(side, side[1:]):
        if y1 <= y <= y0:
            return RIM * (r0 + (r1 - r0) * (y - y0) / (y1 - y0))
    return RIM * side[0][0]


def rim_chunks():
    """덩어리 중심: 그 높이 절벽 반경 바깥으로 덩어리 1.6개만큼 띄우되 수평 0.53m 안."""
    out = []
    for deg, y, size, amplitude, phase in RIM_CHUNKS:
        theta = math.radians(deg)
        r = min(side_radius(y) * outline(theta) + size * 1.6, 0.53)
        out.append((Vector((math.cos(theta) * r, y, math.sin(theta) * r)), size, amplitude, phase))
    return out


def height01(y):
    return max(0.0, min(1.0, (y - TIP_Y) / (TOP_Y - TIP_Y)))


def fbm(p, octaves=4):
    """Perlin fBm(-1~1 근처). 옥타브마다 주파수 ×2.03, 진폭 ×.5."""
    total, amp, freq = 0.0, 0.5, 1.0
    for _ in range(octaves):
        total += amp * noise.noise(p * freq)
        amp *= 0.5
        freq *= 2.03
    return total


def ridged(p, octaves=3):
    """Ridged multifractal 근사: 1 - |Perlin|의 제곱을 겹쳐 날카로운 능선·갈라진 홈을 만든다(평균 ≈ 0 근처로 옮김)."""
    total, amp, freq = 0.0, 0.5, 1.0
    for _ in range(octaves):
        total += amp * (1.0 - abs(noise.noise(p * freq + Vector((5.2, 1.3, 7.7))))) ** 2
        amp *= 0.5
        freq *= 2.1
    return total - 0.42


def mesa_height(x, z):
    """윗면 메사 높이장(고원 + 아래로 벌어진 경사 절벽)과 각 메사의 절벽 진행도(0 윗면 끝 → 1 밑동)."""
    total, wall = 0.0, None
    for (cx, cz), radius, rise, phase in MESAS:
        dx, dz = x - cx, z - cz
        theta = math.atan2(dz, dx)
        d = math.hypot(dx, dz) / (radius * outline(theta, phase))
        t = min(max((d - (1.0 - MESA_EDGE)) / MESA_EDGE, 0.0), 1.0)   # 0 고원, 1 밑동
        plateau = 1.0 - t * t * (3 - 2 * t)
        total += rise * plateau
        if 0.0 < t < 1.0 and (wall is None or t < wall):
            wall = t
    return total, wall


def profile_rows(rows):
    """밀도 가중 길이로 단면 위 rows+1개 점(정규 반경, 높이, 단면 법선 r·y 성분)을 고른다."""
    dense = [Vector((r, y, w)) for r, y, w in PROFILE]
    samples = [kit_catmull(dense, i / 800) for i in range(801)]
    length = [0.0]
    for a, b in zip(samples, samples[1:]):
        length.append(length[-1] + (Vector((b.x, b.y)) - Vector((a.x, a.y))).length * max(.3, (a.z + b.z) / 2))
    out = []
    k = 0
    for j in range(rows + 1):
        target = length[-1] * j / rows
        while k < 799 and length[k + 1] < target:
            k += 1
        a, b = samples[k], samples[min(k + 1, 800)]
        tangent = Vector((b.x - a.x, b.y - a.y))
        if tangent.length < 1e-9:
            tangent = Vector((1.0, 0.0))
        tangent.normalize()
        out.append((a.x if 0 < j < rows else (0.0), a.y if 0 < j < rows else PROFILE[0 if j == 0 else -1][1],
                    tangent.y, -tangent.x))   # 단면 바깥 법선 (r, y) = (t.y, -t.x)
    return out


def kit_catmull(points, t):
    n = len(points) - 1
    i = min(int(t * n), n - 1)
    f = t * n - i
    p0, p1, p2, p3 = (points[min(max(k, 0), n)] for k in (i - 1, i, i + 1, i + 2))
    return 0.5 * (2 * p1 + (p2 - p0) * f + (2 * p0 - 5 * p1 + 4 * p2 - p3) * f * f + (3 * p1 - p0 - 3 * p2 + p3) * f ** 3)


def island(segments, rows):
    piece = kit.Piece()
    grid = []
    for j, (rn, y, nr, ny) in enumerate(profile_rows(rows)):
        pole = j == 0 or j == rows
        ring = []
        for k in range(1 if pole else segments + 1):
            theta = 2 * math.pi * k / segments
            c, s_ = math.cos(theta), math.sin(theta)
            top = rn <= RIM_PROFILE and y > 0.12
            side_depth = 1.0 - height01(y)           # 0 윗면 → 1 뿌리 끝
            shape = outline(theta) if not pole else 1.0
            r = RIM * rn * shape
            # 퇴적층마다 조금씩 다르게 들어가고 나온 풍화 턱(높이 방향으로 촘촘한 저주파 잡음).
            if not top:
                r *= 1.0 + 0.035 * noise.noise(Vector((c * 1.7, y * 16.0, s_ * 1.7)))
            p = Vector((c * r, y, s_ * r)) + TIP_SHIFT * max(0.0, (-0.245 - y) / (-0.245 - TIP_Y))
            wall = None
            if top:
                rise, wall = mesa_height(p.x, p.z)
                p.y += rise
            # 다옥타브 3D 암석 변위: 단면 법선 방향(윗면은 위)으로 fBm + ridged. 윗면은 약하게 둬 평평한 흙 판을 지킨다.
            n = Vector((c * nr, ny, s_ * nr)) if not pole else Vector((0.0, 1.0 if j == 0 else -1.0, 0.0))
            amount = 0.006 if top else (0.020 + 0.012 * side_depth)
            q = p * 4.5 + Vector((PHASES[5], 0.0, 1.3))
            p += n.normalized() * amount * (0.65 * fbm(q) + 0.9 * ridged(p * 9.0))
            if top and wall is None:
                part, key = TOP, 1.0
            elif wall is not None:
                part, key = BEDDING, 0.63 - 0.15 * wall
            else:
                part, key = BEDDING, height01(p.y)
            g = 0.5 + 0.5 * math.sin(theta * 3 + 1.9 * j)
            uv = (p.x * 1.8, p.z * 1.8) if part == TOP else (theta / (2 * math.pi) * RIM * 2 * math.pi * 1.8, p.y * 1.8)
            ring.append(piece.add(p, (part, g, key, 1.0), uv))
        grid.append(ring)
    for k in range(segments):
        piece.tri(grid[0][0], grid[1][k + 1], grid[1][k])
        piece.tri(grid[-2][k], grid[-2][k + 1], grid[-1][0])
    for upper, lower in zip(grid[1:-2], grid[2:-1]):
        for k in range(segments):
            piece.quad(upper[k], upper[k + 1], lower[k + 1], lower[k])
    return piece


def smooth_normals(piece):
    """위치가 같은 정점(원통 이음매 포함)끼리 면적 가중 면 법선을 모아 부드러운 정점 법선을 넣는다."""
    key = [tuple(round(c, 5) for c in v[0]) for v in piece.verts]
    acc = {}
    for a, b, c in piece.tris:
        pa, pb, pc = (piece.verts[i][0] for i in (a, b, c))
        n = (pb - pa).cross(pc - pa)   # 길이 = 면적 × 2
        for i in (a, b, c):
            acc[key[i]] = acc.get(key[i], Vector((0.0, 0.0, 0.0))) + n
    for i, v in enumerate(piece.verts):
        n = acc[key[i]]
        piece.verts[i] = (v[0], v[1], v[2], v[3], v[4], n.normalized() if n.length > 1e-12 else Vector((0.0, 1.0, 0.0)))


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
    segments, rows, sub = LODS[lod]
    pieces = [island(segments, rows)]
    pieces += [pebble(c, s, a, ph, sub) for c, s, a, ph in PEBBLES + rim_chunks()]
    for piece in pieces:
        smooth_normals(piece)
    return pieces


kit.reset()
for name in LODS:
    kit.export(build(name), name, OUT, "EARTH")
