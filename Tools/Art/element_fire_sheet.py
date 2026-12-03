"""element_fire_flipbook.py의 프레임을 끊김 없이 반복되는 플립북 시트로 조립한다.

실행: python Tools/Art/element_fire_sheet.py <프레임 폴더> <출력 PNG> <열> <행>

- 렌더한 2N 프레임에서 N 프레임 루프를 만든다. L[i] = F[i+N]·(1-w) + F[i]·w, w=i/N.
  L[N-1]은 F[N-1]에 가깝고 다음 L[0]=F[N]이 그 바로 뒤 장면이라 이음매가 없다.
- 결과는 RGB 그레이스케일: 화염 세기를 검은 배경 위에 합성한 밝기. ElementMatterParticles가 RGB 최댓값을 밀도로 읽는다.
- 칸 가장자리는 몇 픽셀 어둡게 접어 밉맵·블렌딩 때 옆 칸이 새지 않게 한다.
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

frames_dir, out_path, columns, rows = Path(sys.argv[1]), Path(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4])
files = sorted(frames_dir.glob("*.png"))
count = columns * rows
if len(files) < 2 * count:
    raise SystemExit(f"프레임 {len(files)}개로는 {count}칸 루프를 만들 수 없습니다(2배 필요).")


def load(path):
    # 검은 배경 위 순수 발광 렌더라 RGB 최댓값이 곧 화염 세기다.
    rgb = np.asarray(Image.open(path).convert("RGB"), dtype=np.float32) / 255.0
    return rgb.max(axis=2)


first = load(files[0])
size = first.shape[0]
border = np.minimum(np.arange(size), np.arange(size)[::-1])
edge = np.minimum.outer(border, border)
fold = np.clip(edge / 6.0, 0, 1)
sheet = np.zeros((rows * size, columns * size), dtype=np.float32)
for i in range(count):
    w = i / count
    frame = load(files[i + count]) * (1 - w) + load(files[i]) * w
    r, c = divmod(i, columns)
    sheet[r * size:(r + 1) * size, c * size:(c + 1) * size] = frame * fold
peak = np.percentile(sheet[sheet > 0.02], 99.5) if (sheet > 0.02).any() else 1.0
sheet = np.clip(sheet / max(peak, 1e-3), 0, 1)
Image.fromarray((sheet * 255 + 0.5).astype(np.uint8), "L").convert("RGB").save(out_path)
print(f"FIRE_SHEET {out_path} {columns}x{rows} cell={size}px from {2 * count} frames")
