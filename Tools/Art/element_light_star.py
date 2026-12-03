"""빛 원소 본체: 작은 3D 항성(광구 + 광구를 감싸는 황금 플라스마 궤도 리본 4개 + 코로나 판)을 LOD0/LOD1 FBX로 만든다
(Phase 2, 계획서 3.6절. Phase 2 반려 수정 8.6절: 6갈래 평면 빛살 판을 없애고 3D 궤도 리본으로 바꿨다).

실행: "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" --background --factory-startup
      --python Tools/Art/element_light_star.py -- <출력 폴더(기본 client/Assets/_Project/Art/Elements/Light)>

면 순서: 광구 → 코로나 판 → 궤도 리본. 셰이더는 광구 뒤로 지나는 리본을 광구 구와의 교차로 가린다.

정점 자료(element_mesh_kit 규약, Unity 좌표)
- Col R: 0.20 광구 / 0.85 궤도 리본 / 0.95 코로나 판. G: 리본별 위상. B: 0 리본 / 1 코로나. A 1.
- 광구 UV0: 구면 좌표. 리본 UV0: (경로 위치 0 → 1, 폭 0 → 1). 코로나 판 UV0: 판 좌표(0~1).
- 리본: 정점 위치 = 중심선 + 법선 × 반폭 × (2·UV.y - 1). UV3.x = 반폭(m). 셰이더가 중심선을 되찾아
  화면을 향하는 띠로 다시 편다(어느 줌·각도에서도 폭이 보이고 끝으로 갈수록 가늘게 녹는다).
- 코로나 판은 물체 xy 평면(z = 0)의 정사각 판이다. 셰이더가 물체 회전과 무관하게 화면 평면으로 펼친다(빌보드).
- LOD1 ≤ 650 tris(광구 320), LOD0 ≤ 2,200 tris(광구 1,280). 수평 반경 ≤ 0.62m.
"""
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import element_mesh_kit as kit  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

PHOTOSPHERE, RIBBON, CORONA = 0.20, 0.85, 0.95
OUT = Path(sys.argv[sys.argv.index("--") + 1]) if "--" in sys.argv else Path("client/Assets/_Project/Art/Elements/Light")
# (광구 세분, 리본 분할)
LODS = {"LightBattle": (3, 28), "LightDetail": (4, 72)}
RADIUS = 0.28
CORONA_HALF = 0.58
RIBBON_HALF_WIDTH = 0.028
# 궤도 리본: (궤도면 기울기°, 궤도면 방위°, 시작 각°, 휘감는 각°, 시작 반경 배율, 끝 반경 배율, 위상)
# 광구를 서로 다른 기울기로 감아 돌며 바깥으로 풀려 나가는 나선이다(03-light 시안의 황금 궤도 빛줄기).
RIBBONS = [(24.0, 10.0, 0.0, 290.0, 1.10, 1.86, 0.13),
           (68.0, 100.0, 140.0, 255.0, 1.12, 1.78, 0.41),
           (47.0, 215.0, 250.0, 270.0, 1.08, 1.82, 0.67),
           (80.0, 300.0, 40.0, 235.0, 1.14, 1.70, 0.89)]


def photosphere(subdiv):
    piece = kit.Piece()
    dirs, tris = kit.ico(subdiv)
    for d in dirs:
        uv = (math.atan2(d.z, d.x) / (2 * math.pi) + 0.5, math.asin(max(-1.0, min(1.0, d.y))) / math.pi + 0.5)
        piece.add(d * RADIUS, (PHOTOSPHERE, 0.5, 0.0, 1.0), uv, normal=d)
    for t in tris:
        piece.tri(*t)
    return piece


def corona(piece):
    """광구 뒤로 번지는 코로나·회절 광채를 그릴 정사각 판(셰이더가 화면 평면으로 펼친다)."""
    half = CORONA_HALF
    ids = [piece.add(Vector((x * half, y * half, 0.0)), (CORONA, 0.0, 1.0, 1.0), (x * .5 + .5, y * .5 + .5), normal=(0, 0, -1))
           for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    piece.quad(ids[0], ids[3], ids[2], ids[1])


def ribbon(piece, tilt, azimuth, start, sweep, r0, r1, phase, segments):
    """기울어진 궤도면 위에서 광구를 휘감으며 바깥으로 풀리는 나선 리본. 양 끝은 폭이 0으로 가늘어진다."""
    turn = Matrix.Rotation(math.radians(azimuth), 3, "Y") @ Matrix.Rotation(math.radians(tilt), 3, "X")
    normal = turn @ Vector((0, 1, 0))
    rows = []
    for j in range(segments + 1):
        t = j / segments
        a = math.radians(start + sweep * t)
        rho = RADIUS * (r0 + (r1 - r0) * t ** 1.3)
        lift = 0.035 * math.sin(math.pi * 1.5 * t + phase * 6.28)
        center = turn @ Vector((rho * math.cos(a), lift, rho * math.sin(a)))
        # 끝은 0에 가깝게 가늘어지되 삼각형이 퇴화하지 않게 1.5mm를 남긴다(MikkTSpace 접선).
        half = max(0.0015, RIBBON_HALF_WIDTH * math.sin(math.pi * t) ** 0.7 * (1.0 - 0.35 * t))
        row = []
        for side in (0.0, 1.0):
            row.append(piece.add(center + normal * half * (2 * side - 1), (RIBBON, phase, 0.0, 1.0), (t, side),
                                 uv3=(half, 0.0), normal=normal))
        rows.append(row)
    for a, b in zip(rows, rows[1:]):
        piece.quad(a[0], b[0], b[1], a[1])


def build(lod):
    sub, segments = LODS[lod]
    plate = kit.Piece()
    corona(plate)
    ribbons = kit.Piece()
    for spec in RIBBONS:
        ribbon(ribbons, *spec, segments)
    return [photosphere(sub), plate, ribbons]


kit.reset()
for name in LODS:
    kit.export(build(name), name, OUT, "LIGHT")
