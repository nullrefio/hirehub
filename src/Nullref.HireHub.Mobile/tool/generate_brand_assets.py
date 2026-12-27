#!/usr/bin/env python3
"""Generates the brand derived raster assets that flutter_launcher_icons does not produce.

  python3 tool/generate_brand_assets.py [notification|store|all]

* notification: Android status bar small icon `ic_stat_hirehub.png` (white on transparent, 24dp, all densities).
* store: Play icon (512), Play feature graphic (1024x500) and the framed store screenshots in store/.
  Screenshots come from the golden shots (test/tools/*_shots_test.dart, HIREHUB_SHOTS_DIR).

Geometry is the logo mark of assets/brand/hirehub-mark.svg (64x64 viewBox). Needs Pillow only.
Fonts: Poppins (a close, freely available stand-in for Bricolage Grotesque, which is only used inside the app).
"""
import os
import sys
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
VIOLET = (0x62, 0x52, 0xF0)
VIOLET_LIGHT = (0xA8, 0x9E, 0xFF)
MINT = (0x3E, 0xE0, 0xA1)
INK = (0x0B, 0x0D, 0x12)
WHITE = (255, 255, 255)
FONT_DIRS = ['/usr/share/fonts/truetype/google-fonts', '/usr/share/fonts/truetype/dejavu']
SS = 4  # supersampling


def font(name, size):
    for d in FONT_DIRS:
        p = os.path.join(d, name)
        if os.path.exists(p):
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def draw_mark(img, x, y, size, bar=WHITE, cross=MINT, gap=None):
    """Draws the two bars + crossbar mark with its 64 unit box at (x, y) of `size` px.
    `gap` is the colour of the crossbar outline (None = cut the outline out, i.e. transparent)."""
    k = size / 64.0
    d = ImageDraw.Draw(img)

    def rr(x0, y0, x1, y1, r, fill):
        d.rounded_rectangle([x + x0 * k, y + y0 * k, x + x1 * k, y + y1 * k], radius=r * k, fill=fill)

    rr(14, 14, 23, 50, 4.5, bar)
    rr(38, 14, 47, 50, 4.5, bar)
    # crossbar outline (stroke 3 centred on the 34x11 rect => 1.5 outside)
    if gap is None:
        clear = Image.new('RGBA', img.size, (0, 0, 0, 0))
        cd = ImageDraw.Draw(clear)
        cd.rounded_rectangle([x + 17.5 * k, y + 25 * k, x + 54.5 * k, y + 39 * k], radius=5.5 * k, fill=(0, 0, 0, 255))
        a = img.getchannel('A')
        mask = clear.getchannel('A')
        a = Image.composite(Image.new('L', img.size, 0), a, mask)
        img.putalpha(a)
        d = ImageDraw.Draw(img)
    else:
        rr(17.5, 25, 54.5, 39, 5.5, gap)
    rr(19, 26.5, 53, 37.5, 4, cross)


def notification_icons():
    # Android draws only the alpha channel, so the crossbar is solid white and the outline is cut out.
    out = {'mdpi': 24, 'hdpi': 36, 'xhdpi': 48, 'xxhdpi': 72, 'xxxhdpi': 96}
    for density, px in out.items():
        big = px * SS
        img = Image.new('RGBA', (big, big), (0, 0, 0, 0))
        # mark box 64 -> fills ~ 20/24 of the canvas (design guidance: 2dp padding)
        box = big * (20 / 24) * (64 / 40)
        off = (big - box) / 2
        draw_mark(img, off, off, box, bar=WHITE, cross=WHITE, gap=None)
        # resize the alpha only: the colour stays pure white (a plain RGBA resize would fringe towards black)
        alpha = img.getchannel('A').resize((px, px), Image.LANCZOS)
        img = Image.new('RGBA', (px, px), (255, 255, 255, 0))
        img.putalpha(alpha)
        folder = os.path.join(ROOT, 'android/app/src/main/res', f'drawable-{density}')
        os.makedirs(folder, exist_ok=True)
        img.save(os.path.join(folder, 'ic_stat_hirehub.png'))
        print('wrote', density, px)


def play_icon():
    # Play applies its own mask: deliver the full-bleed square, no alpha.
    src = Image.open(os.path.join(ROOT, 'assets/icon/app_icon.png')).convert('RGB').resize((512, 512), Image.LANCZOS)
    out = os.path.join(ROOT, 'store/play/assets')
    os.makedirs(out, exist_ok=True)
    src.save(os.path.join(out, 'icon-512.png'))


def gradient(size, c0, c1):
    w, h = size
    img = Image.new('RGB', size)
    px = img.load()
    for yy in range(h):
        for xx in range(w):
            t = (xx / w * 0.6 + yy / h * 0.4)
            px[xx, yy] = tuple(int(c0[i] + (c1[i] - c0[i]) * t) for i in range(3))
    return img


def feature_graphic():
    w, h = 1024, 500
    img = gradient((w, h), VIOLET, (0x3A, 0x2C, 0xB8)).convert('RGBA')
    d = ImageDraw.Draw(img)
    # soft mint blob, bottom right
    blob = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(blob).ellipse([700, 220, 1180, 700], fill=MINT + (46,))
    img = Image.alpha_composite(img, blob)
    # logo tile at left
    tile = Image.new('RGBA', (160 * SS, 160 * SS), (0, 0, 0, 0))
    td = ImageDraw.Draw(tile)
    td.rounded_rectangle([0, 0, 160 * SS - 1, 160 * SS - 1], radius=40 * SS, fill=VIOLET + (255,))
    draw_mark(tile, 0, 0, 160 * SS, bar=WHITE, cross=MINT, gap=VIOLET)
    tile = tile.resize((160, 160), Image.LANCZOS)
    shadow = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle([80, 90, 240, 250], radius=40, fill=(0, 0, 0, 70))
    img = Image.alpha_composite(img, shadow)
    img.alpha_composite(tile, (80, 80))
    d = ImageDraw.Draw(img)
    d.text((80, 270), 'HireHub', font=font('Poppins-Bold.ttf', 84), fill=WHITE)
    d.text((82, 372), 'Your hiring pipeline, in your pocket.', font=font('Poppins-Medium.ttf', 30), fill=(235, 232, 255))
    d.text((82, 424), 'For recruiters and healthcare candidates', font=font('Poppins-Regular.ttf', 26), fill=VIOLET_LIGHT)
    # phone-ish pill cards on the right
    for i, (label, col) in enumerate([('Interview booked', MINT), ('Offer ready', (0xFF, 0xB5, 0x47)), ('New applicant', WHITE)]):
        y = 110 + i * 100
        x = 680 + (i % 2) * 30
        d.rounded_rectangle([x, y, x + 310, y + 76], radius=22, fill=(255, 255, 255, 235))
        d.ellipse([x + 22, y + 24, x + 50, y + 52], fill=col if col != WHITE else VIOLET)
        d.text((x + 66, y + 22), label, font=font('Poppins-Medium.ttf', 25), fill=INK)
    out = os.path.join(ROOT, 'store/play/assets')
    os.makedirs(out, exist_ok=True)
    img.convert('RGB').save(os.path.join(out, 'feature-graphic-1024x500.png'))


SHOTS = [
    ('recruiter-today', 'Your day, at a glance'),
    ('recruiter-board', 'Move candidates in a tap'),
    ('recruiter-candidate', 'Call, text and log in one place'),
    ('candidate-home', 'Candidates see where they stand'),
    ('candidate-slots', 'Pick an interview time'),
    ('candidate-offer', 'Answer an offer from your phone'),
]


def framed_shot(shot_path, caption, size, dark=False):
    w, h = size
    bg = INK if dark else VIOLET
    img = gradient(size, VIOLET, (0x3A, 0x2C, 0xB8)).convert('RGBA')
    d = ImageDraw.Draw(img)
    f = font('Poppins-Bold.ttf', int(w * 0.068))
    # wrap caption
    words, lines, cur = caption.split(), [], ''
    for wd in words:
        t = (cur + ' ' + wd).strip()
        if d.textlength(t, font=f) > w * 0.84 and cur:
            lines.append(cur)
            cur = wd
        else:
            cur = t
    lines.append(cur)
    y = int(h * 0.05)
    for ln in lines:
        d.text(((w - d.textlength(ln, font=f)) / 2, y), ln, font=f, fill=WHITE)
        y += int(w * 0.085)
    shot = Image.open(shot_path).convert('RGB')
    top = y + int(h * 0.03)
    avail_h = h - top - int(h * 0.04)
    scale = min(avail_h / shot.height, (w * 0.82) / shot.width)
    sw, sh = int(shot.width * scale), int(shot.height * scale)
    shot = shot.resize((sw, sh), Image.LANCZOS)
    x = (w - sw) // 2
    r = int(sw * 0.06)
    mask = Image.new('L', (sw, sh), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, sw - 1, sh - 1], radius=r, fill=255)
    shade = Image.new('RGBA', size, (0, 0, 0, 0))
    ImageDraw.Draw(shade).rounded_rectangle([x - 6, top - 6, x + sw + 6, top + sh + 6], radius=r + 6, fill=(255, 255, 255, 60))
    img = Image.alpha_composite(img, shade)
    img.paste(shot, (x, top), mask)
    return img.convert('RGB')


def screenshots(shots_dir):
    targets = {
        'play/assets/screenshots': (1080, 1920),
        'ios/screenshots-6.7in': (1290, 2796),
    }
    for sub, size in targets.items():
        out = os.path.join(ROOT, 'store', sub)
        os.makedirs(out, exist_ok=True)
        for i, (name, caption) in enumerate(SHOTS, 1):
            src = os.path.join(shots_dir, f'{name}-light.png')
            if not os.path.exists(src):
                print('skip (no shot)', name)
                continue
            framed_shot(src, caption, size).save(os.path.join(out, f'{i:02d}-{name}.png'), optimize=True)
            print('wrote', sub, name)


if __name__ == '__main__':
    what = sys.argv[1] if len(sys.argv) > 1 else 'all'
    if what in ('notification', 'all'):
        notification_icons()
    if what in ('store', 'all'):
        play_icon()
        feature_graphic()
        screenshots(os.environ.get('HIREHUB_SHOTS_DIR', os.path.expanduser('~/shots')))
