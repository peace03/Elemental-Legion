"""A안의 1m 격자 높이·지층·유향을 같은 곡선에서 굽는다. NumPy, SciPy, Pillow가 필요하다."""

from pathlib import Path
import json
import math
import sys

import numpy as np
from PIL import Image
from maptest_flow_field import bake_flow, write_overview


ROOT = Path(__file__).resolve().parents[2]
OUTPUT = Path(sys.argv[1]) if len(sys.argv)>1 else ROOT / "client/Assets/_Project/Scenes/Preview"
RULES = json.loads((ROOT / "shared/Data/gamedata.json").read_text(encoding="utf-8"))
SIZE = int(RULES["world"]["mapSize"])
RNG = np.random.default_rng(19112026)


def smooth(value):
    t = np.clip(value, 0, 1)
    return t * t * (3 - 2 * t)


def bell(value):
    return np.exp(-value * value)


def region(cx, cz, radius):
    return np.s_[max(0, int(cz-radius)):min(SIZE+1, int(cz+radius)+2),
                 max(0, int(cx-radius)):min(SIZE+1, int(cx+radius)+2)]


z, x = np.mgrid[:SIZE+1, :SIZE+1].astype(np.float32)
# 넓은 기저암의 결을 굽혀 서로 다른 유입 방향과 바깥쪽 화산재 층을 잇는다.
warp = (8*np.sin(x/31+z/79) + 17*np.sin(x/78-z/113) + 32*np.sin(x/170+z/205))
phase = (z + 0.24*x + 65*np.sin(x/151) + 38*np.sin(z/239) + warp) / 6.8
rim = smooth((245 - np.minimum.reduce([x, z, SIZE-x, SIZE-z])) / 220)
patch = smooth(0.46 + 0.44*np.sin(x/69+z/104) + 0.32*np.cos(z/51-x/155))
height = (0.38*np.sin(x/103+z/133) + 0.28*np.cos(x/76-z/90)
          + 0.13*np.sin(phase) + (0.14+0.52*rim)*patch*np.exp(-3*(1-np.cos(phase))))
fold = 0.10 + (0.13+0.55*rim)*patch*np.exp(-1.8*(1-np.cos(phase)))
ash = 0.12 + 0.26*rim + 0.12*(1+np.sin(phase-1))*patch
signed = np.full_like(x, 6)
heat = np.zeros_like(x)


def lava_lobe(source_x, source_z, length, width, angle, bend, relief, seed):
    """굽은 혀 모양의 암판에 두꺼운 앞턱과 끊어진 압축 주름을 더한다."""
    c, s = np.cos(angle), np.sin(angle)
    box = region(source_x+c*length/2, source_z+s*length/2, length*0.55+width*1.55+12)
    dx, dz = x[box]-source_x, z[box]-source_z
    u = dx*c+dz*s
    v = -dx*s+dz*c
    progress = np.clip(u/length, 0, 1)
    v = v - bend*np.sin(np.pi*progress) - width*0.12*np.sin(u/16+seed)
    width_at_u = width*(0.63+0.5*progress)
    major = (u-length*0.5)/(length*0.5)
    minor = v/width_at_u
    ellipse = np.sqrt(major*major + minor*minor)
    # 암판 끝에서 타원식의 등위 간격이 달라지므로 기울기로 나눠 미터 단위 거리를 얻는다.
    gradient = np.sqrt((2*major/length)**2+(minor/width_at_u)**2)
    dist = (ellipse-1)*ellipse/np.maximum(gradient, 0.001)
    dist += (0.52*np.sin(u/4.6+v/5.3+seed)+0.90*np.sin(u/10.3-v/6.6+seed*0.7))
    front = smooth((progress-0.25)/0.69)
    cover = smooth((4.8-dist)/8.8)
    lip = bell((dist+2.9)/3.8)
    ribs = bell((dist+7.5)/2.1) + 0.45*bell((dist+11.6)/2.2)
    shoulder = front*(0.60+0.35*np.sin(v/14+seed))
    h = height[box]
    field = relief*(0.22 + 0.78*front + 0.38*lip + 0.35*ribs*shoulder)
    h[:] = h*(1-0.36*cover) + field*cover
    fold[box] = np.maximum(fold[box]*(1-cover*0.58), (lip*0.87+ribs*0.64)*shoulder)
    ash[box] = ash[box]*(1-cover*0.54)+relief*0.19*bell((dist-1.0)/3.2)*front
    hot_window = front*smooth(0.36+0.46*np.sin(v/9.1+seed)+0.46*np.cos(u/15+seed))
    hot_window *= smooth((np.cos(v/2.9+u/10+seed)+0.82)/0.74)
    d = dist-0.4
    candidate = hot_window*(1-smooth((np.abs(d)-0.8)/3.2))
    # 새 암판이 앞서 굳은 균열을 덮는다. 부호가 다른 두 경계 사이에서는 B가 0이다.
    heat[box] *= 1-cover*0.98
    exposed = candidate > heat[box]
    signed[box] = np.where(exposed, np.clip(d, -6, 6), signed[box])
    heat[box] = np.maximum(heat[box], candidate)
    h[:] -= (0.12+0.34*front)*bell(d/1.7)*smooth(0.4+hot_window)


# 전체 격자를 흘러간 서로 다른 용암류. 이웃한 분출부 사이에서도 길이·곡률·암판 수가 달라진다.
for row in range(9):
    for col in range(10):
        sx = col*200 - 85 + RNG.uniform(-62, 62)
        sz = row*205 - 30 + RNG.uniform(-58, 58)
        heading = -0.34 + 0.71*np.sin(row*0.73+col*0.54) + RNG.uniform(-0.21, 0.21)
        for spread in np.linspace(-0.57, 0.62, RNG.integers(4, 8)):
            lava_lobe(sx, sz, RNG.uniform(115, 239), RNG.uniform(13, 30),
                      heading+spread, RNG.uniform(-23, 23), RNG.uniform(0.57, 1.45), RNG.uniform(0, 40))

# 중앙에서는 북쪽과 서쪽의 용암류가 엇갈린다. 남동쪽 외곽에는 재가 쌓인 짧은 압축 호가 이어진다.
for source_x, source_z, length, width, angle, bend, relief, seed in [
    (742, 849, 111, 18, -0.23, -6.3, 1.25, 7),
    (745, 855, 108, 12, -0.11, 8.7, 1.40, 3),
    (821, 930, 100, 17, -1.32, 9.6, 1.15, 5),
    (817, 927, 98, 10, -1.45, -4.5, 1.40, 21),
    (1305, 172, 135, 18, -0.26, 9.7, 1.28, 11),
    (1313, 188, 128, 14, -0.23, -8.5, 1.39, 4),
    (1314, 196, 128, 13, -0.24, 7.1, 1.15, 10),
]:
    lava_lobe(source_x, source_z, length, width, angle, bend, relief, seed)

# A안의 왼쪽 위에서 들어오는 넓은 암판과 오른쪽에서 말린 부채꼴 끝을 개별 배치한다.
box = region(655, 355, 105)
blend = (1-smooth((np.abs(x[box]-655)-50)/44))*(1-smooth((np.abs(z[box]-355)-40)/51))
height[box] *= 1-blend
fold[box] = fold[box]*(1-blend)+0.09*blend
ash[box] = ash[box]*(1-blend)+0.13*blend
heat[box] *= 1-blend
for length, width, angle, bend, relief, phase_offset in [
    (110, 11.2, -0.70, 6, 0.78, 2), (105, 13, -0.56, -7, 0.87, 8),
    (115, 12, -0.42, 3.8, 0.94, 11), (107, 12, -0.28, -4, 1.22, 4),
    (99, 13.2, -0.15, 4.1, 1.24, 0), (101, 12, -0.04, -3.1, 0.88, 15),
]:
    lava_lobe(601, 382, length, width, angle, bend, relief, phase_offset)

h, f, a = height[box], fold[box], ash[box]
xx, zz = x[box], z[box]
# 홈 주변의 오래된 암판은 이미 식어서 균열의 불빛이 시안에 표시한 노출부에 집중된다.
heat[box] *= 1-0.96*blend
# 분대가 넘는 등성이는 앞쪽 비탈이 급하고 뒷면이 길게 퍼진다. 분화구 입구와 가장자리는 비대칭이다.
along = xx-672
ridge_line = 364+0.42*along+1.5*np.sin(along/12)-0.003*along**2
across = (zz-ridge_line)/1.10
ridge = bell(across/np.where(across>0, 3.4, 4.5))*bell((along-2)/22)
h += 1.70*ridge
f[:] = np.maximum(f, 0.79*ridge)
cx, cz = xx-676, zz-357
dish = np.sqrt(((cx+0.22*cz)/6.1)**2+((cz-0.12*cx)/3.8)**2)
h += -1.20*bell(dish*1.10)+0.26*bell((dish-1.03)/0.36)*(0.65+0.35*np.tanh(cx/2.9))
a += 0.28*bell(dish*1.22)

along = xx-680
axis = 352-0.54*along+0.48*np.sin(along/2.1)+1.03*np.sin(along/7.5)
tangent = -0.54+0.48/2.1*np.cos(along/2.1)+1.03/7.5*np.cos(along/7.5)
d = (zz-axis)/np.sqrt(1+tangent*tangent)
ends = smooth((along+17)/7)*smooth((22-along)/8)
bridges = 1-0.96*bell((along+6)/1.9)-0.98*bell((along-9)/1.7)
groove = bell(d/2.2)*ends
h -= (0.68+0.43*bridges)*groove
a += 0.13*groove
candidate = ends*bridges*(1-smooth((np.abs(d)-0.85)/3.1))
exposed = candidate > heat[box]
signed[box] = np.where(exposed, np.clip(d, -6, 6), signed[box])
heat[box] = np.maximum(heat[box], candidate)

# 분화구 바닥 일부에만 얇게 갈라진 껍질을 남긴다. 올라온 암판의 안쪽에는 이미 재가 덮였다.
twig_d = (zz-357.25 + 0.30*(xx-678) + 0.22*np.sin((xx-678)*1.8))/1.04
twig = 0.45*bell((xx-678)/1.65)*bell(twig_d/0.95)
twig_visible = twig>heat[box]
signed[box] = np.where(twig_visible, np.clip(twig_d,-6,6),signed[box])
heat[box] = np.maximum(heat[box], twig)

# 대표 구간 외곽은 실제 횡단 경로를 벗어난 곳에서 세 겹으로 끝난다. 암판마다 끝의 곡률과 턱 폭이 다르다.
tip_box = region(690, 358, 38)
tx, tz = x[tip_box], z[tip_box]
tip_fade = smooth((tx-683)/7)*smooth((715-tx)/8)*smooth((tz-329)/10)*smooth((392-tz)/9)
tip_fade *= smooth((np.hypot(tx-682, tz-350)-7)/4)
tip_h = 0.22 + 0.19*np.sin(tx/17+tz/13)
tip_fold = np.full_like(tx, 0.09)
tip_ash = np.full_like(tx, 0.12)
for shelf, shoulder, kink, anchors in [
    (0.97, 1.7, 0.50, [(665,385),(679,385),(691,381),(695,377),(693,374),(686,373),(675,376),(662,378)]),
    (1.30, 2.35, 0.66, [(662,376),(680,373),(692,369),(697,366),(702,364),(702,360),(697,358),(688,359),(675,363),(660,367)]),
    (0.92, 3.0, 0.40, [(657,358),(674,358),(688,353),(698,349),(704,347),(706,344),(702,341),(694,341),(681,344),(668,348),(655,351)]),
]:
    # 접선이 이어지는 닫힌 곡선으로 앞코와 꺾인 옆면을 그린 뒤 실제 미터 거리로 둥근 단면을 만든다.
    vertices = np.array(anchors)
    t = np.linspace(0, 1, 9, endpoint=False)[:,None]
    curve = []
    for i in range(len(vertices)):
        p0,p1,p2,p3 = (vertices[(i+j)%len(vertices)] for j in (-1,0,1,2))
        curve.extend(0.5*((2*p1)+(-p0+p2)*t+(2*p0-5*p1+4*p2-p3)*t**2+(-p0+3*p1-3*p2+p3)*t**3))
    edge_sq = np.full_like(tx, np.inf)
    inside = np.zeros_like(tx, dtype=bool)
    for p, q in zip(curve, curve[1:]+curve[:1]):
        uv = q-p
        proj = np.clip(((tx-p[0])*uv[0]+(tz-p[1])*uv[1])/np.dot(uv,uv), 0, 1)
        edge_sq = np.minimum(edge_sq,(tx-p[0]-uv[0]*proj)**2+(tz-p[1]-uv[1]*proj)**2)
        if abs(uv[1])>1e-7:
            inside ^= ((p[1]>tz)!=(q[1]>tz)) & (tx<p[0]+(tz-p[1])*uv[0]/uv[1])
    edge = np.sqrt(edge_sq)*np.where(inside,-1,1)
    edge += 0.15*np.sin(tx*0.85+tz*0.61) + 0.23*np.sin(tx*0.44-tz*0.52)
    upper = smooth((1.55-edge)/3.35)
    nose = smooth((tx-np.max(vertices[:,0])+13)/10)
    inner_roll = nose*bell((edge+shoulder)/1.25)
    one_side = 0.53+0.47*np.sin(tz/5.8+tx/9.2)
    tip_h = tip_h*(1-upper*0.24)+upper*shelf + kink*inner_roll*one_side
    tip_fold = np.maximum(tip_fold*(1-upper*0.55), 0.23*upper+0.70*inner_roll)
    tip_ash = tip_ash*(1-upper*0.54)+0.35*nose*bell((edge-0.55)/1.25)
local_tip = tuple(slice(part.start-main.start,part.stop-main.start) for part,main in zip(tip_box, box))
tip_h -= ((0.68+0.43*bridges)*groove)[local_tip]
heat[tip_box] = heat[tip_box]*(1-tip_fade)+candidate[local_tip]*tip_fade
height[tip_box] = height[tip_box]*(1-tip_fade)+tip_h*tip_fade
fold[tip_box] = fold[tip_box]*(1-tip_fade)+tip_fold*tip_fade
ash[tip_box] = ash[tip_box]*(1-tip_fade)+tip_ash*tip_fade

flow, network = bake_flow(x, z, height, fold, ash, heat)

# WorldMapLayout의 기본 정원과 열 수에 맞춰 두 정착지 및 후방 거점 바닥을 고른다.
players = RULES["server"]["maxPlayers"]
columns = math.ceil(math.sqrt(players))
spacing = SIZE/(columns+1)
layout = RULES["mainWorldLayout"]
settlements = []
for i in range(players):
    row,col = divmod(i, columns)
    gx, gz = (col+1)*spacing, (row+1)*spacing
    outward = -1 if gx<SIZE/2 or gx==SIZE/2 and row%2==0 else 1
    settlements.extend([(gx+outward*layout["settlementOffset"],gz),(gx-outward*layout["settlementOffset"],gz)])
    for offset in (-layout["settlementOffset"], layout["settlementOffset"], outward*layout["retreatOffset"]):
        px = gx+offset
        box_pad = region(px, gz, 21)
        radius = np.hypot(x[box_pad]-px, z[box_pad]-gz)
        outside = smooth((radius-7.2)/11.8)
        height[box_pad] *= outside
        heat[box_pad] *= outside
        flow[box_pad][...,2] *= outside
        fold[box_pad] *= 0.20+0.80*outside
flat_squad = np.hypot(xx-656, zz-355.5)
squad_fade = smooth((flat_squad-2.5)/5.5)
h *= squad_fade
heat[box] *= squad_fade

# 낮은 순서로 식은 암판 사이에 쌓인 재와 바람에 깎인 잿결을 분리해 평평한 거점에도 표면 변화가 남는다.
wind = z + 0.28*x + 3.2*np.sin(x/18.7+z/29.3) + 1.35*np.sin(x/7.3-z/12.7)
ash_pockets = smooth(0.38 + 0.36*np.sin(x/13.7+z/21.3) + 0.31*np.sin(x/29.3-z/9.9))
ash += ash_pockets*(0.075+0.14*np.exp(-2.9*(1-np.cos(wind/2.35))))

def save_checked(name, pixels):
    path = OUTPUT / name
    tmp = path.with_suffix(".tmp")
    # PNG 상단이 북쪽이다. Unity의 (0,0)과 배열의 [z=0,x=0]은 파일 맨 아래에 대응한다.
    Image.fromarray(pixels[::-1]).save(tmp, format="PNG", compress_level=9)
    with Image.open(tmp) as check:
        assert np.array_equal(np.asarray(check)[::-1], pixels), name
    tmp.replace(path)


dz, dx = np.gradient(height)
slope = np.degrees(np.arctan(np.hypot(dx, dz)))
assert height.min()>-4 and height.max()<5 and np.isfinite(height).all()
assert np.max(np.abs(np.diff(height, axis=0)))<1.1 and np.max(np.abs(np.diff(height, axis=1)))<1.1
assert height[364, 672]>height[368, 667]+0.45 and height[364, 672]>height[357, 676]+1.25
assert height[352, 680]<min(height[349, 680], height[355, 680])-0.22
assert heat[352, 680]>0.85 and abs(signed[352, 680])<0.1 and height[336, 656]==0
height_pixels = np.rint((height+4)/9*65535).astype(np.uint16)
strata = np.stack([fold, ash, heat, 0.5+signed/12], axis=-1)
save_checked("MapTestHeight.png", height_pixels)
save_checked("MapTestStrata.png", np.rint(np.clip(strata, 0, 1)*255).astype(np.uint8))
save_checked("MapTestFlow.png", np.rint(np.clip(flow, 0, 1)*255).astype(np.uint8))
if OUTPUT.resolve() != (ROOT / "client/Assets/_Project/Scenes/Preview").resolve():
    write_overview(OUTPUT,height,flow,network,strata,settlements)
print("height [m]", height.min(), height.max(), "slope [degrees, P95/max]", np.percentile(slope,95), slope.max())
for px, pz in [(656,336),(656,355),(667,368),(672,364),(676,357),(680,352),(683,349)]:
    print((px,pz), "height", round(float(height[pz,px]),3), "slope", round(float(slope[pz,px]),1))
