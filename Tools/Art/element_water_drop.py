"""물 원소 본체: 아래가 무겁게 처진 무중력 물방울 + 위성 방울 3개를 LOD0/LOD1 FBX로 만든다(Phase 2, 계획서 3.4절).

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_water_drop.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/Water)>

형태: 하부 반경 1.0 : 상부 0.85의 처진 물방울과 위쪽의 미세한 꼭지. 주위에 작은 위성 방울 3개.
ElementBody.shader의 WaterDropletCenterOS·WaterDropletRadiusOS는 출력되는 WATER_SPHERE 값(최소제곱 구)과 같아야 한다.

정점 자료(element_mesh_kit 규약, Unity 좌표)
- Col R: 0.20 주 물방울 / 0.85 위성 방울. G: 위성별 위상. B 0. A 1.
- UV0: 구면 좌표(경도, 위도).
- UV2 = 위성 피벗 (x, y)×0.5+0.5, UV3 = (피벗 z×0.5+0.5, 위성 반지름 m). 주 물방울은 (0.5, 0.5)/(0.5, 0).
  셰이더는 위성마다 이 피벗·반지름으로 따로 볼 렌즈를 계산하고, 피벗을 축으로 공전·진동시킨다.
- LOD1 ≤ 500 tris, LOD0 ≤ 1,800 tris. 최대 수평 반경 ≤ 0.62m.
"""
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import element_mesh_kit as kit  # noqa: E402
from mathutils import Vector  # noqa: E402

MAIN, SATELLITE = 0.20, 0.85
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Water")
# (주 물방울 세분, 위성 세분)
LODS = {"WaterBattle": (3, 1), "WaterDetail": (4, 2)}
RADIUS = 0.40
CENTER = Vector((0.0, -0.02, 0.0))
# (피벗, 반지름, 위상)
SATELLITES = [(Vector((0.46, -0.10, 0.27)), 0.062, 0.11),
              (Vector((-0.44, 0.12, 0.25)), 0.050, 0.47),
              (Vector((-0.06, -0.26, -0.52)), 0.056, 0.79)]


def smooth01(x):
    x = max(0.0, min(1.0, x))
    return x * x * (3 - 2 * x)


def drop_radius(d):
    """방향별 반경: 아래 반구 1.0, 위로 갈수록 0.85, 맨 위에 작은 꼭지."""
    return RADIUS * (1.0 - 0.15 * smooth01(d.y) + 0.10 * max(0.0, d.y) ** 18)


def sphere_uv(d):
    return (math.atan2(d.z, d.x) / (2 * math.pi) + 0.5, math.asin(max(-1.0, min(1.0, d.y))) / math.pi + 0.5)


def main_drop(subdiv):
    piece = kit.Piece()
    dirs, tris = kit.ico(subdiv)
    for d in dirs:
        piece.add(CENTER + d * drop_radius(d), (MAIN, 0.5, 0.0, 1.0), sphere_uv(d))
    for t in tris:
        piece.tri(*t)
    return piece


def satellite(pivot, radius, phase, subdiv):
    piece = kit.Piece()
    dirs, tris = kit.ico(subdiv)
    uv2 = (pivot.x * 0.5 + 0.5, pivot.y * 0.5 + 0.5)
    uv3 = (pivot.z * 0.5 + 0.5, radius)
    for d in dirs:
        # 위성도 아래가 조금 무겁다.
        piece.add(pivot + d * radius * (1.0 - 0.1 * smooth01(d.y)), (SATELLITE, phase, 0.0, 1.0), sphere_uv(d), uv2, uv3)
    for t in tris:
        piece.tri(*t)
    return piece


def fit_sphere(points):
    """최소제곱 구(중심, 반지름): |p|² = 2c·p + (r² - |c|²)의 선형 최소제곱."""
    import numpy as np
    a = np.array([[2 * p.x, 2 * p.y, 2 * p.z, 1.0] for p in points])
    b = np.array([p.dot(p) for p in points])
    x, *_ = np.linalg.lstsq(a, b, rcond=None)
    c = Vector(x[:3])
    return c, math.sqrt(x[3] + c.dot(c))


kit.reset()
for name, (main_sub, sat_sub) in LODS.items():
    body = main_drop(main_sub)
    center, radius = fit_sphere([v[0] for v in body.verts])
    print(f"WATER_SPHERE {name} center=({center.x:.4f},{center.y:.4f},{center.z:.4f}) radius={radius:.4f}")
    kit.export([body] + [satellite(p, r, ph, sat_sub) for p, r, ph in SATELLITES], name, OUT, "WATER")
