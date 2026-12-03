"""불 원소 본체 입자용 화염 플립북을 Blender Mantaflow로 시뮬레이션해 프레임 PNG로 렌더한다.

실행: blender --background --factory-startup --python Tools/Art/element_fire_flipbook.py -- <출력 폴더> [프레임 수]

- 바닥의 작은 구에서 불꽃이 피어오르는 장면을 굽고, 안정된 구간의 프레임을 카메라 정면에서 렌더한다.
- 출력 프레임: 검은 배경, 밝기=화염 세기(ElementMatterParticles가 RGB 최댓값을 밀도로 읽는다), 알파=불투명도.
- 시트 조립과 루프 이음은 element_fire_sheet.py가 맡는다.
"""
import math
import sys
from pathlib import Path

import bpy

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = Path(argv[0]) if argv else Path("fire_frames")
FRAMES = int(argv[1]) if len(argv) > 1 else 64
WARMUP = 40          # 시뮬레이션이 자리를 잡는 프레임
RESOLUTION = 96      # 도메인 분할 수
PIXELS = 256

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.frame_start = 1
scene.frame_end = WARMUP + FRAMES

# 도메인: 가로 1.2m, 높이 2.0m
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, 0.9))
domain = bpy.context.active_object
domain.scale = (1.2, 1.2, 2.0)
bpy.ops.object.modifier_add(type="FLUID")
settings = domain.modifiers["Fluid"]
settings.fluid_type = "DOMAIN"
d = settings.domain_settings
d.domain_type = "GAS"
d.resolution_max = RESOLUTION
d.cache_directory = str(OUT / "cache")
d.cache_type = "ALL"
d.use_noise = True
d.time_scale = 1.6            # 프레임 사이 움직임을 키운다
d.noise_scale = 2
d.vorticity = 0.45
d.alpha = 0.6                 # 밀도에 따른 부력
d.beta = 2.0                  # 열에 따른 부력
d.burning_rate = 1.15          # 기둥(0.85)과 공(1.8) 사이: 끝이 가늘어지는 화염 혀
d.flame_smoke = 0.35
d.flame_vorticity = 1.1
d.flame_ignition = 1.25
d.flame_max_temp = 1.75
d.dissolve_speed = 18
d.use_dissolve_smoke = True

# 연료: 바닥의 작은 구
bpy.ops.mesh.primitive_uv_sphere_add(radius=0.16, location=(0, 0, 0.12))
flow_obj = bpy.context.active_object
bpy.ops.object.modifier_add(type="FLUID")
flow_obj.modifiers["Fluid"].fluid_type = "FLOW"
flow = flow_obj.modifiers["Fluid"].flow_settings
flow.flow_type = "FIRE"
flow.flow_behavior = "INFLOW"
flow.fuel_amount = 1.0
flow.surface_distance = 0.6
flow.use_initial_velocity = True
flow.velocity_coord = (0, 0, 0.7)
flow_obj.hide_render = True

# 난류 힘장: 불꽃이 좌우로 일렁이고 끝이 갈라진다.
bpy.ops.object.effector_add(type="TURBULENCE", location=(0, 0, 0.6))
turbulence = bpy.context.active_object
turbulence.field.strength = 2.4
turbulence.field.size = 0.22
turbulence.field.flow = 0.5

bpy.ops.object.select_all(action="DESELECT")
domain.select_set(True)
bpy.context.view_layer.objects.active = domain
bpy.ops.fluid.bake_all()

# 재질: 화염 세기만 흰색 순수 발광으로 렌더한다. 산란·흡수가 없어 밝기가 그대로 화염 세기다.
mat = bpy.data.materials.new("FireMask")
mat.use_nodes = True
nodes, links = mat.node_tree.nodes, mat.node_tree.links
nodes.clear()
out = nodes.new("ShaderNodeOutputMaterial")
emission = nodes.new("ShaderNodeEmission")
attr = nodes.new("ShaderNodeAttribute")
attr.attribute_name = "flame"
ramp = nodes.new("ShaderNodeValToRGB")
ramp.color_ramp.elements[0].position = 0.01
ramp.color_ramp.elements[1].position = 0.6
links.new(attr.outputs["Fac"], ramp.inputs["Fac"])
links.new(ramp.outputs["Color"], emission.inputs["Color"])
emission.inputs["Strength"].default_value = 3.0
links.new(emission.outputs["Emission"], out.inputs["Volume"])
domain.data.materials.append(mat)

cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
scene.collection.objects.link(cam)
scene.camera = cam
cam.data.type = "ORTHO"
cam.data.ortho_scale = 1.05
cam.location = (0, -6, 0.48)
cam.rotation_euler = (math.radians(90), 0, 0)

scene.render.engine = "CYCLES"
scene.cycles.samples = 64
scene.cycles.volume_step_rate = 1.0
scene.render.film_transparent = False
scene.render.resolution_x = PIXELS
scene.render.resolution_y = PIXELS
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGBA"
scene.view_settings.view_transform = "Standard"
scene.world = bpy.data.worlds.new("black")
scene.world.use_nodes = True
scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0, 0, 0, 1)

(OUT / "frames").mkdir(parents=True, exist_ok=True)
for i in range(FRAMES):
    scene.frame_set(WARMUP + 1 + i)
    scene.render.filepath = str(OUT / "frames" / f"{i:03d}.png")
    bpy.ops.render.render(write_still=True)
print(f"FIRE_FRAMES {FRAMES} -> {OUT / 'frames'}")
