from PIL import Image, ImageDraw
SS = 8
OUT = (50, 50, 50)          # SolidWorks-achtige omlijning #323232
NAVY = (0, 55, 85)
LBLUE = (124, 196, 226)
BULLET = (58, 135, 196)
LINE = (90, 90, 90)
ORANGE = (243, 146, 0)
ORANGE_D = (196, 104, 0)
GLASS = (205, 232, 245)
TAB = (212, 212, 212)       # tabkleur voor zachte randen
KEY = (255, 255, 255)       # wit = doorzichtig in de Task Pane

def icon(n):
    s = n / 20.0
    ow = {20:1,32:1,40:2,64:2,96:3,128:4}[n]
    big = Image.new('RGBA', (n * SS, n * SS), (0, 0, 0, 0))
    d = ImageDraw.Draw(big)
    P = lambda v: int(round(v * s)) * SS          # rasterpositie, scherp op pixels
    def box(x0, y0, x1, y1, fill, outline=OUT, grad=None):
        X0, Y0, X1, Y1 = P(x0), P(y0), P(x1), P(y1)
        d.rectangle([X0, Y0, X1 - 1, Y1 - 1], fill=outline + (255,))
        o = ow * SS
        if grad:
            top, bot = grad
            h = (Y1 - o) - (Y0 + o)
            for i in range(h):
                t = i / max(1, h - 1)
                c = tuple(round(a + (b - a) * t) for a, b in zip(top, bot))
                d.line([X0 + o, Y0 + o + i, X1 - o - 1, Y0 + o + i], fill=c + (255,))
        else:
            d.rectangle([X0 + o, Y0 + o, X1 - o - 1, Y1 - o - 1], fill=fill + (255,))
    def solid(x0, y0, x1, y1, fill):
        X0, Y0 = P(x0), P(y0)
        X1, Y1 = max(P(x1), X0 + SS), max(P(y1), Y0 + SS)
        d.rectangle([X0, Y0, X1 - 1, Y1 - 1], fill=fill + (255,))
    def wheel(cx, cy, r):
        C = lambda v: v * s * SS
        R = r * s * SS
        d.ellipse([C(cx) - R, C(cy) - R, C(cx) + R, C(cy) + R], fill=OUT + (255,))
        r2 = R * 0.38
        d.ellipse([C(cx) - r2, C(cy) - r2, C(cx) + r2, C(cy) + r2], fill=(170, 170, 170, 255))

    # Stuklijstblad
    box(1, 1, 15, 19, None, grad=((250, 250, 250), (222, 222, 222)))
    # Kopregel (blauw, zoals de SOLIDWORKS-tabelicoontjes)
    box(1, 1, 15, 5, LBLUE, outline=NAVY)
    # Regels met opsommingstekens
    for y in ((6, 9, 12) if n < 40 else (6.5, 9.5, 12.5)):
        solid(3, y, 5, y + 2, BULLET)
        solid(6, y + 1, 13, y + 2, LINE) if n < 40 else solid(6, y + 0.5, 13, y + 1.5, LINE)
    # Vrachtwagentje = leverancier
    box(8, 11, 15, 17, ORANGE)
    box(14, 13, 20, 17, ORANGE)
    solid(16, 14, 18.5, 15.5, GLASS) if n >= 32 else None
    solid(9, 15, 14, 16, ORANGE_D) if n >= 40 else None
    if n < 64:
        solid(9, 17, 11, 19, OUT)      # wielen als scherpe pixels
        solid(16, 17, 18, 19, OUT)
    else:
        wheel(10.5, 17.6, 1.9)
        wheel(17, 17.6, 1.9)

    small = big.resize((n, n), Image.BOX)
    out = Image.new('RGB', (n, n), KEY)
    sp, op = small.load(), out.load()
    for y in range(n):
        for x in range(n):
            r, g, b, a = sp[x, y]
            if a < 20:
                continue
            f = a / 255.0
            c = tuple(min(254, round(v * f + t * (1 - f))) for v, t in zip((r, g, b), TAB))
            op[x, y] = c          # nooit puur wit in de tekening
    return out

imgs = []
for n in (20, 32, 40, 64, 96, 128):
    im = icon(n)
    im.save(f'TaskPane{n}.bmp')   # 24-bit BMP
    imgs.append(im)

# Voorbeeld op de grijze tab, met wit als doorzichtig
W = sum(i.width for i in imgs) + 10 * 7
c = Image.new('RGB', (W, 140), TAB)
x = 10
for im in imgs:
    m = Image.eval(im.convert('L'), lambda v: 0 if v == 255 else 255)
    px = im.load()
    mask = Image.new('L', im.size, 255)
    mp = mask.load()
    for yy in range(im.height):
        for xx in range(im.width):
            if px[xx, yy] == KEY: mp[xx, yy] = 0
    c.paste(im, (x, 5), mask)
    x += im.width + 10
c.resize((W * 3, 420), Image.NEAREST).save('preview.png')
big = icon(128).resize((512, 512), Image.NEAREST)
