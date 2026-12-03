"""암흑물질 원소 본체: 칠흑 공허 특이점 + 3D 코스믹 웹 필라멘트 망 + 얇은 굴절 껍질을 LOD0/LOD1 FBX로 만든다
(Phase 2, 계획서 3.7절·5.5절 결정 1 B안 "Cosmic Web Void"). 원형 고리·링 메시는 만들지 않는다.

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_dark_matter.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/DarkMatter)>

면 순서: 굴절 껍질 → 공허 핵 → 필라멘트. 껍질이 먼저 배경을 휘게 그리고, 핵·필라멘트가 그 위에 그려진다.

정점 자료(element_mesh_kit 규약, Unity 좌표)
- Col R: 0.20 공허 핵 / 0.55 필라멘트 / 0.85 굴절 껍질. G: 가닥별 위상. B: 가닥 종류(0 주 가닥, 0.5 곁가지, 1 이음 가닥). A 1.
- 필라멘트 UV0: (뿌리 0 → 끝 1, 둘레). 핵·껍질 UV0: 구면 좌표.
- 필라멘트 UV3.y: 그 단면의 관 반경(m). 셰이더가 전투 줌에서 화면 폭이 최소 픽셀보다 가늘면 법선 방향으로 부풀린다.
- 관은 넓은 연기 띠 볼륨이다(Phase 2 폴리시: 반경 약 2.6배). 셰이더가 단면 가장자리를 부드럽게 녹이고 가운데에 은청 코어 가닥을 둔다.
- 필라멘트는 구면 위 비대칭 방향으로 뻗고, 곁가지와 이웃 가닥 사이 이음 가닥이 그물을 만든다.
- LOD1 ≤ 680 tris, LOD0 ≤ 2,400 tris. 최대 수평 반경 ≤ 0.62m.
"""
import math
import random
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import element_mesh_kit as kit  # noqa: E402
from mathutils import Vector, noise  # noqa: E402

CORE, FILAMENT, SHELL = 0.20, 0.55, 0.85
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/DarkMatter")
# (핵·껍질 세분, 주 가닥 분할, 곁가지·이음 분할, 단면 변 수)
LODS = {"DarkMatterBattle": (2, 4, 2, 3), "DarkMatterDetail": (3, 10, 4, 4)}
SEED = 1010
CORE_RADIUS = 0.19
# Phase 2 폴리시: 껍질을 .40 → .34로 줄여 필라멘트가 렌즈 원판 바깥으로 뻗어 나온다(셰이더 DarkShellToCoreRatio와 같이).
SHELL_RADIUS = 0.34
STRANDS = 12

rng = random.Random(SEED)
NOISE_OFFSET = Vector((rng.uniform(0, 40), rng.uniform(0, 40), rng.uniform(0, 40)))


def tube(piece, path, radius, segments, sides, color_fn, uv_x=None):
    """kit.tube + 정점마다 UV3 = (0.5, 관 반경)."""
    first = len(piece.verts)
    kit.tube(piece, path, radius, segments, sides, color_fn, uv_x)
    for i in range(first, len(piece.verts)):
        p, col, uv, uv2, _uv3, n = piece.verts[i]
        t = (i - first) // (sides + 1) / segments
        piece.verts[i] = (p, col, uv, uv2, (0.5, radius(t)), n)


def fibonacci(n):
    golden = math.pi * (3 - math.sqrt(5))
    return [Vector((math.cos(golden * i) * math.sqrt(1 - (1 - 2 * (i + .5) / n) ** 2), 1 - 2 * (i + .5) / n,
                    math.sin(golden * i) * math.sqrt(1 - (1 - 2 * (i + .5) / n) ** 2))) for i in range(n)]


# 주 가닥: 방향(흔들어 비대칭), 길이, 휘는 방향, 위상. LOD 공통.
# Phase 2 폴리시: 시안 B안처럼 핵에서 바깥으로 곧게 뻗는 방사형 가닥으로 둔다. 방위는 고르게 돌리고 고도는 -25°~+30°
# 띠 안에 둬, 62.5° 위에서 볼 때도 가닥이 시선과 겹쳐 짧아지지 않고 별처럼 사방으로 뻗는다.
MAIN = []
for i in range(STRANDS):
    azimuth = 2 * math.pi * (i + rng.uniform(-.3, .3)) / STRANDS
    elevation = math.radians(rng.uniform(-18, 22))
    d = Vector((math.cos(elevation) * math.cos(azimuth), math.sin(elevation), math.cos(elevation) * math.sin(azimuth)))
    # 한쪽(+x, 아래)으로 더 길게 뻗어 대칭 별 모양이 되지 않게 한다.
    length = rng.uniform(0.50, 0.62) * (1.0 + 0.08 * d.x - 0.06 * d.y)
    bend = d.cross(Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1)))).normalized()
    MAIN.append((d, min(length, 0.60), bend, rng.random()))


def strand_point(index, t):
    d, length, bend, phase = MAIN[index]
    r = CORE_RADIUS * 0.85 + (length - CORE_RADIUS * 0.85) * t
    curl = bend * (0.035 * math.sin(math.pi * t) + 0.015 * math.sin(3 * math.pi * t + phase * 6))
    wander = Vector((noise.noise(d * 2 + Vector((t * 2.5, 0, 0)) + NOISE_OFFSET), noise.noise(d * 2 + Vector((0, t * 2.5, 7))),
                     noise.noise(d * 2 + Vector((3, 0, t * 2.5))))) * 0.035 * t
    p = d * r + curl * r + wander
    # 수평 반경 상한(관 반경 포함 0.62)을 넘지 않게 중심선을 0.595에서 접는다.
    h = math.hypot(p.x, p.z)
    return p if h <= 0.595 else Vector((p.x * 0.595 / h, p.y, p.z * 0.595 / h))


def sphere_piece(radius, lump, part, subdiv, seed):
    piece = kit.Piece()
    dirs, tris = kit.ico(subdiv)
    for d in dirs:
        r = radius * (1.0 + lump * noise.noise(d * 1.8 + seed))
        uv = (math.atan2(d.z, d.x) / (2 * math.pi) + 0.5, math.asin(max(-1.0, min(1.0, d.y))) / math.pi + 0.5)
        piece.add(d * r, (part, 0.5, 0.0, 1.0), uv, normal=d)
    for t in tris:
        piece.tri(*t)
    return piece


def filaments(main_segments, branch_segments, sides):
    piece = kit.Piece()
    for i in range(STRANDS):
        phase = MAIN[i][3]
        tube(piece, lambda t, i=i: strand_point(i, t), lambda t: 0.046 * (1 - t) + 0.020 * t,
                 main_segments, sides, lambda t, k, ph=phase: (FILAMENT, ph, 0.0, 1.0))
    # 곁가지: 가닥마다 끝쪽(62%)에서 비스듬히 갈라져 Y자로 뻗는다(가닥마다 번갈아 좌우).
    for i in range(STRANDS):
        start = strand_point(i, 0.62)
        d, length, bend, phase = MAIN[i]
        tip = start + (d * 0.8 + bend * (0.6 if i % 2 else -0.6)).normalized() * 0.15
        h = math.hypot(tip.x, tip.z)
        if h > 0.58:
            tip = Vector((tip.x * 0.58 / h, tip.y, tip.z * 0.58 / h))
        tube(piece, lambda t, a=start, b=tip: a.lerp(b, t) + (b - a).cross(d).normalized() * 0.03 * math.sin(math.pi * t),
                 lambda t: 0.030 * (1 - t) + 0.016 * t, branch_segments, sides,
                 lambda t, k, ph=phase: (FILAMENT, (ph + 0.3) % 1.0, 0.5, 1.0), uv_x=lambda t: 0.45 + 0.55 * t)
    # 이음 가닥: 가까운 가닥 끝부분을 잇는 처진 실. 망(web)으로 읽히게 한다.
    links = []
    for i in range(STRANDS):
        a = strand_point(i, 0.72)
        j = min((k for k in range(STRANDS) if k != i), key=lambda k: (strand_point(k, 0.72) - a).length)
        if (min(i, j), max(i, j)) not in links:
            links.append((min(i, j), max(i, j)))
    for i, j in links[:3 if main_segments <= 5 else 6]:
        a, b = strand_point(i, 0.72), strand_point(j, 0.66)
        sag = -(a + b).normalized() * 0.05
        tube(piece, lambda t, a=a, b=b, s=sag: a.lerp(b, t) + s * math.sin(math.pi * t),
                 lambda t: 0.018, branch_segments, sides,
                 lambda t, k, ph=MAIN[i][3]: (FILAMENT, (ph + 0.6) % 1.0, 1.0, 1.0), uv_x=lambda t: 0.66 + 0.06 * math.sin(math.pi * t))
    return piece


def build(lod):
    sub, main_segments, branch_segments, sides = LODS[lod]
    return [sphere_piece(SHELL_RADIUS, 0.16, SHELL, sub, Vector((5.0, 1.0, 2.0))),
            sphere_piece(CORE_RADIUS, 0.10, CORE, sub, Vector((1.0, 7.0, 3.0))),
            filaments(main_segments, branch_segments, sides)]


kit.reset()
for name in LODS:
    kit.export(build(name), name, OUT, "DARK")
