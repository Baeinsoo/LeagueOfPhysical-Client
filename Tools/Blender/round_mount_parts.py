# f5y_ride.svg의 새 부위 윤곽을 게임 좌표(m, x 앞 / y 위, 원점 = 판정 원 중심)로 꺼낸다.
import math, re
PPM = 300.0          # 판정 원 반지름 150px = 0.5 m
CX, CY = 256.0, 280.0

def g(px, py):
    return ((px - CX) / PPM, (CY - py) / PPM)

def parse(d, steps=14):
    toks = re.findall(r'[MLHVQCZ]|-?\d*\.?\d+(?:e-?\d+)?', d)
    i = 0; pts = []; cur = (0, 0); start = (0, 0); cmd = None
    def num():
        nonlocal i; v = float(toks[i]); i += 1; return v
    while i < len(toks):
        if re.match(r'[MLHVQCZ]', toks[i]): cmd = toks[i]; i += 1
        if cmd == 'M': cur = (num(), num()); start = cur; pts.append(cur); cmd = 'L'
        elif cmd == 'L': cur = (num(), num()); pts.append(cur)
        elif cmd == 'H': cur = (num(), cur[1]); pts.append(cur)
        elif cmd == 'V': cur = (cur[0], num()); pts.append(cur)
        elif cmd == 'Q':
            c1 = (num(), num()); e = (num(), num())
            for k in range(1, steps + 1):
                t = k / steps
                pts.append(tuple((1-t)**2*cur[j] + 2*(1-t)*t*c1[j] + t*t*e[j] for j in range(2)))
            cur = e
        elif cmd == 'C':
            c1 = (num(), num()); c2 = (num(), num()); e = (num(), num())
            for k in range(1, steps + 1):
                t = k / steps
                pts.append(tuple((1-t)**3*cur[j] + 3*(1-t)**2*t*c1[j] + 3*(1-t)*t*t*c2[j] + t**3*e[j] for j in range(2)))
            cur = e
        elif cmd == 'Z': cur = start; cmd = None
    out = []
    for p in pts:
        if not out or math.dist(p, out[-1]) > 1e-6: out.append(p)
    if math.dist(out[0], out[-1]) < 1e-6: out.pop()
    return out

def xf(pts, tx=0, ty=0, rot=0, sc=1, pivot=None):
    # SVG: translate(tx ty) rotate(rot) scale(sc) — 점에 오른쪽부터 적용
    out = []
    for x, y in pts:
        x, y = x * sc, y * sc
        a = math.radians(rot)
        if pivot:
            px, py = pivot; x, y = x - px, y - py
            x, y = x * math.cos(a) - y * math.sin(a), x * math.sin(a) + y * math.cos(a)
            x, y = x + px, y + py
        else:
            x, y = x * math.cos(a) - y * math.sin(a), x * math.sin(a) + y * math.cos(a)
        out.append((x + tx, y + ty))
    return out

BODY = parse("M101 246Q119 200 196 196L283 158C360 143 419 217 410 301C399 393 326 442 233 431C139 421 87 336 101 246Z", 24)
BIB = parse("M95 322C270 429 257 224 422 270", 60)
TAIL = xf(parse("M145 298Q60 277 86 263L111 264Q53 224 96 234L148 246Z"), rot=-7, pivot=(125, 254))
FOOT = xf(parse("M12 -11L4 10C-9 24 -37 23 -31 12C-49 11 -47 -5 -32 -4C-39 -18 -24 -20 -15 -7Z"), 164, 386, 24)
TUFT = xf(parse("M-37 7C-64 -60 -37 -56 0 -16C-3 -51 24 -31 32 22Q7 0 -37 7Z"), 324, 170, -7)
WING = xf(parse("M17 -21Q-17 -43 -132 -23Q-120 -1 -84 2Q-113 14 -64 22Q-1 58 17 -21"), 240, 327, 27)
BEAK_UP = xf(parse("M-4 0Q1 -24 26 2Q29 6 20 4Q2 2 -4 0"), 406, 282)
BEAK_LO = xf(parse("M-4 0Q2 25 24 6L17 -2Z"), 406, 282)
BROW = xf(parse("M-21 -37Q-10 -40 6 -30Q-12 -31 -21 -37"), 358, 259, 0, 1.0833333)
ES = 1.0833333
def eyept(x, y): return (358 + x * ES, 259 + y * ES)
# (이름, 중심 px, 반지름 rx ry px, 재질, 띄움 m, 두께 m)
EYE_LAYERS = [
    ('EyeWhite', eyept(-3, 0), 27 * ES, 32 * ES, 'Eye', 0.000, 0.020),
    ('Iris', eyept(3, 1), 21 * ES, 28 * ES, 'Iris', 0.010, 0.010),
    ('Pupil', eyept(6, -2), 17 * ES, 21 * ES, 'Pupil', 0.015, 0.010),
    ('Shine', eyept(10, -13), 6 * ES, 7 * ES, 'Eye', 0.018, 0.010),
    ('Shine2', eyept(-6, 11), 3 * ES, 3 * ES, 'Eye', 0.016, 0.008),
]
CHEEK = ('Cheek', eyept(-31, 32), 19 * ES, 11 * ES)
