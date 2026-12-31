"""선수 몸(소년·소녀)의 뼈 가중치를 계산한다. "이 점은 이 뼈를 얼마나 따라가나"를 점마다 정하는 일이다.

실행:  python Tools/Blender/player_weights.py solve          -> Source~/player_weights.npz (약 1분, numpy·scipy 필요)
       python Tools/Blender/player_weights.py check [파일]   -> 자세마다 얼마나 늘어나고 살이 비치는지 잰 표
다음 순서:  player_rig.py 가 이 결과로 FBX를 만든다.

방법:  게임 동작과 극단 자세(player_poses.npz)를 모두 넣고, 아래를 가장 잘 지키는 가중치를 찾는다.
       1) 이웃한 점 사이 길이가 덜 늘어난다   2) 살과 그 위의 옷, 겉감과 안감이 붙어 움직인다   3) 면이 뒤집히지 않는다
       뼈마다 쓸 수 있는 범위(예: 바지는 반대쪽 다리 뼈를 안 쓴다)는 build() 가 모양을 보고 정한다.
좌표:  블렌더 세상 좌표(+x 캐릭터의 왼쪽, -y 앞, +z 위). 계산은 mm, 저장은 m.
"""
import json, os, sys, time
from concurrent.futures import ProcessPoolExecutor

os.environ.setdefault('OPENBLAS_NUM_THREADS', '4')
import numpy as np
import scipy.sparse as sp
from scipy.sparse.csgraph import connected_components
from scipy.spatial import cKDTree

SOURCE = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Assets/Art/Characters/Player/Source~')
WEIGHTS = os.path.join(SOURCE, 'player_weights.npz')
MESH = dict(np.load(os.path.join(SOURCE, 'player_mesh.npz')))
SKELETON = json.load(open(os.path.join(SOURCE, 'player_skeleton.json')))
BONES = [b['name'] for b in SKELETON['bones']]
BI = {n: i for i, n in enumerate(BONES)}
JOINT = np.array([(np.array(SKELETON['world']) @ np.array(b['matrix']))[:3, 3] for b in SKELETON['bones']]) * 1000

_poses = np.load(os.path.join(SOURCE, 'player_poses.npz'))
assert _poses['bones'].tolist() == BONES[:-2]
#  c_ 로 시작하면 게임 동작, p_ 로 시작하면 관절을 끝까지 꺾어 본 시험 자세. 값은 뼈마다 쉬는 자세에서 옮겨 간 양.
POSES = dict(zip(_poses['names'].tolist(), _poses['T']))


def half_turn(R):
    a = np.arccos(np.clip((np.trace(R) - 1) / 2, -1, 1))
    if a < 1e-6:
        return np.eye(3)
    v = np.array([R[2, 1] - R[1, 2], R[0, 2] - R[2, 0], R[1, 0] - R[0, 1]]) / (2 * np.sin(a))
    K = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + np.sin(a / 2) * K + (1 - np.cos(a / 2)) * K @ K


#  보조 뼈(ArmHalf): 팔과 같은 자리에서, 어깨뼈 기준으로 팔이 돈 만큼의 절반만 돈다. 게임에서는 ChibiShoulders 가 돌린다.
for _p, _t in POSES.items():
    _more = []
    for _s in ('Right', 'Left_'):
        sh, ar, j = _t[BI[_s + 'Shoulder']], _t[BI[_s + 'Arm']], JOINT[BI[_s + 'Arm']] / 1000
        m = np.eye(4)
        m[:3, :3] = sh[:3, :3] @ half_turn(sh[:3, :3].T @ ar[:3, :3])
        m[:3, 3] = (ar @ np.r_[j, 1])[:3] - m[:3, :3] @ j
        _more.append(m)
    POSES[_p] = np.concatenate([_t, _more])

STYLES = ('_Boy', '_Girl')
GAME, TEST = 'c_', 'p_'
SIDES = (('Left_', 1), ('Right', -1))


# ---------- 도형 계산 ----------
def smoothstep(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def edges(F):
    return np.unique(np.sort(np.vstack([F[:, [0, 1]], F[:, [1, 2]], F[:, [2, 0]]]), 1), axis=0)


def shells(n, F):
    """서로 이어지지 않은 덩어리마다 번호를 붙인다."""
    return connected_components(sp.coo_matrix((np.ones(F.size), (F.ravel(), np.roll(F, 1, 1).ravel())), (n, n)))[1]


def weld(X, step):
    """같은 자리에 겹친 점들을 한 번호로 묶는다."""
    _, first, back = np.unique((X / step).round().astype(int), axis=0, return_index=True, return_inverse=True)
    return first, back.ravel()


def closest(p, a, b, c):
    """삼각형 위에서 p에 가장 가까운 점의 무게중심 좌표 (Ericson, Real-Time Collision Detection 5.1.5)."""
    ab, ac, ap, bp, cp = b - a, c - a, p - a, p - b, p - c
    d1, d2, d3, d4, d5, d6 = ((u * v).sum(-1) for u, v in ((ab, ap), (ac, ap), (ab, bp), (ac, bp), (ab, cp), (ac, cp)))
    vc, vb, va = d1 * d4 - d3 * d2, d5 * d2 - d1 * d6, d3 * d6 - d5 * d4
    safe = lambda v: np.where(abs(v) < 1e-30, 1, v)
    s = safe(va + vb + vc)
    B = np.stack([va / s, vb / s, vc / s], -1)
    one, zero = np.ones_like(d1), np.zeros_like(d1)

    def put(mask, *bary):
        B[mask] = np.stack(bary, -1)[mask]
    t, u = d4 - d3, d5 - d6
    w = t / safe(t + u)
    put((va <= 0) & (t >= 0) & (u >= 0), zero, 1 - w, w)
    w = d2 / safe(d2 - d6)
    put((vb <= 0) & (d2 >= 0) & (d6 <= 0), 1 - w, zero, w)
    w = d1 / safe(d1 - d3)
    put((vc <= 0) & (d1 >= 0) & (d3 <= 0), 1 - w, w, zero)
    put((d6 >= 0) & (d5 <= d6), zero, zero, one)
    put((d3 >= 0) & (d4 <= d3), zero, one, zero)
    put((d1 <= 0) & (d2 <= 0), one, zero, zero)
    return B


def nearest(X, V, F, k=24):
    """점마다 가장 가까운 면 번호, 그 면 위의 무게중심 좌표, 거리."""
    _, n = cKDTree(V[F].mean(1)).query(X, k)
    A = V[F[n]]
    B = closest(X[:, None].repeat(k, 1), A[:, :, 0], A[:, :, 1], A[:, :, 2])
    d = np.linalg.norm((B[..., None] * A).sum(2) - X[:, None], axis=-1)
    j, r = d.argmin(1), np.arange(len(X))
    return n[r, j], B[r, j], d[r, j]


# ---------- 처음값과, 점마다 쓸 수 있는 뼈 ----------
SHOULDER, ELBOW, WRIST = (JOINT[BI['Left_' + n]] for n in ('Arm', 'ForeArm', 'Hand'))
ARM = (WRIST - SHOULDER) / np.linalg.norm(WRIST - SHOULDER)
T_ELBOW, T_WRIST = (ELBOW - SHOULDER) @ ARM, (WRIST - SHOULDER) @ ARM
HAND = np.c_[ARM, [0, -1, 0], [ARM[2], 0, -ARM[0]]]     # 손의 세 방향: 손끝, 엄지, 손바닥
HAND_SCALE = dict(_Boy=.91, _Girl=.86)
#  손가락 넷(옆 자리, 뿌리, 끝, 뿌리 굵기, 끝 굵기)과 엄지 마디 자리 — 손을 만들 때 쓴 치수(mm).
FINGERS = [(13.8, 22.5, 40.2, 6.3, 5.7), (4.2, 23.5, 45.2, 6.5, 5.9), (-6.0, 23.0, 42.7, 6.3, 5.7), (-14.8, 21.5, 37.0, 5.7, 5.0)]
THUMB = np.array([(5.7, 8.2, 3.8), (12.8, 15.2, 10.0), (20.0, 18.0, 14.8)])
KNUCKLE1, KNUCKLE2 = 23.8, 32.5
#  이 높이보다 아래의 윗옷은 팔을 안 따라간다. 민소매는 더 높다 — 낮으면 팔을 들 때 겨드랑이 천이 뾰족하게 끌려 나온다.
SLEEVE_BOTTOM = dict(_Boy=199, _Girl=192)


def blend(a, b, k):
    h = np.clip(.5 + .5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


def cone(X, a, b, ra, rb):
    a, b = np.array(a, float), np.array(b, float)
    d = b - a
    t = np.clip(((X - a) @ d) / (d @ d), 0, 1)
    return np.linalg.norm(X - a - t[..., None] * d, axis=-1) - (ra + (rb - ra) * t)


def finger_distance(X):
    out = []
    for y, a, b, r0, r1 in FINGERS:
        m = a + (b - a) * .45
        out.append(blend(cone(X, (a - 3, y * .97, 0), (m, y * 1.07, 1.4), r0, r0 * .985),
                         cone(X, (m, y * 1.07, 1.4), (b - r1, y * 1.2, 7.2), r0 * .985, r1), 2))
    return np.min(out, 0)


def thumb_distance(X):
    return blend(cone(X, THUMB[0], THUMB[1], 8.8, 7.6), cone(X, THUMB[1], THUMB[2], 7.6, 6.6), 3)


def torso(X):
    W, z, rest = np.zeros((len(X), len(BONES))), X[:, 2], np.ones(len(X))
    for a, b, bone in ((190, 216, 'Spine2'), (170, 194, 'Spine1'), (150, 172, 'Spine')):
        t = smoothstep(z, a, b)
        W[:, BI[bone]] += rest * t
        rest = rest * (1 - t)
    W[:, BI['Hips']] += rest
    return W


def along_arm(X, side, S=None):
    """팔을 따라 어깨 -> 위팔 -> 아래팔. 손의 몫은 나누지 않고 따로 준다. S = 살이 어깨에서 옆구리로 꺾인 뒤에도 이어서 잰 자리(메시에 들어 있다)."""
    Q = X * [1 if side == 'Left_' else -1, 1, 1]
    t = (Q - SHOULDER) @ ARM if S is None else S
    W = np.zeros((len(X), len(BONES)))
    arm, fore, hand = smoothstep(t, -8, 12), smoothstep(t, T_ELBOW - 13, T_ELBOW + 13), smoothstep(t, T_WRIST - 9, T_WRIST + 7)
    half = 4 * arm * (1 - arm) * .6
    W[:, BI[side + 'Shoulder']], W[:, BI['Spine2']] = (1 - arm) * (1 - half) * .6, (1 - arm) * (1 - half) * .4
    W[:, BI[side + 'ArmHalf']] = half
    W[:, BI[side + 'Arm']], W[:, BI[side + 'ForeArm']] = arm * (1 - half) * (1 - fore), arm * fore * (1 - hand)
    return W, arm * fore * hand, t, Q


def arm_part(x, style, side, S):
    A = np.zeros((len(x), len(BONES)), bool)
    b = lambda n: BI[side + n]
    W, hand, t, Q = along_arm(x, side, S)
    L = ((Q - SHOULDER - T_WRIST * ARM) @ HAND) / HAND_SCALE[style]
    finger, thumb = finger_distance(L), thumb_distance(L)
    d = THUMB[2] - THUMB[0]
    tt = (L - THUMB[0]) @ d / np.linalg.norm(d)
    tip = smoothstep(tt, 8, 17)
    c = hand * smoothstep(finger - thumb, -2, 2) * smoothstep(tt, -1, 10)
    W[:, b('HandThumb1')], W[:, b('HandThumb2')] = c * (1 - tip), c * tip
    r = hand - c
    k1, k2 = smoothstep(L[:, 0], KNUCKLE1 - 6, KNUCKLE1 + 6), smoothstep(L[:, 0], KNUCKLE2 - 5, KNUCKLE2 + 5)
    W[:, b('HandIndex1')], W[:, b('HandIndex2')], W[:, b('Hand')] = r * k1 * (1 - k2), r * k1 * k2, r * (1 - k1)
    A[:, b('Shoulder')] = A[:, BI['Spine2']] = t < 14
    A[:, b('ArmHalf')] = (t < 26) & (t > -11)
    A[:, b('Arm')] = (t > -6) & (t < T_ELBOW + 20)
    A[:, b('ForeArm')] = (t > T_ELBOW - 20) & (t < T_WRIST + 12)
    A[:, b('Hand')] = (t > T_WRIST - 14) & (L[:, 0] < KNUCKLE1 + 12)
    A[:, b('HandIndex1')] = (L[:, 0] > KNUCKLE1 - 14) & (L[:, 0] < KNUCKLE2 + 12)
    A[:, b('HandIndex2')] = L[:, 0] > KNUCKLE2 - 10
    near = (finger - thumb > -9) & (L[:, 0] > -2)
    A[:, b('HandThumb1')], A[:, b('HandThumb2')] = near & (tt < 22), near & (tt > 5)
    fix = (((L[:, 0] > KNUCKLE2 + 7) & (thumb - finger > 5)) | ((tt > 18) & (finger - thumb > 2))
           | ((L[:, 0] > 4) & (L[:, 0] < 13) & (thumb > 6)))
    return W, A, fix


def neck_part(x):
    W, A, z = np.zeros((len(x), len(BONES))), np.zeros((len(x), len(BONES)), bool), x[:, 2]
    head, neck = smoothstep(z, 244, 268), smoothstep(z, 230, 248)
    W[:, BI['Head']], W[:, BI['Neck']], W[:, BI['Spine2']] = head, (1 - head) * neck, (1 - head) * (1 - neck)
    A[:, BI['Head']], A[:, BI['Neck']], A[:, BI['Spine2']] = z > 238, True, z < 258
    return W, A, (z > 274) | (z < 230)


def top_part(x, style):
    W = torso(x)
    A = W > 0
    A[:, BI['Spine2']] |= x[:, 2] > 185
    for side, _ in SIDES:
        Wa, _, t, Q = along_arm(x, side)
        radius = np.linalg.norm(Q - SHOULDER - t[:, None] * ARM, axis=1)
        g = smoothstep(Q[:, 0], 20, 40) * (1 - smoothstep(radius, 17 if style == '_Girl' else 15, 24)) * smoothstep(Q[:, 2], 188, 204)
        A[:, BI[side + 'Shoulder']] = (Q[:, 0] > 6) & (Q[:, 2] > (196 if style == '_Girl' else 216))
        #  민소매는 몸통에 붙은 옷이라 팔을 안 따라간다.
        A[:, BI[side + 'Arm']] = (Q[:, 0] > 24) & (Q[:, 2] > SLEEVE_BOTTOM[style]) & (radius < 26) & (style == '_Girl')
        A[:, BI[side + 'ArmHalf']] = (Q[:, 0] > 20) & (Q[:, 2] > SLEEVE_BOTTOM[style] - 6) & (radius < 32) & (style == '_Girl')
        if style == '_Boy':
            Wa[:, BI[side + 'Shoulder']] += Wa[:, BI[side + 'Arm']] + Wa[:, BI[side + 'ArmHalf']]
            Wa[:, [BI[side + 'Arm'], BI[side + 'ArmHalf']]] = 0
            low = 1 - smoothstep(Q[:, 2], 216, 234)
            Wa[:, BI['Spine2']] += Wa[:, BI[side + 'Shoulder']] * low
            Wa[:, BI[side + 'Shoulder']] *= 1 - low
        W = W * (1 - g[:, None]) + Wa * g[:, None] * (Wa.sum(1, keepdims=True) > 0)
    W /= W.sum(1, keepdims=True)
    A &= ~((x[:, 2] < 178)[:, None] & (W == 0))
    for side, _ in SIDES:
        W[:, BI[side + 'Arm']] *= A[:, BI[side + 'Arm']]
        W[:, BI[side + 'ArmHalf']] *= A[:, BI[side + 'ArmHalf']]
    return W, A, (x[:, 2] < 178) | (abs(x[:, 0]) < 5)


def shorts_part(x):
    W, A, z = torso(x), np.zeros((len(x), len(BONES)), bool), x[:, 2]
    leg = smoothstep(-z, -160, -126) * smoothstep(abs(x[:, 0]), 0, 16)
    W *= (1 - leg)[:, None]
    for side, sign in SIDES:
        m = x[:, 0] * sign > 0
        W[m, BI[side + 'UpLeg']] += leg[m]
        A[:, BI[side + 'UpLeg']] = m & (z < 176)
    A[:, BI['Hips']], A[:, BI['Spine']], A[:, BI['Spine1']] = True, z > 150, z > 168
    return W, A, z > 174


def leg_part(x, name):
    W, A, z = np.zeros((len(x), len(BONES))), np.zeros((len(x), len(BONES)), bool), x[:, 2]
    shoe = name == 'shoes'
    knee = smoothstep(-z, -112, -82)
    ankle = smoothstep(-z, -52, -40) if shoe else smoothstep(-z, -60, -44)
    toe = smoothstep(-x[:, 1], 10, 30) * (1 - smoothstep(z, 30, 45)) if shoe else 0 * z
    for side, sign in SIDES:
        m = x[:, 0] * sign > 0
        for bone, v, ok in (('UpLeg', 1 - knee, z > 76), ('Leg', knee * (1 - ankle), (z < 118) & (z > 34)),
                            ('Foot', ankle * (1 - toe), z < 66), ('ToeBase', ankle * toe, (z < 44) & (x[:, 1] < -6) & shoe)):
            W[m, BI[side + bone]], A[m, BI[side + bone]] = v[m], ok[m]
    if name.startswith('leg'):
        A[:, BI['Hips']] = z > 122
    return W, A, z < 30 if shoe else z < 36 if name == 'socks' else abs(z - 76) < 1


def build(style, names):
    parts = {}
    for k in names:
        x, F = MESH[f'{k}{style}/P'] * 1000, MESH[f'{k}{style}/F']
        W, A, fix = (arm_part(x, style, 'Left_' if k == 'armL' else 'Right', MESH[f'{k}{style}/S']) if k in ('armL', 'armR') else neck_part(x) if k == 'neck'
                     else top_part(x, style) if k == 'top' else shorts_part(x) if k == 'shorts' else leg_part(x, k))
        A = A | (W > 1e-9)
        W = np.where(W < 1e-9, 0, W)
        W /= W.sum(1, keepdims=True)
        #  겹친 점은 한 점으로 풀어야 이음매가 안 벌어진다.
        first, back = weld(x, 1e-3)
        F = back[F]
        F = F[(F[:, 0] != F[:, 1]) & (F[:, 1] != F[:, 2]) & (F[:, 0] != F[:, 2])]
        x, W, A, fix = x[first], W[first], A[first], fix[first]
        #  바지에는 어느 면에도 안 쓰이는 낱점이 섞여 있다. 빼고 풀고, 끝나면 가까운 천의 값을 준다.
        shell = shells(len(x), F)
        keep = np.bincount(shell)[shell] > 50
        used = np.cumsum(keep) - 1
        F = used[F[keep[F].all(1)]]
        parts[k] = dict(x=x[keep], F=F, W=W[keep], A=A[keep], fix=fix[keep], hem=MESH[f'{k}{style}/S'][first][keep] < -12 if k in ('armL', 'armR') and style == '_Boy' else True, keep=keep, all=x, back=back)
    return parts


# ---------- 풀기 ----------
def training():
    """푸는 데 쓰는 자세. 비대칭인 것은 좌우를 뒤집은 것도 넣어 양쪽이 똑같이 나오게 한다."""
    skip = {'p_foot2x', 'p_armtwist2', 'p_legback', 'p_hipout'}
    names = [p for p in POSES if p.startswith(TEST) and p not in skip]
    names += [p for p in POSES if p.startswith(GAME) and p[-1] in '036' and 'Idle' not in p] + ['c_Idle_0']
    M = np.diag([-1, 1, 1, 1.])
    other = [BI['Right' + n[5:] if n.startswith('Left_') else 'Left_' + n[5:] if n.startswith('Right') else n] for n in BONES]
    T, weight = [], []
    for p in names:
        t = POSES[p].copy()
        t[:, :3, 3] *= 1000
        flipped, w = M @ t[other] @ M, 1. if p.startswith(GAME) else .6
        if abs(t - flipped)[:, :3, :3].max() < .02:
            T.append(t)
            weight.append(w)
        else:
            T += [t, flipped]
            weight += [w / 2, w / 2]
    return np.array(T), np.array(weight)


def to_simplex(V, A):
    """합이 1이고 음수가 없는 가장 가까운 값으로. 못 쓰는 칸은 0."""
    V = np.where(A, V, -1e9)
    u = -np.sort(-V, 1)
    c = np.cumsum(np.where(u > -1e8, u, 0), 1) - 1
    ok = (u - c / np.arange(1, V.shape[1] + 1) > 0) & (u > -1e8)
    r = ok.sum(1) - 1
    return np.maximum(V - (c[np.arange(len(V)), r] / (r + 1))[:, None], 0)


def springs(parts, links):
    """점과 점, 점과 천 사이의 용수철. 한 줄이 용수철 하나: G @ 자리 = 늘어난 방향."""
    offset, n = {}, 0
    for k, p in parts.items():
        offset[k], n = n, n + len(p['x'])
    rows, cols, vals, stiff, ends, count = [], [], [], [], [], 0

    def stick(points, faces, B, strength):
        nonlocal count
        q = np.arange(count, count + len(points))
        rows.extend([q] * 4)
        cols.extend([points] + [faces[:, i] for i in range(3)])
        vals.extend([np.ones(len(points))] + [-B[:, i] for i in range(3)])
        stiff.append(np.broadcast_to(strength, len(points)))
        g = faces[np.arange(len(points)), B.argmax(1)]
        ends.append(np.c_[g, g])
        count += len(points)

    for k, p in parts.items():
        e = edges(p['F'])
        length = np.linalg.norm(p['x'][e[:, 0]] - p['x'][e[:, 1]], axis=1)
        e, length = e[length > 1e-3], length[length > 1e-3]
        q = np.arange(count, count + len(e))
        rows += [q, q]
        cols += [e[:, 0] + offset[k], e[:, 1] + offset[k]]
        vals += [np.ones(len(e)), -np.ones(len(e))]
        stiff.append(1 / np.maximum(length, .6))
        ends.append(e + offset[k])
        count += len(e)
    for skin, cloth, reach, strength in links:
        f, B, d = nearest(parts[skin]['x'], parts[cloth]['x'], parts[cloth]['F'])
        m = np.where((d < reach) & parts[skin].get('hem', True))[0]
        if len(m):
            stick(m + offset[skin], parts[cloth]['F'][f[m]] + offset[cloth], B[m], strength * .3 * (1 - .6 * d[m] / reach))
    #  한 부위 안에서 따로 떨어진 겹(바지 안감, 신발 목 안쪽)도 본체에 붙인다.
    for k, p in parts.items():
        shell = shells(len(p['x']), p['F'])
        size = np.bincount(shell)
        layers = np.arange(len(size)) != size.argmax() if k == 'shorts' else size < size.max() * .7
        for s in np.where(layers)[0]:
            m, body = np.where(shell == s)[0], p['F'][shell[p['F'][:, 0]] != s]
            f, B, d = nearest(p['x'][m], p['x'], body)
            m, f, B = m[d < 5], f[d < 5], B[d < 5]
            stick(m + offset[k], body[f] + offset[k], B, 5. if k == 'shorts' else .5)
    G = sp.csr_matrix((np.concatenate(vals), (np.concatenate(rows), np.concatenate(cols))), (count, n))
    return G, np.concatenate(stiff), np.vstack(ends), offset


def solve(parts, links, T, weight, steps=80, keep_start=2e-3, smooth=.03, flip=4., every=20):
    X, W0, A, fix = (np.concatenate([p[k] for p in parts.values()]) for k in ('x', 'W', 'A', 'fix'))
    G, stiff, ends, offset = springs(parts, links)
    m, n, P = G.shape[0], len(X), len(T)
    use = np.where(A.any(0))[0]
    A, W0 = A[:, use], W0[:, use]
    rest, Gt = (G @ X).astype(np.float32), G.T.tocsr()
    rest_length = np.linalg.norm(rest, axis=1).clip(1.)[:, None]
    S = np.sqrt(weight / weight.sum()).astype(np.float32)[None, :, None]

    #  Y[점, 뼈, 자세] = 그 뼈만 따라갔을 때의 자리. 처음값에서 벗어난 만큼만 남겨 숫자를 작게 둔다.
    Y = np.einsum('pbij,vj->vbpi', T[:, use, :3], np.c_[X, np.ones(n)], optimize=True).astype(np.float32) * S[:, None]
    start = np.einsum('vb,vbpi->vpi', W0, Y, optimize=True)
    Y = (Y - start[:, None]) * A[:, :, None, None]
    spread = (Y ** 2).sum((1, 2, 3)).clip(.05)
    place = lambda W: start + np.einsum('vb,vbpi->vpi', W, Y, optimize=True)

    absG = abs(G).tocsr()
    curvature = lambda c: np.asarray(absG.multiply(np.asarray(absG.sum(1))).T @ c).ravel()
    N = sp.csr_matrix((stiff, (ends[:, 0], ends[:, 1])), (n, n))
    N = N + N.T
    N = sp.diags(1 / np.asarray(N.sum(1)).ravel().clip(1e-9)) @ N

    faces = np.vstack([p['F'] + offset[k] for k, p in parts.items()])
    normal = lambda Q: (lambda c: c / np.linalg.norm(c, axis=-1, keepdims=True).clip(1e-9))(
        np.cross(Q[faces[:, 1]] - Q[faces[:, 0]], Q[faces[:, 2]] - Q[faces[:, 0]]))
    n0 = normal(X)
    at_point = sp.csr_matrix((np.ones(faces.size), (faces.ravel(), np.repeat(np.arange(len(faces)), 3))), (n, len(faces)))
    face_count = np.asarray(at_point.sum(1)).clip(1)

    k = np.repeat(stiff[:, None], P, 1).astype(np.float32)
    W, V, momentum, energy = W0, W0, 1., []
    for i in range(steps):
        Q = place(V)
        g = (G @ Q.reshape(n, -1)).reshape(m, P, 3)
        if i % every == 0:
            #  점마다 "주변이 통째로 얼마나 돌았나"를 뽑아, 돌기만 한 것은 늘어난 것으로 치지 않는다.
            H = (absG.T @ ((g * k[:, :, None])[:, :, :, None] * rest[:, None, None, :]).reshape(m, -1)).reshape(n, P, 3, 3)
            U, _, Vt = np.linalg.svd(H + 1e-6 * np.eye(3))
            U[..., 2] *= np.sign(np.linalg.det(U @ Vt))[..., None]
            turn = (U @ Vt).astype(np.float32)
            goal = np.einsum('rpij,rj->rpi', (turn[ends[:, 0]] + turn[ends[:, 1]]) * .5, rest) * S
            #  많이 늘어난 용수철과 뒤집힌 면의 용수철을 더 세게 해서 다음 묶음에서 먼저 줄인다.
            stretch = (np.linalg.norm((g - goal) / S, axis=2) / rest_length).astype(np.float32)
            facing = (normal(Q / S) * np.einsum('tpij,tj->tpi', turn[faces].mean(1), n0)).sum(2)
            bad = (at_point @ np.clip(.2 - facing, 0, 1)) / face_count
            k = (stiff[:, None] * (1 + np.minimum(stretch, 4) + flip * (bad[ends[:, 0]] + bad[ends[:, 1]]))).astype(np.float32)
            step = (spread * curvature(k.max(1)))[:, None].clip(1e-3)
            W, momentum = V, 1.
        miss = g - goal
        if i % every in (0, every - 1):
            energy.append(round(float((miss ** 2).sum((1, 2)) @ stiff)))
        slope = np.einsum('vpi,vbpi->vb', (Gt @ (miss * k[:, :, None]).reshape(m, -1)).reshape(n, P, 3), Y, optimize=True)
        new = to_simplex(V - slope / step - keep_start * (V - W0) - smooth * (V - N @ V), A)
        new[fix] = W0[fix]
        following = (1 + np.sqrt(1 + 4 * momentum ** 2)) / 2
        V, W, momentum = new + (momentum - 1) / following * (new - W), new, following

    out = {}
    for name, p in parts.items():
        z = np.zeros((len(p['x']), len(BONES)))
        z[:, use] = W[offset[name]:offset[name] + len(z)]
        f, B, _ = nearest(p['all'], p['x'], p['F'])
        full = (B[..., None] * z[p['F'][f]]).sum(1)
        full[p['keep']] = z
        out[name] = four(full[p['back']])
    return out, energy


def four(W):
    """점 하나에 뼈 네 개까지(유니티 한도)."""
    W = W.copy()
    np.put_along_axis(W, np.argsort(-W, 1)[:, 4:], 0, 1)
    W[W < .004] = 0
    return W / W.sum(1, keepdims=True)


UPPER = ('armL', 'armR', 'neck', 'top')
LOWER = ('shorts', 'legL', 'legR', 'socks', 'shoes')


def links_of(style, names):
    """(살, 옷, 이 거리 안이면 붙인다 mm, 세기). 민소매는 헐렁해서 약하게만."""
    if names is LOWER:
        return [('legL', 'shorts', 9, 1.), ('legR', 'shorts', 9, 1.), ('legL', 'socks', 5, 1.), ('legR', 'socks', 5, 1.), ('socks', 'shoes', 9, 1.)]
    reach, strength = (9, 3.) if style == '_Boy' else (9, 1.)
    return [('armL', 'top', reach, strength), ('armR', 'top', reach, strength), ('neck', 'top', 5, 1.)]


def solve_group(job):
    style, upper = job
    names, began = UPPER if upper else LOWER, time.time()
    out, energy = solve(build(style, names), links_of(style, names), *training())
    return {k + style: W for k, W in out.items()}, f'{style[1:]} {"위" if upper else "아래"} 어긋남 {energy} {time.time() - began:.0f}초'


def solve_all():
    out = {}
    with ProcessPoolExecutor(4) as pool:
        for part, log in pool.map(solve_group, [(s, u) for s in STYLES for u in (True, False)]):
            out.update(part)
            print(log, flush=True)
    #  머리·고글은 머리 뼈와 머리카락 흔들림 뼈뿐이라 풀지 않는다 — 머리카락을 만들 때 정한 값을 그대로 쓴다.
    out.update(load(os.path.join(SOURCE, 'player_head_weights.npz')))
    return out


# ---------- 재기 ----------
def pose_points(X, W, t):
    return np.einsum('vb,bij,vj->vi', W, t, np.c_[X, np.ones(len(X))], optimize=True)[:, :3]


CLOTHED = dict(top=('neck', 'armL', 'armR'), shorts=('legL', 'legR'), socks=('legL', 'legR'), shoes=('socks',))


def check(W):
    """게임 크기(1.43 m)에서의 mm 와, 원래 길이의 몇 배로 늘어났나."""
    worst = lambda rows, kind: max(r for r in rows if r[1].startswith(kind))
    for style in STYLES:
        for part in UPPER + LOWER:
            X, F = MESH[f'{part}{style}/P'], MESH[f'{part}{style}/F']
            e = edges(F)
            length = np.linalg.norm(X[e[:, 0]] - X[e[:, 1]], axis=1)
            e, length = e[length > 8e-4], length[length > 8e-4]
            rows = []
            for p, t in POSES.items():
                q = pose_points(X, W[part + style], t)
                rows.append(((np.linalg.norm(q[e[:, 0]] - q[e[:, 1]], axis=1) / length).max(), p))
            print(f'{part + style:12}늘어남   게임 %.1f배 (%s)   시험 %.1f배 (%s)' % (worst(rows, GAME) + worst(rows, TEST)))
        for cloth, skins in CLOTHED.items():
            V, F = MESH[f'{cloth}{style}/P'], MESH[f'{cloth}{style}/F']
            X = np.vstack([MESH[f'{s}{style}/P'] for s in skins])
            WX = np.vstack([W[s + style] for s in skins])
            unit = lambda v: (lambda c: c / np.linalg.norm(c, axis=1, keepdims=True).clip(1e-15))(np.cross(v[F[:, 1]] - v[F[:, 0]], v[F[:, 2]] - v[F[:, 0]]))
            f, B, d = nearest(X, V, F)
            depth = lambda q, v: ((q - (B[..., None] * v[F[f]]).sum(1)) * unit(v)[f]).sum(1)
            h = depth(X, V)
            under = (d < .006) & (h < -.0002) & (h < -.6 * d)
            rows = [(depth(pose_points(X, WX, t), pose_points(V, W[cloth + style], t))[under].max() * 3000, p) for p, t in POSES.items()]
            print(f'{cloth + style:12}살이 밖으로 게임 %.1fmm (%s)   시험 %.1fmm (%s)' % (worst(rows, GAME) + worst(rows, TEST)))


def load(path):
    z, out = np.load(path), {}
    for k in z:
        if k.endswith('/W'):
            W = np.zeros((len(z[k]), len(BONES)))
            W[:, [BI[n] for n in z[k[:-1] + 'names']]] = z[k]
            out[k[:-2]] = W
    return out


if __name__ == '__main__':
    command = sys.argv[1]
    if command == 'solve':
        result = solve_all()
        packed = {}
        for part, w in result.items():
            used = np.where(w.any(0))[0]
            packed[part + '/W'], packed[part + '/names'] = w[:, used].astype(np.float32), np.array([BONES[i] for i in used])
        np.savez_compressed(WEIGHTS, **packed)
    elif command == 'check':
        check(load(sys.argv[2] if len(sys.argv) > 2 else WEIGHTS))
