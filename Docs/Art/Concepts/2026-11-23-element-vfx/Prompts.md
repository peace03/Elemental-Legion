# 원소 시안 이미지 생성 프롬프트

기본 ImageGen 도구에 [원소 대기 외형](../../../Reports/Artifacts/live-elements/idle.png)을 참조 이미지로 첨부했다. 시트 7장은 공통 프롬프트와 해당 시트의 프롬프트를 이어서 사용했다.

## 공통 프롬프트

```text
Use case: stylized-concept. Design an Elemental Legion gameplay VFX contact sheet by taking the two named non-humanoid elemental bodies from the attached project reference (base character silhouette/material reference), isolating them, and redrawing their three action keyframes. Output one landscape image containing EXACTLY THREE COLUMNS by TWO ROWS, six evenly sized rectangular panels with thin slate separators, no outer title area. Columns LEFT TO RIGHT: attack, move, get hit. Rows TOP TO BOTTOM: the two elements named below. Do not reproduce the body gallery layout from the reference. Identical fixed orthographic 55-degree overhead camera and zoom for all six panels. Same very dark matte navy terrain across each panel, subtle near-ground shadow, crisp readable material silhouette, restrained realistic 3D gameplay VFX, low bloom. Unit should be clearly visible and occupy about a third of each panel width, centered or slightly left in attack frames, similar scale across the whole sheet. A single quieter plain gray floating pebble may stand for a target in an attack frame when needed, same zoom. Any movement is generally from left to right. Leave margins around each effect, avoid excessive sparks, secondary ornament, circles surrounding all units, humanoids, creatures, title, numbers, labels, arrows, text, watermark, interface. Preserve the shape families and base palettes in the reference. Art is the peak/action moment; infer motion from local shape or short sparse residue, no layered before/after duplicate actors.
```

## 01-water-fire

```text
TOP Water: rounded refractive silver-blue blob, liquid smoothness. Left attack, blob pinches off a compact blue water bolt and the bolt hits a plain pebble on the right with a low crown splash and a few distinct heavy drops. Middle move, the only water blob turns right and overshoots, curved shallow sweeping wake left of it with a little slosh at its leading edge. Right hit, left side of blue water blob is indented with right side shedding a few separated big droplets, body still largely intact.
BOTTOM Fire: a compact warm yellow-orange living flame. Left attack, source flame leans and surges up and to the right toward a nearby plain target, warm yellow core and few orange flying cinders. Middle move, compact main body leading right and back-leaning flame ribbons streaming to the left close to it. Right hit, coherent flame briefly splits at impact into two visibly offset tongues of flame around a dark cleft, with tiny embers, suggesting they will rejoin.
```

## 02-earth-ice

```text
TOP Earth: compact natural clay-gray ochre rock with a few smaller uneven rocky companions. Left attack, main chunky body is low and angled forward as it strikes, lifts one short shallow forward fan of ochre dust beside a close plain gray pebble target. Middle move, body is low and solid, a short flattened streak of loose sand slides ahead at the moment of braking. Right hit, solid brown body stays whole with just two to four clearly ejected chunky dark rock chips coming off the struck corner.
BOTTOM Ice: flat translucent blue slabs with subtly frosty edges, thin layered broken plates, distinct from lavender faceted crystal. Left attack, two ice plates part and snap together as a single directional shattering snap near a close plain gray target. Middle move, squat layered clear blue slabs cornering with a localized short skim of frost on the outside of the curve. Right hit, one clearly visible branching white crack emanating from a struck face and propagating across the translucent blue slabs, small body stays whole.
```

## 03-wind-smoke

```text
TOP Wind: compact silver-tan spiral of clean semi-transparent air wisps with a very few small dust grains; no sphere or solid body. Left attack, two successive thin aerodynamic C-shaped crescent slashes travel from source toward a small matte target on right. Middle move, neat vortex veers right, an elegant thin curving hook of wind behind it visibly follows the previous direction. Right hit, usually orderly vortex remains but one near-side segment has unwound into two wispy broken strands at impact.
BOTTOM Smoke: a compact soft slate-gray plume with visible shadowed billows. Left attack, front of smoke compresses into a distinct dense low gray puff pushed right toward a small matte target. Middle move, compact puffy leading body veers right and a curved, lagging, diffusing trail lingers in its old direction. Right hit, a dark punched hole from left into the actual dense gray cloud with a ragged dissipating edge; ruptured silhouette, one hollow cavity, no lens flare, no flames.
```

## 04-lightning-light

```text
TOP Lightning: tightly tangled pale lavender-white electrical filaments with no solid orb. Left attack, a crisp jagged arc leaves the left source to hit a right matte pebble, and a smaller crooked filament visibly branches from the struck pebble to a second nearby small pebble. Middle move, compact filament body translates right, one or two short broken electrical sparks fall behind it left. Right hit, a handful of discontinuous white-violet zigzags hang on either side of a narrow near-body gap after the electric core is interrupted.
BOTTOM Light: warm ivory/gold small luminous point with two slim orbit bands, as in reference. Left attack, one pin-straight fine warm gold ray from the source on left passes through two aligned matte gray targets to its right, clear direction, no electrical branches. Middle move, leading compact warm point on right, one soft slim streak only of previous position behind left. Right hit, retain small core, one cleaner sharply defined warm-ivory contour briefly lights up along one edge of body and fades, tightly localized and far dimmer than a white screen flash.
```

## 05-crystal-decay

```text
TOP Crystal: medium-light lavender cluster of clean prism-like faceted short quartz columns. Left attack, side faces catch light that converges as a single sharp localized prismatic gleam at the pointed front facet, toward a tiny gray target at right. Middle move, body turns right and the cool glint is seen stepping across two neighbouring facets only. Right hit, a narrow white-lilac streak follows from the struck face across an adjacent crystal face, crystal keeps its shape, no fracture, glint is on facets, does not encircle the unit.
BOTTOM Decay: charcoal-brown compact eroded rusty stone with sparse amber-yellow hairline fissures, muted radioactive grit, not flame. Left attack, an outward series of grainy particles from fissured rock attaches to one gray target at right, tiny amber points pulse locally on target surface. Middle move, fissured rock goes right trailing only coarse gritty crumbs tapering away near the floor, charcoal with a little warm yellow. Right hit, a thin gritty surface layer peels off the impact face as a dust curtain and sparse powder, recognizable eroded fissured body stays largely intact.
```

## 06-dark-matter-gravity

```text
TOP Dark Matter: nearly black purple void-like small viscous body with a restrained silvery lilac edge. Left attack recovery frame, a short curved stream of dim purple-black motes drifts back from the nearby struck gray pebble at the right and enters the dark body at left as actual lifesteal restores it. Middle move, stretchy black-purple volume pulls forward to right with a sagging elastic tapered rear, a quiet violet glint for readability. Right hit, the struck dark surface visibly buckles inward into a small asymmetrical depression with its purple edge folding toward it. No rocks orbit dark matter.
BOTTOM Gravity: several small ash and brown stones orbit a pale champagne spiral around a low compact center; recognizable separate stones, not merely a black hole. Left attack, miniature dust and small flecks bend inward towards the impact center near one low gray pebble at right, actual pebble target stays put, source remains visible left. Middle move, small solar-system-like body banks right while two outer rocks lag behind its turn. Right hit, main center stays intact, the small orbiting stones are visibly splayed outward in a brief wider offset trajectory. Limited light and a legible inward vs outward distinction.
```

## 07-magnetism-life

```text
TOP Magnetism: a compact charcoal slate central core, encircled by slim cool blue-silver field lines. Left attack, two directional bowed cool filaments bow out and meet at a single nearby small matte pebble at right, clear two-curve geometry, no electrical zigzag. Middle move, the surrounding thin field loops bank right in a single coherent oblique tilt as the main dark core remains compact. Right hit (shield absorption), one small localized blue-silver ripple patch on the left contact side of a transparent shield surface. Show only the contact patch, core intact, avoid a full glowing dome or a ring on the ground.
BOTTOM Life: a compact dark green botanical cluster of distinct green leaves with no humanoid. Left attack/support slot, show the representative allied healing event: source green leaf cluster at left, subtle green seed-like pulse reaches a plain allied pebble at right where a distinctive three-leaf sprout effect unfurls directly above the recipient. Middle move, compact cluster traveling right with its thin leaves trailing backward, tip leaves just starting to relax upright. Right hit, on the struck side individual leaves fold tightly into themselves and the unstruck side stays open; retain distinct natural botanical geometry.
```

## 08-life-neutral

```text
Use case: stylized-concept. Create one single landscape gameplay effects keyframe for Elemental Legion, using the attached game's idle gallery only as body reference. Isolate its dark green plant-leaf unit from the bottom right of the reference. This is the neutral Life unit's basic ranged attack. Viewed from a fixed 55-degree orthographic overhead camera on a very dark matte navy terrain, in a 3D gameplay concept art style, subdued realism and crisp material readability. A tight compact cluster of forest-green leaves floats on the left, leaves parted toward a tiny floating plain midgray pebble enemy on the right. Exactly one clearly separate light yellow-green seed-shaped projectile is in flight in the open gap, with two tiny green motion flecks. Do not show healing, flowers, a sapling sprouting, beam, hand, humanoid, floor circle, label, text, HUD, frames or watermark. Preserve the clustered leaf body and no face; use generous margins and same relative body scale as a VFX review sheet.
```

## 공격 컷 보정

초안 시트를 참조 이미지로 다시 첨부해 물과 얼음의 공격 칸을 보정했다.

### 01-water-fire-v2

```text
Edit the attached six-frame VFX sheet. Change only the TOP LEFT water attack cell. Everything else, including sheet dimensions, 3-column 2-row separators, water move and hit cells, and all fire cells, should be preserved visually. In the top left cell, clearly depict a detached single compact round blue water projectile, with DARK EMPTY GAPS between the blue water blob source on left and the round floating droplet, and between the round droplet and the gray target at right. Remove the continuous water cable/beam entirely. The blob should have a small pinched launch dimple. At the right target, a low localized splash crown shows the immediate impact appearance, kept close to floor, smaller than the source, with two or three airborne large beads. Maintain current angle, body shape, charcoal navy environment, scale, crisp silhouette, subdued highlights and continuity. No label or new decoration.
```

### 02-earth-ice-v2

```text
Edit the attached 3x2 six-frame VFX sheet. Change only the BOTTOM LEFT ice attack cell. Everything else, including the three earth cells and ice movement/hit, grid, camera, colors, and separators must be preserved visually. In the bottom left ice attack: replace all outward airborne icy projectile fragments with two intact translucent blue ice plates close together, visibly just snapping closed at their front edges, and a single very small white-blue contact flash precisely where the two edges meet close to a gray target. Bring the gray target almost into contact with the plate tips, no wide distance or ranged projectiles. Body leans toward target, plates are attached to body, only a few pinhead icy dust grains at contact. Keep same palette and silhouette language. No text or arrows.
```

