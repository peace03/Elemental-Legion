"""중력 원소 본체: 3D 강착 블랙홀(사건지평선 구 + 기울어진 강착 원반 + 렌즈로 휜 원반 뒷면 호)을 LOD0/LOD1 FBX로 만든다
(Phase 2, 계획서 3.8절).

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_gravity_disk.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/Gravity)>

물리 근거: 뒷면 호는 Tools/Art/bake_gravity_lens.py의 슈바르츠실트 널 측지선 적분(trace)으로 구한다.
화면 극좌표마다 그림자 바로 바깥에서 원반 뒤쪽 절반(z > 0)에 처음 닿는 광선 구간을 찾아 띠로 만든다.

시선 고정 규약: 셰이더가 몸체를 y축으로 돌려 물체 -z가 항상 카메라 쪽 수평 방향을 향하게 한다.
이 틀에서 카메라는 고도 CAMERA_PITCH(전장 카메라 높이 48·뒤 25 → 62.5°)에서 내려다본다.
원반은 카메라 반대쪽으로 DISK_TILT 기울여, 카메라가 원반면 위 VIEW_INCLINATION에서 보게 한다.
Phase 2 폴리시: 15°는 원반이 가는 선으로 눌려 링 안에서 왜소해 보여 22°로 올렸다(세로 투영 1.45배).
더 올리면(24° 이상) 아래 2차 상이 앞쪽 원반에 거의 다 가려 아래 호가 사라진다.
뒷면 호는 카메라 시선에 수직이고 중심을 지나는 평면 위에 놓인다.

면 순서: 지평선 구 → 원반 → 뒷면 호(셰이더가 구 뒤 원반을 구 교차로 가린다).

정점 자료(element_mesh_kit 규약, Unity 좌표, 길이 단위 rs = RS_METERS)
- Col R: 0.20 사건지평선 구 / 0.55 강착 원반 / 0.85 뒷면 호. G: 0.5. B: 0(위 호·원반) / 1(아래 2차 상). A 1.
- 원반·호 UV0 = ((r - 3rs)/6rs, φ/2π). 호는 광선이 닿은 원반 점의 좌표라 원반 가스 무늬가 호에 그대로 이어진다.
- LOD1 ≤ 680 tris, LOD0 ≤ 2,400 tris. 최대 수평 반경 ≤ 0.62m.
"""
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import bake_gravity_lens as lens  # noqa: E402
import element_mesh_kit as kit  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

HORIZON, DISK, ARC = 0.20, 0.55, 0.85
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Gravity")
# (구 세분, 원반 둘레 분할, 원반 반경 분할, 호 분할, 호 반경 분할)
LODS = {"GravityBattle": (3, 24, 2, 15, 1), "GravityDetail": (4, 64, 4, 40, 2)}
DISK_IN, DISK_OUT = 3.0, 9.0
RS_METERS = 0.60 / DISK_OUT
SHADOW = lens.CRITICAL_B          # 그림자 반경(rs)
CAMERA_PITCH = math.degrees(math.atan2(48.0, 25.0))
VIEW_INCLINATION = 22.0
DISK_TILT = CAMERA_PITCH - VIEW_INCLINATION
TILT = Matrix.Rotation(math.radians(DISK_TILT), 3, "X")
# 베이크 틀: 원반면 y = 0, 카메라 쪽 (0, sin i, -cos i), 화면 오른쪽 +x, 화면 위 (0, cos i, sin i).
INC = math.radians(VIEW_INCLINATION)
TOWARD = Vector((0.0, math.sin(INC), -math.cos(INC)))
UP = Vector((0.0, math.cos(INC), math.sin(INC)))


def to_object(p):
    """베이크 틀(rs) → 물체 좌표(m). x축 회전이라 화면 오른쪽은 그대로다."""
    rotated = TILT @ Vector(p)
    # Matrix.Rotation(+a, X)는 (y, z) → (y cos a - z sin a, y sin a + z cos a)라 카메라 쪽 벡터의 고도가 a만큼 오른다.
    return rotated * RS_METERS


def disk_uv(x, z):
    r = math.hypot(x, z)
    phi = math.atan2(z, x) % (2 * math.pi)
    return (max(0.0, min(1.0, (r - DISK_IN) / (DISK_OUT - DISK_IN))), phi / (2 * math.pi))


def horizon(subdiv):
    piece = kit.Piece()
    dirs, tris = kit.ico(subdiv)
    radius = SHADOW * 1.004
    for d in dirs:
        n = TILT @ d
        piece.add(n * radius * RS_METERS, (HORIZON, 0.5, 0.0, 1.0), (0.5, 0.5), normal=n)
    for t in tris:
        piece.tri(*t)
    return piece


def disk(around, radial):
    piece = kit.Piece()
    normal = TILT @ Vector((0, 1, 0))
    rings = []
    for j in range(radial + 1):
        r = DISK_IN + (DISK_OUT - DISK_IN) * j / radial
        ring = []
        for k in range(around + 1):
            phi = 2 * math.pi * k / around
            x, z = r * math.cos(phi), r * math.sin(phi)
            ring.append(piece.add(to_object((x, 0.0, z)), (DISK, 0.5, 0.0, 1.0), (j / radial, k / around), normal=normal))
        rings.append(ring)
    for j in range(radial):
        for k in range(around):
            # 원반 윗면(+normal)이 바깥이 되도록 감는다.
            piece.quad(rings[j][k], rings[j][k + 1], rings[j + 1][k + 1], rings[j + 1][k])
    return piece


def far_side_runs(psis):
    """화면 극각마다 그림자 바로 바깥에서 원반 뒤쪽(z > 0)에 처음 닿는 반경 구간과 그 원반 점."""
    lens.INCLINATION_DEG = VIEW_INCLINATION
    radii = np.linspace(SHADOW + 0.02, 7.5, 140)
    bb, pp = np.meshgrid(radii, psis)
    hit, points, _source = lens.trace((bb * np.cos(pp)).ravel(), (bb * np.sin(pp)).ravel())
    far = (hit & (points[:, 1] > 0.0)).reshape(bb.shape)
    points = points.reshape(bb.shape + (2,))
    runs = []
    for row in range(len(psis)):
        ids = np.flatnonzero(far[row])
        if ids.size == 0:
            runs.append(None)
            continue
        start = ids[0]
        end = start
        while end + 1 < len(radii) and far[row, end + 1]:
            end += 1
        runs.append((radii[start], radii[end], points[row, start], points[row, end]))
    return runs


def arc(piece, lower, segments, radial, min_width):
    span = (math.radians(205), math.radians(335)) if lower else (math.radians(28), math.radians(152))
    psis = np.linspace(span[0], span[1], segments + 1)
    runs = far_side_runs(psis)
    valid = [r is not None for r in runs]
    print(f"GRAVITY_ARC {'lower' if lower else 'upper'} valid={sum(valid)}/{len(runs)} "
          f"b=({min(r[0] for r in runs if r):.2f}..{max(r[1] for r in runs if r):.2f})rs")
    toward = TILT @ TOWARD
    rows = []
    for psi, run in zip(psis, runs):
        if run is None:
            rows.append(None)
            continue
        b0, b1, p0, p1 = run
        b1 = max(b1, b0 + min_width)
        row = []
        for j in range(radial + 1):
            f = j / radial
            b = b0 + (b1 - b0) * f
            screen = Vector((math.cos(psi), 0.0, 0.0)) * b + UP * (math.sin(psi) * b)
            hx, hz = p0 * (1 - f) + p1 * f
            # 호 끝으로 갈수록 투명해지도록 G에 가장자리 정도를 넣는다(셰이더는 B와 함께 쓴다).
            edge = math.sin(math.pi * (psi - span[0]) / (span[1] - span[0]))
            row.append(piece.add(to_object(screen), (ARC, edge, 1.0 if lower else 0.0, 1.0), disk_uv(hx, hz), normal=toward))
        rows.append(row)
    for a, b in zip(rows, rows[1:]):
        if a is None or b is None:
            continue
        for j in range(radial):
            piece.quad(a[j], b[j], b[j + 1], a[j + 1])


def build(lod):
    sub, around, radial, arc_segments, arc_radial = LODS[lod]
    arcs = kit.Piece()
    arc(arcs, False, arc_segments, arc_radial, 0.35)
    arc(arcs, True, arc_segments, arc_radial, 0.25)
    return [horizon(sub), disk(around, radial), arcs]


print(f"GRAVITY_FRAME pitch={CAMERA_PITCH:.2f} tilt={DISK_TILT:.2f} rs={RS_METERS:.4f}m shadow={SHADOW * RS_METERS:.4f}m")
kit.reset()
for name in LODS:
    kit.export(build(name), name, OUT, "GRAVITY")
