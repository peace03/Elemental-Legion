"""바람 회오리 셰이더용 4채널 유체 노이즈를 만든다. u·v 모두 정확히 주기 1(FFT 필터와 환형 Worley라 이음새 0).
R: Perlin-Worley 위스피 수증기 밀도(u 방향으로 길게 늘어진 가닥 + 불규칙한 구름 결)
G: 고주파 컬 난류 침식 마스크(리본 가장자리를 뜯어내는 용도)
B, A: 소용돌이 flowmap 벡터(dx, dy), 0.5 기준 [-1, 1] 인코딩(발산 없는 컬 필드)
모든 채널은 순위 정규화해 값이 0~1에 고르게 퍼진다(셰이더 문턱값을 예측하기 쉽다).
실행: python Tools/Art/element_wind_noise.py
"""
import numpy as np
from PIL import Image

SIZE = 512
rng = np.random.default_rng(20261202)
fy, fx = np.meshgrid(np.fft.fftfreq(SIZE) * SIZE, np.fft.fftfreq(SIZE) * SIZE, indexing="ij")


def spectral(stretch_u, cutoff, slope=1.0):
    """주기 가우시안 대역 노이즈. stretch_u가 클수록 u 방향으로 길게 늘어진다."""
    k = np.sqrt((fx * stretch_u) ** 2 + fy ** 2)
    k[0, 0] = 1
    spectrum = np.fft.fft2(rng.standard_normal((SIZE, SIZE))) * np.exp(-(k / cutoff) ** 2) / k ** slope
    spectrum[0, 0] = 0
    return spectrum


def field(spec):
    f = np.real(np.fft.ifft2(spec))
    return (f - f.mean()) / f.std()


def rank01(f):
    """히스토그램 평활화: 값 분포를 0~1 균일하게."""
    order = f.ravel().argsort().argsort()
    return (order / (order.size - 1)).reshape(f.shape)


def worley(cells, stretch_u=1.0):
    """환형 Worley F1 거리(0~1 근사). cells×cells 격자, 가장자리에서 wrap."""
    pts = rng.random((cells, cells, 2))
    y, x = np.meshgrid((np.arange(SIZE) + .5) / SIZE * cells, (np.arange(SIZE) + .5) / SIZE * cells, indexing="ij")
    cy, cx = np.floor(y).astype(int), np.floor(x).astype(int)
    best = np.full((SIZE, SIZE), 9.0)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            ny, nx = cy + dy, cx + dx
            p = pts[ny % cells, nx % cells]
            d = np.sqrt(((nx + p[..., 1] - x) / stretch_u) ** 2 + (ny + p[..., 0] - y) ** 2)
            best = np.minimum(best, d)
    return best


def fbm(stretch_u, cutoffs, gains):
    total = 0
    for c, g in zip(cutoffs, gains):
        total = total + g * field(spectral(stretch_u, c))
    return total / np.sqrt(sum(g * g for g in gains))


# R: Perlin-Worley. 길게 늘인 fBm(가닥)에 역 Worley(구름 덩어리)를 섞는다(Schneider 2015의 구름 기본 형태 방식).
perlin = fbm(3.0, (6, 14, 30, 60), (1, .6, .38, .22))
cloud = 1 - np.clip(worley(7, 2.2) / .85, 0, 1)
cloud2 = 1 - np.clip(worley(14, 2.2) / .85, 0, 1)
density = rank01(perlin * .75 + (cloud * .6 + cloud2 * .4 - .5) * 2.6)

# G: 고주파 침식. 빌로우(|n|) 결을 섞어 증기 가장자리가 불규칙하게 뜯기게 한다.
erosion_a = fbm(1.6, (50, 90, 150), (1, .7, .5))
erosion_b = np.abs(fbm(1.3, (40, 80), (1, .6)))
erosion = rank01(erosion_a * .8 - erosion_b * .9)

# B, A: 퍼텐셜 ψ의 컬(∂ψ/∂y, -∂ψ/∂x). 중간 주파수 + 약간의 가는 와류.
psi = spectral(2.0, 12, 1.4) + spectral(1.2, 34, 1.4) * .6
vx = np.real(np.fft.ifft2(psi * 1j * fy))
vy = np.real(np.fft.ifft2(-psi * 1j * fx))
mag = np.sqrt(vx ** 2 + vy ** 2)
scale = 1.0 / np.percentile(mag, 99.5)
vx, vy = np.clip(vx * scale, -1, 1), np.clip(vy * scale, -1, 1)

rgba = np.stack([density, erosion, vx * .5 + .5, vy * .5 + .5], axis=-1)
Image.fromarray((rgba * 255 + .5).astype(np.uint8), "RGBA").save(
    "client/Assets/_Project/Art/Elements/Wind/WindFlowNoise.png")

# 이음새 자가 검사: 가장자리 이웃 차이가 내부 이웃 차이와 비슷해야 한다.
for c in range(4):
    ch = rgba[..., c]
    seam = max(np.abs(ch[:, 0] - ch[:, -1]).mean(), np.abs(ch[0] - ch[-1]).mean())
    inner = np.abs(ch[:, 1:] - ch[:, :-1]).mean()
    assert seam < inner * 3, (c, seam, inner)
