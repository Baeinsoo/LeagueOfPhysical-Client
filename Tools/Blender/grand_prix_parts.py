"""Flappy 광산 그랑프리 부품 — 판정 크기에 맞춘 단위 부품을 FBX로 뽑는다(그림 전용, 콜라이더 없음).

실행:  blender -b -P Tools/Blender/grand_prix_parts.py -- <LeagueOfPhysical-Client/Assets/Art 절대경로> [부품 이름 ...]
출력:  <Art>/Models/MineGrandPrix/<부품>.fbx

좌표는 게임(유니티) 기준: x = 오른쪽, y = 위, z = 깊이(카메라는 −z 쪽). 단위 m. 모서리는 전부 둥글린다(소프트 툰, ADR-0017).
색은 아래 PALETTE 한 곳에서 정하고 팔레트 그림(grand_prix_palette.png) 한 장으로 뽑는다 — 부품마다 재질 하나로 그린다.
치수의 출처는 GrandPrixCourse.cs다(바꾸면 같이 바꾼다).
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index('--') + 1:]
ART, ONLY = ARGS[0], set(ARGS[1:])
OUT = os.path.join(ART, 'Models', 'MineGrandPrix')
TAU = math.tau

# 웹 시안(docs/mockups/flappy-mine/draw.js)의 색에서, 흙빛 굴에 맞춰 열차·구리·나무·돌을 다시 정했다.
PALETTE = dict(
    Ink='241f58', Cream='fff0cf', Hazard='ffd257', Yellow='ffbd42', Amber='e08f24', Orange='e5482f', Red='a9302a', Gold='ffd257',
    Copper='d9704a', CopperDark='b5533a', Bolt='ffd9b0', Wood='c58a52', WoodDark='946038', Shade='4a3150', RockBrown='c4977a', RockLight='e6c3a0',
    Glow='fff3b8', Aqua='5fd3ff', Pink='ff8fd0', Steel='596184', SteelLight='9aa3c8', Navy='2c3160', Tooth='eef1fb', Blue='3d8fc4',
    Skin='ffdcc0', Mouth='a8483c', Violet='4a42ab', Mauve='a8506a', MauveLight='c46a7c', ShirtRed='e8896a', ShirtBlue='7fb0d8', ShirtGreen='8fbf8a',
    WoodFar='c08a5e')
CELLS = 8                       # 팔레트 한 변의 칸 수
SEPARATE = {'Beacon', 'Far', 'Flag'}   # 연출이 색을 바꾸거나 따로 칠하는 것 — 제 재질을 쓴다


class Part:
    def __init__(self, name):
        self.name, self.bm, self.slots = name, bmesh.new(), []
        self.uv = self.bm.loops.layers.uv.new('UVMap')

    def _add(self, piece, mat, at=(0, 0, 0), rot=0.0):
        """조각(게임 좌표 bmesh)을 z축으로 rot(도) 돌려 at에 놓고 합친다."""
        slot = mat if mat in SEPARATE else 'Palette'
        if slot not in self.slots:
            self.slots.append(slot)
        uv = piece.loops.layers.uv.new('UVMap')
        k = list(PALETTE).index(mat) if slot == 'Palette' else 0
        cell = ((k % CELLS + .5) / CELLS, (k // CELLS + .5) / CELLS)
        m = Matrix.Translation(Vector(at)) @ Matrix.Rotation(math.radians(rot), 4, 'Z')
        piece.transform(m)
        for f in piece.faces:
            f.material_index = self.slots.index(slot)
            for l in f.loops:
                l[uv].uv = cell
        me = bpy.data.meshes.new('tmp')
        piece.to_mesh(me)
        piece.free()
        self.bm.from_mesh(me)
        bpy.data.meshes.remove(me)

    @staticmethod
    def _bevel(bm, width, segments=2, only_caps=False):
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if width > 0:
            edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(35)]
            bmesh.ops.bevel(bm, geom=edges, offset=width, segments=segments, profile=0.5, affect='EDGES', clamp_overlap=True)
        return bm

    def poly(self, pts, z0, z1, mat, bevel=0.06, at=(0, 0, 0), rot=0.0):
        """xy 다각형을 z0~z1로 두께를 준 판."""
        bm = bmesh.new()
        a = [bm.verts.new((p[0], p[1], z0)) for p in pts]
        b = [bm.verts.new((p[0], p[1], z1)) for p in pts]
        n = len(pts)
        for i in range(n):
            bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
        bm.faces.new(a)
        bm.faces.new(b[::-1])
        self._add(self._bevel(bm, bevel), mat, at, rot)

    def box(self, x0, y0, x1, y1, z0, z1, mat, bevel=0.06, at=(0, 0, 0), rot=0.0):
        self.poly([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], z0, z1, mat, bevel, at, rot)

    def disc(self, r, z0, z1, mat, segs=32, bevel=0.06, at=(0, 0, 0), start=0.0):
        self.poly([(r * math.cos(start + i * TAU / segs), r * math.sin(start + i * TAU / segs)) for i in range(segs)], z0, z1, mat, bevel, at)

    def ring(self, r0, r1, z0, z1, mat, a0=0.0, a1=TAU, segs=32, at=(0, 0, 0)):
        """안쪽 r0, 바깥 r1의 고리(또는 호)."""
        bm = bmesh.new()
        full = abs(a1 - a0 - TAU) < 1e-6
        n = segs if full else segs + 1
        rows = []
        for i in range(n):
            a = a0 + (a1 - a0) * i / segs
            c, s = math.cos(a), math.sin(a)
            rows.append([bm.verts.new((r * c, r * s, z)) for r, z in ((r0, z0), (r1, z0), (r1, z1), (r0, z1))])
        for i in range(segs):
            p, q = rows[i], rows[(i + 1) % n]
            for k in range(4):
                bm.faces.new((p[k], p[(k + 1) % 4], q[(k + 1) % 4], q[k]))
        if not full:
            bm.faces.new(rows[0])
            bm.faces.new(rows[-1][::-1])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        self._add(bm, mat, at)

    def pipe(self, r, y0, y1, mat, segs=20, bevel=0.0, at=(0, 0, 0), axis='y'):
        """둥근 기둥. 축은 y(위) 또는 x."""
        bm = bmesh.new()
        ring = [(r * math.cos(i * TAU / segs), r * math.sin(i * TAU / segs)) for i in range(segs)]
        put = (lambda u, v, w: (u, w, v)) if axis == 'y' else (lambda u, v, w: (w, u, v))
        a = [bm.verts.new(put(u, v, y0)) for u, v in ring]
        b = [bm.verts.new(put(u, v, y1)) for u, v in ring]
        for i in range(segs):
            bm.faces.new((a[i], a[(i + 1) % segs], b[(i + 1) % segs], b[i]))
        bm.faces.new(a)
        bm.faces.new(b[::-1])
        self._add(self._bevel(bm, bevel), mat, at)

    def ball(self, r, mat, at=(0, 0, 0), scale=(1, 1, 1), sub=2, wobble=0.0, seed=0, flat=False):
        import random
        rnd = random.Random(seed)
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
        for v in bm.verts:
            k = 1 + (rnd.random() - 0.5) * wobble
            v.co = Vector((v.co.x * scale[0] * k, v.co.y * scale[1] * k, v.co.z * scale[2] * k))
        self._add(bm, mat, at)

    def gem(self, r, mat, at):
        self.poly([(0, -r), (r * .8, 0), (0, r), (-r * .8, 0)], -r * .45, r * .45, mat, r * .22, at)

    def export(self):
        me = bpy.data.meshes.new(self.name)
        for v in self.bm.verts:      # 게임 (x, y, z) → 블렌더 (x, z, y)
            v.co = Vector((v.co.x, v.co.z, v.co.y))
        bmesh.ops.reverse_faces(self.bm, faces=self.bm.faces)
        self.bm.to_mesh(me)
        self.bm.free()
        for s in self.slots:
            me.materials.append(bpy.data.materials.get(s) or bpy.data.materials.new(s))
        me.shade_smooth()
        me.set_sharp_from_angle(angle=math.radians(50))
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        bpy.context.view_layer.objects.active = ob
        for o in bpy.context.scene.objects:
            o.select_set(o == ob)
        os.makedirs(OUT, exist_ok=True)
        bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, self.name + '.fbx'), use_selection=True, object_types={'MESH'},
                                 axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
                                 use_mesh_modifiers=False, mesh_smooth_type='OFF', add_leaf_bones=False, bake_anim=False,
                                 path_mode='STRIP', embed_textures=False)
        me.calc_loop_triangles()
        d = ob.dimensions
        print(f'PART {self.name:14s} tris={len(me.loop_triangles):5d} size=({d.x:.2f},{d.z:.2f},{d.y:.2f}) slots={",".join(self.slots)}')


def stripes(p, x0, x1, y0, y1, zf, step=0.55, slant=0.24, mat='Ink'):
    """앞면(zf)의 경고 줄무늬."""
    x = x0 + 0.12
    while x + 0.24 + slant <= x1 - 0.04:
        p.poly([(x, y0), (x + .26, y0), (x + .26 + slant, y1), (x + slant, y1)], zf - .03, zf + .05, mat, 0)
        x += step


# ── 부품 ──
def pipe_lip():
    """파이프 끝 테. 틈 쪽 끝이 원점: x ±1.1, y −0.7~0. 위 파이프는 y를 뒤집어 쓴다."""
    p = Part('PipeLip')
    p.pipe(1.1, -0.7, 0, 'Hazard', 24, 0.09)
    for i in range(12):                      # 둘레의 경고 줄무늬
        a = i * TAU / 12
        for k, (u, v) in enumerate(((0, .22),)):
            pts = []
            for y, s in ((-.6, 0), (-.1, .16)):
                pts.append((y, a + s))
            bm = bmesh.new()
            vs = []
            for (y, b0) in pts:
                for w in (0, .24):
                    for r in (1.0, 1.112):
                        vs.append(bm.verts.new((r * math.cos(b0 + w), y, r * math.sin(b0 + w))))
            bmesh.ops.convex_hull(bm, input=vs)
            p._add(bm, 'Ink')
    p.pipe(0.62, -0.05, 0.004, 'Ink', 20)
    return p


def pipe_body():
    """구리 파이프 1 m. 아래 끝이 원점 — y로 늘려 쓴다."""
    p = Part('PipeBody')
    p.pipe(0.8, 0, 1, 'Copper', 24)
    return p


def pipe_rib():
    p = Part('PipeRib')
    p.pipe(0.92, -0.2, 0.2, 'CopperDark', 24, 0.06)
    for i in range(10):
        a = i * TAU / 10
        p.ball(.08, 'Bolt', (.92 * math.cos(a), 0, .92 * math.sin(a)), sub=1)
    return p


def pad():
    """꺼지는 발판. 윗면 가운데가 원점: x ±4.2, y −16~0."""
    p = Part('Pad')
    p.box(-4.2, -.7, 4.2, 0, -1.0, 1.0, 'Hazard', .1)
    stripes(p, -4.1, 4.1, -.62, -.08, -1.0, 1.0, .3)
    p.box(-4.05, -1.05, 4.05, -.62, -.9, .9, 'Wood', .05)
    for i in range(5):
        x = -3.7 + i * 1.85
        p.box(x - .22, -16, x + .22, -.9, -.75, .1, 'WoodDark' if i % 2 else 'Wood', .05)
    for y in (-3.2, -6.4, -9.6, -12.8):
        p.box(-4.0, y - .2, 4.0, y + .2, -.95, -.55, 'Wood', .05)
    for y in (-3.2, -9.6):
        for s in (-1, 1):
            p.poly([(s * 3.6, y - .2), (s * 3.2, y - .2), (s * .1, y - 2.8), (s * .5, y - 2.8)], -.8, -.6, 'WoodDark', .03)
    p.box(-4.0, -16, 4.0, -1, .1, .2, 'Shade', 0)
    return p


def boulder():
    """낙석. 반지름 1 — 크기로 늘려 쓴다."""
    p = Part('Boulder')
    p.ball(.985, 'RockBrown', sub=3, wobble=.05, seed=4)
    for i, (a, e, r) in enumerate(((.3, .35, .2), (-.45, .2, .15), (.42, -.35, .14), (-.1, -.55, .17), (-.5, -.4, .1), (.05, .72, .12))):
        z = -math.sqrt(max(0, 1 - a * a - e * e))
        p.ball(r, 'Gold', (a * .97, e * .97, z * .97), sub=1)
        p.ball(r, 'Gold', (a * .97, e * .97, -z * .97), sub=1)
    for a, e, r in ((-.3, .55, .3), (.55, .0, .26), (-.15, -.1, .34)):
        z = -math.sqrt(max(0, 1 - a * a - e * e))
        p.ball(r, 'RockLight', (a * .8, e * .8, z * .8), sub=2, wobble=.1, seed=int(r * 100))
    return p


def wheels(p, xs, r=.4, y=.38):
    for x in xs:
        for z in (-.72, .72):
            p.disc(r, z - .12, z + .12, 'Ink', 20, .04, (x, y, 0))
            p.disc(r * .45, z - .16, z + .16, 'Cream', 12, .02, (x, y, 0))


def loco():
    """기관차. 레일 위 가운데가 원점: x ±2.1, y 0~2.9. 앞 = +x."""
    p = Part('Loco')
    p.box(-2.1, .5, 2.1, 1.15, -.85, .85, 'Orange', .14)
    p.box(-2.05, .85, 2.05, 1.12, -.9, -.8, 'Cream', .02)
    p.pipe(.72, -.4, 1.95, 'Orange', 24, .1, (0, 1.4, 0), 'x')
    p.pipe(.76, .5, .75, 'Gold', 24, .02, (0, 1.4, 0), 'x')
    p.pipe(.76, 1.35, 1.55, 'Gold', 24, .02, (0, 1.4, 0), 'x')
    p.box(-2.1, 1.0, -.4, 2.62, -.85, .85, 'Red', .12)
    p.box(-2.1, 2.56, -.25, 2.9, -.95, .95, 'Ink', .12)
    p.box(-1.75, 1.75, -.75, 2.4, -.9, -.8, 'Glow', .06)
    p.pipe(.26, 2.0, 2.78, 'Ink', 16, .04, (1.15, 0, 0))
    p.pipe(.38, 2.62, 2.9, 'Red', 16, .06, (1.15, 0, 0))
    p.pipe(.3, 1.9, 2.1, 'Glow', 16, .05, (0, 1.45, 0), 'x')
    p.poly([(1.5, .8), (2.1, .3), (2.1, .12), (1.2, .12)], -.8, .8, 'Cream', .05)
    wheels(p, (-1.4, 0, 1.4), .42, .42)
    p.box(-1.4, .36, 1.4, .5, -.92, -.84, 'Bolt', .02)
    return p


def ore_car(name='OreCar', body='Orange'):
    """화차. x ±1.5, y 0~2.3."""
    p = Part(name)
    p.poly([(-1.25, .5), (1.25, .5), (1.5, 1.75), (-1.5, 1.75)], -.85, .85, body, .1)
    p.box(-1.5, 1.6, 1.5, 1.88, -.95, .95, 'Cream', .08)
    for i, (x, r) in enumerate(((-1.0, .44), (-.35, .52), (.35, .5), (1.0, .42))):
        p.ball(r, 'RockLight' if i % 2 else 'RockBrown', (x, 2.3 - r - .02, 0), sub=2, wobble=.18, seed=i)
    for x, m in ((-.7, 'Gold'), (.05, 'Aqua'), (.72, 'Pink')):
        p.gem(.24, m, (x, 2.0, -.55))
    p.box(-1.85, .62, -1.4, .82, -.1, .1, 'Ink', .03)
    wheels(p, (-.85, .85))
    return p


def big_wheel():
    """굴착기 큰 바퀴 몸통. 반지름 6.5."""
    p = Part('BigWheel')
    p.ring(5.95, 6.5, -.7, .7, 'Yellow', segs=56)
    for i in range(0, 28, 2):
        p.ring(6.0, 6.53, -.74, -.6, 'Ink', i * TAU / 28, (i + 1) * TAU / 28, 3)
    p.ring(5.2, 6.0, -.55, .55, 'Steel', segs=56)
    p.disc(5.25, .3, .5, 'Navy', 48, 0)
    for i in range(7):
        a = i * 360 / 7
        p.poly([(1.4, -.75), (5.4, -.4), (5.4, .4), (1.4, .75)], -.4, .25, 'SteelLight', .1, (0, 0, 0), a)
        p.disc(.22, -.7, -.5, 'Bolt', 12, .04, (5.6 * math.cos(math.radians(a)), 5.6 * math.sin(math.radians(a)), 0))
    p.disc(2.0, -.75, .3, 'Orange', 36, .16)
    p.disc(1.1, -.95, -.6, 'Cream', 28, .12)
    p.disc(.42, -1.05, -.85, 'Ink', 16, .06)
    return p


def teeth_row(p, xs, y, dy, z, r):
    for x in xs:
        p.poly([(x - r, y), (x + r, y), (x + r * .25, y + dy)], z - .3, z + .3, 'Tooth', .03)


def bucket():
    """큰 바퀴의 삽. 판정 원(반지름 1.4)이 원점 — 바퀴 바깥이 +x, 도는 쪽이 +y."""
    p = Part('Bucket')
    p.poly([(-1.75, -.92), (.55, -1.2), (1.36, .3), (1.2, .72), (-1.7, .95)], -.8, .8, 'Yellow', .14)
    p.poly([(-1.1, .2), (.95, .1), (1.1, .66), (-1.1, .8)], -.86, -.7, 'RockBrown', .04)
    p.box(-1.2, -.75, .5, -.55, -.88, -.74, 'Amber', .03)
    p.box(-1.2, -.35, .75, -.17, -.88, -.74, 'Amber', .03)
    teeth_row(p, (-.55, .1, .75), .72, .62, 0, .3)
    return p


def jaw_wheel():
    """맞은편 작은 바퀴. 판정: 몸통 1.5 · 이빨 6개(팔 1.9, 반지름 0.7)."""
    p = Part('JawWheel')
    p.ring(1.12, 1.55, -.5, .5, 'Orange', segs=32)
    p.disc(1.16, -.05, .4, 'Navy', 28, 0)
    for i in range(5):
        p.poly([(.2, -.16), (1.15, -.11), (1.15, .11), (.2, .16)], -.38, 0, 'SteelLight', .04, (0, 0, 0), i * 72)
    p.disc(.44, -.62, .2, 'Cream', 20, .08)
    for i in range(6):
        a = i * 60
        c, s = math.cos(math.radians(a)), math.sin(math.radians(a))
        p.poly([(-.62, -.46), (.28, -.58), (.68, .1), (.6, .36), (-.62, .48)], -.45, .45, 'Orange', .07, (1.9 * c, 1.9 * s, 0), a)
        for x in (-.18, .18, .5):
            r = math.radians(a)
            q = [(x - .15, .36), (x + .15, .34), (x + .04, .68)]
            p.poly(q, -.2, .2, 'Tooth', .02, (1.9 * c, 1.9 * s, 0), a)
    return p


def jaw_post():
    """작은 바퀴를 받치는 유압 기둥. 바퀴 가운데가 원점, 아래로 14 m(위 바퀴는 뒤집어 쓴다). 폭 ±1.2."""
    p = Part('JawPost')
    p.box(-1.2, -14, 1.2, 0, 0, .9, 'Steel', .1)
    p.box(-.8, -14, -.35, -.3, -.08, .1, 'SteelLight', .03)
    for i in range(6):
        y = -2.6 - i * 1.7
        p.poly([(-.35, y), (.3, y + .62), (.95, y), (.95, y - .5), (.3, y + .12), (-.35, y - .5)], -.1, .1, 'Hazard', .02)
    return p


def crew(p, x, y, r, z, mood):
    p.ball(r, 'Skin', (x, y, z), sub=2)
    p.ball(r * 1.08, 'Yellow', (x, y + r * .34, z), (1, .82, 1), sub=2)
    p.disc(r * 1.3, -.05, .05, 'Amber', 16, 0, (x, y + r * .28, z)) if False else p.box(x - r * 1.25, y + r * .2, x + r * 1.25, y + r * .38, z - r * 1.15, z + r * .6, 'Amber', .02)
    for k in (-1, 1):
        p.ball(r * .13, 'Ink', (x + k * r * .36, y - r * .08, z - r * .92), sub=1)
    p.ball(r * (.24 if mood else .12), 'Mouth', (x, y - r * .5, z - r * .84), (1, 1, .5), sub=1)


def lift_down():
    """내려가는 승강기 칸. 칸 가운데가 원점: x ±1.9, y −1.15~1.15."""
    p = Part('LiftDown')
    p.box(-1.9, .74, 1.9, 1.15, -.9, .9, 'Hazard', .07)
    stripes(p, -1.85, 1.85, .8, 1.1, -.9, .8, .2)
    p.box(-1.9, -1.15, 1.9, -.74, -.9, .9, 'Hazard', .07)
    stripes(p, -1.85, 1.85, -1.1, -.8, -.9, .8, .2)
    p.box(-1.85, -.85, 1.85, .85, .3, .5, 'Navy', 0)
    for x in (-1.78, 1.78):
        p.box(x - .12, -.85, x + .12, .85, -.85, .85, 'Blue', .04)
    for x in (-1.1, 0, 1.1):
        crew(p, x, -.08, .42, -.3, True)
    return p


def lift_up():
    """올라가는 광석 칸. x ±2.6, y −1.15~1.15."""
    p = Part('LiftUp')
    p.poly([(-2.3, -1.15), (2.3, -1.15), (2.6, .55), (-2.6, .55)], -.9, .9, 'Orange', .1)
    p.box(-2.6, .4, 2.6, .66, -1.0, 1.0, 'Cream', .07)
    for i in range(6):
        x = -2.0 + i * .8
        r = .4 + .06 * (i % 2)
        p.ball(r, 'RockLight' if i % 2 else 'RockBrown', (x, 1.13 - r, 0), sub=2, wobble=.18, seed=i + 7)
    for x, m in ((-1.6, 'Gold'), (0, 'Aqua'), (1.55, 'Pink')):
        p.gem(.27, m, (x, .84, -.5))
    for x in (-1.5, 0, 1.5):
        p.box(x - .12, -1.05, x + .12, .4, -.98, -.85, 'Red', .03)
    return p


def lift_rope():
    p = Part('Rope')
    for x in (-.3, .3):
        p.pipe(.06, 0, 1, 'Ink', 6, 0, (x, 0, 0))
    return p


def sheave():
    """도르래·권양탑 바퀴. 반지름 1."""
    p = Part('Sheave')
    p.ring(.82, 1, -.12, .12, 'Steel', segs=32)
    for i in range(6):
        p.box(0, -.05, .85, .05, -.06, .06, 'SteelLight', .02, (0, 0, 0), i * 60)
    p.disc(.22, -.16, .16, 'Orange', 16, .04)
    return p


def tub():
    """비탈 광차. 둥근 끝(원 1.35)의 가운데가 원점, 받침이 아래로 14 m까지."""
    p = Part('Tub')
    r = 1.35
    p.ball(r * .985, 'RockBrown', (0, 0, 0), (1, 1, .72), sub=3, wobble=.03, seed=2)
    for x, y, m in ((-.5, .85, 'Gold'), (.55, .7, 'Aqua'), (.05, .45, 'Pink')):
        p.gem(.3, m, (x, y, -.75))
    p.poly([(-1.05, -1.7), (1.05, -1.7), (1.35, .1), (-1.35, .1)], -1.0, 1.0, 'Orange', .1)
    p.box(-1.35, -.1, 1.35, .26, -1.08, 1.08, 'Cream', .08)
    for x in (-.85, .85):
        p.disc(.09, -1.12, -1.0, 'Bolt', 10, .02, (x, -.7, 0))
    p.box(-1.0, -14, 1.0, -1.6, -.45, .45, 'Wood', .06)
    for i in range(5):
        y = -2.4 - i * 2.4
        p.box(-1.2, y - .16, 1.2, y + .16, -.6, -.4, 'WoodDark', .04)
    return p


def tub_hanging():
    """매달린 광석 바구니. 둥근 밑(원 1.35)의 가운데가 원점, 틀이 위로 14 m까지."""
    p = Part('TubHanging')
    n = 14
    pts = [(1.35 * math.cos(math.pi + i * math.pi / n), 1.35 * math.sin(math.pi + i * math.pi / n)) for i in range(n + 1)]
    p.poly(pts + [(1.35, .75), (-1.35, .75)], -.95, .95, 'Yellow', .12)
    p.box(-1.35, .6, 1.35, .98, -1.05, 1.05, 'Cream', .08)
    for x in (-.7, 0, .7):
        p.box(x - .07, -.75, x + .07, .5, -1.02, -.9, 'Amber', .02)
    p.poly([(-1.1, .9), (1.1, .9), (.75, 14), (-.75, 14)], -.35, .35, 'Steel', .06)
    for i in range(7):
        y = 1.9 + i * 1.7
        p.poly([(-.45, y + .4), (0, y - .3), (.45, y + .4), (.45, y + .75), (0, y + .05), (-.45, y + .75)], -.42, -.3, 'Navy', .02)
    return p


def tie():
    p = Part('Tie')
    p.box(-.18, -.2, .18, 0, -1.1, 1.1, 'Wood', .04)
    return p


def trestle():
    """레일 받침 다리. 위 끝이 원점, 아래로 9 m."""
    p = Part('Trestle')
    for s in (-1, 1):
        p.poly([(s * .15 - .13, 0), (s * .15 + .13, 0), (s * .9 + .13, -9), (s * .9 - .13, -9)], .5, .8, 'WoodFar', .03)
    for y in (-2.5, -5.5):
        p.box(-.75, y - .12, .75, y + .12, .45, .6, 'WoodFar', .03)
    return p


def fan(name, shirt):
    """관중 한 명(안전모 쓴 치비). 발밑이 원점, 키 1.35. 두 팔을 들었다."""
    p = Part(name)
    p.ball(.3, shirt, (0, .34, 0), (1, 1.2, .8), sub=2)
    for s in (-1, 1):
        p.poly([(s * .2, .42), (s * .3, .32), (s * .56, .98), (s * .44, 1.04)], -.08, .08, shirt, .03)
        p.ball(.09, 'Skin', (s * .51, 1.05, 0), sub=1)
    crew(p, 0, .88, .33, 0, True)
    return p


def stand():
    """관중석 한 칸 3 m. 앉는 판 윗면이 원점."""
    p = Part('Stand')
    p.box(-1.5, -.45, 1.5, 0, -.6, .6, 'WoodFar', .06)
    for x in (-1.2, 1.2):
        p.box(x - .12, -4, x + .12, -.4, 0, .25, 'WoodFar', .03)
    return p


def headframe():
    """권양탑. 바닥 가운데가 원점, 높이 약 9(도르래는 따로 돈다: y 10.4)."""
    p = Part('Headframe')
    for a, b in ((-3.6, -1), (3.6, 1)):
        p.poly([(a - .24, 0), (a + .24, 0), (b + .2, 9), (b - .2, 9)], -.3, .3, 'Mauve', .06)
    for i in range(4):
        w = 3.6 - i * .66
        y = .3 + i * 2.2
        p.poly([(-w, y), (-w + .3, y), (w - .6, y + 2.1), (w - .9, y + 2.1)], -.12, .12, 'MauveLight', .03)
        p.poly([(w, y), (w - .3, y), (-w + .6, y + 2.1), (-w + .9, y + 2.1)], .14, .3, 'MauveLight', .03)
    p.box(-2.4, 8.7, 2.4, 9.3, -.6, .6, 'Mauve', .1)
    for x in (-.55, .55):
        p.box(x - .14, 9.2, x + .14, 10.5, .3, .6, 'Mauve', .04)
    return p


def arch():
    """결승문. 바닥 가운데가 원점: 기둥 x ±2, 간판 y 9~11.5."""
    p = Part('Arch')
    for s in (-1, 1):
        for i in range(9):
            p.box(s * 2 - .42, i * 1.25, s * 2 + .42, i * 1.25 + 1.25, .4, 1.2, 'Violet' if i % 2 else 'Cream', .04)
        p.ball(.55, 'Gold', (s * 2, 11.7, .8))
    p.box(-3.6, 9, 3.6, 11.5, .2, 1.0, 'Orange', .25)
    p.box(-3.3, 9.3, 3.3, 11.2, .12, .3, 'Cream', .15)
    for r in range(3):                      # 바둑판 깃발
        for c in range(10):
            if (r + c) % 2:
                p.box(-3.1 + c * .62, 9.4 + r * .57, -3.1 + (c + 1) * .62, 9.4 + (r + 1) * .57, .06, .2, 'Ink', 0)
    return p


def booth():
    """중계석. 바닥 가운데가 원점: x ±4.4, y −0.5~3.2. 간판(그림 판)은 유니티에서 붙인다."""
    p = Part('Booth')
    p.box(-4.4, -.5, 4.4, .25, -.8, .9, 'Violet', .15)
    p.box(-4.4, 2.3, 4.4, 3.2, -.8, .9, 'Violet', .15)
    for x in (-4.2, 4.2):
        p.box(x - .2, .1, x + .2, 2.5, -.75, .85, 'Violet', .06)
    p.box(-4.1, .2, 4.1, 2.4, .6, .8, 'SteelLight', 0)
    for x, c in ((-1.5, 'ShirtRed'), (1.5, 'ShirtBlue')):
        p.ball(.5, c, (x, .42, 0), (1.1, .9, .8), sub=2)
        crew(p, x, 1.28, .46, -.05, True)
        p.pipe(.05, .1, .8, 'Ink', 8, 0, (x + .75, 0, -.4))
        p.ball(.13, 'Ink', (x + .72, .85, -.42), sub=1)
    return p


def flag():
    """만국기 한 장. 위 가운데가 원점."""
    p = Part('Flag')
    p.poly([(-.42, 0), (.42, 0), (0, -.85)], -.03, .03, 'Flag', .01)
    return p


def beacon():
    p = Part('Beacon')
    p.disc(.32, -.08, .1, 'Ink', 16, .03)
    p.ball(.22, 'Beacon', (0, 0, -.1), sub=2)
    return p


def chute_rim():
    """낙석 구멍 테 한쪽. 천장선이 원점."""
    p = Part('ChuteRim')
    p.box(-.28, -.4, .28, 1.0, -1.2, .4, 'Hazard', .08)
    p.box(-.3, .05, .3, .35, -1.24, -1.1, 'Ink', .02)
    return p


def mountain_wheel():
    """먼 배경의 큰 톱니바퀴 그림자. 반지름 1."""
    p = Part('FarWheel')
    n = 24
    pts = []
    for q in range(n):
        a = q * TAU / n
        e = 1 if q % 4 < 2 else .86
        pts.append((e * math.cos(a), e * math.sin(a)))
    p.poly(pts, 0, .05, 'Far', 0)
    return p


PARTS = [pipe_lip, pipe_body, pipe_rib, pad, boulder, loco, ore_car, big_wheel, bucket, jaw_wheel, jaw_post, lift_down, lift_up, lift_rope,
         sheave, tub, tub_hanging, tie, trestle, lambda: fan('FanRed', 'ShirtRed'), lambda: fan('FanBlue', 'ShirtBlue'),
         lambda: fan('FanGreen', 'ShirtGreen'), stand, headframe, arch, booth, flag, beacon, chute_rim, mountain_wheel]

def bake_palette():
    n = CELLS * 4
    img = bpy.data.images.new('grand_prix_palette', n, n, alpha=False)
    px = [1.0] * (n * n * 4)
    for k, c in enumerate(PALETTE.values()):
        rgb = [int(c[i:i + 2], 16) / 255 for i in (0, 2, 4)]
        for y in range(4):
            for x in range(4):
                o = ((k // CELLS * 4 + y) * n + k % CELLS * 4 + x) * 4
                px[o:o + 3] = rgb
    img.pixels.foreach_set(px)
    folder = os.path.join(ART, 'Textures', 'MineGrandPrix')
    os.makedirs(folder, exist_ok=True)
    img.filepath_raw = os.path.join(folder, 'grand_prix_palette.png')
    img.file_format = 'PNG'
    img.save()


bake_palette()
for make in PARTS:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    part = make()
    if ONLY and part.name not in ONLY:
        part.bm.free()
        continue
    part.export()
print('grand_prix_parts: DONE')
