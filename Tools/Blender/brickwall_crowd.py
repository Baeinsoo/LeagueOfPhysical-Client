"""장독 와장창 관중 열 종을 빚어 Assets/Resources/TriGrab/Crowd/ 로 내보낸다.

  blender -b -P Tools/Blender/brickwall_crowd.py
  PREVIEW=<폴더> 를 주면 회색·색 미리보기 그림도 찍는다.

색은 색판 그림(Crowd.png)의 칸을 가리킨다 — 열 종이 재질 하나로 그려진다. 세로 방향은 아래가 조금 어두운 물감 결이다.
앞줄용(Near)은 자세하게, 뒷줄용(Far)은 단순하게. 이름은 <종>_<모양>_<Near|Far>.
"""
import bpy, math, os, sys
from mathutils import Vector, Quaternion, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'TriGrab', 'Crowd')
PREVIEW = os.environ.get('PREVIEW')

INK = dict(
    black='#35333f', soot='#4a4756', white='#efe9e4', cream='#ecdcb4', glow='#fff3c8', gold='#d9b45a', dark='#2b2430',
    violet='#a68cc4', plum='#5d4c74', vest='#6b5a70', brown='#77594c', red='#bd6a5e', wine='#a04a44', hair='#3a3144',
    fox='#f1e8e2', blush='#e6a9a2', skin='#eebd9b', rose='#e8c3c9', tiger='#cf9152', bark='#6a4b3c', belly='#eed9b2',
    stone='#8593b6', stonedark='#62709a', bell='#dcb64e', sage='#7b9078', sagedark='#5b705c', beard='#eef0ee', leaf='#8aa35f',
    toad='#8aa06a', toaddark='#68804f', mouth='#8a3d44', tongue='#d88584', pale='#dfe3ea',
)
NAMES = list(INK)
SHADES = 16


class Shape:
    def __init__(self, far):
        self.far, self.v, self.f, self.uv, self.smooth = far, [], [], [], []

    def part(self, verts, faces, ink, smooth=True, flat_shade=False):
        """점과 면 한 조각. 조각 안에서 낮은 곳일수록 어두운 물감을 고른다."""
        base = len(self.v)
        zs = [p.z for p in verts]
        lo, hi = min(zs), max(zs)
        u = (NAMES.index(ink) + .5) / len(NAMES)
        for p in verts:
            self.v.append(p)
            self.uv.append((u, .62 if flat_shade else .08 + .84 * ((p.z - lo) / (hi - lo) if hi - lo > 1e-5 else .6)))
        for f in faces:
            self.f.append([base + i for i in f])
            self.smooth.append(smooth)

    def rings(self, rows, ink, smooth=True, cap0=True, cap1=True):
        n = len(rows[0])
        verts = [p for r in rows for p in r]
        faces = []
        for k in range(len(rows) - 1):
            for i in range(n):
                j = (i + 1) % n
                faces.append([k * n + i, k * n + j, (k + 1) * n + j, (k + 1) * n + i])
        if cap0:
            faces.append(list(reversed(range(n))))
        if cap1:
            faces.append([(len(rows) - 1) * n + i for i in range(n)])
        self.part(verts, faces, ink, smooth)

    def ell(self, c, r, ink, seg=10, ring=7, rot=(0, 0, 0)):
        """타원 공. rot은 도(x, y, z)."""
        if self.far:
            seg, ring = max(5, seg * 6 // 10), max(4, ring * 6 // 10)
        c, m = Vector(c), Matrix.Rotation(math.radians(rot[2]), 3, 'Z') @ Matrix.Rotation(math.radians(rot[1]), 3, 'Y') @ Matrix.Rotation(math.radians(rot[0]), 3, 'X')
        verts = [c + m @ Vector((0, 0, -r[2]))]
        for k in range(1, ring):
            t = math.pi * k / ring
            for i in range(seg):
                a = 2 * math.pi * i / seg
                verts.append(c + m @ Vector((math.sin(t) * math.cos(a) * r[0], math.sin(t) * math.sin(a) * r[1], -math.cos(t) * r[2])))
        verts.append(c + m @ Vector((0, 0, r[2])))
        faces, top = [], len(verts) - 1
        for i in range(seg):
            j = (i + 1) % seg
            faces.append([0, 1 + j, 1 + i])
            for k in range(ring - 2):
                faces.append([1 + k * seg + i, 1 + k * seg + j, 1 + (k + 1) * seg + j, 1 + (k + 1) * seg + i])
            faces.append([1 + (ring - 2) * seg + i, 1 + (ring - 2) * seg + j, top])
        self.part(verts, faces, ink)

    def lathe(self, c, line, ink, seg=12, sx=1., sy=1., smooth=True):
        """(반지름, 높이) 선을 세로축으로 돌린다."""
        if self.far:
            seg = max(6, seg * 6 // 10)
        c = Vector(c)
        self.rings([[c + Vector((math.cos(2 * math.pi * i / seg) * r * sx, math.sin(2 * math.pi * i / seg) * r * sy, z)) for i in range(seg)] for r, z in line], ink, smooth)

    def limb(self, a, b, ra, rb, ink, seg=7):
        """두 점을 잇는 통통한 팔다리. 끝은 둥글다."""
        if self.far:
            seg = 5
        a, b = Vector(a), Vector(b)
        d = (b - a).normalized()
        q = Vector((0, 0, 1)).rotation_difference(d)
        rows = []
        ends = [(-.8, .6), (0, 1)] if not self.far else [(0, 1)]
        for o, k in ends:
            rows.append((a + d * o * ra, ra * k))
        for o, k in reversed(ends):
            rows.append((b - d * o * rb, rb * k))
        self.rings([[p + q @ Vector((math.cos(2 * math.pi * i / seg) * r, math.sin(2 * math.pi * i / seg) * r, 0)) for i in range(seg)] for p, r in rows], ink)

    def tube(self, pts, radii, ink, seg=8, flat=1.):
        """점들을 지나는 관. 점마다 굵기가 다르다. flat은 앞뒤 두께 비율."""
        if self.far:
            seg = 5
        pts, rows = [Vector(p) for p in pts], []
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            side = d.cross(Vector((0, 1, 0)))
            side = side.normalized() if side.length > 1e-3 else Vector((1, 0, 0))
            deep = side.cross(d)
            rows.append([p + (side * math.cos(2 * math.pi * k / seg) + deep * math.sin(2 * math.pi * k / seg) * flat) * radii[i] for k in range(seg)])
        a, b, c = rows[0][0], rows[0][1], rows[1][0]
        if (b - a).cross(c - a).dot(a - pts[0]) < 0:
            rows = [list(reversed(q)) for q in rows]
        self.rings(rows, ink)

    def box(self, c, size, ink, roll=0.):
        c, h, m = Vector(c), Vector(size) / 2, Matrix.Rotation(math.radians(roll), 3, 'Y')
        v = [c + m @ Vector((x * h.x, y * h.y, z * h.z)) for z in (-1, 1) for y in (-1, 1) for x in (-1, 1)]
        self.part(v, [[0, 2, 3, 1], [4, 5, 7, 6], [0, 1, 5, 4], [2, 6, 7, 3], [0, 4, 6, 2], [1, 3, 7, 5]], ink, False)

    # ── 얼굴: 머리 타원(앞이 -y) 겉에 얇게 얹는다 ──
    def skin_at(self, head, x, z, off):
        c, r = head
        d = 1 - ((x - c[0]) / r[0]) ** 2 - ((z - c[2]) / r[2]) ** 2
        return Vector((x, c[1] - r[1] * math.sqrt(max(.02, d)) - off, z))

    def front(self, verts, faces, ink):
        """얼굴에 얹는 얇은 면 — 모두 앞(-y)을 보게 돌려 넣는다."""
        out = []
        for f in faces:
            a, b, c = (verts[f[i]] for i in (0, 1, 2))
            out.append(f if (b - a).cross(c - a).y < 0 else list(reversed(f)))
        self.part(verts, out, ink, True, True)

    def strip(self, head, pts, width, ink, off=.006):
        """점을 따라가는 붓 자국. 양끝이 가늘다."""
        if self.far:
            pts = [pts[0], pts[len(pts) // 2], pts[-1]]
        verts = []
        for i, (x, z) in enumerate(pts):
            p0, p1 = pts[max(0, i - 1)], pts[min(len(pts) - 1, i + 1)]
            dx, dz = p1[0] - p0[0], p1[1] - p0[1]
            n = math.hypot(dx, dz) or 1
            w = width * (.45 if i in (0, len(pts) - 1) else 1) / 2
            verts += [self.skin_at(head, x - dz / n * w, z + dx / n * w, off), self.skin_at(head, x + dz / n * w, z - dx / n * w, off)]
        self.front(verts, [[2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2] for i in range(len(pts) - 1)], ink)

    def patch(self, head, pts, ink, off=.01):
        cx, cz = sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts)
        verts = [self.skin_at(head, cx, cz, off)] + [self.skin_at(head, x, z, off) for x, z in pts]
        n = len(pts)
        self.front(verts, [[0, 1 + i, 1 + (i + 1) % n] for i in range(n)], ink)

    def oval(self, head, z, w, h, ink, off=.008):
        """몸 앞에 붙는 둥근 무늬(배). 굽은 면을 따라가게 고리로 나눈다."""
        n, rings = (8, 2) if self.far else (14, 3)
        verts = [self.skin_at(head, 0, z, off)]
        for k in range(1, rings + 1):
            verts += [self.skin_at(head, w * k / rings * math.cos(2 * math.pi * i / n), z + h * k / rings * math.sin(2 * math.pi * i / n), off) for i in range(n)]
        faces = [[0, 1 + i, 1 + (i + 1) % n] for i in range(n)]
        for k in range(rings - 1):
            faces += [[1 + k * n + i, 1 + k * n + (i + 1) % n, 1 + (k + 1) * n + (i + 1) % n, 1 + (k + 1) * n + i] for i in range(n)]
        self.front(verts, faces, ink)

    def eyes(self, head, gap, z, w, h=.035, t=.02, ink='dark'):
        """웃는 눈 ^ ^"""
        for s in (-1, 1):
            self.strip(head, [(s * gap + w * k / 2, z + h * (1 - k * k)) for k in (-1, -.5, 0, .5, 1)], t, ink)

    def laugh(self, head, z, w, h, x=0.):
        """활짝 벌린 입: 위는 거의 평평, 아래는 둥글다."""
        n = 5 if self.far else 9
        low = [(x + w / 2 * math.cos(math.pi * i / n), z - h * math.sin(math.pi * i / n)) for i in range(n + 1)]
        self.patch(head, low + [(x, z - h * .08)], 'mouth')
        if not self.far:
            self.patch(head, [(x + w * .3 * math.cos(2 * math.pi * i / 8), z - h * .74 + h * .2 * math.sin(2 * math.pi * i / 8)) for i in range(8)], 'tongue', .015)

    # ── 함께 쓰는 것 ──
    def stick(self, hand, tilt=0., size=1.):
        """응원 막대. tilt는 좌우 기울기(도)."""
        h, d = Vector(hand), Vector((math.sin(math.radians(tilt)), 0, math.cos(math.radians(tilt))))
        self.limb(h - d * .05 * size, h + d * .07 * size, .02 * size, .02 * size, 'bark', 6)
        self.limb(h + d * .07 * size, h + d * .25 * size, .027 * size, .034 * size, 'glow', 6)

    def sash(self, z, r, ink='cream', sy=.85, tail=.16):
        self.lathe((0, 0, z), [(r, -.022), (r + .012, 0), (r, .022)], ink, 12, 1, sy)
        if self.far:
            return
        y = -r * sy - .012
        self.ell((0, y - .01, z), (.035, .025, .03), ink, 6, 5)
        for s in (-1, 1):
            self.ell((s * .045, y, z + .004), (.036, .018, .024), ink, 6, 4)
        self.box((.018, y - .004, z - tail / 2 - .01), (.042, .03, tail), ink, -5)

    def arm(self, side, shoulder, hand, r, sleeve, skin, hand_r=.05, cuff=None, wide=1.15):
        s, h = Vector((side * shoulder[0], shoulder[1], shoulder[2])), Vector((side * hand[0], hand[1], hand[2]))
        self.limb(s, s.lerp(h, .82), r, r * wide, sleeve)
        if cuff and not self.far:
            self.limb(s.lerp(h, .74), s.lerp(h, .84), r * wide * 1.12, r * wide * 1.12, cuff)
        self.ell(h, (hand_r,) * 3, skin, 8, 6)
        return h


UP, REST = 'Up', 'Rest'


def reaper(s, pose):
    s.ell((-.08, -.03, .035), (.06, .085, .035), 'black', 7, 5)
    s.ell((.08, -.03, .035), (.06, .085, .035), 'black', 7, 5)
    s.lathe((0, 0, 0), [(.20, .05), (.235, .07), (.20, .22), (.165, .36), (.175, .46), (.12, .55)], 'black', 12, 1, .82)
    s.sash(.345, .172)
    if not s.far:
        for k in (-1, 1):
            s.limb((k * .055, -.108, .53), (0, -.142, .44), .016, .016, 'cream', 5)
    head = ((0, -.01, .655), (.152, .138, .165))
    s.ell(*head, 'white', 12, 8)
    s.ell((0, .035, .675), (.168, .14, .175), 'hair', 10, 7)
    for k in (-1, 1):
        s.limb((k * .155, -.02, .74), (k * .172, -.045, .40), .034, .024, 'hair', 6)
        if not s.far:
            s.ell((k * .172, -.05, .37), (.024,) * 3, 'cream', 6, 5)
    #  갓: 넓은 챙과 높은 통
    s.lathe((0, 0, .79), [(.15, -.02), (.28, -.03), (.385, -.062), (.412, -.045), (.395, -.018), (.29, .022), (.16, .04)], 'black', 16, 1, .92)
    s.lathe((0, 0, .80), [(.165, 0), (.145, .10), (.14, .22), (.11, .245)], 'black', 12, 1, .92)
    s.lathe((0, 0, .80), [(.172, .012), (.168, .045)], 'soot', 12, 1, .92)
    for k in (-1, 1):
        s.strip(head, [(k * .068 + .042 * t, .672) for t in (-1, -.4, .4, 1)], .03, 'dark')
    s.strip(head, [(-.022, .585), (0, .587), (.022, .585)], .014, 'dark')
    if pose == UP:
        h = s.arm(-1, (.15, 0, .48), (.315, -.06, .58), .058, 'black', 'white', .05, None, 1.45)
        s.stick(h, -6)
        s.arm(1, (.15, 0, .48), (.27, -.05, .22), .058, 'black', 'white', .045, None, 1.4)
    else:
        #  손뼉: 벌린 모양. 모은 모양은 Clap.
        x = .035 if pose == 'Clap' else .15
        for k in (-1, 1):
            s.arm(k, (.15, 0, .47), (x, -.27, .41), .055, 'black', 'white', .05, None, 1.4)


def goblin(s, pose, big=False):
    skin, vest, hair, pants = ('red', 'brown', 'hair', 'vest') if big else ('violet', 'plum', 'plum', 'brown')
    w = 1.45 if big else 1.
    for k in (-1, 1):
        s.ell((k * .09 * w, -.03, .045), (.068 * w, .09, .045), skin, 8, 5)
        s.limb((k * .085 * w, 0, .05 + .05 * w), (k * .08 * w, 0, .18), .062 * w, .08 * w, pants)
    s.lathe((0, 0, 0), [(.16 * w, .15), (.19 * w, .19), (.185 * w, .30), (.15 * w, .44), (.08, .50)], vest, 12, 1, .82)
    if not s.far:
        for k in (-1, 1):
            s.limb((k * .07 * w, -.098 * w, .455), (0, -.154 * w, .30), .019, .019, 'cream', 5)
            s.ell((k * .11 * w, -.135 * w, .235), (.035, .016, .035), 'cream', 7, 5)
    s.sash(.215, .186 * w, 'cream', .82, .11)
    hz = .60 if not big else .645
    head = ((0, -.03, hz), (.175, .15, .145)) if not big else ((0, -.035, hz), (.21, .17, .165))
    s.ell(*head, skin, 12, 8)
    for k in (-1, 1):
        s.ell((k * (head[1][0] + .005), 0, hz - .02), (.035, .03, .05), skin, 7, 5)
    #  곱슬머리 뭉치와 뿔
    rx = head[1][0]
    curls = [(0, .01, .13, .11), (-.1, -.01, .11, .085), (.1, -.01, .11, .085), (-.175, .01, .03, .075), (.175, .01, .03, .075), (0, .06, .03, .145)]
    if not s.far:
        curls += [(-.05, -.075, .135, .06), (.05, -.075, .135, .06), (-.15, -.045, .075, .05), (.15, -.045, .075, .05)]
    for x, y, z, r in curls:
        s.ell((x * rx / .175, y, hz + z * (1.12 if big else 1)), (r, r * .9, r * .85), hair, 8, 6)
    if big:
        for k in (-1, 1):
            s.lathe((k * .13, -.02, hz + .16), [(.045, 0), (.034, .06), (.008, .13)], 'cream', 7)
    else:
        s.lathe((0, -.045, hz + .17), [(.048, 0), (.034, .07), (.008, .16)], 'cream', 8)
    s.eyes(head, .07 * rx / .175, hz + .005, .075, .03, .018)
    if big and not s.far:
        for k in (-1, 1):
            s.strip(head, [(k * .045, hz + .065), (k * .085, hz + .085), (k * .13, hz + .07)], .03, hair)
    s.laugh(head, hz - .035, .12 if not big else .17, .075 if not big else .095)
    if not s.far:
        for k in (-1, 1):
            s.patch(head, [(k * .035, hz - .036), (k * .05, hz - .036), (k * .043, hz - .06)], 'white', .016)
    sh = (.145 * w, 0, .42)
    if pose == UP:
        h = s.arm(-1, sh, (.27 if not big else .36, -.04, .62 if not big else .68), .045 * w, skin, skin, .058 * (1.15 if big else 1), 'cream')
        s.arm(1, sh, (.27 if not big else .37, -.04, .60), .045 * w, skin, skin, .058 * (1.15 if big else 1), 'cream')
        if big:
            s.limb(h + Vector((.01, 0, -.08)), h + Vector((-.01, 0, .06)), .024, .026, 'gold', 6)
            s.limb(h + Vector((-.01, 0, .08)), h + Vector((-.03, 0, .27)), .05, .075, 'gold', 8)
            if not s.far:
                for a in range(6):
                    for zz in (.13, .23):
                        t = a * math.pi / 3 + zz * 9
                        s.ell(h + Vector((-.02 + math.cos(t) * .068, math.sin(t) * .068, zz)), (.02,) * 3, 'cream', 5, 4)
    else:
        for k in (-1, 1):
            s.arm(k, sh, (.25 * (1 if not big else 1.35), -.06, .22), .045 * w, skin, skin, .055, 'cream')


def imp(s, pose): goblin(s, pose, False)
def brute(s, pose): goblin(s, pose, True)


def fox(s, pose):
    #  꼬리 아홉이 부채처럼
    n = 9
    for i in range(n):
        a = math.radians(-108 + 216 * i / (n - 1))
        d = Vector((math.sin(a), 0, math.cos(a)))
        o = Vector((0, .11 + .03 * (i % 2), .34))
        at = lambda t: o + d * t
        s.tube([at(.05), at(.16), at(.27), at(.345)], [.022, .062, .092, .086], 'pale' if i % 2 else 'fox', 8, .6)
        s.tube([at(.345), at(.41), at(.50)], [.086, .06, .006], 'blush', 8, .6)
    for k in (-1, 1):
        s.ell((k * .06, -.04, .035), (.05, .075, .035), 'fox', 7, 5)
    s.lathe((0, 0, 0), [(.15, .05), (.18, .08), (.15, .22), (.11, .33), (.125, .42), (.08, .48)], 'white', 12, 1, .85)
    s.sash(.335, .118, 'wine', .85, .15)
    head = ((0, -.02, .585), (.16, .135, .135))
    s.ell(*head, 'fox', 12, 8)
    for k in (-1, 1):
        s.ell((k * .135, -.05, .545), (.05, .035, .04), 'fox', 6, 5, (0, k * 25, 0))
        for (ink, r, h, y) in (('fox', .062, .17, .0), ('blush', .04, .125, -.028)):
            if ink == 'blush' and s.far:
                continue
            tip, c = Vector((k * .125, y + .01, .69 + h * .65)), Vector((k * .095, y, .665))
            ring = [c + Vector((math.cos(2 * math.pi * i / 6) * r, math.sin(2 * math.pi * i / 6) * r * .5, k * math.cos(2 * math.pi * i / 6) * -r * .35)) for i in range(6)]
            s.part(ring + [tip], [[i, (i + 1) % 6, 6] for i in range(6)], ink)
    s.eyes(head, .07, .59, .075, .02, .017)
    s.laugh(head, .548, .075, .06)
    if not s.far:
        s.ell((0, -.155, .567), (.014, .01, .009), 'wine', 5, 4)
        s.patch(head, [(.024 * math.cos(a * math.pi / 4), .655 + .024 * math.sin(a * math.pi / 4)) for a in range(8)], 'wine')
        for k in (-1, 1):
            s.patch(head, [(k * .115 + .02 * math.cos(a * math.pi / 3), .555 + .014 * math.sin(a * math.pi / 3)) for a in range(6)], 'blush')
    for k in (-1, 1):
        s.arm(k, (.10, -.01, .41), (.165, -.11, .49) if pose == UP else (.05, -.17, .36), .04, 'white', 'fox', .05)


def maiden(s, pose):
    s.tube([(0, .05, .80), (0, .06, .62), (0, .065, .40), (0, .05, .20), (0, .03, .13)], [.15, .19, .225, .215, .15], 'hair', 12, .5)
    s.lathe((0, 0, 0), [(.17, .03), (.195, .05), (.145, .22), (.105, .36), (.13, .44), (.07, .52)], 'pale', 12, 1, .85)
    s.sash(.37, .112, 'cream', .85, .17)
    head = ((0, -.03, .665), (.15, .135, .155))
    s.ell(*head, 'rose', 12, 8)
    s.ell((0, .02, .70), (.172, .15, .165), 'hair', 12, 8)
    for k in (-1, 1):
        #  가르마 양쪽으로 흘러내린 앞머리
        s.ell((k * .088, -.098, .775), (.095, .045, .052), 'hair', 8, 6, (0, k * 38, 0))
        s.tube([(k * .135, -.05, .78), (k * .175, -.055, .64), (k * .19, -.05, .46), (k * .185, -.05, .30), (k * .15, -.055, .22)], [.03, .05, .062, .052, .012], 'hair', 7)
    s.eyes(head, .066, .655, .068, .022, .016)
    s.laugh(head, .605, .07, .055)
    if not s.far:
        for k in (-1, 1):
            s.patch(head, [(k * .105 + .022 * math.cos(a * math.pi / 3), .615 + .015 * math.sin(a * math.pi / 3)) for a in range(6)], 'blush')
    for k in (-1, 1):
        h = s.arm(k, (.11, -.01, .43), (.115, -.16, .46) if pose == UP else (.045, -.19, .37), .048, 'pale', 'rose', .04, None, 1.45)
        if pose == UP:
            s.stick(h, k * 24, .85)


def egg(s, pose):
    for k in (-1, 1):
        s.ell((k * .085, -.03, .035), (.055, .07, .04), 'white', 7, 5)
    s.lathe((0, 0, 0), [(.11, .035), (.20, .075), (.252, .14), (.275, .24), (.272, .35), (.25, .46), (.21, .57), (.155, .66), (.09, .715), (.03, .735)], 'white', 14, 1, .92)
    for k in (-1, 1):
        h = s.arm(k, (.23, 0, .36), (.34, -.03, .46) if pose == UP else (.30, -.10, .24), .042, 'white', 'white', .052)
        if pose == UP:
            s.stick(h, k * 9)


def tiger(s, pose):
    if not s.far:
        s.tube([(.12, .12, .12), (.23, .14, .10), (.315, .14, .14), (.345, .14, .215)], [.045, .047, .047, .047], 'tiger', 7)
        s.tube([(.345, .14, .215), (.335, .14, .29), (.285, .14, .335), (.25, .14, .33)], [.048, .05, .046, .016], 'bark', 7)
    for k in (-1, 1):
        s.ell((k * .11, -.05, .045), (.082, .10, .05), 'belly', 8, 5)
    s.ell((0, 0, .27), (.235, .195, .245), 'tiger', 12, 9)
    s.oval(((0, 0, .27), (.235, .195, .245)), .235, .125, .15, 'belly')
    if not s.far:
        body = ((0, 0, .27), (.235, .195, .245))
        for k in (-1, 1):
            for z in (.16, .25, .34):
                s.strip(body, [(k * .228, z + .012), (k * .195, z), (k * .16, z + .008)], .034, 'bark', .008)
    head = ((0, -.03, .635), (.215, .175, .165))
    for k in (-1, 1):
        s.ell((k * .155, .01, .785), (.062, .035, .062), 'bark', 8, 6)
        if not s.far:
            s.ell((k * .15, -.018, .78), (.036, .022, .036), 'belly', 7, 5)
    s.ell(*head, 'tiger', 13, 9)
    #  흰 주둥이
    muzzle = ((0, -.085, .575), (.145, .145, .095))
    s.ell(*muzzle, 'belly', 11, 7)
    s.ell((0, -.235, .625), (.03, .02, .02), 'dark', 6, 5)
    s.eyes(head, .085, .655, .08, .032, .02)
    s.laugh(muzzle, .575, .12, .07)
    for x, w in ((0, .05), (-.06, .042), (.06, .042)):
        s.strip(head, [(x - w / 2 * .2, .785 - abs(x) * .3), (x, .755), (x * .8, .72)], .024, 'bark', .008)
    for k in (-1, 1):
        for z in (.60, .655):
            s.strip(head, [(k * .208, z + .01), (k * .185, z), (k * .155, z - .004)], .024, 'bark', .008)
    s.lathe((0, 0, .475), [(.145, -.03), (.175, 0), (.145, .03)], 'cream', 12, 1, .9)
    if not s.far:
        s.ell((0, -.17, .465), (.035, .03, .03), 'cream', 6, 5)
        for k in (-1, 1):
            s.ell((k * .05, -.17, .425), (.03, .016, .06), 'cream', 6, 5, (0, k * -28, 0))
    for k in (-1, 1):
        sh, ha = Vector((.18, 0, .40)), Vector((.315, -.05, .575 if k < 0 else .535)) if pose == UP else Vector((.27, -.10, .22))
        s.arm(k, sh, ha, .056, 'tiger', 'belly', .068)
        if not s.far:
            m = sh.lerp(ha, .5)
            s.limb((k * m.x - k * .008, m.y, m.z - .012), (k * m.x + k * .008, m.y, m.z + .012), .066, .066, 'bark')


def haetae(s, pose):
    for k in (-1, 1):
        s.ell((k * .19, .03, .14), (.115, .15, .15), 'stone', 9, 7)
        s.ell((k * .225, -.10, .04), (.075, .085, .045), 'stone', 7, 5)
    s.ell((0, 0, .29), (.20, .175, .25), 'stone', 12, 8)
    for k in (-1, 1):
        if k > 0 or pose != UP:
            s.limb((k * .10, -.12, .28), (k * .105, -.16, .08), .088, .082, 'stone')
            s.ell((k * .11, -.20, .052), (.10, .105, .056), 'stone', 8, 5)
        if not s.far:
            s.ell((k * .30, .0, .16), (.02, .05, .05), 'stonedark', 7, 5)
    if pose == UP:
        s.limb((-.15, -.05, .38), (-.30, -.10, .58), .066, .07, 'stone')
        s.ell((-.31, -.11, .61), (.08, .07, .065), 'stone', 8, 6)
        s.ell((-.11, -.18, .052), (.10, .105, .056), 'stone', 8, 5)
    hz = .63
    head = ((0, -.06, hz), (.185, .165, .165))
    #  구름 갈기
    n = 7 if s.far else 11
    for i in range(n):
        a = math.radians(-118 + 236 * i / (n - 1))
        s.ell((math.sin(a) * .215, .02, hz + .01 + math.cos(a) * .195), (.075, .085, .075), 'stone' if i % 2 else 'stonedark', 7, 6)
    s.ell((0, .06, hz), (.20, .15, .19), 'stonedark', 9, 7)
    s.ell(*head, 'stone', 12, 8)
    muzzle = ((0, -.13, hz - .055), (.13, .125, .08))
    s.ell(*muzzle, 'stone', 10, 7)
    s.ell((0, -.255, hz + .0), (.045, .03, .028), 'stone', 7, 5)
    for k in (-1, 1):
        s.ell((k * .075, -.205, hz + .085), (.06, .03, .03), 'pale', 7, 5, (0, k * 12, 0))
    s.eyes(head, .08, hz + .02, .07, .024, .019)
    s.laugh(muzzle, hz - .045, .15, .07)
    if not s.far:
        for k in (-1, 1):
            s.patch(muzzle, [(k * .04, hz - .05), (k * .062, hz - .05), (k * .051, hz - .078)], 'white', .017)
    s.lathe((0, -.01, .455), [(.16, -.025), (.185, 0), (.16, .025)], 'wine', 12, 1, .95)
    s.ell((0, -.20, .415), (.048,) * 3, 'bell', 9, 7)


def sage(s, pose):
    for k in (-1, 1):
        s.ell((k * .08, -.05, .035), (.06, .09, .036), 'bark', 7, 5)
    s.lathe((0, 0, 0), [(.20, .05), (.235, .07), (.20, .24), (.17, .38), (.165, .46), (.09, .54)], 'sage', 12, 1, .85)
    if not s.far:
        s.lathe((0, 0, 0), [(.238, .068), (.226, .115)], 'cream', 12, 1, .855)
        s.limb((0, -.155, .42), (0, -.205, .10), .016, .016, 'sagedark', 5)
    head = ((0, -.03, .635), (.155, .14, .155))
    s.ell(*head, 'skin', 12, 8)
    s.ell((0, .03, .67), (.17, .145, .155), 'beard', 10, 7)
    for k in (-1, 1):
        s.ell((k * .165, -.01, .625), (.03, .025, .042), 'skin', 6, 5)
        s.ell((k * .07, -.158, .70), (.055, .024, .024), 'beard', 7, 5, (0, k * 16, 0))
        s.ell((k * .055, -.175, .585), (.062, .03, .024), 'beard', 7, 5, (0, k * 22, 0))
    #  상투와 잎
    s.ell((0, .02, .86), (.07, .07, .06), 'beard', 8, 6)
    s.lathe((0, .02, .80), [(.06, -.015), (.065, 0), (.06, .015)], 'bark', 9)
    if not s.far:
        s.limb((.05, .02, .81), (.15, .02, .84), .01, .008, 'bark', 5)
        s.ell((.16, .01, .875), (.022, .012, .045), 'leaf', 6, 5, (0, 20, 0))
        s.ell((.19, .01, .83), (.045, .012, .02), 'leaf', 6, 5, (0, -10, 0))
    #  긴 수염
    s.lathe((0, -.115, 0), [(.03, .27), (.085, .305), (.115, .37), (.128, .46), (.12, .55), (.05, .60)], 'beard', 10, 1, .6)
    s.eyes(head, .066, .645, .066, .024, .017)
    s.ell((0, -.172, .625), (.025, .022, .022), 'skin', 6, 5)
    s.laugh(((0, -.115, .52), (.10, .09, .10)), .565, .07, .045)
    for k in (-1, 1):
        up = pose == UP
        #  넓은 소매
        sh, ha = Vector((k * .13, 0, .45)), Vector((k * .29, -.05, .60 if k < 0 else .44)) if up else Vector((k * .20, -.15, .32))
        s.tube([sh, sh.lerp(ha, .45), sh.lerp(ha, .84) + Vector((0, 0, -.035))], [.055, .075, .108], 'sage', 8, .75)
        if not s.far:
            s.tube([sh.lerp(ha, .80) + Vector((0, 0, -.034)), sh.lerp(ha, .88) + Vector((0, 0, -.038))], [.108, .114], 'cream', 8, .75)
        h = s.arm(k, (.15, 0, .45), ((.29, -.05, .60) if k < 0 else (.29, -.05, .44)) if up else (.20, -.15, .32), .058, 'sage', 'skin', .05, None, 1.4)
        if up and k < 0:
            #  부채
            n = 5 if s.far else 8
            o = h + Vector((.0, -.01, .03))
            rim = [o + Vector((math.sin(t) * .24, 0, math.cos(t) * .24)) for t in [math.radians(-78 + 112 * i / n) for i in range(n + 1)]]
            hub = [o + Vector((math.sin(t) * .07, 0, math.cos(t) * .07)) for t in [math.radians(-78 + 112 * i / n) for i in range(n + 1)]]
            for dy in (-.008, .008):
                q = [[i, i + 1, n + 2 + i, n + 1 + i] for i in range(n)]
                s.part([p + Vector((0, dy, 0)) for p in rim + hub], q if dy > 0 else [list(reversed(f)) for f in q], 'cream', False)
                q = [[i, i + 1, n + 1] for i in range(n)]
                s.part([p + Vector((0, dy, 0)) for p in hub] + [o + Vector((0, dy, 0))], q if dy > 0 else [list(reversed(f)) for f in q], 'bark', False)


def toad(s, pose):
    for k in (-1, 1):
        s.ell((k * .15, -.07, .035), (.09, .11, .038), 'toad', 8, 5)
        s.ell((k * .18, .02, .14), (.11, .14, .13), 'toad', 9, 7)
    s.ell((0, 0, .25), (.245, .20, .225), 'toad', 12, 8)
    s.oval(((0, 0, .25), (.245, .20, .225)), .225, .15, .15, 'belly')
    head = ((0, -.03, .52), (.225, .185, .145))
    for k in (-1, 1):
        s.ell((k * .125, -.04, .625), (.078, .075, .07), 'toad', 9, 7)
        eye = ((k * .125, -.04, .625), (.078, .075, .07))
        s.strip(eye, [(k * .125 + .045 * t, .628 + .028 * (1 - t * t)) for t in (-1, -.5, 0, .5, 1)], .02, 'dark')
    s.ell(*head, 'toad', 13, 8)
    chin = ((0, -.05, .475), (.195, .178, .095))
    s.ell(*chin, 'belly', 11, 7)
    s.laugh(((0, -.045, .49), (.215, .195, .13)), .535, .235, .125)
    if not s.far:
        for x, z in ((-.20, .33), (.19, .36), (.215, .24), (-.21, .22)):
            s.patch(((0, 0, .25), (.245, .20, .225)), [(x + .024 * math.cos(a * math.pi / 3), z + .024 * math.sin(a * math.pi / 3)) for a in range(6)], 'toaddark', .008)
        for k in (-1, 1):
            s.ell((k * .022, -.20, .59), (.007,) * 3, 'toaddark', 4, 3)
    s.lathe((0, 0, .395), [(.155, -.025), (.19, 0), (.155, .025)], 'cream', 12, 1, .92)
    if not s.far:
        s.ell((0, -.19, .385), (.033, .028, .028), 'cream', 6, 5)
        for k in (-1, 1):
            s.ell((k * .055, -.19, .355), (.03, .016, .055), 'cream', 6, 5, (0, k * -35, 0))
    for k in (-1, 1):
        h = s.arm(k, (.19, 0, .33), (.315, -.05, .455 if k < 0 else .50) if pose == UP else (.25, -.15, .18), .05, 'toad', 'toad', .06)
        if pose == UP and k > 0:
            s.stick(h, 4)


KINDS = [('Reaper', reaper), ('Imp', imp), ('Brute', brute), ('Fox', fox), ('Maiden', maiden),
         ('Egg', egg), ('Tiger', tiger), ('Haetae', haetae), ('Sage', sage), ('Toad', toad)]


def rgb(h): return [int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)]


def paint():
    cell = 8
    w, h = len(NAMES) * cell, SHADES
    img = bpy.data.images.new('Crowd', w, h, alpha=False)
    px = []
    for y in range(h):
        t = y / (h - 1)
        k = .80 + .27 * t
        for n in NAMES:
            r, g, b = rgb(INK[n])
            #  아래로 갈수록 푸른 그늘이 살짝 돈다.
            c = [min(1, r * (k - .03 * (1 - t))), min(1, g * (k - .015 * (1 - t))), min(1, b * (k + .05 * (1 - t)))]
            if n in ('glow', 'dark', 'mouth'):
                c = [r, g, b]
            px += (c + [1]) * cell
    img.pixels = px
    img.filepath_raw = os.path.join(OUT, 'Crowd.png')
    img.file_format = 'PNG'
    img.save()
    return img


def mesh_of(name, fn, pose, far, mat):
    s = Shape(far)
    fn(s, pose)
    me = bpy.data.meshes.new(name)
    me.from_pydata(s.v, [], s.f)
    uv = me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        p.use_smooth = s.smooth[p.index]
        for li in p.loop_indices:
            uv.data[li].uv = s.uv[me.loops[li].vertex_index]
    me.validate()
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    return ob, tris


def render(obs, path, colour, yaw=0.):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light, sh.color_type, sh.single_color = 'STUDIO', 'TEXTURE' if colour else 'SINGLE', (.72, .72, .74)
    sh.show_cavity = not colour
    sh.show_backface_culling = True
    sh.background_type, sh.background_color = 'VIEWPORT', (.44, .55, .75)
    sc.view_settings.view_transform = 'Standard'
    for o in bpy.data.objects:
        o.hide_render = o not in obs and o.type == 'MESH'
    for i, o in enumerate(obs):
        o.location = ((i % 5 - 2) * 1.0, 0, -(i // 5) * 1.25)
        o.rotation_euler = (0, 0, math.radians(yaw))
    cam = bpy.data.objects.get('cam')
    if cam is None:
        cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
        bpy.context.collection.objects.link(cam)
        sc.camera = cam
    cam.data.type, cam.data.ortho_scale = 'ORTHO', 5.1
    cam.location, cam.rotation_euler = (0, -10, -.12), (math.pi / 2, 0, 0)
    sc.render.resolution_x, sc.render.resolution_y = 1600, 800
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    for o in obs:
        o.location, o.rotation_euler = (0, 0, 0), (0, 0, 0)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(OUT, exist_ok=True)
    img = paint()
    mat = bpy.data.materials.new('Crowd')
    mat.use_nodes = True
    tex = mat.node_tree.nodes.new('ShaderNodeTexImage')
    tex.image = img
    mat.node_tree.nodes.active = tex
    near, rest, far = [], [], []
    for name, fn in KINDS:
        a = mesh_of(f'{name}_Up_Near', fn, UP, False, mat)
        b = mesh_of(f'{name}_Rest_Near', fn, REST, False, mat)
        c = mesh_of(f'{name}_Up_Far', fn, UP, True, mat)
        near.append(a[0]); rest.append(b[0]); far.append(c[0])
        print('CROWD', name, 'near', a[1], b[1], 'far', c[1], 'high', round(max(v.co.z for v in a[0].data.vertices), 2))
    clap = mesh_of('Reaper_Clap_Near', reaper, 'Clap', False, mat)[0]
    if PREVIEW:
        render(near, os.path.join(PREVIEW, 'grey_front.png'), False)
        render(near, os.path.join(PREVIEW, 'grey_45.png'), False, 45)
        render(near, os.path.join(PREVIEW, 'grey_side.png'), False, 90)
        render(near, os.path.join(PREVIEW, 'colour_front.png'), True)
        render(near, os.path.join(PREVIEW, 'colour_45.png'), True, 40)
        render(rest, os.path.join(PREVIEW, 'rest_front.png'), True)
        render(far, os.path.join(PREVIEW, 'far_front.png'), True)
    return near + rest + far + [clap]


def export(obs):
    for ob in obs:
        #  유니티에서 앞이 +z가 되게 돌린다.
        for v in ob.data.vertices:
            x, y, z = v.co
            v.co = (-x, -y, z)
        ob.data.update()
    bpy.ops.object.select_all(action='DESELECT')
    for ob in obs:
        ob.select_set(True)
        ob.hide_render = False
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, 'Crowd.fbx'), use_selection=True, object_types={'MESH'}, axis_forward='Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, use_mesh_modifiers=False, mesh_smooth_type='FACE',
                             add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False)


if __name__ == '__main__':
    made = main()
    if '--export' in sys.argv:
        export(made)
