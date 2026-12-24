"""앱 아이콘(icon.ico, icon.png)을 그린다. 필요: Pillow.

    python tools/make_icon.py

16칸 격자에 맞춰 그려 트레이 크기(16px)에서도 글자가 번지지 않는다. 글꼴은 쓰지 않는다.
"""
from pathlib import Path

from PIL import Image, ImageDraw

BLUE, WHITE = (0x2B, 0x7D, 0xE9, 255), (255, 255, 255, 255)
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


def draw(size: int) -> Image.Image:
    unit = 64  # 크게 그린 뒤 줄여 가장자리를 부드럽게 한다
    image = Image.new("RGBA", (16 * unit, 16 * unit), (0, 0, 0, 0))
    d = ImageDraw.Draw(image)

    def box(x0, y0, x1, y1, fill, radius=0.0, corners=None):
        d.rounded_rectangle((x0 * unit, y0 * unit, x1 * unit - 1, y1 * unit - 1), radius * unit, fill, corners=corners)

    right = (False, True, True, False)
    box(0, 0, 16, 16, BLUE, 3.5)
    box(3, 4, 5, 12, WHITE)  # I
    box(7, 4, 9, 12, WHITE)  # P의 기둥
    box(8, 4, 13, 10, WHITE, 2.5, right)  # P의 고리
    box(9, 6, 11, 8, BLUE, 0.8, right)
    return image.resize((size, size), Image.Resampling.BOX if size in (16, 32, 64, 128, 256) else Image.Resampling.LANCZOS)


assets = Path(__file__).resolve().parent.parent / "src/IpMonitor.App/Assets"
images = [draw(s) for s in SIZES]
images[-1].save(assets / "icon.png")
images[-1].save(assets / "icon.ico", sizes=[(s, s) for s in SIZES], append_images=images[:-1])
print("Saved", assets)
