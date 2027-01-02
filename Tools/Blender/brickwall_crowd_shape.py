"""관중 열 종의 생김새. 치수는 확정 그림(가로 1600)의 픽셀 자리 그대로 적는다.

부위마다 "겉면까지의 거리"를 재는 함수를 두고 서로 부드럽게 녹여 붙인다(찰흙처럼).
x는 그림의 오른쪽, y는 깊이(앞이 -), z는 위. 단위는 픽셀.
"""
import math
import numpy as np

INK = dict(
    black='#4a4760', hat='#424056', white='#f4efec', cream='#f0dfb8', glow='#fff0b4', dark='#40292e', gold='#deb55a',
    violet='#b295d6', plum='#6f5a8c', vest='#6d5874', brown='#7d5f50', red='#d4685a', hair='#54456c', horn='#f2dfb4',
    fox='#f6efec', blush='#f0a09c', skin='#f3bd98', rose='#f3ccd2', gown='#f1ecf0', tiger='#e59a45', bark='#784a38', belly='#f7dfb4',
    stone='#8497c6', stonedark='#5c6ea2', sash='#cf6254', beard='#f6f5f3', robe='#7f9a7c', robedark='#597259', leaf='#87a650',
    toad='#9bb062', paw='#f6e3bf', tail='#f6efec', palm='#9bb062', brow='#c6d0ea', muzzle='#9fb0da', toaddark='#788f4b', shell='#f1e6e2', cuff='#3f5a48', fan='#f2e3bd', pale='#f5f1f2',
)
RGB = {k: np.array([int(v[i:i + 2], 16) / 255 for i in (1, 3, 5)]) for k, v in INK.items()}
RGB['shine'] = np.array([1.3, 1.3, 1.3])    # 그늘을 입혀도 하얗게 남는 광택
NAMES = list(INK)
UP, REST, CLAP = 'Up', 'Rest', 'Clap'


def _a(v):
    return np.asarray(v, float)


def segment(p, a, b):
    """선분까지의 거리와 선분 위 자리(0~1)."""
    a, b = _a(a), _a(b)
    d = b - a
    t = np.clip(((p - a) @ d) / max(d @ d, 1e-9), 0, 1)
    return np.linalg.norm(p - a - t[:, None] * d, axis=1), t


class Figure:
    def __init__(self, cx, ground):
        self.cx, self.ground, self.parts, self.paints = cx, ground, [], []

    def at(self, x, y, depth=0.):
        return np.array([x - self.cx, depth, self.ground - y], float)

    # ------------------------------------------------ 부위
    def add(self, ink, k, fn, lo, hi):
        #  너무 얕게 붙이면 틈에 검은 실선이 남는다.
        pad, k = 30, max(k, 4)
        self.parts.append((NAMES.index(ink), k, fn, _a(lo) - pad, _a(hi) + pad))

    def ell(self, c, r, ink, k=3., tilt=0.):
        """타원 공. tilt는 그림 위에서 도는 각도(도)."""
        c, r, s, co = _a(c), _a(r), math.sin(math.radians(tilt)), math.cos(math.radians(tilt))

        def fn(p):
            q = p - c
            if tilt:
                q = np.stack([q[:, 0] * co + q[:, 2] * s, q[:, 1], -q[:, 0] * s + q[:, 2] * co], 1)
            k0 = np.linalg.norm(q / r, axis=1)
            k1 = np.linalg.norm(q / (r * r), axis=1)
            return np.where(k0 < 1e-6, -r.min(), k0 * (k0 - 1) / np.maximum(k1, 1e-9))
        m = r.max() if tilt else r
        self.add(ink, k, fn, c - m, c + m)

    def tube(self, pts, radii, ink, k=3., flat=1.):
        """점들을 지나는 살. 점마다 굵기가 다르다. flat은 앞뒤 두께 비율."""
        pts = [_a(p) for p in pts]
        #  꺾이지 않게 사이를 곡선으로 채운다.
        line, rad = [pts[0]], [radii[0]]
        for i in range(len(pts) - 1):
            p0, p1, p2, p3 = pts[max(i - 1, 0)], pts[i], pts[i + 1], pts[min(i + 2, len(pts) - 1)]
            for j in range(1, 7 if len(pts) > 2 else 2):
                t = j / (6 if len(pts) > 2 else 1)
                line.append(.5 * ((2 * p1) + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t ** 3))
                u = t * t * (3 - 2 * t)
                rad.append(radii[i] * (1 - u) + radii[i + 1] * u)
        y0 = np.mean([p[1] for p in line])

        def fn(p):
            best = np.full(len(p), 1e9)
            q = p.copy()
            q[:, 1] = (q[:, 1] - y0) / flat + y0
            for i in range(len(line) - 1):
                d, t = segment(q, line[i], line[i + 1])
                e = d - (rad[i] * (1 - t) + rad[i + 1] * t)
                h = np.maximum(6 - np.abs(best - e), 0)
                best = np.minimum(best, e) - h * h / 24 * (i > 0)
            return best * min(1., flat) if flat != 1 else best
        m = max(radii)
        self.add(ink, k, fn, np.min(line, 0) - m, np.max(line, 0) + m)

    def lathe(self, c, profile, ink, k=3., soft=3., deep=1., wave=0., waves=9):
        """옆모습 (반지름, 높이)를 돌려 만든 몸통·치마·갓. wave는 치맛자락 물결."""
        c, n = _a(c), len(profile)
        line = []
        for i in range(n - 1):
            p0, p1, p2, p3 = (_a(profile[min(max(j, 0), n - 1)]) for j in range(i - 1, i + 3))
            line += [tuple(.5 * ((2 * p1) + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t ** 3)) for t in (0, .25, .5, .75)]
        prof = [(0., profile[0][1])] + line + [profile[-1], (0., profile[-1][1])]
        lo_z, hi_z = min(q[1] for q in profile), max(q[1] for q in profile)

        def fn(p):
            x, y, z = p[:, 0] - c[0], (p[:, 1] - c[1]) / deep, p[:, 2] - c[2]
            r = np.hypot(x, y)
            if wave:
                r = r - wave * np.clip((hi_z - z) / (hi_z - lo_z), 0, 1) ** 2 * np.cos(waves * np.arctan2(y, x))
            d, inside = np.full(len(p), 1e9), np.zeros(len(p), bool)
            for (r0, z0), (r1, z1) in zip(prof, prof[1:] + prof[:1]):
                er, ez = r1 - r0, z1 - z0
                if abs(er) + abs(ez) < 1e-6:
                    continue
                if r0 > 0 or r1 > 0:
                    t = np.clip(((r - r0) * er + (z - z0) * ez) / (er * er + ez * ez), 0, 1)
                    d = np.minimum(d, np.hypot(r - r0 - t * er, z - z0 - t * ez))
                hit = (z0 > z) != (z1 > z)
                if ez:
                    inside ^= hit & (r < er * (z - z0) / ez + r0)
            return np.where(inside, -d, d) * min(1., deep) - soft
        m = max(q[0] for q in profile) + abs(wave)
        self.add(ink, k, fn, c + _a([-m, -m * deep, lo_z]), c + _a([m, m * deep, hi_z]))

    def ring(self, c, rx, ry, thick, ink, k=2., tall=1., tilt=0.):
        """몸을 두르는 띠."""
        c = _a(c)

        def fn(p):
            q = p - c
            z = q[:, 2] - tilt * q[:, 1]
            k0 = np.hypot(q[:, 0] / rx, q[:, 1] / ry)
            k1 = np.hypot(q[:, 0] / rx ** 2, q[:, 1] / ry ** 2)
            return np.hypot(k0 * (k0 - 1) / np.maximum(k1, 1e-9), z / tall) * min(1, tall) - thick
        m = _a([rx, ry, 0]) + thick * max(1, tall) + abs(tilt) * ry
        self.add(ink, k, fn, c - m, c + m)

    def disc(self, c, axis, r, half, ink, k=2., soft=4.):
        """축을 두른 납작한 원통(소매 끝동, 손목 띠)."""
        c, axis = _a(c), _a(axis) / np.linalg.norm(axis)

        def fn(p):
            q = p - c
            h = q @ axis
            a = np.linalg.norm(q - h[:, None] * axis, axis=1) - (r - soft)
            b = np.abs(h) - (half - soft)
            return np.hypot(np.maximum(a, 0), np.maximum(b, 0)) + np.minimum(np.maximum(a, b), 0) - soft
        self.add(ink, k, fn, c - r - half, c + r + half)

    def slab(self, c, half, ink, k=2., soft=3., turn=0., lean=0.):
        """모서리 둥근 판."""
        c, half = _a(c), _a(half)
        s, co, s2, c2 = math.sin(math.radians(turn)), math.cos(math.radians(turn)), math.sin(lean), math.cos(lean)

        def fn(p):
            q = p - c
            q = np.stack([q[:, 0] * co + q[:, 2] * s, q[:, 1], -q[:, 0] * s + q[:, 2] * co], 1)
            q = np.stack([q[:, 0], q[:, 1] * c2 + q[:, 2] * s2, -q[:, 1] * s2 + q[:, 2] * c2], 1)
            q = np.abs(q) - (half - soft)
            return np.linalg.norm(np.maximum(q, 0), axis=1) + np.minimum(q.max(1), 0) - soft
        m = np.linalg.norm(half)
        self.add(ink, k, fn, c - m, c + m)

    def dist(self, p, inks=False):
        d, raw, ink = np.full(len(p), 60.), np.full(len(p), 1e9), np.zeros(len(p), int)
        mix, total = np.zeros((len(p), 3)), np.full(len(p), 1e-30)
        for i, k, fn, lo, hi in self.parts:
            near = np.where(np.all((p > lo) & (p < hi), 1))[0]
            if not len(near):
                continue
            e, a = fn(p[near]), d[near]
            h = np.maximum(k - np.abs(a - e), 0) / k
            d[near] = np.minimum(a, e) - h * h * k * .25
            if inks:
                win = e < raw[near]
                raw[near[win]], ink[near[win]] = e[win], i
                w = np.exp(-np.clip(e, -20, 60) / .8)
                mix[near] += w[:, None] * RGB[NAMES[i]]
                total[near] += w
        #  발밑은 바닥에서 납작하게 끊는다.
        d = np.maximum(d, -p[:, 2])
        return (d, ink, mix / total[:, None]) if inks else d

    # ------------------------------------------------ 물감
    def paint(self, fn, ink, on=None, front=True, alpha=1.):
        """fn(x, y, z) < 0 인 곳을 칠한다. on은 그 색 위에만."""
        self.paints.append((fn, ink, [NAMES.index(o) for o in on] if on else None, front, alpha))

    def stroke(self, pts, width, ink, on=None, front=True, alpha=1., curve=True):
        """그림에 그은 붓 자국. width 하나면 끝이 둥글고, 둘이면 처음·끝, 셋이면 처음·가운데·끝 굵기."""
        pts = [self.at(*q)[[0, 2]] for q in pts]
        if curve and len(pts) > 2:
            line = []
            for i in range(len(pts) - 1):
                p0, p1, p2, p3 = pts[max(i - 1, 0)], pts[i], pts[i + 1], pts[min(i + 2, len(pts) - 1)]
                for j in range(6):
                    t = j / 6
                    line.append(.5 * ((2 * p1) + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t ** 3))
            pts = line + [pts[-1]]
        w = np.atleast_1d(_a(width))
        n = len(pts) - 1

        def fn(x, y, z):
            p, best = np.stack([x, z], 1), np.full(len(x), 1e9)
            for i in range(n):
                d, t = segment(p, pts[i], pts[i + 1])
                best = np.minimum(best, d - np.interp((i + t) / n, np.linspace(0, 1, len(w)), w) if len(w) > 1 else d - w[0])
            return best
        self.paint(fn, ink, on, front, alpha)

    def dab(self, x, y, rx, ry, ink, on=None, front=True, alpha=1., soft=0., tilt=0.):
        """둥근 물감. soft가 있으면 가장자리가 번진다(볼 터치)."""
        c, s, co = self.at(x, y), math.sin(math.radians(tilt)), math.cos(math.radians(tilt))

        def fn(px, py, pz):
            u, v = px - c[0], pz - c[2]
            u, v = u * co + v * s, -u * s + v * co
            e = (np.hypot(u / rx, v / ry) - 1) * min(rx, ry)
            return e / soft if soft else e
        self.paint(fn, ink, on, front, alpha if not soft else -alpha)

    def eyes(self, x0, x1, y, w, on, thick=3.4, h=.62, ink='dark'):
        for x in (x0, x1):
            self.stroke([(x - w, y + w * h * .5), (x - w * .55, y - w * h * .32), (x, y - w * h * .62), (x + w * .55, y - w * h * .32), (x + w, y + w * h * .5)],
                        (thick * .7, thick * 1.15, thick * .7), ink, on)

    def laugh(self, x, y, w, h, on, fangs=0, inside='#8f3d3f', tongue='#f09a92'):
        """활짝 벌린 입: 위는 완만하고 아래는 둥글다. (x, y)는 윗입술 가운데."""
        c = self.at(x, y)

        def hole(px, py, pz):
            u, v = (px - c[0]) / w, (c[2] - pz)
            top = -h * .16 * u * u
            round_ = (np.hypot(u, np.maximum(v - top, 0) / h) - 1) * min(w, h)
            return np.maximum(round_, top - v)
        for name, col in (('_in', inside), ('_to', tongue)):
            if name not in RGB:
                RGB[name] = np.array([int(col[i:i + 2], 16) / 255 for i in (1, 3, 5)])
        self.paint(lambda a, b, d: hole(a, b, d) - 2.2, 'dark', on, True, .35)
        self.paint(hole, '_in', on)
        self.paint(lambda a, b, d: np.maximum(hole(a, b, d) + 1.5, (np.hypot((a - c[0]) / (w * .72), (c[2] - d - h * 1.02) / (h * .56)) - 1) * h * .5), '_to', on)
        for k in ((-1, 1) if fangs else ()):
            fx = c[0] + k * w * .56

            def fang(px, py, pz, fx=fx):
                down = c[2] - pz
                side = np.abs(px - fx) - fangs * .55 * (1 - down / fangs)
                return np.maximum(np.maximum(side, down - fangs), hole(px, py, pz))
            self.paint(fang, 'white')

    def blush(self, x0, x1, y, r, on, alpha=.55):
        for x in (x0, x1):
            self.dab(x, y, r, r * .72, 'blush', on, True, alpha, soft=r * .5)

    def swirl(self, x, y, r, width, ink, on, flip=1, turns=1.6, start=0., alpha=1., front=True):
        pts = []
        for i in range(18):
            t = i / 17
            a = math.radians(start) + flip * t * turns * 2 * math.pi
            pts.append((x + math.cos(a) * r * (1 - t * .86), y - math.sin(a) * r * (1 - t * .86)))
        self.stroke(pts, (width * .8, width, width * .6), ink, on, front, alpha, curve=False)

    def colour(self, p, n):
        """겉면 점 p의 색. 접힌 곳은 어둡고 위를 보는 면은 밝다."""
        _, ink, col = self.dist(p, True)
        x, y, z = p.T
        for fn, name, on, front, alpha in self.paints:
            e = fn(x, y, z)
            a = np.clip(.5 - e / 1.4, 0, 1) * alpha if alpha >= 0 else np.clip(-e, 0, 1) * -alpha
            if front:
                a = a * np.clip(.35 - n[:, 1] * 4, 0, 1)
            if on is not None:
                a = a * np.isin(ink, on)
            col = col * (1 - a[:, None]) + RGB[name] * a[:, None]
        dark = np.zeros(len(p))
        for h, w in ((4., .45), (9., .75), (18., .6), (32., .35)):
            dark += w * np.clip(1 - self.dist(p + n * h) / h, 0, 1)
        shade = np.clip(dark / 2.4, 0, 1) ** 1.15
        col = col * (1 - shade[:, None] * np.array([.30, .38, .32]))
        #  왼쪽 위 앞에서 드는 부드러운 빛을 미리 그려 넣는다. 그늘은 검정이 아니라 보랏빛으로 진다.
        key = n @ (np.array([-.42, -.62, .66]) / 1.0)
        lit = np.clip(.5 + .62 * key, 0, 1)
        lit = (lit * lit * (3 - 2 * lit))[:, None]
        col = col * (np.array([.78, .75, .82]) * (1 - lit) + np.array([1.05, 1.04, 1.03]) * lit)
        #  가장자리로 돌아가는 면에 얇은 달빛.
        edge = np.clip(1 + n[:, 1] * 1.25, 0, 1) ** 2.5 * np.clip(n[:, 2] + .35, 0, 1) * (1 - shade)
        col = col + edge[:, None] * np.array([.10, .12, .20])
        high = np.clip(z / max(z.max(), 1), 0, 1)
        col = col * (.93 + .09 * high)[:, None]
        return np.clip(col, 0, 1)

    # ------------------------------------------------ 함께 쓰는 부품
    def stick(self, hand, tip, k=2.):
        """응원봉."""
        a, b = _a(hand), _a(tip)
        d = (b - a) / np.linalg.norm(b - a)
        self.tube([a - d * 2, a + d * 24], [6.5, 6.5], 'brown', k)
        self.tube([a + d * 26, b], [9.5, 12.5], 'glow', k)

    def bow(self, x, y, depth, ink, size=1., drop=55, spread=12, out=8):
        c = self.at(x, y, depth)
        for s in (-1, 1):
            self.ell(c + [s * 13 * size, 1, 3], (13 * size, 7 * size, 9 * size), ink, 3, s * 14)
            self.tube([c + [0, 0, -4], c + [s * spread * .5, -3 - out * .5, -drop * .5], c + [s * spread, -2 - out, -drop]], [6.5 * size, 9 * size, 10 * size], ink, 3, .6)
        self.ell(c + [0, -4, 0], (9 * size, 9 * size, 9 * size), ink, 2)

    def feet(self, x0, x1, y, r, ink, toes=True, depth=-10, k=4):
        for x in (x0, x1):
            self.ell(self.at(x, y, depth), r, ink, k)
            if toes:
                for j in (-1, 1):
                    self.stroke([(x + j * r[0] * .28, y + 1), (x + j * r[0] * .30, y + r[2] * .75)], 2., 'dark', [ink], alpha=.25)


def reaper(pose):
    f = Figure(187, 388)
    f.lathe(f.at(187, 388), [(70, 24), (82, 30), (70, 78), (52, 120), (50, 150), (42, 172), (26, 182)], 'black', 8, 4, .78, 3.5, 7)
    f.feet(152, 223, 375, (27, 32, 15), 'hat', False)
    f.ell(f.at(187, 170, -4), (59, 52, 54), 'pale', 3)
    f.ell(f.at(187, 157, 18), (68, 50, 64), 'hair', 3)
    f.tube([f.at(130, 140, -8), f.at(125, 190, -14), f.at(127, 240, -24)], [12, 15, 10], 'hair', 4)
    f.tube([f.at(244, 140, -8), f.at(249, 190, -14), f.at(247, 240, -24)], [12, 15, 10], 'hair', 4)
    for x in (126, 248):
        f.ell(f.at(x, 219, -32), (11, 11, 11), 'cream', 1)
        f.ell(f.at(x, 268, -42), (9.5, 9.5, 9.5), 'cream', 1)
        f.tube([f.at(x, 225, -33), f.at(x, 262, -39)], [3.6, 3.6], 'hair', 1)
    #  갓
    f.lathe(f.at(190, 100, 0), [(60, 7), (112, 0), (140, -16), (142, -14), (118, 4), (66, 15), (54, 20), (47, 68), (30, 73)], 'hat', 3, 2, .88)
    f.ring(f.at(190, 90, 0), 53, 47, 4, 'black', 2, 2.)
    #  깃과 띠
    f.stroke([(222, 208), (187, 250)], 6.5, 'cream', ['black'])
    f.stroke([(152, 208), (187, 252), (192, 262)], 6.5, 'cream', ['black'], curve=False)
    f.ring(f.at(187, 273, 0), 53, 42, 6, 'cream', 2, 1.3)
    f.bow(207, 273, -44, 'cream', .95, 66, 6, 17)
    for x in (128, 160, 232, 250):
        f.stroke([(x + (187 - x) * .35, 300), (x, 362)], (1, 3), 'dark', ['black'], alpha=.25)
    f.stroke([(150, 160), (176, 162)], (3.4, 4.2), 'dark', ['pale'])
    f.stroke([(200, 162), (226, 160)], (4.2, 3.4), 'dark', ['pale'])
    f.stroke([(178, 184), (197, 184)], 2., 'dark', ['pale'])
    f.blush(150, 226, 180, 15, ['pale'], .22)

    def sleeve(a, b, hand, r=27):
        f.tube([a, (_a(a) + b) / 2 + [0, 0, 2], b], [26, r - 2, r], 'black', 12)
        f.ell(hand, (16, 16, 17), 'pale', 3)
    if pose == UP:
        sleeve(f.at(148, 238), f.at(84, 226, -12), f.at(68, 194, -14))
        f.stick(f.at(67, 194, -22), f.at(74, 128, -24))
        sleeve(f.at(226, 238), f.at(268, 296, -2), f.at(274, 325, -4))
    else:
        gap = 34 if pose == REST else 11
        sleeve(f.at(146, 238), f.at(187 - gap - 34, 268, -46), f.at(187 - gap, 250, -72), 25)
        sleeve(f.at(228, 238), f.at(187 + gap + 34, 268, -46), f.at(187 + gap, 250, -72), 25)
    return f


def _goblin(pose, brute):
    f = Figure(787 if brute else 484, 388)
    if brute:
        X, skin, vest, pants = 787, 'red', 'brown', 'vest'
        f.lathe(f.at(X, 388), [(92, 58), (112, 66), (110, 104), (101, 138), (80, 166), (40, 182)], vest, 8, 5, .82)
        for s in (-1, 1):
            f.ell(f.at(X + s * 46, 342, 0), (54, 52, 32), pants, 10)
            f.tube([f.at(X + s * 50, 345, 0), f.at(X + s * 54, 368, -2)], [32, 32], skin, 5)
        f.feet(X - 56, X + 56, 373, (45, 50, 17), skin)
        hc, hr, hw = (X + 4, 152), (88, 68, 68), 1.28
    else:
        X, skin, vest, pants = 484, 'violet', 'vest', 'brown'
        f.lathe(f.at(X, 388), [(62, 66), (70, 72), (62, 110), (50, 140), (30, 158)], vest, 7, 4, .78)
        for s in (-1, 1):
            f.ell(f.at(X + s * 32, 338, 0), (38, 38, 25), pants, 9)
            f.tube([f.at(X + s * 38, 345, 0), f.at(X + s * 42, 368, -2)], [22, 23], skin, 4)
        f.feet(X - 44, X + 44, 374, (29, 34, 15), skin)
        hc, hr, hw = (X, 174), (68, 56, 57), 1.
    hx, hy = hc
    f.ell(f.at(hx, hy, -6), hr, skin, 3)
    for s in (-1, 1):
        f.ell(f.at(hx + s * hr[0] * .99, hy + 14, 0), (13 * hw, 9, 16 * hw), skin, 5)
    #  곱슬머리
    f.ell(f.at(hx, hy - 20, 20), (hr[0] * 1.10, hr[1] * .98, hr[2] * .98), 'hair', 6)
    curls = [(-1.16, .10, 20), (-1.20, -.34, 24), (-1.0, -.74, 26), (-.62, -1.0, 26), (-.2, -1.10, 24), (.24, -1.10, 24), (.64, -1.0, 26), (1.0, -.74, 26), (1.20, -.34, 24), (1.16, .10, 20)]
    for i, (u, v, r) in enumerate(curls):
        f.ell(f.at(hx + u * hr[0], hy + v * hr[2] + 6, 2 if i % 2 else 10), (r * hw, r * hw * 1.05, r * hw * .92), 'hair', 7)
    lift = .16 if brute else 0
    for u, v, r in ((-.84, -.50 - lift, 20), (-.42, -.76 - lift, 23), (.06, -.64 - lift, 19), (.46, -.82 - lift, 22), (.84, -.52 - lift, 19)):
        f.ell(f.at(hx + u * hr[0], hy + v * hr[2], -hr[1] * .62), (r * hw, 15, r * hw * .8), 'hair', 6)
    horns = [(hx - 50, 92, -14), (hx + 52, 92, 14)] if brute else [(hx + 10, 118, 2)]
    for x, y, lean in horns:
        f.tube([f.at(x, y, -12), f.at(x + lean * .5, y - 22, -14), f.at(x + lean, y - (50 if brute else 54), -14)], [19, 14, 4], 'horn', 3)
        for j in (10, 22):
            f.stroke([(x - 16, y - j + 1), (x, y - j + 4), (x + 18, y - j + 1)], 1.3, 'brown', ['horn'], False, .45)
    w = 17 if brute else 15
    f.eyes(hx - hr[0] * .46, hx + hr[0] * .46, hy + 2, w, [skin], 3.8 if brute else 3.3)
    f.laugh(hx + 2, hy + (16 if brute else 15), 37 if brute else 27, 33 if brute else 27, [skin], 5 if brute else 0)
    f.blush(hx - hr[0] * .68, hx + hr[0] * .68, hy + 22, 15 * hw, [skin], .4)
    if brute:
        for s in (-1, 1):
            f.stroke([(hx + s * 21, hy - 29), (hx + s * 38, hy - 35), (hx + s * 57, hy - 25)], (4, 6, 4), 'dark', [skin])
    #  조끼 깃, 구름 무늬, 띠
    top, mid = (212, 285) if brute else (232, 292)
    span = 34 if brute else 27
    f.stroke([(X + span, top - 4), (X - 8, mid - 6)], 6.5 * hw, 'cream', [vest])
    f.stroke([(X - span, top - 4), (X + 2, mid - 26)], 6.5 * hw, 'cream', [vest])
    for s in (-1, 1):
        bx, by, r = X + s * (62 if brute else 42), (272 if brute else 288), (21 if brute else 14)
        f.swirl(bx, by, r, 3.6 * hw, 'cream', [vest], -s, 1.35, 90)
        f.stroke([(bx, by - r), (bx + s * r * 1.1, by - r * .2), (bx + s * r * 2.0, by + r * .55), (bx + s * r * 3, by + r * .4)], (3.6 * hw, 5 * hw, 4 * hw), 'cream', [vest])
    hem = 322 if brute else 314
    f.ring(f.at(X, hem - (22 if brute else 12), 0), 110 if brute else 69, 90 if brute else 54, 6 * hw, 'cream', 2, 1.1)
    f.bow(X + 2, hem - (20 if brute else 11), -94 if brute else -57, 'cream', 1.25 if brute else .85, 40 if brute else 32, 20)

    R = 30 if brute else 18
    def arm(s, pts, fist):
        f.tube(pts, [R * 1.08, R, R * .92], skin, 10)
        a, b = _a(pts[1]), _a(pts[2])
        c = a + (b - a) * .62
        d = (b - a) / np.linalg.norm(b - a)
        f.disc(c, d, R * 1.2, 8.5 * hw, 'cream', 2, 5)
        f.ell(fist, (R * 1.18, R * 1.1, R * 1.18), skin, 4)
        for j in (-1, 0, 1):
            x, z = fist[0] + f.cx, f.ground - fist[2]
            f.stroke([(x + j * R * .46, z - R * .5), (x + j * R * .42, z + R * .1)], 2.2, 'dark', [skin], alpha=.2)
    if brute:
        if pose == UP:
            arm(-1, [f.at(716, 228), f.at(694, 190, -6), f.at(676, 158, -10)], f.at(671, 142, -20))
            a, b = f.at(652, 190, -14), f.at(686, 44, -24)
            f.tube([a, a + (b - a) * .45, b], [10, 14, 27], 'gold', 3)
            d = (b - a) / np.linalg.norm(b - a)
            for t in (.62, .82, 1.0):
                for s, dy in ((-1, 0), (1, 0), (0, -1)):
                    f.ell(a + (b - a) * t + np.array([s * d[2], 0, -s * d[0]]) * (17 + 8 * t) + [0, dy * (17 + 8 * t), 0], (8, 8, 8), 'horn', 2)
            arm(1, [f.at(858, 228), f.at(888, 240, -6), f.at(908, 222, -12)], f.at(914, 206, -14))
        else:
            arm(-1, [f.at(712, 226), f.at(672, 262, -8), f.at(668, 296, -22)], f.at(672, 308, -28))
            arm(1, [f.at(862, 226), f.at(902, 262, -8), f.at(906, 296, -22)], f.at(902, 308, -28))
    elif pose == UP:
        arm(-1, [f.at(438, 252), f.at(412, 226, -6), f.at(392, 204, -10)], f.at(384, 190, -12))
        arm(1, [f.at(530, 252), f.at(556, 228, -6), f.at(574, 206, -10)], f.at(582, 192, -12))
    else:
        arm(-1, [f.at(438, 250), f.at(414, 278, -8), f.at(412, 304, -18)], f.at(414, 312, -20))
        arm(1, [f.at(530, 250), f.at(554, 278, -8), f.at(556, 304, -18)], f.at(554, 312, -20))
    return f


def imp(pose):
    return _goblin(pose, False)


def brute(pose):
    return _goblin(pose, True)


def fox(pose):
    f = Figure(1125, 386)
    X = 1125
    #  꼬리 아홉: 뿌리는 좁고 가운데가 통통하고 끝이 뾰족하다. 번갈아 앞뒤로 겹친다.
    tips = [(1108, 52), (1004, 108), (1246, 108), (962, 186), (1288, 186), (956, 268), (1294, 268), (986, 342), (1264, 342)]
    for i, (tx, ty) in enumerate(tips):
        o, t = f.at(X, 268, 40), f.at(tx, ty, 44 + (i % 2) * 20)
        d = t - o
        side = np.array([-d[2], 0, d[0]]) / np.linalg.norm(d)
        bend = side * (14 if tx < X else -14)
        f.tube([o + d * .1, o + d * .42 + bend * .4, o + d * .70 + bend, o + d * .87 + bend * .55, t + d * .07 - side * np.sign(bend @ side) * 9], [14, 34, 43, 27, 3], 'tail', 3, .72)
        L, c2, dd = np.linalg.norm(d), (o + d)[[0, 2]], (d / np.linalg.norm(d))[[0, 2]]
        f.paint(lambda x, y, z, c2=c2, dd=dd: np.where(y > 14, -(((x - c2[0]) * dd[0] + (z - c2[1]) * dd[1]) + 15) / 26, 9), 'blush', ['tail'], False, -.85)
        for s in (-1, 1):
            a, b = o + d * .5 + side * s * 11, o + d * .78 + side * s * 9
            f.stroke([(a[0] + X, f.ground - a[2]), (b[0] + X, f.ground - b[2])], (.6, 1.6, .6), 'brown', ['tail'], True, .09)
    f.lathe(f.at(X, 386), [(62, 22), (72, 30), (62, 70), (36, 112), (38, 142), (26, 164)], 'fox', 6, 4, .8, 3, 8)
    f.feet(1092, 1160, 375, (23, 27, 13), 'fox')
    f.ell(f.at(X, 166, -14), (64, 50, 48), 'fox', 4)
    for s in (-1, 1):
        for dy, l in ((8, 84), (24, 78)):
            f.tube([f.at(X + s * 44, 176 + dy * .6, -14), f.at(X + s * l, 176 + dy, -12)], [20, 3], 'fox', 9)
        f.tube([f.at(X + s * 42, 138, -8), f.at(X + s * 52, 112, -6), f.at(X + s * 60, 84, -4)], [25, 17, 3], 'fox', 6, .55)
        f.stroke([(X + s * 49, 122), (X + s * 53, 110), (X + s * 57, 97)], (9, 7.5, 1.5), 'blush', ['fox'])
    f.eyes(X - 32, X + 32, 173, 16, ['fox'], 3.3)
    for s in (-1, 1):
        f.stroke([(X + s * 47, 176), (X + s * 55, 172)], (2.4, 1), 'dark', ['fox'])
    f.laugh(X, 187, 15, 24, ['fox'], 0)
    f.dab(X, 181, 5, 3.2, 'sash', ['fox'])
    f.blush(X - 48, X + 48, 188, 15, ['fox'], .6)
    f.swirl(X, 148, 11, 2.7, 'sash', ['fox'], 1, 1.3, 250)
    f.stroke([(X + 24, 222), (X - 8, 258)], 4, 'cream', ['fox'])
    f.stroke([(X - 24, 222), (X + 4, 250)], 4, 'cream', ['fox'])
    f.ring(f.at(X, 271, 0), 39, 32, 6.5, 'sash', 2, 1.2)
    f.bow(X + 2, 271, -36, 'sash', .82, 58, 15, 20)
    for k, x in enumerate((1094, 1112, 1140, 1158)):
        f.stroke([(X + (x - X) * .6, 300), (x, 358)], (.6, 2), 'brown', ['fox'], alpha=.12)
    for s in (-1, 1):
        if pose == UP:
            paw = f.at(X + s * 58, 213, -52)
            f.tube([f.at(X + s * 32, 246, -6), f.at(X + s * 52, 244, -36), paw], [17, 17, 16], 'fox', 7)
            f.ell(paw, (24, 21, 22), 'fox', 5)
            f.dab(X + s * 58, 217, 7.5, 6, 'blush', ['fox'])
            for j in (-1, 0, 1):
                f.dab(X + s * 58 + j * 9, 204 + abs(j) * 3, 3.4, 4, 'blush', ['fox'])
        else:
            f.tube([f.at(X + s * 32, 246, -6), f.at(X + s * 44, 270, -32), f.at(X + s * 16, 264, -52)], [17, 19, 18], 'fox', 7)
    return f


def maiden(pose):
    f = Figure(1443, 386)
    X = 1443
    f.lathe(f.at(X, 386), [(66, 3), (78, 8), (62, 60), (42, 118), (42, 142), (28, 166)], 'gown', 6, 4, .78, 8, 8)
    f.ell(f.at(X, 170, -14), (63, 50, 53), 'rose', 3)
    f.ell(f.at(X, 158, 14), (79, 54, 78), 'hair', 6)
    f.tube([f.at(X, 170, 34), f.at(X, 250, 40), f.at(X, 318, 34)], [66, 72, 60], 'hair', 8, .5)
    for s in (-1, 1):
        #  가르마에서 양쪽으로 흐르는 앞머리와 안으로 말린 옆머리
        f.tube([f.at(X + s * 4, 96, -26), f.at(X + s * 44, 114, -46), f.at(X + s * 67, 156, -38), f.at(X + s * 76, 205, -14)], [13, 18, 17, 18], 'hair', 7)
        f.tube([f.at(X + s * 70, 190, -4), f.at(X + s * 84, 246, 4), f.at(X + s * 93, 296, 6), f.at(X + s * 88, 332, -2)], [20, 28, 24, 7], 'hair', 7)
        for j in range(3):
            f.stroke([(X + s * (64 + j * 8), 200), (X + s * (70 + j * 9), 250), (X + s * (74 + j * 7), 300)], (.5, 1.5, .5), 'plum', ['hair'], True, .7)
        f.stroke([(X + s * 10, 94), (X + s * 40, 108), (X + s * 62, 150)], (.5, 1.7, .6), 'plum', ['hair'], True, .9)
    f.eyes(X - 29, X + 29, 170, 13, ['rose'], 3.2)
    f.laugh(X, 182, 13, 17, ['rose'])
    f.blush(X - 38, X + 38, 183, 15, ['rose'], .8)
    for s in (-1, 1):
        f.stroke([(X + s * 19, 143), (X + s * 27, 139), (X + s * 36, 143)], (1, 2, 1), 'hair', ['rose'], alpha=.55)
    f.stroke([(X + 22, 222), (X - 4, 252)], 4, 'cream', ['gown'])
    f.stroke([(X - 22, 222), (X + 3, 246)], 4, 'cream', ['gown'])
    f.ring(f.at(X, 262, 0), 45, 35, 6, 'cream', 2, 1.3)
    f.bow(X + 2, 262, -38, 'cream', .85, 76, 5, 20)
    for x in (1398, 1418, 1470, 1490):
        f.stroke([(X + (x - X) * .6, 300), (x, 376)], (1, 4), 'plum', ['gown'], alpha=.12)
    for s in (-1, 1):
        if pose == UP:
            f.tube([f.at(X + s * 38, 240, -4), f.at(X + s * 60, 276, -22), f.at(X + s * 40, 252, -46)], [20, 30, 21], 'gown', 8)
            hand = f.at(X + s * 33, 236, -56)
            f.ell(hand, (16, 15, 17), 'rose', 3)
            f.stick(hand + [0, -12, 0], f.at(X + s * 62, 180, -62))
        else:
            f.tube([f.at(X + s * 38, 240, -4), f.at(X + s * 54, 272, -26), f.at(X + s * 26, 270, -48)], [20, 29, 23], 'gown', 8)
            f.ell(f.at(X + s * 11, 262, -60), (14, 13, 14), 'rose', 3)
    return f


def egg(pose):
    f = Figure(170, 752)
    f.lathe(f.at(170, 752), [(44, 24), (74, 36), (91, 66), (95, 104), (90, 146), (76, 188), (54, 220), (28, 239), (4, 245)], 'shell', 4, 8, .92)
    f.feet(136, 204, 738, (25, 30, 14), 'shell', False, -16, 2)
    for s in (-1, 1):
        if pose == UP:
            a, h = f.at(170 + s * 82, 634), f.at(170 + s * 108, 594, -12)
            f.tube([a, f.at(170 + s * 102, 622, -8), h], [20, 17, 16], 'shell', 9)
            f.ell(h, (20, 19, 20), 'shell', 4)
            f.stick(h + [0, -10, 0], f.at(170 + s * 122, 522, -24))
        else:
            f.tube([f.at(170 + s * 82, 640), f.at(170 + s * 106, 676, -8), f.at(170 + s * 104, 700, -14)], [20, 18, 19], 'shell', 12)
    f.dab(134, 552, 13, 21, 'shine', ['shell'], True, .8, soft=5, tilt=-30)
    return f


def tiger(pose):
    f = Figure(490, 752)
    X = 490
    f.ell(f.at(X, 668, 0), (90, 76, 80), 'tiger', 5)
    for s in (-1, 1):
        f.ell(f.at(X + s * 52, 712, -6), (46, 52, 34), 'tiger', 14)
    f.feet(X - 60, X + 60, 737, (44, 52, 17), 'belly', True, -20)
    f.ell(f.at(X, 592, -2), (60, 48, 26), 'belly', 6)
    f.ell(f.at(X, 524, -14), (95, 68, 73), 'tiger', 4)
    f.ell(f.at(X, 556, -44), (58, 38, 32), 'belly', 16)
    for s in (-1, 1):
        f.ell(f.at(X + s * 67, 460, 2), (28, 15, 28), 'bark', 6)
        f.dab(X + s * 66, 462, 17, 18, 'belly', ['bark'])
        f.ell(f.at(X + s * 62, 556, -26), (36, 32, 28), 'belly', 14)
    #  크림색 아래 얼굴
    c = f.at(X, 582)
    f.paint(lambda x, y, z: (np.hypot((x - c[0]) / 94, (z - c[2]) / 46) - 1) * 40, 'belly', ['tiger', 'belly'])
    f.dab(X, 694, 56, 52, 'belly', ['tiger'])
    f.eyes(X - 38, X + 38, 517, 17, ['tiger', 'belly'], 3.8)
    f.laugh(X, 536, 27, 33, ['belly', 'tiger'], 0)
    f.dab(X, 524, 12, 7.5, 'dark', None)
    f.blush(X - 62, X + 62, 546, 16, ['belly', 'tiger'], .55)
    f.stroke([(X, 468), (X, 494)], (5, 7, 1.5), 'bark', ['tiger'])
    for s in (-1, 1):
        f.stroke([(X + s * 20, 466), (X + s * 24, 480), (X + s * 15, 490)], (5, 6, 1), 'bark', ['tiger'])
        for y0, y1, l in ((514, 519, 73), (542, 543, 77)):
            f.stroke([(X + s * 102, y0), (X + s * l, y1)], (7.5, 3), 'bark', ['tiger', 'belly'], False)
        for y0, y1, l in ((632, 638, 70), (664, 667, 70), (696, 693, 72)):
            f.stroke([(X + s * 104, y0), (X + s * l, y1)], (9, 4), 'bark', ['tiger'], False)
    f.ring(f.at(X, 600, -4), 62, 52, 10, 'cream', 4, 1., .12)
    f.bow(X + 4, 608, -62, 'cream', 1.25, 42, 24)
    tail = [f.at(420, 706, 40), f.at(366, 704, 44), f.at(338, 668, 40), f.at(352, 636, 36)]
    f.tube(tail, [17, 18, 18, 17], 'tiger', 5)
    f.ell(f.at(354, 634, 36), (19, 18, 18), 'bark', 5)
    f.stroke([(352, 720), (372, 690)], 6, 'bark', ['tiger'], False)
    f.stroke([(316, 672), (356, 664)], 6, 'bark', ['tiger'], False)

    for s in (-1, 1):
        if pose == UP:
            pts = [f.at(X + s * 72, 632), f.at(X + s * 100, 600, -8), f.at(X + s * 120, 562, -12)] if s < 0 else [f.at(X + 72, 634), f.at(X + 104, 604, -8), f.at(X + 116, 576, -12)]
            paw = pts[2] + [s * 2, -2, 10]
        else:
            pts = [f.at(X + s * 72, 616), f.at(X + s * 98, 654, -14), f.at(X + s * 84, 684, -36)]
            paw = pts[2] + [-s * 3, -6, -4]
        f.tube(pts, [30, 26, 22], 'tiger', 8)
        f.ell(paw, (28, 26, 26), 'paw', 5)
        px, py = paw[0] + X, f.ground - paw[2]
        for j in (-1, 1):
            f.stroke([(px + j * 9, py - 18), (px + j * 9, py - 4)], 1.7, 'dark', ['paw'], alpha=.4)
        for t in (.25, .6):
            a = pts[1] * (1 - t) + pts[2] * t if t > .5 else pts[0] * (1 - t * 2) + pts[1] * t * 2
            x, y = a[0] + X, f.ground - a[2]
            f.stroke([(x + s * 34, y - 2), (x - s * 8, y + 8)], (8, 4), 'bark', ['tiger'], False)
    return f


def haetae(pose):
    f = Figure(786, 752)
    X = 786
    f.ell(f.at(X, 664, 6), (82, 74, 88), 'stone', 6)
    for s in (-1, 1):
        f.ell(f.at(X + s * 88, 690, 16), (44, 58, 52), 'stone', 8)
        f.swirl(X + s * 92, 680, 22, 3.6, 'stonedark', ['stone'], s, 1.5, 90)
        f.ell(f.at(X + s * 102, 736, -16), (36, 46, 17), 'stone', 5)
    legs = (1,) if pose == UP else (-1, 1)
    for s in (-1, 1):
        f.tube([f.at(X + s * 48, 650 if s in legs else 690, -42), f.at(X + s * 52, 722, -52)], [32, 32], 'stone', 6)
        f.ell(f.at(X + s * 51, 734, -66), (42, 42, 19), 'stone', 5)
        f.swirl(X + s * 50, 682, 17, 3.2, 'stonedark', ['stone'], -s, 1.4, 90)
        for base in (51, 104):
            for j in (-1, 1):
                f.stroke([(X + s * base + j * 13, 732), (X + s * base + j * 14, 748)], 2.4, 'stonedark', ['stone'], alpha=.7)
    f.ell(f.at(X, 538, -14), (80, 62, 68), 'stone', 4)
    #  갈기: 소라처럼 말린 덩어리
    f.ell(f.at(X, 528, 26), (98, 54, 86), 'stonedark', 6)
    ring = [(-86, 600, 27), (-104, 556, 36), (-106, 502, 30), (-80, 462, 37), (-38, 444, 30), (6, 434, 38), (50, 446, 30), (84, 468, 37), (106, 512, 30), (106, 562, 36), (86, 602, 27)]
    for i, (dx, y, r) in enumerate(ring):
        f.ell(f.at(X + dx, y, 4 if i % 2 else 14), (r, r * .95, r), 'stone', 6)
        f.swirl(X + dx - 2.5, y - 3, r * .72, 5, 'brow', ['stone'], 1 if dx < 0 else -1, 1.35, 90, .6)
        f.swirl(X + dx, y, r * .72, 4.4, 'stonedark', ['stone'], 1 if dx < 0 else -1, 1.35, 90, .75)
    for s in (-1, 1):
        f.ell(f.at(X + s * 42, 496, -62), (31, 13, 13), 'brow', 6, s * -16)
        f.ell(f.at(X + s * 15, 530, -76), (12, 11, 9), 'stone', 6)
        f.ell(f.at(X + s * 44, 556, -58), (28, 24, 24), 'stone', 12)
    f.ell(f.at(X, 524, -78), (17, 14, 12), 'stone', 7)
    f.ell(f.at(X, 566, -66), (50, 26, 30), 'stone', 14)
    f.eyes(X - 42, X + 42, 524, 17, ['stone'], 3.9)
    f.dab(X, 562, 55, 33, 'muzzle', ['stone'], True, .85, soft=5)
    f.laugh(X, 546, 44, 34, ['stone'], 8, '#4d5884', '#a3b0da')
    f.blush(X - 62, X + 62, 548, 15, ['stone'], .28)
    f.ring(f.at(X, 604, -6), 66, 56, 11, 'sash', 3, 1., .12)
    f.ell(f.at(X + 4, 632, -72), (25, 23, 25), 'gold', 2)
    f.stroke([(X - 20, 634), (X + 28, 634)], 1.8, 'brown', ['gold'], alpha=.8)
    f.dab(X + 4, 643, 4, 4, 'brown', ['gold'])
    f.stroke([(X + 4, 644), (X + 4, 656)], 1.8, 'brown', ['gold'])
    if pose == UP:
        f.tube([f.at(X - 62, 628, -16), f.at(X - 96, 592, -34), f.at(X - 108, 556, -40)], [34, 33, 31], 'stone', 10)
        f.ell(f.at(X - 110, 546, -42), (33, 29, 28), 'stone', 6)
        for j in (-1, 0, 1):
            f.stroke([(X - 110 + j * 15, 532), (X - 110 + j * 15, 550)], 2.6, 'stonedark', ['stone'], alpha=.6)
    return f


def sage(pose):
    f = Figure(1145, 752)
    X = 1145
    f.lathe(f.at(X, 752), [(92, 22), (106, 28), (92, 80), (70, 130), (54, 164), (30, 182)], 'robe', 7, 4, .78, 2.5, 8)
    f.feet(X - 40, X + 40, 741, (30, 36, 13), 'bark', False, -24)
    f.ell(f.at(X, 536, -12), (70, 54, 58), 'skin', 3)
    f.ell(f.at(X, 520, 14), (80, 56, 66), 'beard', 6)
    for s in (-1, 1):
        f.ell(f.at(X + s * 74, 545, -2), (13, 10, 17), 'skin', 4)
        f.ell(f.at(X + s * 46, 490, -32), (32, 22, 18), 'beard', 9, s * -24)
        f.ell(f.at(X + s * 30, 510, -60), (21, 9, 8.5), 'beard', 4, s * -10)
        f.ell(f.at(X + s * 58, 574, -28), (26, 28, 32), 'beard', 12)
        f.tube([f.at(X + s * 4, 548, -70), f.at(X + s * 26, 552, -68), f.at(X + s * 48, 566, -52)], [10, 13, 4], 'beard', 3)
    f.tube([f.at(X, 592, -46), f.at(X - 2, 622, -62), f.at(X - 4, 652, -68), f.at(X - 10, 676, -66)], [38, 36, 25, 5], 'beard', 9, .7)
    for s in (-1, 1):
        f.tube([f.at(X + s * 44, 584, -40), f.at(X + s * 36, 618, -54), f.at(X + s * 20, 648, -60)], [26, 19, 5], 'beard', 7, .8)
    f.ell(f.at(X, 539, -68), (11, 10, 9), 'skin', 4)
    f.eyes(X - 30, X + 30, 531, 14, ['skin'], 3.2)
    f.laugh(X, 560, 15, 15, None)
    f.blush(X - 46, X + 46, 546, 14, ['skin'], .6)
    for x, y0, y1 in ((-30, 590, 626), (-14, 600, 655), (6, 600, 662), (24, 590, 640)):
        f.stroke([(X + x, y0), (X + x * .8, (y0 + y1) / 2), (X + x * .45 - 4, y1)], (1, 2.6, 1), 'stone', ['beard'], alpha=.2)
    f.ell(f.at(X, 436, 4), (30, 28, 25), 'beard', 4)
    f.ring(f.at(X, 459, 4), 21, 20, 6, 'bark', 2)
    f.tube([f.at(X + 14, 458, 0), f.at(X + 44, 452, 0), f.at(X + 62, 440, 0)], [4, 3.6, 2.5], 'bark', 2)
    for dx, dy, l in ((48, 436, 60), (70, 452, -20), (68, 430, 32)):
        f.ell(f.at(X + dx, dy, -2), (18, 5, 9), 'leaf', 2, l)
    #  도포: 앞섶, 크림 단, 산 무늬
    f.paint(lambda x, y, z: np.abs(z - 31) - 5.5, 'cream', ['robe'], False)
    f.stroke([(X, 630), (X, 752)], (5, 19), 'cream', ['robe'])
    f.stroke([(X, 630), (X, 752)], (1, 12), 'robedark', ['robe'])
    for s in (-1, 1):
        for dx, y, r in ((48, 700, 15), (66, 690, 12)):
            f.stroke([(X + s * (dx - r), y + 6), (X + s * (dx - r * .3), y - r * .8), (X + s * (dx + r * .2), y - 2), (X + s * (dx + r), y + 6)], 2.8, 'cream', ['robe'], alpha=.85)
        f.stroke([(X + s * 34, 712), (X + s * 84, 712)], 2.6, 'cream', ['robe'], alpha=.85)

    def sleeve(a, b, hand, r):
        a, b, hand = _a(a), _a(b), _a(hand)
        f.tube([a, (a + b) / 2, b], [30, r * .88, r], 'robe', 12)
        d = (b - a) / np.linalg.norm(b - a)
        f.disc(b + d * r * .35, d, r * 1.13, 8, 'cream', 3, 5)
        f.disc(b + d * (r * .35 + 6), d, r * .9, 4, 'cuff', 1, 2)
        f.ell(hand, (20, 19, 20), 'skin', 3)
    if pose == UP:
        sleeve(f.at(X - 54, 620), f.at(X - 112, 584, -16), f.at(X - 128, 544, -24), 35)
        h = f.at(X - 128, 544, -24)
        #  펼친 부채
        o = h + [2, -20, 8]

        def sector(p):
            q = p - o
            r, a = np.hypot(q[:, 0], q[:, 2]), np.degrees(np.arctan2(q[:, 0] + 6, q[:, 2]))
            e = np.maximum(np.maximum(r - 100, 34 - r), (np.abs(a + 4) - 50) * np.maximum(r, 1) * .0175)
            return np.maximum(e, np.abs(q[:, 1] + 1.6 * np.sin(np.radians(a * 22))) - 2.6) * .8
        f.add('fan', 2, sector, o + [-104, -8, 0], o + [90, 8, 104])
        f.tube([o + [0, 0, -6], o + [0, 0, 34]], [5, 8], 'bark', 2)
        ox, oy = o[0] + X, f.ground - o[2]
        for a in range(-50, 46, 12):
            q = math.radians(a)
            f.stroke([(ox + math.sin(q) * 8, oy - math.cos(q) * 8), (ox + math.sin(q) * 52, oy - math.cos(q) * 52)], (2.4, 4.4), 'bark', ['fan'], False)
        f.stroke([(ox - 42, oy - 66), (ox - 26, oy - 84), (ox - 10, oy - 72), (ox + 8, oy - 88), (ox + 28, oy - 70)], 4, 'robe', ['fan'], False)
        sleeve(f.at(X + 54, 620), f.at(X + 100, 620, -10), f.at(X + 112, 582, -18), 34)
    else:
        for s in (-1, 1):
            sleeve(f.at(X + s * 54, 620), f.at(X + s * 62, 672, -40), f.at(X + s * 44, 690, -66), 28)
    return f


def toad(pose):
    f = Figure(1436, 752)
    X = 1436
    f.ell(f.at(X, 670, 4), (113, 86, 80), 'toad', 8)
    for s in (-1, 1):
        f.ell(f.at(X + s * 78, 706, -6), (42, 54, 36), 'toad', 10)
    f.feet(X - 66, X + 66, 738, (42, 48, 16), 'toad', True, -34)
    f.ell(f.at(X, 618, -4), (74, 56, 24), 'belly', 6)
    f.ell(f.at(X, 576, -12), (103, 70, 60), 'toad', 12)
    for s in (-1, 1):
        f.ell(f.at(X + s * 55, 526, -22), (33, 31, 32), 'toad', 9)
    c = f.at(X, 608)
    f.paint(lambda x, y, z: (np.hypot((x - c[0]) / 102, (z - c[2]) / 38) - 1) * 32, 'belly', ['toad'])
    f.dab(X, 698, 70, 48, 'belly', ['toad'])
    f.eyes(X - 55, X + 55, 523, 18, ['toad'], 4.2)
    f.laugh(X, 552, 45, 42, ['toad', 'belly'], 0)
    for s in (-1, 1):
        f.dab(X + s * 9, 535, 2.6, 3.2, 'toaddark', ['toad'])
        for x, y, r in ((88, 640, 9), (98, 668, 7), (78, 660, 5), (82, 712, 8)):
            f.dab(X + s * x, y, r, r * 1.1, 'toaddark', ['toad'], False)
    f.blush(X - 74, X + 74, 574, 14, ['toad', 'belly'], .5)
    f.ring(f.at(X, 622, -6), 78, 62, 10, 'cream', 4, 1., .12)
    f.bow(X + 4, 632, -74, 'cream', 1.25, 40, 26)
    for s in (-1, 1):
        if pose == UP:
            hand = f.at(X + s * 126, 600 if s < 0 else 566, -14)
            f.tube([f.at(X + s * 80, 652), f.at(X + s * 118, 636, -8), hand], [26, 22, 18], 'toad', 10)
        else:
            hand = f.at(X + s * 92, 690, -44)
            f.tube([f.at(X + s * 84, 640), f.at(X + s * 112, 664, -16), hand], [26, 23, 20], 'toad', 10)
        f.ell(hand, (22, 20, 21), 'palm', 5)
        for j in (-1, 1):
            f.stroke([(hand[0] + X + j * 8, f.ground - hand[2] - 14), (hand[0] + X + j * 8, f.ground - hand[2])], 2, 'toaddark', ['palm'], alpha=.7)
        if s > 0 and pose == UP:
            f.stick(hand + [0, -12, 0], f.at(X + 112, 498, -26))
    return f


KINDS = dict(Reaper=reaper, Imp=imp, Brute=brute, Fox=fox, Maiden=maiden, Egg=egg, Tiger=tiger, Haetae=haetae, Sage=sage, Toad=toad)
