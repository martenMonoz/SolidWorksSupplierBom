# Tekent de Task Pane-iconen voor de tab Vergelijkingen (Equations):
# een blad met blauwe kopregel en een oranje sigmateken, in dezelfde stijl als de stuklijsttab.
# Gebruik: python tools/Draw-EquationIcons.py  (schrijft Equations<n>.bmp in de huidige map)
from PIL import Image, ImageDraw
SS = 8
OUT = (50, 50, 50)
NAVY = (0, 55, 85)
LBLUE = (124, 196, 226)
LINE = (90, 90, 90)
ORANGE = (243, 146, 0)
ORANGE_D = (196, 104, 0)
TAB = (212, 212, 212)
KEY = (255, 255, 255)

def icon(n):
    s = n / 20.0
    ow = {20: 1, 32: 1, 40: 2, 64: 2, 96: 3, 128: 4}[n]
    big = Image.new('RGBA', (n * SS, n * SS), (0, 0, 0, 0))
    d = ImageDraw.Draw(big)
    P = lambda v: int(round(v * s)) * SS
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

    # Blad met kopregel
    box(1, 1, 15, 19, None, grad=((250, 250, 250), (222, 222, 222)))
    box(1, 1, 15, 5, LBLUE, outline=NAVY)
    # Regels "a = b"
    for y in (7, 10, 13):
        solid(3, y, 5.5, y + 1, LINE)
        solid(6.5, y - 0.5, 8, y, NAVY) if n >= 40 else None
        solid(6.5, y + 0.5, 8, y + 1, NAVY) if n >= 40 else None
        solid(9, y, 13, y + 1, LINE)
    # Oranje sigma rechtsonder
    t = max(1.4, 2.0 if n < 40 else 1.6)
    x0, y0, x1, y1 = 10, 9, 19.5, 19.5
    pts_outer = [(x0, y0), (x1, y0), (x1, y0 + 3), (x1 - t, y0 + 3), (x1 - t, y0 + t),
                 (x0 + 3.4, y0 + t), (x0 + 6.2, (y0 + y1) / 2), (x0 + 3.4, y1 - t),
                 (x1 - t, y1 - t), (x1 - t, y1 - 3), (x1, y1 - 3), (x1, y1), (x0, y1), (x0, y1 - 1.2),
                 (x0 + 4.0, (y0 + y1) / 2), (x0, y0 + 1.2)]
    C = lambda p: (p[0] * s * SS, p[1] * s * SS)
    d.polygon([C(p) for p in pts_outer], fill=ORANGE + (255,), outline=ORANGE_D + (255,))

    small = big.resize((n, n), Image.BOX)
    out = Image.new('RGB', (n, n), KEY)
    sp, op = small.load(), out.load()
    for y in range(n):
        for x in range(n):
            r, g, b, a = sp[x, y]
            if a < 20:
                continue
            f = a / 255.0
            op[x, y] = tuple(min(254, round(v * f + t2 * (1 - f))) for v, t2 in zip((r, g, b), TAB))
    return out

if __name__ == '__main__':
    imgs = []
    for n in (20, 32, 40, 64, 96, 128):
        im = icon(n)
        im.save(f'Equations{n}.bmp')
        imgs.append(im)
    W = sum(i.width for i in imgs) + 10 * 7
    c = Image.new('RGB', (W, 140), TAB)
    x = 10
    for im in imgs:
        mask = Image.new('L', im.size, 255)
        px, mp = im.load(), mask.load()
        for yy in range(im.height):
            for xx in range(im.width):
                if px[xx, yy] == KEY: mp[xx, yy] = 0
        c.paste(im, (x, 5), mask)
        x += im.width + 10
    c.resize((W * 3, 420), Image.NEAREST).save('equations-preview.png')
