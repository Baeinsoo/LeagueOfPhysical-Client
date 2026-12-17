"""플래피 둥근 새 탈것 — 부위별 메시 + 뼈대를 FBX 하나로 뽑는다(spec 2026-12-17 flappy-round-mount).

실행:  blender -b -P Tools/Blender/round_mount.py -- <출력.fbx> 0.82 0.5 1.0 front 1.15 [blend]
       게임에 들어간 모델(Assets/Art/Mounts/WingBird/WingBird.fbx)은 위 인자 그대로다.
인자:  몸 단면 너비/높이 · 눈의 옆 위치 · 눈 크기 배율 · 눈 모양(front/anime/bead) · 얼굴 크기 배율.
       맨 끝에 blend를 주면 같은 이름의 .blend도 남긴다(Assets 안에 쓰면 유니티가 읽으니 주지 말 것).
좌표:  게임 좌표(+x 앞, +y 위, z 옆, m)로 짜고 마지막에 블렌더 좌표로 돌린다. 원점 = 반지름 0.5 원의 중심 —
       게임은 이걸 0.94배 해 판정 원(0.45)을 덮게 둔다(FlappyRoundMountPose).
부위 윤곽은 round_mount_parts.py에 있다.
"""
import bpy, bmesh, sys, os, math
from mathutils import Vector, Matrix
D = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, D)
import round_mount_parts as S
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = args[0] if args else D + '/RoundMount.fbx'
DEP = float(args[1]) if len(args) > 1 else 0.82
EYE_SIDE = float(args[2]) if len(args) > 2 else 0.5
EK = float(args[3]) if len(args) > 3 else 1.0
STYLE = args[4] if len(args) > 4 else 'anime'   # bead = 흰자·눈썹 없는 까만 구슬 눈       # 눈 크기 배율(흰자 중심 기준)      # 몸 단면 너비 / 높이

bpy.ops.wm.read_factory_settings(use_empty=True)
G = lambda p: Vector((*S.g(*p), 0.0))

# ---------- 몸: 옆 윤곽을 세로로 잘라 타원 단면을 잇는다 ----------
body2 = [S.g(*p) for p in S.BODY]
def span(x):
    ys = []
    n = len(body2)
    for i in range(n):
        (x1, y1), (x2, y2) = body2[i], body2[(i + 1) % n]
        if (x1 - x) * (x2 - x) <= 0 and x1 != x2:
            ys.append(y1 + (y2 - y1) * (x - x1) / (x2 - x1))
    return (min(ys), max(ys)) if len(ys) >= 2 else None
xmin = min(p[0] for p in body2); xmax = max(p[0] for p in body2)
def zs(x, y):
    s = span(x) if xmin < x < xmax else None
    if not s: return 0.0
    c, h = (s[0] + s[1]) / 2, (s[1] - s[0]) / 2
    u = (y - c) / h if h > 1e-6 else 2
    return DEP * h * math.sqrt(max(0.0, 1 - u * u))
def normal_near(x, y):
    e = 0.004
    dzx = (zs(x + e, y) - zs(x - e, y)) / (2 * e); dzy = (zs(x, y + e) - zs(x, y - e)) / (2 * e)
    return Vector((-dzx, -dzy, 1.0)).normalized()   # 먼 쪽(+z) 바깥 방향. 가까운 쪽은 z 부호만 뒤집는다

bib = [S.g(*p) for p in S.BIB]
def bib_y(x):
    if x <= bib[0][0]: return bib[0][1]
    for (x1, y1), (x2, y2) in zip(bib, bib[1:]):
        if x1 <= x <= x2: return y1 + (y2 - y1) * (x - x1) / (x2 - x1)
    return bib[-1][1]
bm = bmesh.new()
N, M = 64, 48
end_l = min(body2, key=lambda p: p[0]); end_r = max(body2, key=lambda p: p[0])
rings = []
for i in range(1, N):
    x = (xmin + xmax) / 2 - (xmax - xmin) / 2 * math.cos(math.pi * i / N)
    s = span(x); c, h = (s[0] + s[1]) / 2, (s[1] - s[0]) / 2
    by = bib_y(x)
    u = max(-0.97, min(0.97, (by - c) / h)); t0 = math.asin(u)
    # 고리 앞 절반(인덱스 0..M/2)은 등(경계 t0 → 위 → π-t0), 뒤 절반은 배. 경계가 늘 같은 인덱스라 계단이 안 생긴다
    H2 = M // 2
    th = [t0 + (math.pi - 2 * t0) * k / H2 for k in range(H2)] + [math.pi - t0 + (math.pi + 2 * t0) * k / H2 for k in range(H2)]
    rings.append([bm.verts.new((x, c + h * math.sin(t), DEP * h * math.cos(t))) for t in th])
vl = bm.verts.new((end_l[0], end_l[1], 0)); vr = bm.verts.new((end_r[0], end_r[1], 0))
for a, b in zip(rings, rings[1:]):
    for k in range(M):
        bm.faces.new((a[k], a[(k + 1) % M], b[(k + 1) % M], b[k]))
for k in range(M):
    bm.faces.new((vl, rings[0][(k + 1) % M], rings[0][k]))
    bm.faces.new((vr, rings[-1][k], rings[-1][(k + 1) % M]))
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
me = bpy.data.meshes.new('Body'); bm.to_mesh(me); bm.free()
body = bpy.data.objects.new('Body', me); bpy.context.collection.objects.link(body)
for p in me.polygons: p.use_smooth = True

# 배(밝은 부분): 옆에서 본 경계 곡선 아래

# ---------- 평평한 윤곽을 통통하게 두께를 준다 ----------
def puffy(name, pts, half, zfun=None, taper=None, bevel=0.6):
    cu = bpy.data.curves.new(name, 'CURVE'); cu.dimensions = '2D'; cu.fill_mode = 'BOTH'
    cu.extrude = half * (1 - bevel); cu.bevel_depth = half * bevel; cu.bevel_resolution = 3
    sp = cu.splines.new('POLY'); sp.points.add(len(pts) - 1)
    for p, q in zip(sp.points, pts): p.co = (q[0], q[1], 0, 1)
    sp.use_cyclic_u = True
    ob = bpy.data.objects.new(name, cu); bpy.context.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob; ob.select_set(True)
    bpy.ops.object.convert(target='MESH'); ob.select_set(False)
    for v in ob.data.vertices:
        if taper: v.co.z *= taper(v.co.x, v.co.y)
        if zfun: v.co.z += zfun(v.co.x, v.co.y)
    for p in ob.data.polygons: p.use_smooth = True
    return ob

def tri(pts): return [S.g(*p) for p in pts]

objs = {}
objs['Tail'] = puffy('Plume', tri(S.TAIL), 0.022, taper=lambda x, y: 0.5 + 0.5 * max(0, min(1, (x - S.g(80, 0)[0]) / 0.2)))
objs['Tuft'] = puffy('Tuft', tri(S.TUFT), 0.02)
bx0 = S.g(402, 0)[0]
bt = lambda x, y: max(0.25, 1 - (x - bx0) / 0.1)
objs['Beak'] = puffy('Beak', tri(S.BEAK_UP), 0.03, taper=bt, bevel=0.8)
objs['BeakLower'] = puffy('BeakLower', tri(S.BEAK_LO), 0.024, taper=bt, bevel=0.8)
for side, sgn in (('L', -1), ('R', 1)):
    objs['Leg' + side] = puffy('Foot' + side, tri(S.FOOT), 0.016, zfun=lambda x, y, s=sgn: s * 0.11)
    objs['Wing' + side] = puffy('Wing' + side, tri(S.WING), 0.02, zfun=lambda x, y, s=sgn: s * (zs(x, y) + 0.018))

# ---------- 얼굴: 몸 표면에 붙인 납작한 원판 ----------
def decal(name, cpx, rx, ry, lift, depth, side, rot=0):
    x, y = S.g(*cpx); z = zs(x, y)
    n = normal_near(x, y); n = (n + Vector((0, 0, EYE_SIDE))).normalized(); n = Vector((n.x, n.y, n.z * side))
    p = Vector((x, y, side * z))
    up = Vector((0, 1, 0)); up = (up - n * up.dot(n)).normalized(); rt = up.cross(n)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=16, radius=1)
    ob = bpy.context.active_object; ob.name = name
    R = Matrix((rt, up, n)).transposed().to_4x4() @ Matrix.Rotation(math.radians(rot), 4, 'Z')
    ob.matrix_world = Matrix.Translation(p + n * lift) @ R @ Matrix.Diagonal((rx / S.PPM, ry / S.PPM, depth / 2, 1))
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for q in ob.data.polygons: q.use_smooth = True
    ob.select_set(False)
    return ob
face = {'L': [], 'R': []}
for side, sgn in (('L', -1), ('R', 1)):
    c0 = S.EYE_LAYERS[0][1]
    layers = S.EYE_LAYERS
    if STYLE == 'bead':
        layers = [('Pupil', c0, 17 * S.ES, 21 * S.ES, 'Pupil', 0.0, 0.026),
                  ('Shine', (c0[0] + 5 * S.ES, c0[1] - 8 * S.ES), 5.5 * S.ES, 6.5 * S.ES, 'Eye', 0.013, 0.008),
                  ('Shine2', (c0[0] - 5 * S.ES, c0[1] + 8 * S.ES), 2.5 * S.ES, 2.5 * S.ES, 'Eye', 0.011, 0.006)]
    for nm, c, rx, ry, mat, lift, dep in layers:
        cc = (c0[0] + (c[0] - c0[0]) * EK, c0[1] + (c[1] - c0[1]) * EK)
        face[side].append(decal(nm + side, cc, rx * EK, ry * EK, lift, dep, sgn))
    nm, c, rx, ry = S.CHEEK
    objs['Cheek' + side] = decal('Cheek' + side, c, rx, ry, 0.002, 0.008, sgn)
    bc = S.g(*(sum(p[0] for p in S.BROW) / len(S.BROW), sum(p[1] for p in S.BROW) / len(S.BROW)))
    if STYLE != 'bead': objs['Brow' + side] = decal('Brow' + side, (c0[0] - 5 * S.ES * EK, c0[1] - 35 * S.ES * EK), 14 * S.ES * EK, 3.2 * S.ES, 0.004, 0.008, sgn, rot=-14 * sgn * -1)

# ---------- 정면 얼굴(h3): 게임 카메라 쪽(+z) 몸 표면에 화면 그대로 투영해 붙인다 ----------
FRONT = None
if STYLE == 'front':
    from mathutils.bvhtree import BVHTree
    for ob in face['L'] + face['R'] + [objs.pop(k) for k in ('CheekL', 'CheekR', 'BrowL', 'BrowR', 'Beak', 'BeakLower') if k in objs]:
        bpy.data.objects.remove(ob, do_unlink=True)
    face = {'L': [], 'R': []}
    bvh = BVHTree.FromPolygons([v.co for v in body.data.vertices], [list(q.vertices) for q in body.data.polygons])
    FCX, FCY, FS, BL = 343.0, 262.0, float(args[5]) if len(args) > 5 else 1.15, 0.55
    def fpx(u, v): return (FCX + FS * u, FCY + FS * v)
    def hit(px, py):
        x, y = S.g(px, py)
        loc, nrm, _, _ = bvh.ray_cast(Vector((x, y, 5.0)), Vector((0, 0, -1)))
        if loc is None: return Vector((x, y, 0)), Vector((0, 0, 1))
        return loc, (nrm + Vector((0, 0, BL))).normalized()
    def proj_decal(name, uv_pts, lift, thick=0.004):
        bm = bmesh.new()
        vs = [bm.verts.new((*S.g(*fpx(u, v)), 0)) for u, v in uv_pts]
        f = bm.faces.new(vs); bmesh.ops.triangulate(bm, faces=[f])
        for _ in range(2): bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=1, use_grid_fill=True)
        for v in bm.verts:
            loc, n = hit(S.CX + v.co.x * S.PPM, S.CY - v.co.y * S.PPM)
            v.co = loc + n * lift
        bm.normal_update()
        for fc in bm.faces:
            if fc.normal.z < 0: fc.normal_flip()
        me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
        ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
        md = ob.modifiers.new('sol', 'SOLIDIFY'); md.thickness = thick; md.offset = -1
        bpy.context.view_layer.objects.active = ob; ob.select_set(True); bpy.ops.object.modifier_apply(modifier='sol'); ob.select_set(False)
        for q in ob.data.polygons: q.use_smooth = True
        return ob
    def lid(u, sgn):   # 눈꺼풀 선(바깥쪽이 높다) — 이 선 위는 잘라 낸다
        au = abs(u); best = None
        for i in range(41):
            t = i / 40; x = (1-t)**2*4 + 2*(1-t)*t*27 + t*t*50; y = (1-t)**2*-10 + 2*(1-t)*t*-11 + t*t*-23
            if best is None or abs(x - au) < abs(best[0] - au): best = (x, y)
        return best[1] if au <= 50 else -23
    def ell(cx, cy, rx, ry, sgn=None, n=40):
        pts = []
        for i in range(n):
            a = 2 * math.pi * i / n; u, v = cx + rx * math.cos(a), cy + ry * math.sin(a)
            if sgn: v = max(v, lid(u, sgn))
            pts.append((u, v))
        out = []
        for q in pts:
            if not out or math.dist(q, out[-1]) > 0.3: out.append(q)
        return out
    EYES = {'R': (1, (27, 0), (24, 1), [(29, -7, 4.6, 5), (19, 8, 2, 2)]), 'L': (-1, (-27, 0), (-22, 1), [(-17, -7, 4.6, 5), (-27, 8, 2, 2)])}
    FRONT = {}
    for side, (sgn, ec, pc, shines) in EYES.items():
        face[side].append(proj_decal('EyeWhite' + side, ell(*ec, 20, 22, sgn), 0.004, 0.006))
        face[side].append(proj_decal('Pupil' + side, ell(*pc, 14.2, 15.84, sgn), 0.008, 0.004))
        for k, (cx, cy, rx, ry) in enumerate(shines):
            if cy - ry >= lid(cx, sgn) - 1:
                face[side].append(proj_decal(('Shine' if k == 0 else 'Shine2') + side, ell(cx, cy, rx, ry), 0.011, 0.003))
        objs['Cheek' + side] = proj_decal('Cheek' + side, ell(46 * sgn, 23, 12, 6), 0.004, 0.003)
        FRONT['Eye' + side] = hit(*fpx(*ec))
    # 부리: 눈 사이 아래, 카메라 쪽·앞쪽으로 내민 통통한 뿔
    bl, bn = hit(*fpx(0, 17))
    bd = (bn + Vector((0.35, -0.15, 0.2))).normalized()
    def beak(name, center, w, h, ln):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=1)
        ob = bpy.context.active_object; ob.name = name
        for v in ob.data.vertices:
            k = 1 - 0.6 * max(0.0, v.co.z)
            v.co.x *= w * k; v.co.y *= h * k; v.co.z *= ln
        up = Vector((0, 1, 0)); up = (up - bd * up.dot(bd)).normalized(); rt = up.cross(bd)
        ob.matrix_world = Matrix.Translation(center) @ Matrix((rt, up, bd)).transposed().to_4x4()
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        for q in ob.data.polygons: q.use_smooth = True
        ob.select_set(False); return ob
    upv = Vector((0, 1, 0))
    objs['Beak'] = beak('Beak', bl + bd * 0.012 + upv * 0.012, 0.055 * FS, 0.032 * FS, 0.06 * FS)
    objs['BeakLower'] = beak('BeakLower', bl + bd * 0.004 - upv * 0.02, 0.04 * FS, 0.022 * FS, 0.045 * FS)
    FRONT['Beak'] = (bl + upv * 0.012, bd); FRONT['BeakLower'] = (bl - upv * 0.02, bd)

# ---------- 재질(이름만 — 유니티에서 게임 재질로 바꾼다) ----------
def mat(n, c):
    m = bpy.data.materials.get(n) or bpy.data.materials.new(n); m.diffuse_color = (*c, 1); return m
MY = mat('Yellow', (1.0, 0.72, 0.15)); MB = mat('Belly', (1.0, 0.95, 0.78)); MO = mat('Orange', (1.0, 0.45, 0.12))
MW = mat('White', (1, 1, 1)); MI = mat('Iris', (0.35, 0.15, 0.08)); MP = mat('Pupil', (0.05, 0.03, 0.07)); MC = mat('Cheek', (1.0, 0.5, 0.45))
body.data.materials.append(MY); body.data.materials.append(MB)
for p in body.data.polygons:
    ks = [v % M for v in p.vertices if v < len(rings) * M]     # 고리 안 인덱스
    top = max(ks) <= H2 and not (0 in ks and M - 1 in ks)
    p.material_index = 0 if top else 1
for k in ('Tail', 'Tuft', 'WingL', 'WingR'): objs[k].data.materials.append(MY)
for k in ('Beak', 'BeakLower', 'LegL', 'LegR'): objs[k].data.materials.append(MO)
for s in 'LR':
    objs['Cheek' + s].data.materials.append(MC)
    if 'Brow' + s in objs: objs['Brow' + s].data.materials.append(MP)
    for ob in face[s]:
        ob.data.materials.append({'EyeWhite': MW, 'Iris': MI, 'Pupil': MP, 'Shine': MW, 'Shine2': MW}[ob.name[:-1]])

# ---------- 뼈대 ----------
P = lambda px, py, z=0.0: Vector((*S.g(px, py), z))
eyeC = S.g(*S.EYE_LAYERS[0][1])
def eyeP(sgn): return Vector((eyeC[0], eyeC[1], sgn * (zs(*eyeC) + 0.01)))
wr = S.g(262, 314); wt = S.g(140, 252)
BONES = [  # 이름, 부모, 머리, 꼬리
    ('Root', None, P(256, 280), P(256, 240)),
    ('Body', 'Root', P(250, 330), P(250, 280)),
    ('Head', 'Body', P(305, 290), P(355, 215)),
    ('EyeL', 'Head', eyeP(-1), eyeP(-1) + Vector((0, 0.06, 0))),
    ('EyeR', 'Head', eyeP(1), eyeP(1) + Vector((0, 0.06, 0))),
    ('Beak', 'Head', P(402, 281), P(432, 279)),
    ('BeakLower', 'Head', P(402, 283), P(428, 293)),
    ('Tuft', 'Head', P(318, 180), P(330, 140)),
    ('WingL', 'Body', Vector((*wr, -(zs(*wr) + 0.01))), Vector((*wt, -(zs(*wt) + 0.01)))),
    ('WingR', 'Body', Vector((*wr, zs(*wr) + 0.01)), Vector((*wt, zs(*wt) + 0.01))),
    ('Tail', 'Body', P(150, 262), P(95, 250)),
    ('LegL', 'Body', P(185, 365, -0.11), P(160, 392, -0.11)),
    ('LegR', 'Body', P(185, 365, 0.11), P(160, 392, 0.11)),
]
if FRONT:
    BONES = [b for b in BONES if b[0] not in ('EyeL', 'EyeR', 'Beak', 'BeakLower')]
    for n in ('EyeL', 'EyeR'):
        BONES.append((n, 'Head', FRONT[n][0], FRONT[n][0] + Vector((0, 0.06, 0))))
    for n in ('Beak', 'BeakLower'):
        h0, d0 = FRONT[n]; BONES.append((n, 'Head', h0, h0 + d0 * 0.06))
# 게임 좌표 → 블렌더 좌표(회전만): bx = -gx, by = gz, bz = gy
CONV = Matrix(((-1, 0, 0), (0, 0, 1), (0, 1, 0))).to_4x4()
arm_d = bpy.data.armatures.new('Rig'); arm = bpy.data.objects.new('Rig', arm_d); bpy.context.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT')
for n, par, h, t in BONES:
    b = arm_d.edit_bones.new(n); b.head = CONV @ h; b.tail = CONV @ t
    if par: b.parent = arm_d.edit_bones[par]; b.use_connect = False
bpy.ops.object.mode_set(mode='OBJECT')

# ---------- 붙이기(가중치) ----------
def bind(ob, groups):
    ob.data.transform(CONV)
    for g, w in groups.items():
        vg = ob.vertex_groups.new(name=g)
        if callable(w):
            for v in ob.data.vertices:
                ww = w(v); 
                if ww > 0: vg.add([v.index], ww, 'REPLACE')
        else:
            vg.add([v.index for v in ob.data.vertices], w, 'REPLACE')
    md = ob.modifiers.new('Rig', 'ARMATURE'); md.object = arm; ob.parent = arm
def headw(v):   # 블렌더 좌표 v.co → 게임 x = -bx, y = bz
    x, y = -v.co.x, v.co.z
    px, py = S.CX + x * S.PPM, S.CY - y * S.PPM
    t = max(0, min(1, (px - 285) / 55)) * max(0, min(1, (345 - py) / 40))
    return t * t * (3 - 2 * t)
body_head = None
bind(body, {'Head': headw, 'Body': lambda v: 1 - headw(v)})
bind(objs['Tail'], {'Tail': 1.0}); bind(objs['Tuft'], {'Tuft': 1.0})
bind(objs['Beak'], {'Beak': 1.0}); bind(objs['BeakLower'], {'BeakLower': 1.0})
for s in 'LR':
    bind(objs['Wing' + s], {'Wing' + s: 1.0}); bind(objs['Leg' + s], {'Leg' + s: 1.0})
    bind(objs['Cheek' + s], {'Head': 1.0})
    if 'Brow' + s in objs: bind(objs['Brow' + s], {'Eye' + s: 1.0})
    for ob in face[s]: bind(ob, {'Eye' + s: 1.0})

if 'blend' in args[6:]:
    bpy.ops.wm.save_as_mainfile(filepath=os.path.splitext(OUT)[0] + '.blend')
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                         axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
                         mesh_smooth_type='FACE', bake_anim=False)
print('DONE', OUT, 'verts', sum(len(o.data.vertices) for o in bpy.data.objects if o.type == 'MESH'))
