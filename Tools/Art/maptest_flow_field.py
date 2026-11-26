"""굽은 용암길의 높이·유향·노출된 바닥을 같은 미터 좌표에서 계산한다."""

import json
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.spatial import cKDTree


# 지류 끝은 본류의 경유점과 공유한다. 좌표가 이어지는 지점에서 층이 겹치고 흐름이 합쳐진다.
PATHS = [
    [(-70,1510),(122,1457),(264,1305),(420,1248),(536,1090),(638,964),(725,925),(774,878),(810,852),(838,842),(869,830),(909,798),(947,767),(1051,755),(1174,705),(1250,624),(1345,532),(1328,398),(1392,289),(1398,192),(1430,150),(1508,119),(1607,146),(1735,103)],
    [(-60,575),(99,568),(231,517),(378,466),(510,428),(650,370),(773,331),(872,346),(944,371),(980,355),(1038,334),(1161,319),(1251,358),(1328,398)],
    [(380,1740),(368,1649),(395,1551),(483,1411),(501,1262),(536,1090)],
    [(-50,1024),(121,1075),(263,1012),(395,1020),(531,963),(638,964)],
    [(907,1740),(905,1585),(833,1457),(859,1335),(785,1199),(754,1088),(783,967),(774,878)],
    [(1218,1728),(1136,1594),(1082,1433),(1008,1372),(950,1240),(1007,1097),(977,948),(909,798)],
    [(1708,1348),(1577,1293),(1488,1200),(1385,1160),(1381,1013),(1326,882),(1257,781),(1174,705)],
    [(1698,862),(1583,808),(1501,699),(1418,652),(1345,532)],
    [(-55,175),(86,194),(214,240),(327,260),(424,338),(510,428)],
    [(334,-41),(398,82),(536,128),(656,217),(773,331)],
    [(771,-37),(861,105),(930,185),(993,227),(1038,334)],
    [(1735,452),(1610,422),(1548,338),(1482,324),(1392,289)],
    [(1355,1722),(1428,1562),(1390,1430),(1441,1306),(1488,1200)],
    [(-65,373),(52,280),(125,272),(214,240)],
    [(1470,-65),(1544,47),(1628,156),(1600,241),(1548,338)],
]

# (위치, 앞뒤 길이, 반폭, 돌다리까지의 거리). 홈이 넓어지는 곳은 실제 유로 위에만 배치한다.
OPENINGS = {
    0: [(269,1304,36,3.3,8),(638,964,32,3.1,-8),(838,842,45,3.75,12),
        (1051,755,34,3.1,9),(1250,624,38,3.1,-8)],
    1: [(231,517,36,3.0,9),(510,428,26,2.8,7),(1161,319,31,2.9,-8)],
    2: [(483,1411,34,3.1,8)], 3: [(263,1012,33,3,7)],
    4: [(833,1457,30,3.2,8),(754,1088,34,2.7,-8)],
    5: [(1008,1372,32,2.8,9),(977,948,31,2.9,7)], 6: [(1381,1013,36,3.6,10)],
    7: [(1501,699,30,2.7,7)], 8: [(214,240,32,3.0,-8)],
    9: [(536,128,29,2.9,9)], 10: [(930,185,31,2.8,8)],
    11: [(1548,338,27,2.8,8)], 12: [(1390,1430,33,3.1,8)],
}


def smooth(value):
    v = np.clip(value,0,1)
    return v*v*(3-2*v)


def sample_path(anchors):
    points = np.asarray(anchors,dtype=np.float64)
    pieces = []
    for i,(a,b) in enumerate(zip(points,points[1:])):
        p0,p3 = points[max(0,i-1)],points[min(len(points)-1,i+2)]
        t = np.linspace(0,1,max(4,round(np.linalg.norm(b-a)/1.5)),endpoint=False)[:,None]
        pieces.append(0.5*(2*a + (-p0+b)*t +(2*p0-5*a+4*b-p3)*t*t+(-p0+3*a-3*b+p3)*t*t*t))
    xy = np.concatenate(pieces+[points[-1:]])
    delta = np.gradient(xy,axis=0)
    tangent = delta / np.linalg.norm(delta,axis=1)[:,None]
    length = np.r_[0,np.cumsum(np.linalg.norm(np.diff(xy,axis=0),axis=1))]
    return xy, tangent.astype(np.float32), length.astype(np.float32)


def paint_cold_fronts(x,z,height,fold,ash,seam_heat,floor,semantic,tx,tz):
    """외곽에선 암판 앞이 밀려 주름지고, 통로에선 두 암판의 높이가 어긋나며 남북 틈이 난다."""
    for cx,cz in [(1430,150),(980,355)]:
        box = np.s_[cz-83:cz+84,cx-108:cx+109]
        xx,zz = x[box]-cx,z[box]-cz
        margin = (1-smooth((np.abs(xx)-47)/50))*(1-smooth((np.abs(zz)-32)/40))
        old = height[box]
        active = np.zeros_like(xx)
        pocket = np.zeros_like(xx)
        if cx==1430:
            # 한쪽으로 밀려난 네 개의 둥근 선단. 양옆이 다른 길이에서 재에 묻힌다.
            bend = 0.012*(zz+6)**2 + 0.12*zz + 1.75*np.sin(zz/12) + 0.68*np.sin(zz/4.8)
            d = xx+bend
            relief = 0.42 + 0.21*np.sin(xx/27-zz/19)
            folds = np.full_like(xx,0.14)
            soil = 0.38+0.08*np.cos(zz/15+xx/24)
            for i,(lip,width,amplitude,low,high) in enumerate([(-24,4.9,1.25,-38,46),(-10,4.1,1.02,-45,33),
                                                              (5,4.7,1.52,-29,44),(25,5.4,1.28,-47,29)]):
                edge = d-lip-1.7*np.sin(zz/(11+i*3)+i*1.6)
                body = smooth((zz-low)/11)*smooth((high-zz)/13)
                roll = np.exp(-(edge/np.where(edge>0,width*.77,width*1.38))**2)*body
                relief += amplitude*roll
                folds = np.maximum(folds,roll*(.84+.12*np.cos(zz/13+i)))
                soil += .20*body*np.exp(-((edge-4.6)/3.4)**2)-.24*roll
                if i<3:
                    station = [14,-11,21][i]
                    slit = np.exp(-((zz-station)/[3.2,2.3,3.8][i])**2 - ((edge-4.7)/1.09)**2)
                    pocket = np.maximum(pocket,.57*slit)
                    relief -= .18*slit
            paint_height = .25*old+relief
            strata = np.clip(.79+.20*folds,0,1)
            dx = np.ones_like(xx)
            dz = .024*(zz+6)+.12+.146*np.cos(zz/12)+.14*np.cos(zz/4.8)
            active[:] = pocket
        else:
            bend = .17*zz+3.25*np.sin(zz/11)+.75*np.sin(zz/4.5)
            across = xx-bend
            west = across+4.2+1.8*np.sin(zz/12+.4)
            east = across-5.0+1.3*np.sin(zz/8-.65)
            # 왼쪽 장판은 남쪽까지 뻗고 오른쪽 판은 먼저 끝나므로 두 턱을 동시에 따라갈 수 없다.
            west_end = smooth((zz+50+.15*xx)/15)*smooth((32-zz-.17*xx)/15)
            east_end = smooth((zz+25-.27*xx)/13)*smooth((54-zz+.10*xx)/15)
            slab_w = (1-smooth((west+1.7)/4.8))*west_end
            slab_e = smooth((east+2.3)/5.7)*east_end
            lower_step = (1-smooth((west+13+.15*zz)/4.9))*west_end
            west_roll = np.exp(-((west+2.5)/2.6)**2)*west_end
            east_roll = np.exp(-((east-3.1)/3.2)**2)*east_end
            taper = smooth((zz+20)/8)*smooth((15-zz)/10)
            width = .89+.33*np.sin(zz/5.7)+.19*np.sin(zz/2.3)
            active = .85*taper*(1-smooth((np.abs(across)-width*.56)/(1.05+width*.35)))
            active *= .72+.28*np.cos(zz/5.6)
            pocket = .42*np.exp(-((across-.65)/.96)**2-((zz-21)/2.6)**2)
            active = np.maximum(active,pocket)
            paint_height = (.24*old+.46+.19*np.sin(xx/26+zz/22)+1.27*slab_w+.78*slab_e+
                            .53*lower_step+.40*west_roll+.38*east_roll-.48*taper*np.exp(-(across/2.65)**2))
            folds = .14+.65*west_roll+.57*east_roll+.30*np.exp(-((west+13+.15*zz)/3.4)**2)*west_end
            soil = .21+.24*np.exp(-((west-1.6)/3.9)**2)+.15*np.exp(-((east+1.8)/3.2)**2)-.11*west_roll
            strata = .57+.13*np.maximum(west_roll,east_roll)
            dx = .17+(3.25/11)*np.cos(zz/11)+(.75/4.5)*np.cos(zz/4.5)
            dz = np.ones_like(xx)
        length = np.hypot(dx,dz)
        old[:] = old*(1-margin)+paint_height*margin
        fold[box] = fold[box]*(1-margin)+np.clip(folds,0,1)*margin
        ash[box] = ash[box]*(1-margin)+np.clip(soil,0,1)*margin
        seam_heat[box] *= 1-margin*.98
        floor[box] = floor[box]*(1-margin)+active*margin
        semantic[box] = semantic[box]*(1-margin)+strata*margin
        tx[box] = tx[box]*(1-margin)+dx/length*margin
        tz[box] = tz[box]*(1-margin)+dz/length*margin


def bake_flow(x,z,height,fold,ash,seam_heat):
    tx = 0.44*np.cos(z/537+x/678)+0.62
    tz = -0.40+0.30*np.sin(x/425-z/473)
    semantic = np.zeros_like(x)
    floor = np.zeros_like(x)
    previous_band = np.zeros_like(x)
    # 확정된 본진의 외곽판과 분화구, 횡단부는 원래 위치·높이·표면을 보존한다.
    preserve = 1-(1-smooth((np.abs(x-660)-58)/21))*(1-smooth((np.abs(z-355)-40)/19))
    network = []
    for order,anchors in enumerate(PATHS):
        path,tangent,meters = sample_path(anchors)
        network.append(path)
        tree = cKDTree(path)
        lo = np.maximum(np.floor(path.min(axis=0)-118).astype(int),0)
        hi = np.minimum(np.ceil(path.max(axis=0)+119).astype(int),x.shape[0])
        for start in range(lo[1],hi[1],72):
            box = np.s_[start:min(hi[1],start+72),lo[0]:hi[0]]
            xx,zz = x[box],z[box]
            pair = np.stack([xx,zz],axis=-1)
            distance,index = tree.query(pair,workers=1)
            v = tangent[index]
            off = (pair-path[index]).astype(np.float32)
            u = meters[index] + np.sum(off*v,axis=-1)
            d = -off[...,0]*v[...,1]+off[...,1]*v[...,0]
            # 구간 끝으로 갈수록 폭과 표고가 함께 가늘어진다. 화면 밖 무한 직선을 방지한다.
            width = (39 if order in (0,1) else 32) + 9*np.sin(u/97+order) + 6*np.sin(u/43+order*.6)
            band = (1-smooth((distance.astype(np.float32)-width*.55)/(width+26)))*preserve[box]
            end = smooth((u+8)/38)*smooth((meters[-1]+10-u)/37)
            band *= end
            if not np.any(band):
                continue
            join = np.minimum(previous_band[box],band)
            previous_band[box] = np.maximum(previous_band[box],band)
            # 판의 선단은 일직선 등고선이 아니라 흐름 중심에서 먼저 밀리고 양옆에서 감긴다.
            spread = d/width
            displacement = 6.8*np.sin(u/59+order*.8)+2.0*np.sin(u/21+order*.5)
            across = d-displacement
            front_phase = (u + 0.011*across**2 + 4*np.sin(across/9+u/100) + 5*np.sin(u/43)) / 8.1
            ends = smooth((np.abs(spread)-0.18)/0.79)
            bunch = (0.5+0.5*np.sin(front_phase))**4
            fire_front = np.exp(-((np.abs(across)-width*.68-2.0*np.sin(u/12))/5.5)**2)
            top = 0.56 + 0.83*np.exp(-(across/(width*.84))**4) + 0.71*bunch*(0.38+0.62*ends)
            top += 0.35*fire_front + 0.37*join + 0.13*np.sin(u/37+across/7)
            height[box] = height[box]*(1-0.64*band)+top*band
            fold[box] = np.clip(fold[box]*(1-0.57*band)+band*(0.12+0.55*bunch*ends+0.25*fire_front),0,1)
            ash[box] = np.clip(ash[box]*(1-0.49*band)+band*(0.08+0.25*ends*(1-bunch)),0,1)
            seam_heat[box] *= 1-band*.80
            tx[box] = tx[box]*(1-band*.87)+v[...,0]*band*.87
            tz[box] = tz[box]*(1-band*.87)+v[...,1]*band*.87
            semantic[box] = np.maximum(semantic[box],band*(0.34+0.36*join+0.10*ends))
            for cx,cz,run,half,bridge in OPENINGS.get(order,[]):
                if not (start-run-12 < cz < start+72+run+12):
                    continue
                s0 = meters[tree.query((cx,cz))[1]]
                along = u-s0
                if not np.any(np.abs(along)<run*1.25):
                    continue
                offset = 0.72*np.sin(along/5.5) + 0.40*np.sin(along/2.9) + 0.57*np.sin(along/12)
                cross = d-offset
                width_here = half*(1+0.16*np.sin(along/4.8)+0.17*np.sin(along/12.4))
                # 양안의 불규칙한 턱 사이에 넓고 낮은 바닥을 둔다. 석교를 지나는 부분에서는 높이도 복원한다.
                limit = smooth((run-np.abs(along))/(run*.44))
                stone = 1-smooth((np.abs(along-bridge)-2.0)/4.5)
                if (cx,cz)!=(838,842):
                    style = (cx+cz+round(half*10))%5
                    width_here *= [.54,.79,1.06,.68,.88][style]*(1+.22*np.sin(along/7.3+style))
                    cross -= [1.7,.52,1.0,.65,1.35][style]*np.sin(along/6.6+style)
                    stop = [0.60,.78,.98,.67,.85][style]
                    limit *= smooth((stop*run+along)/(8+style))
                    if style==0:
                        stone *= 0
                    elif style==1:
                        stone = np.maximum(stone,1-smooth((np.abs(along+run*.37)-1.5)/3))
                    elif style==3:
                        stone = 1-smooth((np.abs(along-run*.5)-1.2)/2.8)
                deep = limit*(1-stone)*band
                signed_bank = np.abs(cross)-width_here
                opening = deep*(1-smooth((signed_bank+0.60)/1.45))
                floor[box] = np.maximum(floor[box],opening)
                bank = np.exp(-((signed_bank-1.75)/2.1)**2)
                cut = (1-smooth((signed_bank+0.78)/(3.9+0.36*np.tanh(cross/3))))*deep
                height[box] -= 1.24*cut
                height[box] += 0.25*bank*deep*(1+0.40*np.tanh(cross/2))
                fold[box] = np.clip(fold[box]+0.25*bank*deep,0,1)
                ash[box] = np.clip(ash[box]+stone*limit*np.exp(-(cross/6)**2)*0.22,0,1)
            edge = np.minimum.reduce((xx,zz,x.shape[0]-1-xx,z.shape[0]-1-zz))
            semantic[box] = np.maximum(semantic[box],band*(0.44+0.56*(1-smooth((edge-48)/170)))*ends)
    paint_cold_fronts(x,z,height,fold,ash,seam_heat,floor,semantic,tx,tz)
    norm = np.hypot(tx,tz)
    tx /= np.maximum(norm,0.0001)
    tz /= np.maximum(norm,0.0001)
    # 본진에 기존 암판의 실제 유향을 이어 제어맵에서도 절단선이 생기지 않게 한다.
    hero = 1-preserve
    vx = x-593
    vz = z-387
    n = np.maximum(np.hypot(vx,vz),1)
    tx = tx*(1-hero)+hero*vx/n
    tz = tz*(1-hero)+hero*vz/n
    n = np.maximum(np.hypot(tx,tz),0.0001)
    semantic = np.maximum(semantic,hero*(0.35+0.48*smooth((x-673)/35)))
    return np.stack([0.5+0.5*tx/n,0.5+0.5*tz/n,floor,semantic],axis=-1),network


def write_overview(output,height,atlas,network,strata,settlements):
    from hashlib import sha256
    dz,dx = np.gradient(height)
    light = np.clip(0.61 - dx*1.25 + dz*1.70,0,1)
    # 유향 리본은 밝은 회색, 합류/압축부는 금색, 실제 열린 바닥만 적황색으로 구분한다.
    tone = 28+65*light+29*atlas[...,3]
    pixels = np.stack([tone*1.08,tone*1.01,tone*.95],axis=-1)
    seam = (strata[...,2]*np.exp(-(((strata[...,3]-.5)*12)/.90)**2))[...,None]
    pixels = pixels*(1-seam)+np.array([161,49,43])*seam
    exposed = np.clip(atlas[...,2]*1.3,0,1)[...,None]
    pixels = pixels*(1-exposed)+np.array([255,93,36])*exposed
    image = Image.fromarray(np.uint8(np.clip(pixels,0,255))[::-1]).resize((1008,1008),Image.Resampling.LANCZOS)
    def pt(xz):
        return (float(xz[0])*.60,(1680-float(xz[1]))*.60)
    try:
        font = ImageFont.truetype("malgun.ttf",15)
        heading = ImageFont.truetype("malgunbd.ttf",23)
        korean = True
    except OSError:
        font = ImageFont.load_default(size=15)
        heading = ImageFont.load_default(size=23)
        korean = False
    ink = Image.new("RGBA",image.size)
    lines = ImageDraw.Draw(ink)
    for number,path in enumerate(network):
        lines.line([pt(q) for q in path[::3]],fill=(65,161,153,90 if number<2 else 54),width=2 if number<2 else 1)
        for j in range(28,len(path)-7,66):
            a = np.array(pt(path[j]))
            v = np.array(pt(path[j+6]))-a
            v /= np.linalg.norm(v)
            side = np.array([-v[1],v[0]])
            lines.line((tuple(a-v*4+side*2.6),tuple(a+v*3),tuple(a-v*4-side*2.6)),fill=(165,227,210,220),width=2)
    image.paste(ink,mask=ink.getchannel('A'))
    draw = ImageDraw.Draw(image)
    for site in settlements:
        px,py = pt(site)
        draw.polygon([(px,py-3),(px+3,py),(px,py+3),(px-3,py)],outline='#d9cb9b')
    for site,label,en in [((656,355),'본진','Base'),((838,842),'중앙 합류부','Central opening'),((980,355),'이동 구간','Crossing'),((1430,150),'외곽 압축부','Rim front')]:
        px,py = pt(site)
        draw.ellipse((px-4,py-4,px+4,py+4),outline='#ffe3a5',width=2)
        draw.text((px+7,py-22),label if korean else en,font=font,fill='white',stroke_width=2,stroke_fill='#252627')
    board = Image.new("RGB",(1008,1130),'#232626')
    board.paste(image,(0,58))
    key = ImageDraw.Draw(board)
    key.text((16,12),'화산 평원 · 전역 흐름과 실제 노출부' if korean else 'Volcanic plain / terrain and exposed lava',font=heading,fill='white')
    key.text((655,20),'1,680 × 1,680 m   |   1 m / texel   |   N ↑',font=font,fill='#c3c9c4')
    for px,color,kr,en in [(15,'#85c9bd','곡선과 화살표 · 유로 중심과 진행 방향','Channel and flow direction'),
                            (385,'#ff6b27','주황 · 열려 있는 용암 바닥','Exposed lava floor'),
                            (691,'#e0c0a0','명암 · 실제 높이에서 계산한 음영','Shading from measured elevation')]:
        key.line((px,1082,px+17,1082),fill=color,width=4)
        key.text((px+23,1071),kr if korean else en,font=font,fill='#e1e4de')
    key.polygon([(20,1104),(24,1108),(20,1112),(16,1108)],outline='#d9cb9b')
    key.text((38,1097),'마름모 · 본진 후보 30곳' if korean else '30 settlement candidates',font=font,fill='#e1e4de')
    key.line((385,1108,402,1108),fill='#a1312b',width=4)
    key.text((408,1097),'짙은 적색 · 암판 균열 속 잔열' if korean else 'Residual heat within thin seams',font=font,fill='#e1e4de')
    board.save(output/'flow-overview.png')
    angular = np.hypot(atlas[...,0]*2-1,atlas[...,1]*2-1)
    proj = 1+np.diff(height,axis=0)*25/48
    assert angular.min()>0.999 and proj.min()>0
    stats = {'grid':list(height.shape),'minHeight':float(height.min()),'maxHeight':float(height.max()),
             'minNormalY':float((1/np.sqrt(1+dx*dx+dz*dz)).min()),'minProjectedZ':float(proj.min()),
             'maxSlopeDegrees':float(np.degrees(np.arctan(np.hypot(dx,dz))).max()),
             'pathCount':len(network),'activeFloorPercent':float(np.mean(atlas[...,2]>0.5)*100),
             'heightSha256':sha256((output/'MapTestHeight.png').read_bytes()).hexdigest()}
    (output/'flow-validation.json').write_text(json.dumps(stats,indent=2)+'\n',encoding='utf-8')
