"""중력(style 11) 블랙홀 렌즈 룩업 텍스처를 오프라인으로 굽는다.

실행: python Tools/Art/bake_gravity_lens.py
출력: client/Assets/_Project/Art/Elements/Gravity/GravityLensLut.png (256x256, RGBA 16비트, 선형)

모델
- 슈바르츠실트 블랙홀의 빛 경로를 3차원에서 RK4로 적분한다. 단위는 슈바르츠실트 반경 rs = 1.
  가속도 a = -1.5 * h^2 * x / r^5 (h = |x × v|)는 슈바르츠실트 널 측지선의 궤적 모양과 정확히 같다.
  (CC0 godotshaders "Black Hole Shader"의 편향식 la = -1.5 rs p / r^4 계열을 시선 고정 오프라인 계산으로 바꾼 것)
- 관찰자는 무한히 먼 정사영 카메라다. 원반면(y = 0) 위 INCLINATION_DEG만큼 올라간 방향에서 본다.
  화면 좌표(bx, by)는 충격 매개변수(rs 단위)이고 판 좌표 q = b / FIELD_RS 이다.
- 원반은 반경 DISK_IN_RS ~ DISK_OUT_RS의 얇은 판이다. 광선이 처음 원반면을 지나는 점을 기록한다.
  처음 교차만 쓰므로 앞면 띠, 그림자 위로 휘는 뒷면 호(1차 상), 아래쪽 고리(2차 상)가 저절로 생긴다.
- 원반을 지나지 못하고 빠져나간 광선은 블랙홀 뒤 SOURCE_PLANE_RS 거리의 배경 평면에 닿는 위치를 기록한다.

채널 인코딩 (셰이더 ElementCosmicGravity.hlsl과 반드시 같이 바꾼다)
- R = 원반 교차점 x / DISK_ENCODE_RS * 0.5 + 0.5   (x: 화면 오른쪽 방향 원반 좌표)
- G = 원반 교차점 z / DISK_ENCODE_RS * 0.5 + 0.5   (z: 카메라에서 멀어지는 방향 원반 좌표)
      반경·방위각 대신 직교 좌표를 넣어 방위각 이음매 없이 쌍선형 보간된다. 반경 r = length(xz), φ = atan2(z, x).
      원반에 닿지 않은 텍셀은 이웃 값으로 채워 가장자리 보간이 r = 0으로 끌려가지 않게 한다.
- B = 원반 덮임률(3x3 초표본 평균, 0..1). 원반 가장자리 안티에일리어싱과 가시성 마스크.
- A = 배경 평면의 부호 있는 반경 좌표 s / FIELD_RS * 0.5 + 0.5 (0.5 = 중심).
      슈바르츠실트 렌즈는 화면에서 순수 반경 방향이므로 스칼라 하나로 충분하다.
      편향이 없으면 s = |b|, 아인슈타인 고리 안쪽에서는 부호가 뒤집힌다. 그림자(포획 광선)는 0.5.
- 사건의 지평선 그림자와 광자 고리는 원형이므로 셰이더가 반경 SHADOW_Q로 해석적으로 그린다.
"""
import math
import struct
import zlib
from pathlib import Path

import numpy as np

SIZE = 256
SUPERSAMPLE = 3
FIELD_RS = 9.5            # 판 좌표 |q| = 1에 해당하는 충격 매개변수(rs)
INCLINATION_DEG = 14.0    # 원반면 위 카메라 고도
DISK_IN_RS = 3.0          # ISCO = 3 rs
DISK_OUT_RS = 9.0
DISK_ENCODE_RS = 10.0
SOURCE_PLANE_RS = 12.5    # 블랙홀 뒤 배경 평면 거리
START_RS = 60.0
ESCAPE_RS = 70.0
MAX_STEPS = 3000
CRITICAL_B = 1.5 * math.sqrt(3.0)  # 그림자 반경 = 광자구의 충격 매개변수

OUTPUT = Path(__file__).resolve().parents[2] / "client/Assets/_Project/Art/Elements/Gravity/GravityLensLut.png"


def accel(x, h2):
    r2 = np.einsum("ij,ij->i", x, x)
    return -1.5 * (h2 / (r2 * r2 * np.sqrt(r2)))[:, None] * x


def trace(bx, by):
    """광선별 (원반 hit 여부, 원반 x, z, 배경 s)를 돌려준다."""
    inc = math.radians(INCLINATION_DEG)
    toward_camera = np.array([0.0, math.sin(inc), -math.cos(inc)])
    right = np.array([1.0, 0.0, 0.0])
    up = np.cross(right, toward_camera)  # (0, cos i, sin i)
    n = bx.size
    x = START_RS * toward_camera + bx[:, None] * right + by[:, None] * up
    v = np.tile(-toward_camera, (n, 1))
    h2 = np.einsum("ij,ij->i", *(np.cross(x, v),) * 2)

    hit = np.zeros(n, bool)
    disk = np.zeros((n, 2))
    source = np.zeros(n)
    active = np.arange(n)
    for _ in range(MAX_STEPS):
        if active.size == 0:
            break
        xa, va, ha = x[active], v[active], h2[active]
        r = np.linalg.norm(xa, axis=1)
        # 빛 근처에서는 촘촘히, 멀리서는 크게 걷는다. 광자구 근처의 여러 바퀴도 놓치지 않는다.
        dt = (np.clip(0.035 * r, 0.02, 2.0))[:, None]
        k1v = accel(xa, ha); k1x = va
        k2v = accel(xa + 0.5 * dt * k1x, ha); k2x = va + 0.5 * dt * k1v
        k3v = accel(xa + 0.5 * dt * k2x, ha); k3x = va + 0.5 * dt * k2v
        k4v = accel(xa + dt * k3x, ha); k4x = va + dt * k3v
        xn = xa + dt / 6.0 * (k1x + 2 * k2x + 2 * k3x + k4x)
        vn = va + dt / 6.0 * (k1v + 2 * k2v + 2 * k3v + k4v)

        # 원반면 교차: y 부호가 바뀐 구간을 선형 보간한다.
        crossed = (xa[:, 1] * xn[:, 1] < 0.0) & ~hit[active]
        if crossed.any():
            f = xa[crossed, 1] / (xa[crossed, 1] - xn[crossed, 1])
            point = xa[crossed] + f[:, None] * (xn[crossed] - xa[crossed])
            radius = np.hypot(point[:, 0], point[:, 2])
            on_disk = (radius >= DISK_IN_RS) & (radius <= DISK_OUT_RS)
            ids = active[crossed][on_disk]
            hit[ids] = True
            disk[ids] = point[on_disk][:, [0, 2]]

        x[active], v[active] = xn, vn
        rn = np.linalg.norm(xn, axis=1)
        captured = rn < 1.02
        escaped = (rn > ESCAPE_RS) & (np.einsum("ij,ij->i", xn, vn) > 0.0)
        if escaped.any():
            ids = active[escaped]
            source[ids] = background_coordinate(x[ids], v[ids], toward_camera, right, up, bx[ids], by[ids])
        active = active[~(captured | escaped)]
    # 남은 광선은 광자구를 계속 도는 경계 광선이다. 그림자로 취급한다(source = 0).
    return hit, disk, source


def background_coordinate(x, v, toward_camera, right, up, bx, by):
    """빠져나간 광선이 뒤 배경 평면에 닿는 점을 화면 반경 방향의 부호 있는 좌표로 바꾼다."""
    plane = -SOURCE_PLANE_RS * toward_camera
    along = np.einsum("ij,j->i", v, toward_camera)
    away = along < -0.05
    t = np.where(away, np.einsum("ij,j->i", plane - x, toward_camera) / np.where(away, along, -1.0), 0.0)
    p = x + t[:, None] * v
    sx, sy = p @ right, p @ up
    b = np.hypot(bx, by) + 1e-9
    s = (sx * bx + sy * by) / b
    # 카메라 쪽으로 되돌아온 광선은 가장 크게 휜 값으로 고정한다.
    s = np.where(away, s, -FIELD_RS)
    return np.clip(s, -FIELD_RS, FIELD_RS)


def dilate(values, mask, passes=6):
    """원반 밖 텍셀을 가까운 원반 값으로 채워 쌍선형 보간이 가장자리에서 튀지 않게 한다."""
    values, mask = values.copy(), mask.copy()
    for _ in range(passes):
        total = np.zeros_like(values)
        count = np.zeros(mask.shape)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                m = np.roll(np.roll(mask, dy, 0), dx, 1)
                total += np.roll(np.roll(values, dy, 0), dx, 1) * m[..., None]
                count += m
        fill = ~mask & (count > 0)
        values[fill] = total[fill] / count[fill][:, None]
        mask = mask | fill
    return values


def bake():
    # PNG 첫 행이 q.y = +1(위)이다. Unity는 PNG 위쪽을 v = 1로 가져온다.
    offsets = (np.arange(SUPERSAMPLE) + 0.5) / SUPERSAMPLE
    fine = (np.arange(SIZE)[:, None] + offsets[None, :]).ravel() / SIZE * 2.0 - 1.0
    qx, qy = np.meshgrid(fine, -fine)
    hit, disk, source = trace(qx.ravel() * FIELD_RS, qy.ravel() * FIELD_RS)

    shape = (SIZE, SUPERSAMPLE, SIZE, SUPERSAMPLE)
    hits = hit.reshape(shape)
    coverage = hits.mean(axis=(1, 3))
    # 한 텍셀에 앞면 띠와 뒷면 호가 같이 걸리면 평균이 엉뚱한 반경이 된다.
    # 중심 초표본을 우선하고, 없으면 처음 맞은 초표본 하나의 좌표를 쓴다.
    order = sorted(range(SUPERSAMPLE * SUPERSAMPLE), key=lambda k: k != SUPERSAMPLE * SUPERSAMPLE // 2)
    per_texel = hits.transpose(0, 2, 1, 3).reshape(SIZE, SIZE, -1)[..., order]
    points = disk.reshape(shape + (2,)).transpose(0, 2, 1, 3, 4).reshape(SIZE, SIZE, -1, 2)[..., order, :]
    pick = per_texel.argmax(axis=2)
    disk_xz = np.take_along_axis(points, pick[..., None, None], axis=2)[..., 0, :]
    disk_xz = dilate(disk_xz, coverage > 0.0)
    source_q = source.reshape(shape).mean(axis=(1, 3)) / FIELD_RS

    rgba = np.empty((SIZE, SIZE, 4))
    rgba[..., 0:2] = disk_xz / DISK_ENCODE_RS * 0.5 + 0.5
    rgba[..., 2] = coverage
    rgba[..., 3] = source_q * 0.5 + 0.5
    return np.clip(rgba, 0.0, 1.0)


def write_png16(path, rgba):
    data = np.round(rgba * 65535.0).astype(">u2")
    raw = b"".join(b"\x00" + row.tobytes() for row in data.reshape(rgba.shape[0], -1))

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))

    header = struct.pack(">IIBBBBB", rgba.shape[1], rgba.shape[0], 16, 6, 0, 0, 0)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def read_png16(path):
    blob = path.read_bytes()
    width, height = struct.unpack(">II", blob[16:24])
    pos, idat = 8, b""
    while pos < len(blob):
        length = struct.unpack(">I", blob[pos:pos + 4])[0]
        if blob[pos + 4:pos + 8] == b"IDAT":
            idat += blob[pos + 8:pos + 8 + length]
        pos += 12 + length
    rows = np.frombuffer(zlib.decompress(idat), np.uint8).reshape(height, -1)
    assert (rows[:, 0] == 0).all(), "필터 없는 행만 지원"
    return rows[:, 1:].copy().view(">u2").reshape(height, width, 4) / 65535.0


def check(rgba):
    """룩업이 퇴화하지 않았는지 확인하고 채널 통계를 출력한다."""
    for i, name in enumerate("RGBA"):
        c = rgba[..., i]
        print(f"{name}: min {c.min():.4f} max {c.max():.4f} mean {c.mean():.4f}")
    coverage = rgba[..., 2]
    covered = coverage > 0.5
    radius = np.hypot(rgba[..., 0] - 0.5, rgba[..., 1] - 0.5)[covered] * 2.0 * DISK_ENCODE_RS
    print(f"disk coverage {covered.mean():.3f}, hit radius {radius.min():.2f}..{radius.max():.2f} rs")
    assert 0.05 < covered.mean() < 0.6
    assert DISK_IN_RS - 0.2 < radius.min() and radius.max() < DISK_OUT_RS + 0.2
    # 중심은 그림자(원반 없음, 포획), 중심 바로 아래는 그림자를 가로지르는 앞면 띠다.
    center = SIZE // 2
    assert coverage[center, center] == 0.0 and abs(rgba[center, center, 3] - 0.5) < 1e-3
    below = center + int(1.5 / FIELD_RS * SIZE / 2)
    assert coverage[below, center] > 0.5
    # 바깥으로 갈수록 휘는 정도가 줄어 배경 좌표가 같은 쪽(양수)에 남는다.
    edge_s = (rgba[center, -1, 3] - 0.5) * 2.0
    assert 0.4 < edge_s < 1.0, edge_s
    print(f"shadow radius (q) {CRITICAL_B / FIELD_RS:.4f}")


if __name__ == "__main__":
    lut = bake()
    write_png16(OUTPUT, lut)
    readback = read_png16(OUTPUT)
    assert np.abs(readback - lut).max() < 1.0 / 65535.0
    check(readback)
    print(f"wrote {OUTPUT}")
