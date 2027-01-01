"""선수 머리를 감싸는 공용 틀과 머리 모양마다의 겉틀을 만든다. 게임 화면에는 그리지 않는다.

얼굴형은 틀의 셰이프 키로만 있다. 머리·머리카락·고글은 틀에 묶여 따라온다(에디터 메뉴 LOP/Chibi/Bind Head Items).

첫 모양 만들기:  blender -b --factory-startup -P Tools/Blender/player_head_cage.py -- seed <새.blend>
               이미 있는 파일에는 쓰지 않는다. 손으로 빚은 모양을 지우지 않기 위해서다.
게임용으로 내기:  blender -b <player_head_cage.blend> -P Tools/Blender/player_head_cage.py -- export <출력.fbx>

약속: 점은 162개이고 번호를 바꾸지 않는다. 번호는 UV의 가로 자리 (번호+0.5)/162 에 적혀 있다.
      겉틀(HairCage_*)의 점은 같은 번호의 틀 점 바로 바깥이다.
좌표: player_rig.py와 같다(+x 캐릭터의 왼쪽, -y 앞, +z 위, 키 0.475 m).
"""
import bpy, bmesh, os, sys
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

SOURCE = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Assets/Art/Characters/Player/Source~')
CENTER = np.array([0, .012, .325])
COUNT = 162
HAIRS = ('Boy', 'Girl')


def sphere():
    b = bmesh.new()
    bmesh.ops.create_icosphere(b, subdivisions=3, radius=1)
    V = np.array([v.co for v in b.verts])
    V /= np.linalg.norm(V, axis=1, keepdims=True)
    return V, np.array([[v.index for v in f.verts] for f in b.faces]), np.array([[v.index for v in e.verts] for e in b.edges])


def smooth(r, known, edges, fill, soft):
    """모르는 자리(귀·목)를 둘레 값으로 메우고 전체를 조금 고르게 한다."""
    n = len(r)
    count = np.bincount(edges.ravel(), minlength=n)
    around = lambda r: (np.bincount(edges[:, 0], r[edges[:, 1]], n) + np.bincount(edges[:, 1], r[edges[:, 0]], n)) / count
    r = np.where(known, r, r[known].mean())
    for _ in range(fill):
        r = np.where(known, r, around(r))
    for _ in range(soft):
        r = (r + around(r)) / 2
    return r


def outside(tree, way):
    """가운데에서 그쪽으로 본 가장 바깥 거리."""
    hit = tree.ray_cast(Vector(CENTER + way * .5), Vector(-way))[3]
    return 0 if hit is None else .5 - hit


def head_cage(D, edges, tree):
    r = np.array([outside(tree, v) for v in D])
    P = CENTER + D * r[:, None]
    ear = (np.abs(P[:, 0]) > .066) & (np.abs(P[:, 1] - .0145) < .0375) & (P[:, 2] < .345) & (np.abs(D[:, 0]) > .75)
    r = smooth(r, (r > .03) & ~ear & (D[:, 2] > -.75), edges, 400, 3)
    mirror = np.array([np.argmin(((D - v * [-1, 1, 1]) ** 2).sum(1)) for v in D])
    return CENTER + D * ((r + r[mirror]) / 2)[:, None]


def hair_cage(D, edges, tree, head):
    """머리카락 덩어리의 바깥. 뻗친 가닥 끝에 끌려가지 않게 둘레 여러 방향 중 위쪽 값을 쓴다."""
    least = np.linalg.norm(head - CENTER, axis=1)
    random = np.random.default_rng(1)
    r = []
    for v in D:
        near = v + random.normal(size=(24, 3)) * .1
        r.append(np.percentile([outside(tree, w / np.linalg.norm(w)) for w in near], 70))
    r = np.where((np.array(r) > least) & (D[:, 2] > -.55), r, least)
    return CENTER + D * np.maximum(smooth(r, np.ones(COUNT, bool), edges, 0, 2), least)[:, None]


def ramp(v, a, b):
    t = np.clip((v - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def shapes(P):
    """얼굴형 항목의 첫 모양: 이름 → 틀 점이 움직이는 양. +는 늘리는 끝, -는 줄이는 끝."""
    x, y, z = P.T
    top = ramp(z, .28, .335)
    low = 1 - top
    front = ramp(-y, -.055, .01)
    side = ramp(np.abs(x), .01, .045)
    neck = 1 - ramp(np.hypot(x, y - .01), .03, .055)
    free = 1 - neck * (1 - ramp(z, .262, .285))      # 목과 이어지는 아래쪽은 움직이지 않는다
    brow = ramp(-y, -.01, .045) * ramp(z, .33, .352) * (1 - ramp(z, .375, .415))
    cheek = front * side * ramp(z, .262, .285) * (1 - ramp(z, .315, .345))
    jaw = low * (.35 + .65 * front)
    chin = front * (1 - ramp(z, .27, .305))
    o = np.zeros_like(x)
    move = lambda a, b, c: np.stack([a, b, c], 1) * free[:, None]
    grow = lambda k, pivot, w=1: (P - pivot) * k * np.reshape(w, (-1, 1) if np.ndim(w) else ())
    base = np.array([0, .006, .264])
    pair = lambda up, down, f: (f(up), f(-down))
    made = dict(
        HeadSize=pair(.12, .10, lambda k: grow(k, base) * free[:, None]),
        HeadWidth=pair(.14, .13, lambda k: move(x * k * (.45 + .55 * top), o, o)),
        HeadHeight=pair(.12, .16, lambda k: move(o, o, np.maximum(z - .285, 0) * k)),
        HeadDepth=pair(.09, .09, lambda k: move(o, (y - .012) * k * (.3 + .7 * top), o)),
        Forehead=pair(.009, .008, lambda k: move(o, -k * brow, o)),
        CheekWidth=pair(.17, .12, lambda k: move(x * k * cheek, -abs(k) * .01 * cheek * np.sign(k), o)),
        JawWidth=pair(.20, .18, lambda k: move(x * k * jaw, o, o)),
        ChinLength=pair(.009, .008, lambda k: move(o, o, -k * chin)),
        ChinForward=pair(.008, .007, lambda k: move(o, -k * chin, o)),
    )
    return {name + sign: d for name, both in made.items() for sign, d in zip('+-', both)}


def add(name, P, F):
    me = bpy.data.meshes.new(name)
    me.from_pydata(P.tolist(), [], F.tolist())
    uv = np.stack([(F.ravel() + .5) / COUNT, np.full(F.size, .5)], 1)
    me.uv_layers.new(name='Index').data.foreach_set('uv', uv.ravel())
    me.polygons.foreach_set('use_smooth', [True] * len(F))
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def seed(path):
    if os.path.exists(path):
        raise SystemExit('이미 있다 — 손으로 빚은 모양을 덮지 않는다: ' + path)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh = np.load(os.path.join(SOURCE, 'player_mesh.npz'))
    tree = lambda part: BVHTree.FromPolygons(mesh[part + '/P'].tolist(), mesh[part + '/F'].tolist())
    D, F, edges = sphere()
    assert len(D) == COUNT
    cage = head_cage(D, edges, tree('head_Boy'))
    o = add('HeadCage', cage, F)
    o.shape_key_add(name='Basis')
    for name, d in shapes(cage).items():
        key = o.shape_key_add(name=name, from_mix=False)
        key.data.foreach_set('co', (cage + d).ravel())
    for hair in HAIRS:
        add('HairCage_' + hair, hair_cage(D, edges, tree('hair_' + hair), cage), F)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(path))


def export(path):
    names = ['HeadCage'] + ['HairCage_' + h for h in HAIRS]
    for o in bpy.data.objects:
        o.select_set(o.name in names)
    for name in names:
        assert len(bpy.data.objects[name].data.vertices) == COUNT, name + '의 점 수가 바뀌었다'
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'}, bake_anim=False,
                             path_mode='STRIP', mesh_smooth_type='OFF', use_mesh_modifiers=False)


command, target = sys.argv[sys.argv.index('--') + 1:]
dict(seed=seed, export=export)[command](target)
