# BarBuddy ikonlarını üretir: uygulama/MSIX logoları (turuncu karo üstünde
# beyaz pati) ve tepsi ikonları (açık/koyu görev çubuğu için tek renk pati).
# Kullanım: python3 tools/make_icons.py  (BarBuddyWindows klasöründen)
import os
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SS = 4  # süper örnekleme: kenarlar yumuşak olsun


def paw(draw, cx, cy, size, fill):
    # Büyük taban + 4 parmak; size = patinin yaklaşık genişliği.
    s = size
    pad_w, pad_h = s * 0.52, s * 0.42
    draw.ellipse([cx - pad_w / 2, cy - pad_h * 0.05, cx + pad_w / 2, cy + pad_h * 0.95], fill=fill)
    toes = [(-0.36, -0.08, 0.20), (-0.13, -0.33, 0.21), (0.13, -0.33, 0.21), (0.36, -0.08, 0.20)]
    for dx, dy, r in toes:
        x, y, rr = cx + dx * s, cy + dy * s, r * s / 2
        draw.ellipse([x - rr, y - rr * 1.15, x + rr, y + rr * 1.15], fill=fill)


def tile(size, padding=0.0, background=True):
    big = size * SS
    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    inset = big * padding
    if background:
        # Dikey turuncu degrade, yuvarlak köşeli karo.
        grad = Image.new("RGBA", (big, big))
        gd = ImageDraw.Draw(grad)
        for y in range(big):
            t = y / big
            gd.line([(0, y), (big, y)], fill=(int(255 - 20 * t), int(159 - 45 * t), int(28 + 0 * t), 255))
        mask = Image.new("L", (big, big), 0)
        ImageDraw.Draw(mask).rounded_rectangle([inset, inset, big - inset, big - inset], radius=(big - 2 * inset) * 0.22, fill=255)
        img.paste(grad, (0, 0), mask)
    inner = big - 2 * inset
    paw(d, big / 2, big / 2 + inner * 0.02, inner * (0.62 if background else 0.9), (255, 255, 255, 255))
    return img.resize((size, size), Image.LANCZOS)


def mono(size, color):
    big = size * SS
    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    paw(ImageDraw.Draw(img), big / 2, big / 2 + big * 0.02, big * 0.92, color)
    return img.resize((size, size), Image.LANCZOS)


assets = os.path.join(ROOT, "Package", "Assets")
res = os.path.join(ROOT, "Resources")
os.makedirs(assets, exist_ok=True)
os.makedirs(res, exist_ok=True)

tile(50).save(os.path.join(assets, "StoreLogo.png"))
tile(44, padding=0.04).save(os.path.join(assets, "Square44x44Logo.png"))
tile(150, padding=0.12).save(os.path.join(assets, "Square150x150Logo.png"))
tile(300, padding=0.12).save(os.path.join(assets, "StoreListing300.png"))

wide = Image.new("RGBA", (310, 150), (0, 0, 0, 0))
wide.paste(tile(120), (95, 15))
wide.save(os.path.join(assets, "Wide310x150Logo.png"))

sizes = [16, 20, 24, 32, 48, 64, 128, 256]
tile(256).save(os.path.join(res, "AppIcon.ico"), sizes=[(s, s) for s in sizes])
# macOS sürümü (Xcode AppIcon): Apple ızgarası 1024'te 824'lük karo, kenarda ~%10 boşluk.
mac_icons = os.path.join(os.path.dirname(ROOT), "BarBuddy", "BarBuddy", "Assets.xcassets", "AppIcon.appiconset")
if os.path.isdir(mac_icons):
    import json
    images = []
    for size in [16, 32, 128, 256, 512]:
        for scale in [1, 2]:
            name = f"icon_{size}x{size}{'@2x' if scale == 2 else ''}.png"
            tile(size * scale, padding=100 / 1024).save(os.path.join(mac_icons, name))
            images.append({"filename": name, "idiom": "mac", "scale": f"{scale}x", "size": f"{size}x{size}"})
    with open(os.path.join(mac_icons, "Contents.json"), "w") as f:
        json.dump({"images": images, "info": {"author": "xcode", "version": 1}}, f, indent=2)

# Açık görev çubuğu → koyu pati, koyu görev çubuğu → beyaz pati.
mono(64, (32, 32, 32, 255)).save(os.path.join(res, "TrayLight.ico"), sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (48, 48), (64, 64)])
mono(64, (255, 255, 255, 255)).save(os.path.join(res, "TrayDark.ico"), sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (48, 48), (64, 64)])
print("ok")
