"""생명 원소용 타일링 균사(mycelium) 네트워크 마스크를 오프라인 생성한다.

실행: python Tools/Art/element_life_mycelium.py [출력 PNG 경로]

- Space Colonization 알고리즘(Runions et al. 2007)을 토러스(주기 경계) 도메인에서 실행해
  이음매 없이 반복되는 512x512 그레이스케일(R8) 균사 분기 마스크를 만든다.
- 주 균사(굵은 가지)와 미세 균사(가는 곁가지) 2단계를 합성하고, Murray 법칙으로
  끝에서 뿌리로 갈수록 굵기와 밝기가 자연스럽게 증가하도록 렌더한다.
"""
import math
import random
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

DEFAULT_OUT = Path("client/Assets/_Project/Art/Elements/Life/MyceliumMask.png")
SIZE = 512
SEED = 1337


def torus_delta(a: np.ndarray, b: np.ndarray) -> np.ndarray:
    """[0, 1)^2 토러스 공간에서 a -> b 최단 변위 벡터를 반환한다."""
    d = b - a
    d -= np.round(d)
    return d


def run_space_colonization(
    rng: random.Random,
    n_attractors: int,
    n_roots: int,
    influence_radius: float,
    kill_radius: float,
    step_size: float,
    max_iters: int,
    jitter: float,
):
    """토러스 공간에서 Space Colonization으로 분기 트리를 생성한다."""
    attractors = np.array([[rng.random(), rng.random()] for _ in range(n_attractors)], dtype=np.float64)
    active = np.ones(n_attractors, dtype=bool)

    nodes = []
    parents = []
    # 루트 노드는 격자 기반 지터로 고르게 분산시켜 타일 전체에 균일하게 퍼지게 한다.
    grid = max(1, int(round(math.sqrt(n_roots))))
    for i in range(n_roots):
        gx = (i % grid + 0.5 + rng.uniform(-0.35, 0.35)) / grid
        gy = ((i // grid) % grid + 0.5 + rng.uniform(-0.35, 0.35)) / grid
        nodes.append(np.array([gx % 1.0, gy % 1.0], dtype=np.float64))
        parents.append(-1)

    inf_sq = influence_radius * influence_radius
    kill_sq = kill_radius * kill_radius

    for _ in range(max_iters):
        act_idx = np.flatnonzero(active)
        if len(act_idx) == 0:
            break
        node_arr = np.array(nodes, dtype=np.float64)
        att_pts = attractors[act_idx]

        # 각 어트랙터에서 가장 가까운 노드 탐색
        diff = att_pts[:, None, :] - node_arr[None, :, :]
        diff -= np.round(diff)
        dist_sq = np.sum(diff * diff, axis=2)

        nearest = np.argmin(dist_sq, axis=1)
        nearest_dist_sq = dist_sq[np.arange(len(act_idx)), nearest]

        # kill 반경 안의 어트랙터 제거
        killed = nearest_dist_sq < kill_sq
        if np.any(killed):
            active[act_idx[killed]] = False

        # influence 반경 안의 어트랙터로 성장 방향 누적
        in_range = (~killed) & (nearest_dist_sq < inf_sq)
        if not np.any(in_range):
            break

        grow_dirs = {}
        for k in np.flatnonzero(in_range):
            ni = int(nearest[k])
            v = diff[k, ni]
            norm = math.hypot(v[0], v[1])
            if norm > 1e-9:
                u = v / norm
                if ni in grow_dirs:
                    grow_dirs[ni] += u
                else:
                    grow_dirs[ni] = u.copy()

        if not grow_dirs:
            break

        added = 0
        for ni, vec in grow_dirs.items():
            norm = math.hypot(vec[0], vec[1])
            if norm < 1e-6:
                continue
            d = vec / norm
            angle = math.atan2(d[1], d[0]) + rng.uniform(-jitter, jitter)
            new_pos = (nodes[ni] + np.array([math.cos(angle), math.sin(angle)]) * step_size) % 1.0
            # 지나치게 겹치는 노드 방지
            d_exist = torus_delta(node_arr, new_pos)
            if np.min(np.sum(d_exist * d_exist, axis=1)) < (step_size * 0.45) ** 2:
                continue
            nodes.append(new_pos)
            parents.append(ni)
            added += 1

        if added == 0:
            break

    # Murray 법칙(파이프 모델)으로 끝에서 뿌리 방향으로 굵기 누적
    n_nodes = len(nodes)
    children = [[] for _ in range(n_nodes)]
    for i, p in enumerate(parents):
        if p >= 0:
            children[p].append(i)

    thickness = np.ones(n_nodes, dtype=np.float64)
    # 역순으로 순회하면 자식 노드가 항상 부모보다 먼저 계산된다.
    exponent = 2.35
    for i in range(n_nodes - 1, -1, -1):
        if children[i]:
            s = sum(thickness[c] ** exponent for c in children[i])
            thickness[i] = s ** (1.0 / exponent)

    return nodes, parents, thickness


def draw_torus_tree(
    img_arr: np.ndarray,
    nodes,
    parents,
    thickness: np.ndarray,
    base_width: float,
    max_width: float,
    intensity_scale: float,
):
    """토러스 래핑을 적용해 3x3 타일 경계를 넘나드는 가지를 고해상도(2x SSAA)로 그린다."""
    ss = 2
    canvas_size = SIZE * ss
    layer = Image.new("L", (canvas_size, canvas_size), 0)
    draw = ImageDraw.Draw(layer)

    max_t = float(np.max(thickness)) if len(thickness) else 1.0
    log_denom = math.log1p(max_t) if max_t > 0 else 1.0

    for i, p in enumerate(parents):
        if p < 0:
            continue
        a = nodes[p]
        b = nodes[i]
        d = torus_delta(a, b)
        t_norm = math.log1p(thickness[i]) / log_denom
        width_px = (base_width + (max_width - base_width) * (t_norm ** 0.85)) * ss
        val = int(min(255, round((95 + 160 * (t_norm ** 0.65)) * intensity_scale)))
        w_int = max(1, int(round(width_px)))

        x0, y0 = a[0] * canvas_size, a[1] * canvas_size
        x1, y1 = (a[0] + d[0]) * canvas_size, (a[1] + d[1]) * canvas_size

        # 3x3 주기 오프셋으로 경계 이음매 제거
        for ox in (-canvas_size, 0, canvas_size):
            for oy in (-canvas_size, 0, canvas_size):
                px0, py0 = x0 + ox, y0 + oy
                px1, py1 = x1 + ox, y1 + oy
                if (
                    max(px0, px1) < -w_int * 2
                    or min(px0, px1) > canvas_size + w_int * 2
                    or max(py0, py1) < -w_int * 2
                    or min(py0, py1) > canvas_size + w_int * 2
                ):
                    continue
                draw.line((px0, py0, px1, py1), fill=val, width=w_int)
                if w_int >= 3:
                    r = w_int * 0.45
                    draw.ellipse((px0 - r, py0 - r, px0 + r, py0 + r), fill=val)

    down = layer.resize((SIZE, SIZE), Image.Resampling.LANCZOS)
    arr = np.asarray(down, dtype=np.float32) / 255.0
    np.maximum(img_arr, arr, out=img_arr)


def tileable_gaussian_blur(arr: np.ndarray, radius: float) -> np.ndarray:
    """3x3 패딩 후 가우시안 블러를 적용해 타일 경계를 완벽히 유지한다."""
    tiled = np.tile(arr, (3, 3))
    img = Image.fromarray(np.clip(tiled * 255.0, 0, 255).astype(np.uint8), mode="L")
    blurred = img.filter(ImageFilter.GaussianBlur(radius=radius))
    b_arr = np.asarray(blurred, dtype=np.float32) / 255.0
    return b_arr[SIZE : SIZE * 2, SIZE : SIZE * 2]


def generate(out_path: Path):
    rng = random.Random(SEED)
    mask = np.zeros((SIZE, SIZE), dtype=np.float32)

    # 1단계: 주 균사 줄기 네트워크
    nodes_main, parents_main, thick_main = run_space_colonization(
        rng,
        n_attractors=1800,
        n_roots=9,
        influence_radius=0.14,
        kill_radius=0.018,
        step_size=0.011,
        max_iters=220,
        jitter=0.22,
    )
    draw_torus_tree(mask, nodes_main, parents_main, thick_main, base_width=0.9, max_width=4.2, intensity_scale=1.0)

    # 2단계: 미세 보조 균사망 (가는 실가지 밀도 보강)
    nodes_fine, parents_fine, thick_fine = run_space_colonization(
        rng,
        n_attractors=2600,
        n_roots=16,
        influence_radius=0.095,
        kill_radius=0.014,
        step_size=0.0085,
        max_iters=160,
        jitter=0.30,
    )
    fine = np.zeros((SIZE, SIZE), dtype=np.float32)
    draw_torus_tree(fine, nodes_fine, parents_fine, thick_fine, base_width=0.65, max_width=2.1, intensity_scale=0.68)

    combined = np.maximum(mask, fine)
    # 부드러운 산란 후광을 약하게 더해 유기적 균사 두께감을 준다.
    glow = tileable_gaussian_blur(combined, radius=2.2) * 0.35
    final = np.clip(combined * 0.92 + glow, 0.0, 1.0)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_img = Image.fromarray(np.round(final * 255.0).astype(np.uint8), mode="L")
    out_img.save(out_path, format="PNG", optimize=True)
    print(
        f"MYCELIUM_OK {out_path} size={out_img.size} mode={out_img.mode} "
        f"main_nodes={len(nodes_main)} fine_nodes={len(nodes_fine)} "
        f"coverage={(final > 0.1).mean():.3f}"
    )


if __name__ == "__main__":
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_OUT
    generate(out)
