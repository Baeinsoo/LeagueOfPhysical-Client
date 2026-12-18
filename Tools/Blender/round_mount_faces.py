"""둥근 새 탈것 표정 8벌(spec 2026-12-18 flappy-mount-faces §3). round_mount.py(front 스타일)가 부른다.

얼굴 좌표는 round_mount.py의 정면 얼굴 좌표(u 오른쪽 = 부리 쪽, v 아래 +, 단위 = 원본 그림 px) 그대로다.
부품 메시 이름은 Face<표정>_<부위><L|R|C>[번호] — 게임(FlappyMountFaceView)과 프리팹 빌더가 이 이름으로 찾는다.
모양 값은 12-18 사용자가 고른 시안(Client .superpowers/flappy-mount-faces/face_sheet.py, 기절 = dizzy_odd)에서 옮겼다.
아래 부리를 벌리는 각은 게임이 BeakLower 뼈로 낸다 — 여기서는 그 각에 맞는 입 속(Mouth) 크기만 정한다.
"""
import math

FACES = ['Normal', 'Blink', 'Strain', 'Panic', 'Focus', 'Boost', 'Shock', 'Dizzy']
#  게임이 아래 부리를 벌리는 각(도) — 입 속 크기가 이 각을 따른다. 게임 쪽 값(FlappyMountFaceRules)과 같아야 한다.
JAW = {'Panic': 16, 'Boost': 40, 'Shock': 38, 'Dizzy': 24}
EYE = {'R': (1, 27, 0), 'L': (-1, -27, 0)}   # 정면에서 R = 부리 쪽(앞) 눈

#  부위 → 재질 이름(블렌더 안에서만 쓰는 이름 — 유니티 빌더가 이름 규칙으로 게임 재질을 붙인다)
COLORS = {'EyeWhite': (1, 1, 1), 'Shine': (1, 1, 1), 'Pupil': (0.05, 0.03, 0.07), 'Lid': (0.05, 0.03, 0.07),
          'Brow': (0.18, 0.09, 0.05), 'Cheek': (1.0, 0.5, 0.45), 'Mouth': (0.35, 0.06, 0.08),
          'Tongue': (1.0, 0.42, 0.5), 'Sweat': (0.55, 0.8, 1.0)}


def clipped(cx, cy, rx, ry, top=None, bot=None, n=48):
    pts = []
    for i in range(n):
        a = 2 * math.pi * i / n
        u, v = cx + rx * math.cos(a), cy + ry * math.sin(a)
        if top: v = max(v, top(u))
        if bot: v = min(v, bot(u))
        pts.append((u, v))
    out = []
    for q in pts:
        if not out or math.dist(q, out[-1]) > 0.3: out.append(q)
    return out


def bar(x0, y0, x1, y1, th, bend=0.0, n=12):
    """굵은 획(가운데가 두껍고 살짝 휜) — 눈썹·감은 눈·눈꺼풀."""
    top, bot = [], []
    dx, dy = x1 - x0, y1 - y0
    L = math.hypot(dx, dy); nx, ny = -dy / L, dx / L
    for i in range(n + 1):
        t = i / n; b = bend * 4 * t * (1 - t)
        x, y = x0 + dx * t + nx * b, y0 + dy * t + ny * b
        w = th * (0.55 + 0.45 * math.sin(math.pi * t))
        top.append((x + nx * w / 2, y + ny * w / 2)); bot.append((x - nx * w / 2, y - ny * w / 2))
    return top + bot[::-1]


def flat(v): return lambda u: v


def build(proj_decal, lid, material):
    """표정 8벌의 부품 메시를 만든다. proj_decal(name, uv_pts, lift, thick) → 블렌더 오브젝트, lid(u, sgn) = 평상시 눈꺼풀 선,
    material(name, rgb) → 재질. 만든 오브젝트 목록을 돌려준다."""
    made = []
    counts = {}

    def add(face, part, side, pts, lift, thick):
        key = (face, part, side)
        counts[key] = counts.get(key, 0) + 1
        k = counts[key]
        name = 'Face%s_%s%s%s' % (face, part, '' if k == 1 else str(k), side)
        ob = proj_decal(name, pts, lift, thick)
        ob.name = name; ob.data.name = name
        ob.data.materials.append(material('Face' + part, COLORS[part]))
        made.append(ob)
        return ob

    def eye(face, side, white=(20, 22), pupil=(14.2, 15.8), look=(0, 1), top=None, shine=True, squint=None):
        sgn, ex, ey = EYE[side]
        if squint:   # 가늘게 뜬 눈: 납작한 흰자 + 그 안에 잘린 동공
            add(face, 'EyeWhite', side, clipped(ex, ey + 2, 20, squint), 0.004, 0.006)
            add(face, 'Pupil', side, clipped(ex + look[0] - 3 * sgn, ey + 2, 11, 13, flat(ey + 3 - squint), flat(ey + 1 + squint)), 0.008, 0.004)
            add(face, 'Shine', side, clipped(ex + look[0] - 3 * sgn + 4, ey - 1, 3, 2.5), 0.011, 0.003)
            return
        add(face, 'EyeWhite', side, clipped(ex, ey, *white, top), 0.004, 0.006)
        py = ey + look[1]
        add(face, 'Pupil', side, clipped(ex + look[0] - 3 * sgn, py, *pupil, top), 0.008, 0.004)
        if shine and pupil[0] > 6:
            add(face, 'Shine', side, clipped(ex + look[0] - 3 * sgn + 4, py - 7, pupil[0] * 0.33, pupil[1] * 0.32, top), 0.011, 0.003)

    def brow(face, side, inner_dy, outer_dy, y=-30, th=10, bend=-2):
        sgn, ex, ey = EYE[side]
        add(face, 'Brow', side, bar(ex - 12 * sgn, y + inner_dy, ex + 14 * sgn, y + outer_dy, th, bend * sgn), 0.010, 0.004)

    def cheek(face, side, rx=12, ry=6, dy=0):
        add(face, 'Cheek', side, clipped(46 * EYE[side][0], 23 + dy, rx, ry), 0.004, 0.003)

    def mouth(face):
        deg = JAW.get(face, 0)
        if deg > 10:   # 벌린 부리 사이로 보이는 입 속
            add(face, 'Mouth', 'C', clipped(0, 24 + deg * 0.12, 9 + deg * 0.12, 3 + deg * 0.22), 0.012, 0.004)

    normal_lid = lambda side: (lambda u: lid(u, EYE[side][0]))

    # 평상시 — 지금 게임 얼굴 그대로
    for s in 'LR':
        eye('Normal', s, top=normal_lid(s)); cheek('Normal', s)
    # 깜빡임 — 평상시에서 눈만 감는다(아래로 둥근 획)
    for s in 'LR':
        sgn, ex, ey = EYE[s]
        add('Blink', 'Lid', s, bar(ex - 17, ey + 2, ex + 17, ey + 2, 5, bend=-5), 0.006, 0.005); cheek('Blink', s)
    # 힘주기(연속 날갯짓) — > < 질끈, 볼 빵빵
    for s in 'LR':
        sgn, ex, ey = EYE[s]
        add('Strain', 'Lid', s, bar(ex + 13 * sgn, ey - 9, ex - 9 * sgn, ey, 5.5), 0.006, 0.005)
        add('Strain', 'Lid', s, bar(ex + 13 * sgn, ey + 9, ex - 9 * sgn, ey, 5.5), 0.006, 0.005)
        brow('Strain', s, 7, -1, y=-26); cheek('Strain', s, 17, 10, -1)
    # 당황(빠른 낙하) — 흰자 크게, 동공 작게 아래로, 팔자 눈썹, 식은땀
    for s in 'LR':
        eye('Panic', s, white=(22, 25), pupil=(6.5, 7.5), look=(0, 9)); brow('Panic', s, -14, -4, y=-36, bend=2); cheek('Panic', s)
    add('Panic', 'Sweat', 'C', clipped(44, -44, 6, 9), 0.010, 0.004)
    mouth('Panic')
    # 집중(다이브 충전) — 가늘게 앞을 노려봄, V 눈썹
    for s in 'LR':
        eye('Focus', s, look=(6, 0), squint=8); brow('Focus', s, 7, -8, y=-20); cheek('Focus', s, 10, 5)
    # 부스트 — 스피드광: V 눈썹, 가는 눈, 부리 활짝
    for s in 'LR':
        eye('Boost', s, look=(7, 0), squint=10); brow('Boost', s, 8, -10, y=-21); cheek('Boost', s, 14, 7)
    mouth('Boost')
    # 충격(충돌 순간) — 흰자 최대, 동공 콩알, 눈썹 솟음, 부리 툭
    for s in 'LR':
        eye('Shock', s, white=(23, 26), pupil=(3.5, 4), look=(0, 0), shine=False)
        brow('Shock', s, -18, -14, y=-40, th=8, bend=3); cheek('Shock', s)
    mouth('Shock')
    # 기절 — 짝눈: 앞 눈은 졸린 듯 처진 반눈(눈꺼풀 선), 뒤 눈은 동공이 콩알만 하게 위로 굴러감 + 혀 빼꼼
    sgnR, exR, eyR = EYE['R']
    lidR = lambda u: eyR - 4 + (u - exR) * 0.32 + 0.012 * (u - exR) ** 2
    eye('Dizzy', 'R', white=(19, 20), pupil=(12, 13), look=(1, 8), top=lidR)
    a = (exR - 18, lidR(exR - 18) - 0.5); b = (exR + 18, lidR(exR + 18) - 0.5)
    add('Dizzy', 'Lid', 'R', bar(*a, *b, 5, bend=-2.5), 0.012, 0.005)
    brow('Dizzy', 'R', 4, 9, y=-27, th=8, bend=2)
    eye('Dizzy', 'L', white=(23, 26), pupil=(5, 5.5), look=(-7, -13), shine=False)
    brow('Dizzy', 'L', -16, -6, y=-42, th=8, bend=3)
    for s in 'LR': cheek('Dizzy', s)
    mouth('Dizzy')
    add('Dizzy', 'Tongue', 'C', clipped(-4, 41, 6, 9), 0.014, 0.004)
    return made
