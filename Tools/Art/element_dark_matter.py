"""암흑물질 원소 본체: 칠흑 공허 특이점 + 3D 코스믹 웹 필라멘트 망 + 얇은 굴절 껍질을 LOD0/LOD1 FBX로 만든다
(Phase 2, 계획서 3.7절·5.5절 결정 1 B안 "Cosmic Web Void"). 원형 고리·링 메시는 만들지 않는다.

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_dark_matter.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/DarkMatter)>

면 순서: 굴절 껍질 → 공허 핵 → 필라멘트. 껍질이 먼저 배경을 휘게 그리고, 핵·필라멘트가 그 위에 그려진다.

정점 자료(element_mesh_kit 규약, Unity 좌표)
- Col R: 0.20 공허 핵 / 0.55 필라멘트 / 0.85 굴절 껍질. G: 가닥별 위상. B: 가닥 종류(0 주 가닥, 0.5 곁가지, 1 이음 가닥). A 1.
- 이음 가닥 UV0.x는 0 → 1(셰이더가 양 끝을 녹인다), 곁가지는 0.45 → 1.
- 필라멘트 UV0: (뿌리 0 → 끝 1, 둘레). 핵·껍질 UV0: 구면 좌표.
- 필라멘트 UV3.y: 그 단면의 관 반경(m). 셰이더가 전투 줌에서 화면 폭이 최소 픽셀보다 가늘면 법선 방향으로 부풀린다.
- 관은 넓은 연기 띠 볼륨이다(Phase 2 폴리시: 반경 약 2.6배). 셰이더가 단면 가장자리를 부드럽게 녹이고 가운데에 은청 코어 가닥을 둔다.
- 필라멘트는 핵을 나선형으로 휘감으며 바깥으로 풀려 나가는 3D 곡선 가닥이다(Phase 2 2차 반려 수정: 직선 방사 가시 폐기).
  이웃 가닥 사이를 핵 둘레로 잇는 나선 이음 가닥과, 근접 LOD의 휘는 곁가지가 코스믹 웹 망을 만든다.
- LOD1 ≤ 680 tris, LOD0 ≤ 2,400 tris. 최대 수평 반경 ≤ 0.62m.
"""
import math
import random
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import element_mesh_kit as kit  # noqa: E402
from mathutils import Matrix, Vector, noise  # noqa: E402

CORE, FILAMENT, SHELL = 0.20, 0.55, 0.85
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/DarkMatter")
# (핵·껍질 세분, 주 가닥 분할, 곁가지 분할, 이음 분할, 단면 변 수, 이음 가닥 수, 곁가지 여부)
LODS = {"DarkMatterBattle": (2, 6, 0, 4, 3, 5, False), "DarkMatterDetail": (3, 12, 4, 6, 4, 8, True)}
SEED = 1010
CORE_RADIUS = 0.19
# Phase 2 폴리시: 껍질을 .40 → .34로 줄여 필라멘트가 렌즈 원판 바깥으로 뻗어 나온다(셰이더 DarkShellToCoreRatio와 같이).
SHELL_RADIUS = 0.34
STRANDS = 10
# 휘감는 방향이 반대인 가닥(서로 교차해 망을 만든다)
REVERSED = (2, 5, 8)

rng = random.Random(SEED)
# mathutils.noise는 Blender 프로세스마다 시드가 달라 고정한다(같은 스크립트 → 같은 메시).
noise.seed_set(SEED)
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


# 주 가닥: 핵 표면에서 시작해 나선형으로 휘감으며 바깥으로 풀려 나가는 3D 곡선 성운 가닥(Phase 2 2차 반려 수정).
# 예전에는 핵에서 곧게 뻗는 방사형 가닥 + Y자 곁가지라 뻣뻣한 성게 가시 공처럼 보였다.
# - 가닥마다 거의 수직인(±20°) 자기 축 둘레로 57~97° 휘감는다(접선 성분). 10개 중 3개는 반대 방향이라 서로 교차한다.
# - 반경은 핵 → 끝으로 늘고(나선), 위아래로 부드럽게 휘며(sin) 저주파 잡음으로 비대칭으로 흔들린다.
# - 관 반경은 뿌리 .054 → 끝 .010으로 가늘어지고(넓은 연기 띠 볼륨) 끝은 셰이더가 길게 녹인다.
MAIN = []
for i in range(STRANDS):
    azimuth = 2 * math.pi * (i + rng.uniform(-.25, .25)) / STRANDS
    elevation = math.radians(rng.uniform(-24, 26))
    d = Vector((math.cos(elevation) * math.cos(azimuth), math.sin(elevation), math.cos(elevation) * math.sin(azimuth)))
    axis = Vector((rng.uniform(-.35, .35), 1.0, rng.uniform(-.35, .35))).normalized()
    swirl = (-1.0 if i in REVERSED else 1.0) * math.radians(rng.uniform(57, 97))
    length = rng.uniform(0.50, 0.60)
    lift = rng.uniform(-0.07, 0.07)
    MAIN.append((d, length, axis, swirl, lift, rng.random()))


def rotate(v, axis, angle):
    return Matrix.Rotation(angle, 3, axis) @ v


def fold(p, limit=0.595):
    """수평 반경 상한(관 반경 포함 0.62)을 넘지 않게 중심선을 접는다."""
    h = math.hypot(p.x, p.z)
    return p if h <= limit else Vector((p.x * limit / h, p.y, p.z * limit / h))


def strand_point(index, t):
    d, length, axis, swirl, lift, phase = MAIN[index]
    r0 = CORE_RADIUS * 0.9
    r = r0 + (length - r0) * t ** 0.9
    direction = rotate(d, axis, swirl * t ** 1.15)
    wander = Vector((noise.noise(d * 2 + Vector((t * 2.2, 0, 0)) + NOISE_OFFSET), noise.noise(d * 2 + Vector((0, t * 2.2, 7))),
                     noise.noise(d * 2 + Vector((3, 0, t * 2.2))))) * 0.045 * t
    return fold(direction * r + axis * (lift * math.sin(math.pi * t)) + wander)


def strand_radius(t):
    return 0.010 + 0.044 * (1 - t) ** 1.2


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


def filaments(main_segments, branch_segments, wrap_segments, sides, wraps, branches):
    piece = kit.Piece()
    for i in range(STRANDS):
        phase = MAIN[i][5]
        tube(piece, lambda t, i=i: strand_point(i, t), strand_radius,
             main_segments, sides, lambda t, k, ph=phase: (FILAMENT, ph, 0.0, 1.0))
    # 곁가지(근접 LOD만): 가닥 중간에서 휘감는 방향과 반대쪽으로 비스듬히 갈라져 휘며 가늘어진다(직선 Y자 아님).
    if branches:
        for i in range(STRANDS):
            d, length, axis, swirl, lift, phase = MAIN[i]
            tb = 0.45 + 0.17 * ((i * 7) % 5) / 4
            start = strand_point(i, tb)
            tangent = (strand_point(i, tb + 0.02) - strand_point(i, tb - 0.02)).normalized()
            heading = rotate(tangent, axis, -0.6 if swirl > 0 else 0.6)
            reach = 0.14 + 0.05 * ((i * 3) % 4) / 3
            control = start + heading * reach * 0.6 + start.normalized() * 0.03
            tip = fold(start + rotate(heading, axis, -0.5 if swirl > 0 else 0.5) * reach, 0.58)
            tube(piece, lambda t, a=start, c=control, b=tip: fold(a * (1 - t) ** 2 + c * 2 * t * (1 - t) + b * t * t),
                 lambda t: 0.008 + 0.022 * (1 - t), branch_segments, sides,
                 lambda t, k, ph=phase: (FILAMENT, (ph + 0.3) % 1.0, 0.5, 1.0), uv_x=lambda t: 0.45 + 0.55 * t)
    # 이음 가닥: 이웃 가닥 사이를 핵 둘레로 휘감아 잇는 나선 호(반경이 a → b로 바뀌어 원형 고리가 되지 않는다).
    # 코스믹 웹처럼 가닥들이 서로 연결된 망으로 읽힌다.
    step = max(1, STRANDS // wraps)
    for n in range(wraps):
        i = (n * step) % STRANDS
        j = (i + 1) % STRANDS
        a, b = strand_point(i, 0.40 + 0.08 * (n % 3)), strand_point(j, 0.62 + 0.06 * (n % 2))
        ra, rb = a.length, b.length
        da, db = a.normalized(), b.normalized()

        def arc(t, da=da, db=db, ra=ra, rb=rb, n=n):
            direction = (da * (1 - t) + db * t).normalized()
            bulge = 1.0 + 0.10 * math.sin(math.pi * t)
            sway = Vector((0, 0.03 * math.sin(math.pi * t) * (1 if n % 2 else -1), 0))
            return fold(direction * (ra + (rb - ra) * t) * bulge + sway)

        tube(piece, arc, lambda t: 0.010 + 0.016 * math.sin(math.pi * t), wrap_segments, sides,
             lambda t, k, ph=MAIN[i][5]: (FILAMENT, (ph + 0.6) % 1.0, 1.0, 1.0))
    return piece


def build(lod):
    sub, main_segments, branch_segments, wrap_segments, sides, wraps, branches = LODS[lod]
    return [sphere_piece(SHELL_RADIUS, 0.16, SHELL, sub, Vector((5.0, 1.0, 2.0))),
            sphere_piece(CORE_RADIUS, 0.10, CORE, sub, Vector((1.0, 7.0, 3.0))),
            filaments(main_segments, branch_segments, wrap_segments, sides, wraps, branches)]


kit.reset()
for name in LODS:
    kit.export(build(name), name, OUT, "DARK")
