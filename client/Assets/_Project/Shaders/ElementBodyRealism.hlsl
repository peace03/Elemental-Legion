#ifndef ELEMENTAL_LEGION_BODY_REALISM_INCLUDED
#define ELEMENTAL_LEGION_BODY_REALISM_INCLUDED

struct BodySurface
{
    float3 albedo;
    float3 emission;
    float3 scatter;
    float roughness;
    float alpha;
    float frost;
    float thicknessScale;
    float transmissionFilter;
    float reflectedEdgeWeight;
};

// 픽셀보다 가는 광맥의 폭은 화면 미분으로 정하고, 넓어진 만큼 밝기를 낮춘다.
float BodyLine(float distanceToLine, float width, float footprint)
{
    float filterWidth = max(footprint * .5, .001);
    return (1 - smoothstep(max(0, width - filterWidth), width + filterWidth, distanceToLine))
        * saturate(width / filterWidth);
}

float BodyBands(float phase, float width)
{
    return BodyLine(abs(frac(phase + .5) - .5), width, fwidth(phase));
}

// 꼭짓점의 색은 원본 메시를 만들 때 나눈 물질과 부품을 식별한다.
BodySurface EvaluateElementBody(Varyings input, float3 normal, float3 view, float3 surface,
    float mapRoughness, float time)
{
    BodySurface b = (BodySurface)0;
    b.albedo = _BaseColor.rgb * surface;
    b.roughness = mapRoughness;
    b.alpha = _CoreOpacity;
    b.thicknessScale = 1;
    b.transmissionFilter = 1;
    b.reflectedEdgeWeight = 1;
    float3 p = input.local;
    float2 uv = input.uv;
    float part = input.detail.x;
    float phase = input.detail.y * 6.283;
    float facing = saturate(abs(dot(normal,view)));
    float grain = saturate(dot(surface,float3(.2126,.7152,.0722)));
    float3 primary = _BaseColor.rgb;
    float3 secondary = _SecondColor.rgb;
    float attack = input.action.x;
    float hit = input.action.y;
    float travel = input.action.z;
    float pulse = max(hit,attack*.72);

    if (_Element == 0)
    {
        float sheet = step(.45,part) * (1-step(.78,part));
        float ripple = sin(p.z*12+p.x*7-time*1.3-travel*1.7-attack*1.1) * cos(p.y*10-p.x*4+time*.7);
        float lip = sheet*smoothstep(.17,.40,p.y)*smoothstep(.1,.85,ripple)*_FoamStrength;
        b.thicknessScale = lerp(1.28+.29*ripple,.57+.20*ripple,sheet);
        b.transmissionFilter = 1-lip*.68;
        float ridge = smoothstep(.16,.83,ripple);
        // 어두운 바닥을 굴절하는 깊은 부분에도 물속의 청록색 산란광이 남는다.
        b.scatter = float3(.018,.48,.60)*(.72+.32*ridge)
            + float3(.06,.55,.59)*ridge*hit;
        b.reflectedEdgeWeight = .24+.68*saturate(normal.y*.6-normal.x*.4+.4);
        b.albedo = lerp(lerp(primary,float3(.024,.35,.43),.67)*(.75+.24*ripple),float3(.48,.82,.82),lip);
        b.emission = float3(.016,.20,.24)*(.24+.68*ridge)*(1-facing*.58);
        b.roughness = lerp(clamp(mapRoughness,.035,.22),.35,lip);
        b.alpha *= lerp(.98,.72+.23*(1-facing),sheet);
    }
    else if (_Element == 1)
    {
        // 관의 둘레를 따라 서로 다른 높이로 갈라지며, 아래쪽 안에 밝은 불꽃이 겹친다.
        float height = saturate((p.y+.42)/1.26);
        float curl = sin(p.x*19+p.z*15-height*8+time*3.4);
        float fold = .5+.5*sin(uv.y*12.566+height*7+curl*1.8-time*2.7);
        float tongue = smoothstep(height-.16,height+.12,.23+.70*fold);
        float heat = saturate((1-height)*(.5+.58*fold)+.15*curl);
        b.albedo = primary*.025;
        b.emission = lerp(primary,secondary,smoothstep(.19,.75,heat))
            * (.41+heat*.72+heat*fold*pulse*.49)*_EmissionStrength;
        b.alpha *= tongue * (.43+.53*heat);
        b.roughness = .94;
    }
    else if (_Element == 2)
    {
        float dust = .5+.5*sin(uv.x*24+phase-time*2.1+.8*sin(uv.x*13+time));
        float across = uv.y-.5-.12*sin(uv.x*10+phase-travel);
        float trail = BodyLine(abs(across),.22,fwidth(across));
        float veil = 1-smoothstep(.15,.48,abs(across));
        b.albedo = lerp(float3(.17,.14,.095)*(.65+grain),float3(.51,.48,.38),part);
        b.alpha *= lerp(.85,(veil*.28+trail*.72)*(.57+.42*dust),part);
        b.emission = secondary*trail*part*(.19+.31*dust+.28*pulse*dust)*_EmissionStrength;
        b.roughness = .82;
    }
    else if (_Element == 3)
    {
        float density = saturate(.44+.27*sin(p.x*12+p.y*9-time*.8+phase)
            +.29*cos(p.z*14-p.y*7+sin(p.x*8-time*.6)));
        float relief = saturate(normal.y*.46-normal.x*.29+.38);
        b.albedo = lerp(primary*.33,secondary*.76,density*(.22+.78*relief))
            * (1+.34*relief*density*pulse);
        b.alpha *= smoothstep(.04,.70,density+.21*facing)*(.26+.53*facing);
        b.roughness = .96;
    }
    else if (_Element == 4)
    {
        float bedding = dot(p,float3(-1.8,3.8,2.5))+.16*sin(p.z*12+p.x*4);
        float crossPlane = dot(p,float3(3.3,1.5,-1.9))+.14*sin(p.x*8-p.y*3);
        float fracture = max(BodyBands(bedding,.047+hit*.040),BodyBands(crossPlane,.026+attack*.016)*.67);
        float frostSkin = BodyBands(bedding+.072,.065)*saturate(.48+normal.y*.42);
        float pocket = smoothstep(.38,.85,sin(p.x*13+p.z*8)*cos(p.y*11-p.z*5));
        float cloudy = pocket*(.45+.55*BodyBands(bedding+.16,.19));
        b.frost = saturate(fracture*.88+cloudy*.89+frostSkin*.61);
        b.albedo = lerp(primary*(.63+.24*frac(bedding)),float3(.67,.85,.91),b.frost);
        b.roughness = lerp(clamp(mapRoughness,.045,.25),.60,cloudy);
        b.emission = secondary*(fracture*(.30+pulse*.48)+cloudy*.054+frostSkin*.17)*_EmissionStrength;
        b.transmissionFilter = 1-b.frost*.49;
        b.thicknessScale = .78+.55*frac(crossPlane)+.34*cloudy;
    }
    else if (_Element == 5)
    {
        float bedding = p.y*6.3+p.x*.9-p.z*.66+.17*sin(p.x*8+p.z*5);
        float warmLayer = smoothstep(.12,.71,frac(bedding));
        float mineral = BodyBands(bedding+.10,.038);
        b.albedo = lerp(primary*.65,primary*float3(1.37,1.12,.85),warmLayer)
            * (.18+surface*.97) + float3(.13,.072,.035)*mineral;
        b.roughness = clamp(.67+mapRoughness*.29-mineral*.10,.54,.96);
        b.emission = float3(.36,.19,.074)*mineral*pulse;
    }
    else if (_Element == 6)
    {
        // 이미 갈라져 있는 관의 중심만 희게 남겨 끝이 가늘어 보이도록 한다.
        float wire = smoothstep(.18,.88,facing);
        float flicker = .87+.13*sin(time*21+uv.x*9+phase);
        b.albedo = 0;
        b.emission = lerp(lerp(primary,float3(.48,.39,.91),.60),
            lerp(secondary,float3(.91,.93,1),.77),wire)*_EmissionStrength*flicker;
        b.emission *= 1+pulse*wire*smoothstep(.22,.80,uv.x)*.64;
        b.alpha *= .22+.78*wire;
        b.roughness = .90;
    }
    else if (_Element == 7)
    {
        float ribbon = step(.8,part);
        float openRibbon = 1-step(.09,abs(input.detail.z-.5));
        float filament = BodyLine(abs(uv.y-.48),.14,fwidth(uv.y));
        float tracer = lerp(.58,filament,openRibbon)*lerp(1,.44,uv.x);
        float core = .76+.43*facing*facing;
        b.albedo = 0;
        b.emission = lerp(secondary,float3(1,.94,.76),.65)*_EmissionStrength*lerp(core,.26+.48*tracer,ribbon);
        b.emission *= 1+pulse*lerp(pow(facing,4),tracer,ribbon)*.42;
        b.alpha *= lerp(1,tracer,ribbon);
        b.roughness = .90;
    }
    else if (_Element == 8)
    {
        float prism = step(.4,part);
        float growth = p.y*4.8 + p.x*1.65 - p.z*1.3+.075*sin(p.z*12);
        float zone = smoothstep(.22,.77,frac(growth));
        float ghost = BodyBands(growth+.13,.038);
        float inclusion = ghost*smoothstep(.02,.70,sin(p.x*18+p.y*10)*cos(p.z*9));
        float3 amethyst = lerp(primary*.49,lerp(primary,secondary,.34),zone);
        b.albedo = lerp(surface*.36,amethyst+inclusion*float3(.15,.10,.19),prism);
        b.emission = prism*secondary*(ghost*(.08+.39*pulse)+.09*inclusion)*_EmissionStrength;
        b.roughness = lerp(.86,clamp(mapRoughness*.69,.035,.22),prism);
        b.alpha = lerp(1,b.alpha,prism);
        b.thicknessScale = 1.45-.42*zone;
        b.transmissionFilter = .73-.26*zone;
        b.reflectedEdgeWeight = prism*.60;
    }
    else if (_Element == 9)
    {
        float cleavage = dot(p,float3(1.86,3.76,-.89))+.21*sin(p.x*11+p.z*5)+.09*sin(p.z*17-p.y*9);
        float gap = BodyBands(cleavage,.081);
        float ember = BodyBands(cleavage,.024+.012*hit)*(.68+.32*sin(p.x*12-p.z*7))*(1-part*.75);
        float pores = 1-smoothstep(.05,.26,grain);
        b.albedo = primary*(.11+surface*.97)*(1-.53*gap)*(1-.4*pores);
        b.roughness = clamp(.75+.17*pores+.12*mapRoughness,.71,.97);
        b.emission = lerp(secondary,float3(1,.36,.055),.59)*ember*_EmissionStrength*(1+.77*pulse);
    }
    else if (_Element == 10)
    {
        float disc = step(.8,part);
        float rim = pow(1-facing,1.95);
        float lensArc = smoothstep(-.47,.72,dot(normal,float3(-.54,.71,.42)));
        float offset = uv.y-.46-.09*sin(uv.x*9);
        float thread = BodyLine(abs(offset),.23,fwidth(offset));
        float shoulder = 1-smoothstep(.20,.49,abs(offset));
        float brightArc = pow(saturate(.52+.48*cos(uv.x*6.1+phase)),2);
        float arc = lerp(rim*(.18+.72*lensArc),(.35*shoulder+.65*thread)*(.21+.88*brightArc),disc);
        b.albedo = 0;
        b.emission = lerp(secondary,float3(.53,.30,.81),.48)*arc*_EmissionStrength*(1+pulse*.6);
        b.alpha *= lerp(1,.57*shoulder+.42*thread,disc);
        b.roughness = .74;
    }
    else if (_Element == 11)
    {
        float stream = step(.8,part);
        float nucleus = step(.4,part)*(1-stream);
        float braid = uv.y-.50-.14*sin(uv.x*15+phase-time*.64);
        float silt = BodyLine(abs(braid),.17,fwidth(braid));
        float wisp = BodyLine(abs(braid-.24),.065,fwidth(braid));
        float diffuseDust = 1-smoothstep(.09,.43,abs(braid));
        float dust = saturate((silt+.47*wisp+.32*diffuseDust)*(.77+.23*cos(uv.x*12+phase-time)));
        float3 sand = lerp(secondary,float3(.78,.63,.39),.84);
        b.albedo = lerp(primary*(.28+surface),float3(.021,.017,.012),nucleus);
        b.albedo = lerp(b.albedo,sand*.21,stream);
        b.emission = sand*_EmissionStrength*(dust*stream*(.84+.51*pulse)+nucleus*pow(1-facing,2)*(.27+.20*hit));
        b.alpha *= lerp(1,.34*diffuseDust+.66*dust,stream);
        b.roughness = lerp(max(.61,mapRoughness),.45,nucleus);
    }
    else if (_Element == 12)
    {
        float arc = step(.8,part);
        float center = BodyLine(abs(uv.y-.5),.13,fwidth(uv.y));
        float parallel = BodyLine(abs(abs(uv.y-.5)-.25),.050,fwidth(uv.y));
        float lines = center+.38*parallel;
        float3 steel = lerp(float3(.20,.24,.27),float3(.48,.54,.60),grain);
        b.albedo = lerp(steel*(.48+.58*surface),float3(.16,.22,.29),arc);
        float pole = smoothstep(-.15,.20,p.x);
        b.emission = lerp(secondary,float3(.60,.76,.91),.85)*lines*arc*(.65+.56*pulse*pole)*_EmissionStrength;
        b.alpha *= lerp(1,lines*.94,arc);
        b.roughness = lerp(clamp(.13+.43*mapRoughness,.15,.49),.42,arc);
    }
    else
    {
        float leaf = step(.8,part);
        float moss = step(.3,part)*(1-leaf);
        float side = abs(uv.x-.5);
        float rib = BodyLine(side,.038,fwidth(uv.x));
        float veins = BodyBands(uv.y*4.1-side*(2.1+.7*uv.y),.045)*(1-smoothstep(.39,.5,side));
        float blade = .68+.43*input.detail.y+.20*uv.y;
        float3 wetLeaf = primary*blade*(.75+.36*(1-side*2))+lerp(secondary,float3(.52,.69,.17),.58)*(rib*.32+veins*.13);
        float3 root = float3(.18,.082,.036)*(.44+.87*surface);
        b.albedo = lerp(lerp(root,primary*(.22+.80*surface),moss),wetLeaf,leaf);
        b.roughness = lerp(.90,.23+.14*side+.18*rib,leaf);
        b.emission = float3(.17,.39,.05)*(rib+.46*veins)*leaf*pulse;
    }
    return b;
}

#endif
