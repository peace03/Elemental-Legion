# 사실풍 원소 시안 이미지 생성 프롬프트

기본 ImageGen 도구에 [기존 원소 대기 화면](../../../Reports/Artifacts/live-elements/idle.png)을 참조 이미지로 첨부했다. 아래 공통 프롬프트와 각 시트의 프롬프트를 이어서 사용했다.

## 공통 프롬프트

```text
Use case: photorealistic-natural. Elemental Legion game art direction sheet, isolated non-humanoid elemental bodies at rest. Redraw only the requested named subjects from the attached Elemental Legion gameplay idle gallery as detailed photoreal cinematic VFX material studies. The input is a silhouette / palette reference, not the output layout. All panels look like the same real-world controlled studio set: matte dark blue-charcoal slate floor merging into a charcoal background, the same subtle cool side light and off-white overhead softbox, with physically plausible reflected light and shadows. Camera is near-orthographic, viewed about 42 degrees downward, equally framed per panel. Crisp micro-texture and natural optical depth with realistic exposure, understated cinematic color, no painterly rendering, no low poly, no flat vector outlines. Each floating subject is large, centered, fully in frame with negative space around every edge. Same material sample scale and consistent empty ground. Keep self emissions localized. No body anatomy, eyes, face, limbs, character, attack, landscape, explosions, or ornaments. No HUD, rings on the ground, pedestal, cards, watermark, or title. Only use the exact short Korean label under each cell's subject, in small warm-white clean sans-serif; no other text. Thin unobtrusive grid dividers. Photorealism should come from specific material behavior rather than oversized glow.
```

## 물 · 불 · 흙 · 얼음

```text
One wide landscape 2 by 2 presentation sheet, four large even cells. Top left exact label “물”: a single asymmetric, floating clear water mass curled inward like a heavy droplet captured with high-speed photography; the slate ground refracts through the dark translucent interior, precise narrow edge reflections on a curved surface, a few isolated satellite beads, almost clear with a soft blue cast. Top right “불”: one floating upright orange-yellow real combustion flame, natural flickering thin sheets fold into a bright low central region, warm heat shimmer, two or three isolated ash cinders, weak warm bounce on floor. No object in the flame. Bottom left “흙”: one irregular dark warm-brown clay and sediment clod, broken strata of soil lit obliquely, sandy grains, a few heavier fragments floating nearby with sharp irregular edges. Dry and rough. Bottom right “얼음”: two to three interlocking broad, thin, pale blue broken lake-ice plates with irregular sawed-looking edges, trapped fine air bubbles and pale freeze lines, frosty thin lip above a clear deep interior; layered flat slabs rather than prismatic gems. Ensure the four names and placements are exact.
```

## 바람 · 연기 · 번개

```text
One wide three-column triptych, exactly three equal cells in a single row. Left exact label “바람”: a compact asymmetrical 3D vortex made of nearly clear moving air; optically subtle warm silver-gray fine sand grains form two sweeping thin curved streams and a curved streak of condensate. Open, mostly empty center and clear background between the arcs. No dense cloud. Middle “연기”: one compact suspended charcoal/slate-grey plume, layered fine volumetric soot billows with dark dense interior and cool soft rim-lit translucency on wispy fading edges; volumetric turbulence, the soft outline extends gently upward; grounded exposure. No flame or bright spiral. Right “번개”: compact irregular isolated corona of sharp forked plasma arcs in three dimensions; slim lavender-white incandescent main filaments and thinner short-lived ionized side branches, bloom confined to the lightning, subdued purplish reflected light on slate below. No ball or wire. Distinguish a thin curved airflow, an opaque gray plume and sharply forked electricity even with saturation removed.
```

## 빛 · 결정 · 생명 · 붕괴

```text
One wide landscape 2 by 2 presentation sheet, exactly four equal cells. Top left label “빛”: a tiny very bright warm white optical focus with nested fine, smooth pale-gold arcs and a softly concentrated caustic on the slate beneath. Treat it as a cinematic photography study of luminous light traveling in fine luminous ribbons and gaussian bloom, with a clean simple silhouette. No planet or wireframe. Top right “결정”: a compact cluster of believable natural pale lavender quartz prisms, inclined at several angles, predominantly six-sided terminations, micro-scratches, layered internal inclusions and sharp glancing reflections. Amethyst with low saturation and no neon. The geometry is pointed prismatic quartz, not sheet ice. Bottom left “생명”: a compact floating living knot with deep forest-green leaves unfurling from tiny intertwined damp stems. Show natural venation, moist translucent young leaf edges with subtle subsurface light, textured moss very near the roots, no flowerpot or face. Bottom right “붕괴”: a suspended lump of charcoal porous volatile stone with sharp dusted erosion edges, granular fragments peeling away and yellow-amber light confined deep in sparse hairline fissures. Look like oxidizing friable rock rather than orange molten lava. Allow warm cracks to reveal stone surface texture. Keep the geometry and correct short label of each panel.
```

## 암흑 물질 · 중력 · 자기장

```text
One wide three-column triptych, exactly three equal cells in a single row. These are fictional visible analogues for physical phenomena. Left exact label “암흑 물질”: an oblong patch of deep black void, matte nearly lightless soft volume with the environment edge optically warped, an asymmetric extremely thin silvery violet glancing rim and a faint folded secondary rim. Suspended clearly above ground, no stones, starfield, halo uniform ring or glossy purple substance. Middle “중력”: about seven irregular natural basalt stones of unequal sizes float in slanted eccentric orbits around an open, compact space, a pale diffuse spiral stream of dust and a small warped reflected spot on the slate indicate a gravity well. The dark stones retain sharp surface detail and a visibly tiered depth. Right “자기장”: a floating compact metallic dark iron core with detailed tarnished facets and thin slivers of ferromagnetic filings physically lining up along a dipole field in two three-dimensional lobes. Strong structure from parallel clean elliptical alignment of filings, narrow gunmetal blue highlights and a few stray metallic grains. No lightning, no neon wire, visually distinguish two narrow pole arcs from the gravitational chaos and the void's warped rim. All three labels exact.
```

## 불꽃 구도 보정

첫 시트를 다시 첨부해 불꽃 끝이 화면에 들어오도록 오른쪽 위 칸을 보정했다.

```text
Precisely edit this existing four-panel photoreal material sheet. The only change is the top-right Fire panel: fit the entire live flame within its own panel, with visible dark slate clearance (around 8–12 percent panel height) between the top of the tallest faint flame tongue and the top border. Shorten or slightly scale down the flame vertically from its hot root, retain natural finely curled hot orange membranes, central yellow luminosity, tiny separate embers, and the same bottom reflected glow. Leave the same Korean label “불” in place. Preserve the other three panels “물”, “흙”, “얼음”, the grid size, exact crop, and all text, unchanged. Do not add additional text or any objects.
```

