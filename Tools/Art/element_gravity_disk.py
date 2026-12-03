"""중력 원소 본체: 3D 강착 블랙홀(사건지평선 구 + 기울어진 강착 원반 + 그림자를 한 바퀴 감싸는 닫힌 렌즈 고리)을
LOD0/LOD1 FBX로 만든다(Phase 2, 계획서 3.8절, Phase 2 반려 수정 8.6절).

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_gravity_disk.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/Gravity)>

물리 근거: 고리의 위·아래 폭은 Tools/Art/bake_gravity_lens.py의 슈바르츠실트 널 측지선 적분(trace)으로 구한다.
화면 극좌표마다 그림자 바로 바깥에서 원반 뒤쪽 절반(z > 0)에 처음 닿는 광선 구간을 찾는다. 예전에는 위(28~152°)·
아래(205~335°) 반쪽 호 두 개라 좌우 53°씩 끊겨 보였다. 지금은 좌우를 광자 구 윤곽 바로 바깥으로 이어 ψ 0~360°
한 바퀴로 닫는다.

시선 고정 규약: 셰이더가 몸체를 y축으로 돌려 물체 -z가 항상 카메라 쪽 수평 방향을 향하게 하고,
x축으로 (실제 카메라 고도 - CAMERA_PITCH)만큼 돌려 최대 줌(34°)에서도 구운 시점과 같은 모습으로 보이게 한다.
이 틀에서 카메라는 고도 CAMERA_PITCH(전장 카메라 높이 48·뒤 25 → 62.5°)에서 내려다본다.
원반은 카메라 반대쪽으로 DISK_TILT 기울여, 카메라가 원반면 위 VIEW_INCLINATION에서 보게 한다.
Phase 2 폴리시: 15°는 원반이 가는 선으로 눌려 링 안에서 왜소해 보여 22°로 올렸다(세로 투영 1.45배).
더 올리면(24° 이상) 아래 2차 상이 앞쪽 원반에 거의 다 가려 아래 호가 사라진다.
닫힌 고리는 카메라 시선에 수직이고 중심을 지나는 평면 위에 놓인다.

면 순서: 렌즈 원판 → 지평선 구 → 원반 뒤쪽 절반 → 닫힌 고리 → 원반 앞쪽 절반(셰이더가 구 뒤 원반을 구 교차로 가린다).
렌즈 원판(2차 반려 수정)은 휜 배경을 먼저 깔아 지평선·원반·고리가 그 위에 얹힌다.

정점 자료(element_mesh_kit 규약, Unity 좌표, 길이 단위 rs = RS_METERS)
- Col R: 0.20 사건지평선 구 / 0.55 강착 원반 / 0.85 닫힌 렌즈 고리 / 0.95 슈바르츠실트 렌즈 원판. G: 0.5. B: 0. A 1.
- 렌즈 원판 UV0 = (반경 비율 0 중심 → 1 가장자리, ψ/2π). 반지름 9rs(.60m).
- 원반 UV0 = ((r - 3rs)/6rs, φ/2π). 고리 UV0 = (반경 비율 0 안 → 1 바깥, ψ/2π). 둘 다 둘레 방향 0 → 1로 한 바퀴 감긴다.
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

HORIZON, DISK, ARC, LENS = 0.20, 0.55, 0.85, 0.95
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Gravity")
# (구 세분, 원반 둘레 분할, 원반 반경 분할, 닫힌 고리 둘레 분할, 렌즈 원판 둘레 분할)
LODS = {"GravityBattle": (3, 24, 2, 96, 32), "GravityDetail": (4, 64, 4, 160, 64)}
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
# 슈바르츠실트 렌즈 원판 반지름(rs). 원반 바깥 반경(9rs = .60m)과 같아 소유 링 안(수평 ≤ .62m)에 남는다.
LENS_RS = DISK_OUT


def to_object(p):
    """베이크 틀(rs) → 물체 좌표(m). x축 회전이라 화면 오른쪽은 그대로다."""
    rotated = TILT @ Vector(p)
    # Matrix.Rotation(+a, X)는 (y, z) → (y cos a - z sin a, y sin a + z cos a)라 카메라 쪽 벡터의 고도가 a만큼 오른다.
    return rotated * RS_METERS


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


def disk(around, radial, far):
    """원반 절반. far = True는 카메라 반대쪽(φ 0~π, 베이크 틀 z > 0), False는 앞쪽(φ π~2π)."""
    piece = kit.Piece()
    normal = TILT @ Vector((0, 1, 0))
    rings = []
    half = around // 2
    for j in range(radial + 1):
        r = DISK_IN + (DISK_OUT - DISK_IN) * j / radial
        ring = []
        for k in range(half + 1):
            phi = math.pi * (k / half + (0 if far else 1))
            x, z = r * math.cos(phi), r * math.sin(phi)
            ring.append(piece.add(to_object((x, 0.0, z)), (DISK, 0.5, 0.0, 1.0), (j / radial, phi / (2 * math.pi)), normal=normal))
        rings.append(ring)
    for j in range(radial):
        for k in range(half):
            # 원반 윗면(+normal)이 바깥이 되도록 감는다.
            piece.quad(rings[j][k], rings[j][k + 1], rings[j + 1][k + 1], rings[j + 1][k])
    return piece


def far_side_runs(psis):
    """화면 극각마다 그림자 바로 바깥에서 원반 뒤쪽(z > 0)에 처음 닿는 반경 구간(b0, b1). 없으면 None."""
    lens.INCLINATION_DEG = VIEW_INCLINATION
    radii = np.linspace(SHADOW + 0.02, 7.5, 140)
    bb, pp = np.meshgrid(radii, psis)
    hit, points, _source = lens.trace((bb * np.cos(pp)).ravel(), (bb * np.sin(pp)).ravel())
    far = (hit & (points[:, 1] > 0.0)).reshape(bb.shape)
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
        runs.append((radii[start], radii[end]))
    return runs


def ring_profile(count):
    """닫힌 360° 렌즈 고리의 안·바깥 반경(rs) b0(ψ), b1(ψ)을 ψ = 2πk/count마다 구한다(k = count는 k = 0과 같다).
    - 위(90°): 원반 뒤쪽 1차 상이 그림자 위로 넓게 휘어 오른다(광선 추적 값, 약 3.5~6.5rs).
    - 아래(270°): 2차 상이 그림자 아래로 좁게 감긴다(약 3.4~4.0rs).
    - 좌우(0°·180°): 광선 추적으로는 앞 원반·원반면과 겹치는 구간이라, 광자 구 윤곽 바로 바깥(약 2.85~3.25rs)으로
      이어 붙여 위·아래 호가 끊김 없이 합류한다. 그 사이는 주기 보간 후 원형 저역 통과로 매끄럽게 한다.
    - 안쪽 반경은 모든 ψ에서 그림자 + 0.22rs, 바깥 반경은 4.8rs 이하로 둔다(아래 설명)."""
    fine = 72
    psis = np.linspace(0.0, 2 * math.pi, fine, endpoint=False)
    runs = far_side_runs(psis)
    b0 = np.full(fine, np.nan)
    b1 = np.full(fine, np.nan)
    for i, (psi, run) in enumerate(zip(psis, runs)):
        side = abs(math.cos(psi))
        if run is None or run[0] < SHADOW + 0.3 or side > 0.82:
            continue
        b0[i], b1[i] = run[0], min(run[1], 6.6)
    # 좌우 합류점: 광자 구 윤곽 바로 바깥의 얇은 띠.
    for i, psi in enumerate(psis):
        if abs(math.cos(psi)) > 0.97:
            b0[i], b1[i] = SHADOW + 0.25, SHADOW + 0.55
    known = np.flatnonzero(~np.isnan(b0))
    ext = np.concatenate([known - fine, known, known + fine])
    for arr in (b0, b1):
        vals = np.concatenate([arr[known]] * 3)
        missing = np.isnan(arr)
        arr[missing] = np.interp(np.flatnonzero(missing), ext, vals)
    kernel = np.exp(-0.5 * (np.arange(-6, 7) / 2.5) ** 2)
    kernel /= kernel.sum()

    def smooth(arr):
        return np.array([sum(kernel[j + 6] * arr[(i + j) % fine] for j in range(-6, 7)) for i in range(fine)])

    b0, b1 = smooth(b0), smooth(b1)
    # 안쪽 가장자리는 어느 ψ에서나 광자 구 윤곽 바로 바깥에 붙여 고리가 그림자를 감싼다(사이에 어두운 틈이 뜨지 않는다).
    # 위쪽 바깥 반경은 시안처럼 그림자 반지름의 약 1.85배(4.8rs)에서 자른다(광선 추적 값 6.5rs는 모자처럼 높이 솟았다).
    b0[:] = SHADOW + 0.22
    b1 = np.maximum(np.minimum(b1, 4.8), b0 + 0.40)
    out = np.linspace(0.0, 2 * math.pi, count + 1)
    wrap = np.concatenate([psis, [2 * math.pi]])
    r0 = np.interp(out, wrap, np.concatenate([b0, b0[:1]]))
    r1 = np.interp(out, wrap, np.concatenate([b1, b1[:1]]))
    print(f"GRAVITY_RING count={count} top=({r0[count // 4]:.2f}..{r1[count // 4]:.2f}) "
          f"side=({r0[0]:.2f}..{r1[0]:.2f}) bottom=({r0[3 * count // 4]:.2f}..{r1[3 * count // 4]:.2f})rs")
    return out, r0, r1


def ring(count):
    """원반 뒷면 빛이 그림자를 한 바퀴 감싸는 닫힌 고리 띠(시선에 수직, 중심을 지나는 평면).
    UV0 = (반경 비율 0 안 → 1 바깥, ψ/2π 0 → 1). k = 0과 k = count는 위치가 같고 UV.y만 0/1이라 셰이더의
    정수 주기 함수가 이음매 없이 이어진다."""
    piece = kit.Piece()
    psis, r0, r1 = ring_profile(count)
    toward = TILT @ TOWARD
    rows = []
    for k, psi in enumerate(psis):
        u = k / count
        direction = Vector((math.cos(psi), 0.0, 0.0)) + UP * math.sin(psi)
        row = []
        for f, b in ((0.0, r0[k]), (1.0, r1[k])):
            row.append(piece.add(to_object(direction * b), (ARC, 0.5, 0.0, 1.0), (f, u), normal=toward))
        rows.append(row)
    for a, b in zip(rows, rows[1:]):
        piece.quad(a[0], b[0], b[1], a[1])
    return piece


def lens_disc(count):
    """실시간 슈바르츠실트 렌즈 껍질(Phase 2 2차 반려 수정). 블랙홀 중심을 지나고 시선에 수직인 원판이다.
    셰이더가 몸체를 시선에 고정하므로 반지름 9rs 구 껍질의 화면 투영과 같은 원을 덮고, 앞·뒤 면이 겹치지 않아
    픽셀마다 장면 색을 한 번만 읽는다. 중심에 정점을 모으지 않고 칸마다 중심 정점을 따로 둔 부채꼴이라
    UV가 퇴화하지 않는다(MikkTSpace 접선이 유한하다).
    UV0 = (반경 비율 0 중심 → 1 가장자리, ψ/2π). 셰이더가 UV.x로 가장자리에서 왜곡과 알파를 0으로 녹인다."""
    piece = kit.Piece()
    toward = TILT @ TOWARD
    for k in range(count):
        a0, a1 = 2 * math.pi * k / count, 2 * math.pi * (k + 1) / count
        rim = []
        for a, u in ((a0, k / count), (a1, (k + 1) / count)):
            direction = Vector((math.cos(a), 0.0, 0.0)) + UP * math.sin(a)
            rim.append(piece.add(to_object(direction * LENS_RS), (LENS, 0.5, 0.0, 1.0), (1.0, u), normal=toward))
        center = piece.add(to_object((0.0, 0.0, 0.0)), (LENS, 0.5, 0.0, 1.0), (0.0, (k + 0.5) / count), normal=toward)
        # 고리와 같은 감김(ψ 증가 방향 = 화면 반시계)이라 카메라 쪽에서 앞면이다.
        piece.tri(center, rim[0], rim[1])
    return piece


def build(lod):
    sub, around, radial, ring_count, lens_count = LODS[lod]
    # 렌즈 원판이 먼저 휜 배경을 깔고, 그 위에 지평선 구 → 원반 뒤쪽 절반 → 고리 → 앞쪽 절반 순서로 그린다.
    # 렌즈 고리는 원반 뒤쪽의 휜 상이라 뒤쪽 절반 위에 덮이고, 앞쪽 절반은 고리의 좌우·아래(2차 상)를 덮는다.
    return [lens_disc(lens_count), horizon(sub), disk(around, radial, True), ring(ring_count), disk(around, radial, False)]


print(f"GRAVITY_FRAME pitch={CAMERA_PITCH:.2f} tilt={DISK_TILT:.2f} rs={RS_METERS:.4f}m shadow={SHADOW * RS_METERS:.4f}m")
kit.reset()
for name in LODS:
    kit.export(build(name), name, OUT, "GRAVITY")
