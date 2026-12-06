"""벽 허물기(맵 24) 소품 5차 — 벽돌·받침대·망치·파편 FBX + 색 띠(팔레트) 텍스처 한 장.

실행:  blender -b -P Tools/Blender/brickwall_props.py -- <출력 폴더 절대경로> [이름 ...]
출력:  <폴더>/<이름>.fbx (Brick0..2, Pedestal, Hammer, Chunk0..3, Shard0..2), <폴더>/BrickWallPalette.png
미리보기는 블렌더가 아니라 유니티에서 게임 툰 셰이더로 그린다(Tools/Blender 밖 — 보고서 참고).

5차 방향(사용자: "야숨 계열, 우리 아트 컨셉에 맞춰서", 회색 돌, 조금 귀엽게):
  - 모양: 손으로 깎은 듯한 덩어리. 큰 평면 모서리 깎음(둥근 쿠션 아님), 살짝 비대칭·좁아지는 위, 몇 군데 떨어진 모서리.
    귀여움은 비율(망치 머리 크게·자루 짧고 굵게, 받침대 밑동 넓게)에서 낸다. 음영은 전부 각진 면(평면 법선).
  - 칠: 색 띠 텍스처 한 장. 한 줄 = 한 가지 색의 아래(어둡게)→위(밝게) 그러데이션. UV u = 물체 안 높이, v = 줄.
    그래서 위가 밝고 아래가 어두운 "위에서 비춘 칠"이 노이즈 없이 들어간다. 깎은 모서리 면은 밝은 줄(모서리 빛 띠),
    떨어진 자리는 갓 깨진 밝은 돌 줄, 새긴 홈은 어두운 줄. 큰 면마다 u를 조금씩 밀어 붓으로 칠한 얼룩처럼 보인다.
  - 틴트 슬롯(Grip·Band·Trim)은 흰 줄이라 게임이 _BaseColor로 자리 색을 곱한다. Iron도 밝은 회색 줄 — 쇠 색과 열기는
    지금처럼 _BaseColor(HammerIron + 열기)로 준다.

지키는 약속(게임 코드가 기대는 것) — 좌표는 게임(유니티) 좌표: x 오른쪽, y 위, +z 앞(글자판 쪽), 단위 m.
  벽돌    1.2 x 0.45 x 0.6, 원점 가운데. 앞면 가운데 1.6 cm 파인 남색 판(StoneDark). 슬롯 Stone, StoneDark.
  받침대  원점 바닥 가운데, 윗면 y 1.6. 개체 Pedestal(Base·Column·Top) + 자식 Trim(Trim, y 1.31~1.42 — 자리 색 틴트).
  망치    원점 자루 밑동(손). Hammer(Wood·Cap) + 자식 Grip(Grip 틴트) + 자식 Head(원점 (0,0.95,0), Iron만 — 열기 틴트)
          + Head 아래 HeadCap(Cap), HeadBand(Band 틴트). 머리 긴 축 x, |x| <= 0.255.
          틴트는 렌더러 단위(MaterialPropertyBlock)라 틴트 영역마다 개체를 나눴다.
  파편    Chunk0..3(반지름 1 안, Stone), Shard0..2(가로세로 1 안, 두께 1 = z -0.5..0.5, 앞 +z = StoneDark, 나머지 Stone).
"""
import bpy, bmesh, math, os, sys, random, struct, zlib
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = ARGS[0] if ARGS else None
ONLY = set(ARGS[1:])
if not OUT:
    raise SystemExit('usage: blender -b -P brickwall_props.py -- <출력 폴더> [이름 ...]')
os.makedirs(OUT, exist_ok=True)

# ---------------------------------------------------------------- 색 띠(팔레트)
# 줄 이름 -> (아래 어두운 색, 위 밝은 색). sRGB 16진. 그림자는 셰이더가 푸른 보라로 넣으니 어두운 쪽을 너무 깊게 칠하지 않는다.
ROWS = [
    ('STONE_A', 0x7C838C, 0xAEB4BB),     # 보통 회색 돌(해가 따뜻해서 살짝 차게 칠해야 회색으로 읽힌다)
    ('STONE_B', 0x84807C, 0xB3B0AC),     # 조금 따뜻한 회색
    ('STONE_C', 0x737D88, 0xA5AEB8),     # 찬 회색
    ('STONE_EDGE', 0xB2B8BF, 0xD9DDE1),  # 깎은 모서리 빛 띠
    ('STONE_CHIP', 0x9EA2A6, 0xC9CACB),  # 갓 깨진 자리(조금 밝게)
    ('GROOVE', 0x5A5E66, 0x767A82),      # 새긴 홈
    ('MOSS', 0x52703E, 0x7E9C52),        # 이끼(조금만, 가라앉은 초록)
    ('PLATE', 0x222944, 0x2C3454),       # 글자판 남색(거의 고르게 — 글자가 얹힌다)
    ('PLATE_WALL', 0x39425F, 0x4A5475),  # 판이 파인 벽
    ('PED_BASE', 0x3E3B4E, 0x5E5A72),    # 받침: 보랏빛 점판암 — 벽돌보다 한 단 어둡게
    ('PED_BASE2', 0x433E4E, 0x645D74),
    ('PED_COL', 0x4A4760, 0x76718E),
    ('PED_COL2', 0x524A60, 0x7E7490),
    ('PED_TOP', 0x5E5A78, 0x8E89A8),
    ('PED_EDGE', 0x8580A0, 0xB4AFCA),
    ('PED_CHIP', 0x7A7288, 0xA49BB2),
    ('PED_GROOVE', 0x24212E, 0x34303F),
    ('WHITE', 0xC4C4C4, 0xFFFFFF),       # 틴트 슬롯 바탕
    ('WHITE_DARK', 0x9E9E9E, 0xD6D6D6),  # 틴트 슬롯 겹(감은 끈의 골)
    ('IRON', 0x8E8E8E, 0xE4E4E4),        # 쇠 — 색은 _BaseColor
    ('IRON_EDGE', 0xE8E8E8, 0xFFFFFF),
    ('IRON_DARK', 0x5E5E5E, 0x8A8A8A),
    ('BRONZE', 0x8C6A3A, 0xCDA25A),      # 닳은 청동 테
    ('BRONZE_EDGE', 0xD6B26C, 0xF4D892),
    ('WOOD', 0x7C5434, 0xAE7C4E),
    ('WOOD_EDGE', 0xBE905F, 0xDDB27F),
    ('WOOD_DARK', 0x5A3B24, 0x7C5434),
    ('STONE_WARM_EDGE', 0xB8B6B2, 0xDCDAD6),
    ('WHITE_EDGE', 0xE6E6E6, 0xFFFFFF),
    # 6차 단색(아래·위 같은 색 — 그러데이션 없음)
    ('BRICK6_A', 0xAEB4BC, 0xAEB4BC),
    ('BRICK6_A_TOP', 0xC6CBD1, 0xC6CBD1),
    ('BRICK6_B', 0xA4AAB3, 0xA4AAB3),
    ('BRICK6_B_TOP', 0xBCC1C8, 0xBCC1C8),
    ('BRICK6_C', 0xB5B1AC, 0xB5B1AC),
    ('BRICK6_C_TOP', 0xCBC7C1, 0xCBC7C1),
    ('PLATE6', 0x262E4D, 0x262E4D),
    ('PLATE6_WALL', 0x3A4468, 0x3A4468),
    ('MOSS6', 0x6CB85A, 0x6CB85A),
    ('PED6_BASE', 0x6F6A82, 0x6F6A82),
    ('PED6_COL', 0x7D7890, 0x7D7890),
    ('PED6_TOP', 0x8C879F, 0x8C879F),
    ('TRIM6', 0xE2E2E2, 0xE2E2E2),
    ('STUD6', 0xFFFFFF, 0xFFFFFF),
    ('TINT6', 0xFFFFFF, 0xFFFFFF),
    ('TINT6_DARK', 0xC8C8C8, 0xC8C8C8),
    ('IRON6', 0xFFFFFF, 0xFFFFFF),
    ('BRONZE6', 0xD9A44A, 0xD9A44A),
    ('WOOD6', 0x9B6A3E, 0x9B6A3E),
]
ROW = {name: i for i, (name, _, _) in enumerate(ROWS)}
TEX_W, ROW_H = 256, 8
TEX_H = 512
U_LO, U_HI = 6 / TEX_W, 1 - 6 / TEX_W


def srgb(h):
    return ((h >> 16) & 255, (h >> 8) & 255, h & 255)


def write_palette(path):
    px = [[(128, 128, 128)] * TEX_W for _ in range(TEX_H)]   # px[y][x], y=0 아래
    for r, (_, lo, hi) in enumerate(ROWS):
        a, b = srgb(lo), srgb(hi)
        for x in range(TEX_W):
            t = min(1.0, max(0.0, (x + 0.5 - 6) / (TEX_W - 12)))
            t = t * t * (3 - 2 * t) * 0.5 + t * 0.5        # 반쯤 부드러운 곡선 — 위아래 끝에서 살짝 머문다
            c = tuple(int(round(a[k] + (b[k] - a[k]) * t)) for k in range(3))
            for y in range(r * ROW_H, r * ROW_H + ROW_H):
                px[y][x] = c
    raw = b''.join(b'\x00' + bytes([v for c in px[TEX_H - 1 - y] for v in c]) for y in range(TEX_H))

    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data) & 0xffffffff)
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', TEX_W, TEX_H, 8, 2, 0, 0, 0))
                + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def row_v(name):
    return (ROW[name] * ROW_H + ROW_H * 0.5) / TEX_H


# ---------------------------------------------------------------- 메시 쌓기

def g2b(v):
    """게임 좌표 -> 블렌더 (x, 앞=+y, 위=z). 손잡이가 바뀌는 바꿈이라 면 감김을 뒤집는다(FBX가 다시 되돌린다)."""
    return Vector((v[0], v[2], v[1]))


class Part:
    """개체 하나. 조각을 게임 좌표 bmesh로 쌓고, 면마다 재질 슬롯과 색 줄(row)·u 밀기(shift)를 단다."""

    def __init__(self, name, pivot=(0, 0, 0), parent=None, grad=None):
        self.name, self.pivot, self.parent = name, Vector(pivot), parent
        self.grad = grad              # (ymin, ymax) — 없으면 개체 높이 범위
        self.bm = bmesh.new()
        self.row = self.bm.faces.layers.int.new('row')
        self.shift = self.bm.faces.layers.float.new('shift')
        self.slots = []
        self.smooth = False

    def slot(self, mat):
        if mat not in self.slots:
            self.slots.append(mat)
        return self.slots.index(mat)

    def add(self, tmp, mat, row, shift=0.0, closed=True, paint=None):
        """paint(face) -> (재질, 줄, 밀기) 이면 면마다 고른다."""
        if closed:
            bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces[:])
        tmp.normal_update()
        had = tmp.faces.layers.int.get('row') is not None
        rl = tmp.faces.layers.int.get('row') or tmp.faces.layers.int.new('row')
        sl = tmp.faces.layers.float.get('shift') or tmp.faces.layers.float.new('shift')
        for f in tmp.faces:
            got = paint(f) if paint else None
            if got is None:
                m, r, s = (mat, f[rl], f[sl]) if had else (mat, row, shift)
            else:
                m, r, s = got
            f.material_index = self.slot(m)
            f[rl] = ROW[r] if isinstance(r, str) else r
            f[sl] = s
        me = bpy.data.meshes.new('tmp')
        tmp.to_mesh(me)
        tmp.free()
        self.bm.from_mesh(me)
        bpy.data.meshes.remove(me)
        self.row = self.bm.faces.layers.int.get('row')
        self.shift = self.bm.faces.layers.float.get('shift')

    @property
    def tris(self):
        return sum(len(f.verts) - 2 for f in self.bm.faces)


def xf(bm, pos=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    m = Matrix.Translation(Vector(pos)) @ Matrix.Rotation(rot[1], 4, 'Y') @ Matrix.Rotation(rot[0], 4, 'X') \
        @ Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Diagonal(Vector((scale[0], scale[1], scale[2], 1.0)))
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts[:])
    return bm


def tag(bm, faces, row, shift=0.0):
    rl = bm.faces.layers.int.get('row') or bm.faces.layers.int.new('row')
    sl = bm.faces.layers.float.get('shift') or bm.faces.layers.float.new('shift')
    for f in faces:
        if not f.is_valid:
            continue
        f[rl] = ROW[row]
        f[sl] = shift
    return bm


def block(size, pos=(0, 0, 0), c=0.03, taper=0.0, jitter=0.0, rng=None, keep_front=False, body='STONE_A', edge='STONE_EDGE',
          shifts=0.06):
    """모서리를 비스듬히 크게 한 번 깎은 상자. taper = 위가 그만큼 좁아짐(비율), jitter = 꼭짓점 흔들기(m).
    keep_front면 앞(+z) 꼭짓점 z는 안 흔든다(글자판이 평평해야 하므로). 깎은 면은 edge 줄, 나머지는 body 줄."""
    rng = rng or random.Random(1)
    t = bmesh.new()
    bmesh.ops.create_cube(t, size=1.0)
    for v in t.verts:
        x, y, z = v.co
        k = 1.0 - (taper if y > 0 else 0.0)
        v.co = Vector((x * size[0] * k, y * size[1], z * size[2] * (1.0 - (taper * 0.6 if y > 0 else 0.0))))
        if jitter:
            v.co.x += rng.uniform(-jitter, jitter)
            v.co.y += rng.uniform(-jitter, jitter) * 0.6
            if not (keep_front and z > 0):
                v.co.z += rng.uniform(-jitter, jitter)
    t.faces.layers.int.new('row')            # 층(layer)은 깎기 전에 — 나중에 더하면 면 참조가 무효가 된다
    t.faces.layers.float.new('shift')
    edges = set()
    if c > 0:
        res = bmesh.ops.bevel(t, geom=t.edges[:], offset=c, segments=1, profile=0.5, affect='EDGES', clamp_overlap=True)
        edges = set(f for f in res['faces'] if f.is_valid)
    # 깎기가 면을 새로 만들며 면 값을 지우므로 칠은 깎은 뒤에 단다.
    tag(t, [f for f in t.faces if f not in edges], body)
    tag(t, list(edges), edge)
    sl = t.faces.layers.float.get('shift')
    for f in t.faces:
        if f not in edges:
            f[sl] = rng.uniform(-shifts, shifts)
    return xf(t, pos)


def revolve(profile, seg, pos=(0, 0, 0), rot=(0, 0, 0), phase=0.0, close=True, rows=None):
    """(반지름, 높이) 단면을 y축으로 돌린다. rows[i] = i번째 띠(단면 i..i+1)의 줄 이름."""
    t = bmesh.new()
    rl = t.faces.layers.int.new('row')
    t.faces.layers.float.new('shift')
    rings = []
    for (r, y) in profile:
        if r <= 1e-6:
            rings.append([t.verts.new((0, y, 0))])
            continue
        rings.append([t.verts.new((math.sin(phase + 2 * math.pi * i / seg) * r, y, math.cos(phase + 2 * math.pi * i / seg) * r))
                      for i in range(seg)])
    for k, (a, b) in enumerate(zip(rings, rings[1:])):
        if len(a) == 1 and len(b) == 1:
            continue
        for i in range(seg):
            j = (i + 1) % seg
            if len(a) == 1:
                f = t.faces.new((a[0], b[j], b[i]))
            elif len(b) == 1:
                f = t.faces.new((a[i], a[j], b[0]))
            else:
                f = t.faces.new((a[i], a[j], b[j], b[i]))
            if rows:
                f[rl] = ROW[rows[min(k, len(rows) - 1)]]
    if close:
        for ring, rev, rr in ((rings[0], True, rows[0] if rows else None), (rings[-1], False, rows[-1] if rows else None)):
            if len(ring) > 2:
                f = t.faces.new(list(reversed(ring)) if rev else ring)
                if rr:
                    f[rl] = ROW[rr]
    return xf(t, pos, rot)


def chip(t, corner, n, depth, row='STONE_CHIP'):
    """꼭짓점을 법선 n 쪽 평면으로 떼어 낸다(끌로 쳐서 떨어진 자리). 새 면은 갓 깨진 밝은 줄."""
    n = Vector(n).normalized()
    co = Vector(corner) - n * depth
    before = set(t.faces)
    geom = t.verts[:] + t.edges[:] + t.faces[:]
    bmesh.ops.bisect_plane(t, geom=geom, dist=1e-5, plane_co=co, plane_no=n, clear_outer=True)
    edges = [e for e in t.edges if len(e.link_faces) < 2]
    if edges:
        res = bmesh.ops.holes_fill(t, edges=edges, sides=0)
        tag(t, res['faces'], row)
    t.normal_update()


def flat_poly(pts, row, lift_normal, lift=0.0015):
    """면 위에 얹는 얇은 무늬(새긴 홈을 칠한 듯) — 게임 좌표 꼭짓점 목록, 법선 방향으로 lift만큼 띄운다."""
    t = bmesh.new()
    t.faces.layers.int.new('row')
    t.faces.layers.float.new('shift')
    n = Vector(lift_normal).normalized()
    vs = [t.verts.new(Vector(p) + n * lift) for p in pts]
    f = t.faces.new(vs)
    f.normal_update()
    if f.normal.dot(n) < 0:
        f.normal_flip()
    return tag(t, [f], row)


def strip(a, b, w, normal, row, lift=0.0015):
    """a->b 선분을 폭 w 띠로(면 위 홈 선)."""
    a, b, n = Vector(a), Vector(b), Vector(normal).normalized()
    side = (b - a).cross(n).normalized() * (w / 2)
    return flat_poly([a - side, b - side, b + side, a + side], row, n, lift)


def chevron(center, normal, right, up, w, h, thick, row, lift=0.0015, part=None, mat=None):
    """'V' 꺾쇠 무늬(두 띠). part가 있으면 바로 붙인다."""
    c, r, u = Vector(center), Vector(right).normalized(), Vector(up).normalized()
    tip = c - u * (h / 2)
    for s in (-1, 1):
        top = c + u * (h / 2) + r * (s * w / 2)
        part.add(strip(top, tip, thick, normal, row, lift), mat, row, closed=False)


# ---------------------------------------------------------------- 벽돌

BW, BH, BD = 1.2, 0.45, 0.6
PLATE_DEPTH = 0.016
BRICK_STYLE = [
    # 몸 줄, 모서리 줄, 떨어진 모서리 [(코너 부호 x,y,z), 깊이], 이끼 (새김 무늬는 5b에서 뺐다 — 뜻 없는 기호)
    dict(body='STONE_B', edge='STONE_WARM_EDGE', chips=[((1, 1, -1), 0.07), ((-1, -1, -1), 0.05)], moss=False),
    dict(body='STONE_A', edge='STONE_EDGE', chips=[((-1, 1, -1), 0.09)], moss=True),
    dict(body='STONE_C', edge='STONE_EDGE', chips=[((1, 1, -1), 0.06), ((-1, 1, -1), 0.045), ((1, -1, -1), 0.05)], moss=False),
]


HANDLE_LEN = 0.95
BAKE = os.environ.get('BW_BAKE', '1') == '1'
HEAD_HALF = 0.252
HEAD_R = 0.158
PED_H = 1.6


# ================================================================ 6차 — 귀여운 장난감 모양
# 스카이다이브 태풍 맵 소품(SkydiveStormBodyDress)의 말씨를 따른다: 큰 덩이 몇 개, 둥근 모양(매끈한 음영),
# 덩이마다 한 가지 단색(그러데이션 없음), 툰 외곽선(재질 쪽), 장난감 비율. 돌은 회색, 망치는 쇠·나무 — 야숨 기운은 색에만 살짝.

def rrect_ring(t, c, a, hu, hv, r, axis, seg):
    """축(axis) 위 위치 a의 둥근 사각 고리. hu·hv = 반너비, r = 모서리 반지름. y축이면 (x, z), z축이면 (x, y) 평면."""
    r = max(0.004, min(r, hu - 1e-4, hv - 1e-4))
    pts = []
    for (cu, cv, a0) in ((hu - r, hv - r, 0.0), (-(hu - r), hv - r, 0.5 * math.pi), (-(hu - r), -(hv - r), math.pi), (hu - r, -(hv - r), 1.5 * math.pi)):
        for k in range(seg + 1):
            q = a0 + 0.5 * math.pi * k / seg
            u, v = cu + math.cos(q) * r, cv + math.sin(q) * r
            p = (c[0] + u, c[1] + a, c[2] + v) if axis == 'y' else (c[0] + u, c[1] + v, c[2] + a)
            pts.append(t.verts.new(p))
    return pts


def soft_rings(a0, a1, hu, hv, rc, r0, r1, n=4, bulge=0.0, mid=3):
    """둥글게 부푼 덩이의 고리 목록 [(위치, 반너비u, 반너비v, 모서리 반지름)]. r0/r1 = 아래/위 끝을 둥글게 말 반지름."""
    out = []
    for k in range(n + 1):                       # 아래 끝: 안쪽에서 바깥으로 말려 나온다
        q = 0.5 * math.pi * k / n
        ins = r0 * (1 - math.sin(q))
        out.append((a0 + r0 * (1 - math.cos(q)), hu - ins, hv - ins, rc - ins))
    for k in range(1, mid):                       # 가운데: 살짝 부푼다
        s = k / mid
        b = bulge * math.sin(math.pi * s)
        out.append((a0 + r0 + (a1 - r1 - a0 - r0) * s, hu + b, hv + b, rc + b))
    for k in range(n + 1):                       # 위 끝
        q = 0.5 * math.pi * k / n
        ins = r1 * (1 - math.cos(q))
        out.append((a1 - r1 + r1 * math.sin(q), hu - ins, hv - ins, rc - ins))
    return out


def soft_loft(rings, row, c=(0, 0, 0), axis='y', seg=4, cap0=True, cap1=True, paint=None):
    """고리 목록을 이어 닫힌 매끈한 덩이로. paint(face) -> 줄 이름(없으면 row)."""
    t = bmesh.new()
    rl = t.faces.layers.int.new('row')
    t.faces.layers.float.new('shift')
    vs = [rrect_ring(t, c, a, hu, hv, r, axis, seg) for (a, hu, hv, r) in rings]
    n = len(vs[0])
    for i in range(len(vs) - 1):
        for j in range(n):
            t.faces.new((vs[i][j], vs[i][(j + 1) % n], vs[i + 1][(j + 1) % n], vs[i + 1][j]))
    if cap0:
        t.faces.new(vs[0])
    if cap1:
        t.faces.new(vs[-1])
    bmesh.ops.recalc_face_normals(t, faces=t.faces[:])
    t.normal_update()
    for f in t.faces:
        f[rl] = ROW[paint(f) if paint else row]
    return t, vs


def blob(center, radius, squash=(1, 1, 1), row='MOSS6', subdiv=2, seed=0, wobble=0.08):
    """말랑한 공(이끼 덩이·조약돌)."""
    rng = random.Random(seed)
    t = bmesh.new()
    t.faces.layers.int.new('row')
    t.faces.layers.float.new('shift')
    bmesh.ops.create_icosphere(t, subdivisions=subdiv, radius=radius)
    for v in t.verts:
        k = 1 + rng.uniform(-wobble, wobble)
        v.co = Vector((v.co.x * squash[0] * k, v.co.y * squash[1] * k, v.co.z * squash[2] * k))
    xf(t, center)
    tag(t, t.faces[:], row)
    return t


BRICK6 = [  # 몸 색, 윗면 색(한 톤 밝게), 이끼
    dict(body='BRICK6_A', top='BRICK6_A_TOP', moss=False, tilt=0.006),
    dict(body='BRICK6_B', top='BRICK6_B_TOP', moss=True, tilt=-0.005),
    dict(body='BRICK6_C', top='BRICK6_C_TOP', moss=False, tilt=0.004),
]


def brick(variant):
    """귀여운 돌 벽돌: 앞뒤로 쌓은 둥근 사각 고리(옆 모서리 반지름 7 cm, 뒤 끝은 크게, 앞 끝은 작게 말림),
    가운데가 살짝 부푼 베개 모양. 앞면에 1.6 cm 파인 남색 글자판(둥근 모서리). 단색 둘(몸 + 한 톤 밝은 윗면), 1번은 이끼 덩이."""
    st = BRICK6[variant]
    hx, hy, hz = BW / 2, BH / 2, BD / 2
    pil = 0.008
    rings = []
    n = 4
    for k in range(n + 1):                                    # 뒤 끝: 크게 말림
        q = 0.5 * math.pi * k / n
        ins = 0.07 * (1 - math.sin(q))
        rings.append((-hz + 0.07 * (1 - math.cos(q)), hx - pil - ins, hy - pil - ins, 0.075 - ins))
    for s in (0.33, 0.66):                                    # 가운데: 베개처럼 부풂(겉 크기 안)
        rings.append((-hz + 0.07 + (2 * hz - 0.09) * s, hx, hy, 0.075))
    for k in range(n + 1):                                    # 앞 끝: 작게 말림(글자판 자리를 남긴다)
        q = 0.5 * math.pi * k / n
        ins = 0.02 * (1 - math.cos(q))
        rings.append((hz - 0.02 + 0.02 * math.sin(q), hx - pil * 0.5 - ins, hy - pil * 0.5 - ins, 0.075 - ins))
    t, vs = soft_loft(rings, st['body'], axis='z', cap1=False)
    rl = t.faces.layers.int.get('row')
    front = vs[-1]
    fa = front[0].co.z
    # 글자판: 앞 고리 → 1.2 cm 안쪽 고리(같은 z) → 1.6 cm 들어간 고리 → 판
    _, fu, fv, fr = rings[-1]
    inner = rrect_ring(t, (0, 0, 0), fa, fu - 0.012, fv - 0.012, fr - 0.012, 'z', 4)
    deep = rrect_ring(t, (0, 0, 0), fa - PLATE_DEPTH, fu - 0.012, fv - 0.012, fr - 0.012, 'z', 4)
    m = len(front)
    rim, wall = [], []
    for j in range(m):
        rim.append(t.faces.new((front[j], front[(j + 1) % m], inner[(j + 1) % m], inner[j])))
        wall.append(t.faces.new((inner[j], inner[(j + 1) % m], deep[(j + 1) % m], deep[j])))
    plate = t.faces.new(list(reversed(deep)))
    bmesh.ops.recalc_face_normals(t, faces=t.faces[:])
    t.normal_update()
    for f in t.faces:
        if f is plate:
            f[rl] = ROW['PLATE6']
        elif f in wall:
            f[rl] = ROW['PLATE6_WALL']
        else:
            f[rl] = ROW[st['top'] if f.normal.y > 0.75 else st['body']]
    # 아주 조금 기울여 손으로 쌓은 듯(앞판은 그대로 평평)
    for v in t.verts:
        v.co.y += v.co.x * st['tilt'] * (1 if v.co.y > 0 else 0)
    p = Part('Brick%d' % variant, grad=(-hy, hy))
    p.smooth = True
    p.add(t, 'Stone', st['body'], paint=lambda f: ('StoneDark', f[rl], 0.0) if f[rl] in (ROW['PLATE6'], ROW['PLATE6_WALL']) else None)
    if st['moss']:
        for (x, z, r) in ((-0.34, -0.17, 0.085), (-0.2, -0.2, 0.06), (0.32, -0.19, 0.07)):
            p.add(blob((x, hy + 0.006 - r * 0.42 * 1.1, z), r, squash=(1.2, 0.42, 0.85), row='MOSS6', seed=int(x * 100)), 'Stone', 'MOSS6')  # 벽돌 겉 크기(0.45)를 넘지 않게 거의 묻는다
    return [p]


def pedestal():
    """장난감 받침대: 통통하게 부푼 둥근 발 + 짧고 굵은 기둥(살짝 부풂) + 크게 덮는 말랑한 머리.
    단색 보랏빛 회색, 벽돌보다 한 톤 어둡게. 자리 색 띠(Trim)는 두툼한 둥근 띠 + 같은 색 둥근 징."""
    p = Part('Pedestal', grad=(0.0, PED_H))
    p.smooth = True
    p.slots = ['Base', 'Column', 'Top']
    t, _ = soft_loft(soft_rings(0.0, 0.38, 0.95, 0.62, 0.18, 0.05, 0.1, bulge=0.012, n=3), 'PED6_BASE', seg=3)
    p.add(t, 'Base', 'PED6_BASE')
    t, _ = soft_loft(soft_rings(0.34, 1.34, 0.64, 0.41, 0.14, 0.03, 0.03, bulge=0.02, mid=4, n=3), 'PED6_COL', seg=3)
    p.add(t, 'Column', 'PED6_COL')
    t, _ = soft_loft(soft_rings(1.42, PED_H, 0.84, 0.55, 0.16, 0.05, 0.07, bulge=0.006, n=3), 'PED6_TOP', seg=3)
    p.add(t, 'Top', 'PED6_TOP')

    trim = Part('Trim', parent='Pedestal', grad=(1.31, 1.42))
    trim.smooth = True
    trim.slots = ['Trim']
    t, _ = soft_loft(soft_rings(1.31, 1.42, 0.735, 0.475, 0.2, 0.035, 0.035, bulge=0.0, mid=2, n=2), 'TRIM6', seg=3)
    trim.add(t, 'Trim', 'TRIM6')
    studs = [(x, s * 0.478) for x in (-0.42, -0.14, 0.14, 0.42) for s in (-1, 1)] + [(s * 0.738, z) for s in (-1, 1) for z in (-0.15, 0.15)]
    for (x, z) in studs:
        n = Vector((x, 0, z)); n = Vector((1 if abs(x) > 0.7 else 0, 0, 0 if abs(x) > 0.7 else (1 if z > 0 else -1))) * (1 if x >= 0 or abs(x) <= 0.7 else -1)
        trim.add(blob((x, 1.365, z), 0.04, squash=(1, 1, 1), row='STUD6', subdiv=1, wobble=0.0), 'Trim', 'STUD6')
    return [p, trim]


def smooth_revolve(profile, seg, pos=(0, 0, 0), rot=(0, 0, 0), row='WOOD6', rows=None):
    """매끈한 회전체(끝은 반지름 0으로 모아 닫는다 — 뾰족한 테두리 없이 둥근 끝)."""
    t = revolve(profile, seg, pos=pos, rot=rot, close=False, rows=rows or [row] * (len(profile) - 1))
    return t


def arc(r0, y0, r1, y1, n=4, outward=True):
    """둥근 끝 단면 조각: (r0,y0)에서 (r1,y1)까지 사분원."""
    pts = []
    for k in range(n + 1):
        q = 0.5 * math.pi * k / n
        if outward:
            pts.append((r0 + (r1 - r0) * math.sin(q), y0 + (y1 - y0) * (1 - math.cos(q))))
        else:
            pts.append((r0 + (r1 - r0) * (1 - math.cos(q)), y0 + (y1 - y0) * math.sin(q)))
    return pts


def hammer():
    """장난감 쇠망치: 통통한 통 모양 쇠머리(끝은 둥글게 말림), 굵은 청동 테 둘, 자리 색 굵은 띠, 짧고 굵은 나무 자루,
    큰 동그란 청동 꼭지, 자리 색 감개. 새김 없음. 전부 매끈한 음영 + 단색."""
    SEG = 24
    root = Part('Hammer', grad=(-0.1, HANDLE_LEN))
    root.smooth = True
    root.slots = ['Wood', 'Cap']
    root.add(smooth_revolve([(0.0, 0.0), (0.056, 0.0), (0.058, 0.3), (0.054, 0.6), (0.05, HANDLE_LEN - 0.1), (0.0, HANDLE_LEN - 0.1)], 16, row='WOOD6'), 'Wood', 'WOOD6')
    # 큰 동그란 꼭지(살짝 납작한 공)
    root.add(blob((0, -0.045, 0), 0.085, squash=(1, 0.85, 1), row='BRONZE6', subdiv=3, wobble=0.0), 'Cap', 'BRONZE6')
    root.add(smooth_revolve([(0.0, -0.03)] + arc(0.05, -0.03, 0.068, 0.0) + [(0.068, 0.0)] + arc(0.068, 0.0, 0.05, 0.03, outward=False)[1:] + [(0.0, 0.03)],
                            SEG, pos=(0, HANDLE_LEN - HEAD_R - 0.03, 0), row='BRONZE6'), 'Cap', 'BRONZE6')

    grip = Part('Grip', parent='Hammer', grad=(0.02, 0.4))
    grip.smooth = True
    grip.slots = ['Grip']
    gp = [(0.0, 0.03)]
    y = 0.03
    for k in range(6):                           # 통통한 감개 여섯 겹(골은 같은 틴트의 어두운 줄)
        gp += [(0.06, y), (0.069, y + 0.02), (0.069, y + 0.04), (0.06, y + 0.058)]
        y += 0.058
    gp += [(0.0, y)]
    rows = []
    for i in range(len(gp) - 1):
        rows.append('TINT6_DARK' if i % 4 in (0, 3) else 'TINT6')
    grip.add(revolve(gp, SEG, close=False, rows=rows), 'Grip', 'TINT6')

    hy = HANDLE_LEN
    side = (0, 0, -math.pi / 2)
    head = Part('Head', pivot=(0, hy, 0), parent='Hammer', grad=(hy - HEAD_R, hy + HEAD_R))
    head.smooth = True
    head.slots = ['Iron']
    H, R = 0.25, 0.155
    prof = [(0.0, -H)] + arc(0.09, -H, R, -H + 0.065) + [(R + 0.008, -0.08), (R + 0.012, 0.0), (R + 0.008, 0.08)] + \
        arc(R, H - 0.065, 0.09, H, outward=False)[::-1][::-1] + [(0.0, H)]
    # 위 사분원(끝 말림)은 순서를 바로잡아 붙인다
    prof = [(0.0, -H)] + arc(0.09, -H, R, -H + 0.065) + [(R + 0.008, -0.08), (R + 0.012, 0.0), (R + 0.008, 0.08)] + \
        [(R + (0.09 - R) * (1 - math.cos(0.5 * math.pi * k / 4)), H - 0.065 + 0.065 * math.sin(0.5 * math.pi * k / 4)) for k in range(5)] + [(0.0, H)]
    head.add(smooth_revolve(prof, SEG, pos=(0, hy, 0), rot=side, row='IRON6'), 'Iron', 'IRON6')

    cap = Part('HeadCap', pivot=(0, hy, 0), parent='Hammer', grad=(hy - R - 0.03, hy + R + 0.03))
    cap.smooth = True
    cap.slots = ['Cap']
    for s in (-1, 1):
        ring = [(R - 0.01, -0.03)] + arc(R - 0.01, -0.03, R + 0.03, 0.0) + arc(R + 0.03, 0.0, R - 0.01, 0.03, outward=False)[1:]
        ring = [(R - 0.01, -0.03), (R + 0.012, -0.03), (R + 0.026, -0.018), (R + 0.03, 0.0), (R + 0.026, 0.018), (R + 0.012, 0.03), (R - 0.01, 0.03)]
        cap.add(revolve(ring, SEG, pos=(s * 0.175, hy, 0), rot=side, close=False, rows=['BRONZE6'] * 6), 'Cap', 'BRONZE6', closed=False)
    band = Part('HeadBand', pivot=(0, hy, 0), parent='Hammer', grad=(hy - R, hy + R))
    band.smooth = True
    band.slots = ['Band']
    bp = [(R - 0.01, -0.045), (R + 0.016, -0.045), (R + 0.03, -0.03), (R + 0.034, 0.0), (R + 0.03, 0.03), (R + 0.016, 0.045), (R - 0.01, 0.045)]
    band.add(revolve(bp, SEG, pos=(0, hy, 0), rot=side, close=False, rows=['TINT6'] * 6), 'Band', 'TINT6', closed=False)
    return [root, grip, head, cap, band]


def chunk(variant):
    """돌 부스러기: 말랑한 조약돌(살짝 찌그러진 공 + 한 번 깨진 평평한 면). 단색 회색."""
    rng = random.Random(101 + variant * 17)
    body = ['BRICK6_A', 'BRICK6_B', 'BRICK6_C', 'BRICK6_A'][variant]
    t = blob((0, 0, 0), 1.0, squash=(rng.uniform(0.9, 1.0), rng.uniform(0.6, 0.75), rng.uniform(0.75, 0.9)), row=body, subdiv=2, seed=variant, wobble=0.1)
    n = Vector((rng.uniform(-1, 1), rng.uniform(0.2, 1), rng.uniform(-1, 1))).normalized()
    chip(t, n, n, 0.35, row=body)
    m = max(v.co.length for v in t.verts)
    for v in t.verts:
        v.co /= m
    p = Part('Chunk%d' % variant, grad=(-0.7, 0.7))
    p.smooth = True
    p.add(t, 'Stone', body)
    return [p]


def shard(variant):
    """글자판 조각: 둥글게 다듬은 들쭉날쭉한 판(가로세로 1 안, 두께 1). 앞(+z) 남색 단색, 옆·뒤 회색 단색."""
    rng = random.Random(301 + variant * 29)
    sides = 7
    ring = []
    for i in range(sides):
        a = (i + (rng.random() - 0.5) * 0.5) / sides * math.pi * 2
        ring.append(Vector((math.cos(a), math.sin(a))) * rng.uniform(0.34, 0.48))
    t = bmesh.new()
    rl = t.faces.layers.int.new('row')
    t.faces.layers.float.new('shift')
    layers = [(0.5, 0.9), (0.4, 1.0), (-0.4, 1.0), (-0.5, 0.9)]
    vs = [[t.verts.new((q.x * k, q.y * k, z)) for q in ring] for (z, k) in layers]
    for i in range(len(vs) - 1):
        for j in range(sides):
            f = t.faces.new((vs[i][j], vs[i][(j + 1) % sides], vs[i + 1][(j + 1) % sides], vs[i + 1][j]))
            f[rl] = ROW['BRICK6_A']
    ftop = t.faces.new(vs[0]); ftop[rl] = ROW['PLATE6']
    fb = t.faces.new(list(reversed(vs[-1]))); fb[rl] = ROW['BRICK6_A']
    bmesh.ops.recalc_face_normals(t, faces=t.faces[:])
    t.normal_update()
    p = Part('Shard%d' % variant, grad=(-0.5, 0.5))
    p.add(t, 'Stone', 'BRICK6_A', paint=lambda f: ('StoneDark', 'PLATE6', 0.0) if f[rl] == ROW['PLATE6'] else None)
    return [p]


# ---------------------------------------------------------------- 개체·UV·내보내기

def material(name):
    return bpy.data.materials.get(name) or bpy.data.materials.new(name)


def build_objects(parts):
    objs = {}
    info = []
    for p in parts:
        bm = p.bm
        bm.normal_update()
        rl, sl = bm.faces.layers.int.get('row'), bm.faces.layers.float.get('shift')
        ys = [v.co.y for v in bm.verts]
        y0, y1 = p.grad if p.grad else (min(ys), max(ys))
        uv = bm.loops.layers.uv.new('UVMap')
        for f in bm.faces:
            v = (f[rl] * ROW_H + ROW_H * 0.5) / TEX_H
            for l in f.loops:
                h = (l.vert.co.y - y0) / max(1e-6, y1 - y0)
                u = min(1.0, max(0.0, h * 0.86 + 0.07 + f[sl]))
                l[uv].uv = (U_LO + (U_HI - U_LO) * u, v)
            f.smooth = p.smooth
        tris = p.tris
        for vv in bm.verts:
            vv.co = g2b(vv.co - p.pivot)
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
        bm.normal_update()
        me = bpy.data.meshes.new(p.name)
        bm.to_mesh(me)
        bm.free()
        for s in p.slots:
            me.materials.append(material(s))
        ob = bpy.data.objects.new(p.name, me)
        bpy.context.scene.collection.objects.link(ob)
        if p.smooth:
            # 넓은 평면은 평면 법선, 둥근 띠만 매끈하게 — 매끈한 법선이 큰 면을 가로질러 번지면 툰 띠가 얼룩진다.
            wn = ob.modifiers.new('wn', 'WEIGHTED_NORMAL')
            wn.mode = 'FACE_AREA'
            wn.weight = 50
        objs[p.name] = (ob, p)
        info.append((p.name, tris, list(p.slots), tuple(round(c, 4) for c in p.pivot)))
    # 부모를 먼저 제자리에 놓고(월드 위치 = pivot), 자식은 블렌더식 부모 역행렬로 붙인다.
    # (역행렬 없이 지역 위치만 주면 bake_space_transform이 손자 개체 위치를 틀리게 굽는다.)
    for name, (ob, p) in objs.items():
        ob.location = g2b(p.pivot)
    bpy.context.view_layer.update()
    for name, (ob, p) in objs.items():
        if p.parent and p.parent in objs:
            pob, pp = objs[p.parent]
            ob.parent = pob
            ob.matrix_parent_inverse = pob.matrix_world.inverted()
    bpy.context.view_layer.update()
    return [ob for (ob, p) in objs.values()], info


def export_fbx(objs, path):
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objs:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
                             axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                             bake_space_transform=BAKE, use_mesh_modifiers=True, mesh_smooth_type='OFF',
                             add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False)


ASSETS = [('Brick0', lambda: brick(0)), ('Brick1', lambda: brick(1)), ('Brick2', lambda: brick(2)),
          ('Pedestal', pedestal), ('Hammer', hammer)] + \
         [('Chunk%d' % i, (lambda i=i: chunk(i))) for i in range(4)] + \
         [('Shard%d' % i, (lambda i=i: shard(i))) for i in range(3)]


def main():
    if not ONLY or 'Palette' in ONLY:
        write_palette(os.path.join(OUT, 'BrickWallPalette.png'))
    for name, fn in ASSETS:
        if ONLY and name not in ONLY:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        parts = fn()
        objs, info = build_objects(parts)
        export_fbx(objs, os.path.join(OUT, name + '.fbx'))
        for (n, tris, slots, piv) in info:
            print('ASSET %s / %s tris=%d slots=%s pivot=%s' % (name, n, tris, ','.join(slots), piv))


main()
