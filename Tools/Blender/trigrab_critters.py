"""삼색 그랩 카드 속 동물·잡동사니 7종 — 원점 기준 FBX와 256x256 투명 PNG로 뽑는다.

실행:  blender -b -P Tools/Blender/trigrab_critters.py -- <출력 폴더 절대경로> [이름 ...]
출력:  <폴더>/<이름>.fbx , <폴더>/<이름>.png   (이름 순서 = 그림 번호 0..6)

좌표는 게임(유니티) 좌표로 짠다: x 오른쪽, y 위, +z = 앞(얼굴 쪽). 높이 약 1, 원점 = 발바닥 가운데.
웹 시안(trigrab-ring3d-v32.html buildShape)의 모양을 10분의 1로 옮겼다. 재질 슬롯: Body·Eye·Pupil·Outline 등.
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = ARGS[0] if ARGS else None
ONLY = set(ARGS[1:])
if not OUT:
    raise SystemExit('usage: blender -b -P trigrab_critters.py -- <출력 폴더>')
AXIS_FORWARD, AXIS_UP = 'Z', 'Y'
OUTLINE_COLOR = 0x0D0B16
OUTLINE_THICK = 0.025
S = 0.1  # 시안 단위 -> 블렌더 단위


def rgb(hexv):
    def lin(c):
        c /= 255.0
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (lin((hexv >> 16) & 255), lin((hexv >> 8) & 255), lin(hexv & 255), 1.0)


class Part:
    def __init__(self, name, body_hex):
        self.name, self.body_hex = name, body_hex
        self.bm = bmesh.new()
        self.slots = ['Body']
        self.colors = {'Body': body_hex, 'Eye': 0xFFFFFF, 'Pupil': 0x1A1A1A, 'Outline': OUTLINE_COLOR}
        self.eyes = []

    def slot(self, mat, hexv=None):
        if hexv is not None:
            self.colors[mat] = hexv
        if mat not in self.slots:
            self.slots.append(mat)
        return self.slots.index(mat)

    def _add(self, tmp, mat, outline):
        """임시 bmesh(게임 좌표 변환 끝난 것)를 본체에 합친다. outline이면 뒤집힌 셸도 같이."""
        idx = self.slot(mat)
        bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces[:])
        tmp.normal_update()
        if outline:
            sh = tmp.copy()
            sh.normal_update()
            for v in sh.verts:
                v.co += v.normal * OUTLINE_THICK
            bmesh.ops.reverse_faces(sh, faces=sh.faces[:])
            oi = self.slot('Outline')
            for f in sh.faces:
                f.material_index = oi
            self._merge(sh)
        for f in tmp.faces:
            f.material_index = idx
            f.smooth = True
        self._merge(tmp)

    def _merge(self, src):
        me = bpy.data.meshes.new('tmp')
        src.to_mesh(me)
        src.free()
        self.bm.from_mesh(me)
        bpy.data.meshes.remove(me)

    def _xf(self, tmp, pos, scale, rot):
        m = Matrix.Translation(Vector(pos) * S) @ Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Rotation(rot[1], 4, 'Y') \
            @ Matrix.Rotation(rot[0], 4, 'X') @ Matrix.Diagonal(Vector((scale[0], scale[1], scale[2], 1.0)))
        bmesh.ops.transform(tmp, matrix=m, verts=tmp.verts[:])

    def sphere(self, r, pos, scale=(1, 1, 1), mat='Body', hexv=None, outline=True, seg=14):
        if hexv is not None:
            self.slot(mat, hexv)
        t = bmesh.new()
        bmesh.ops.create_uvsphere(t, u_segments=seg, v_segments=max(6, seg // 2), radius=r * S)
        self._xf(t, pos, scale, (0, 0, 0))
        self._add(t, mat, outline)

    def cone(self, r, h, pos, rot=(0, 0, 0), mat='Body', hexv=None, outline=True, seg=8):
        """세운 원뿔(y축). pos = 가운데."""
        if hexv is not None:
            self.slot(mat, hexv)
        t = bmesh.new()
        bmesh.ops.create_cone(t, cap_ends=True, segments=seg, radius1=r * S, radius2=0, depth=h * S)
        bmesh.ops.rotate(t, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, 'X'), verts=t.verts[:])
        self._xf(t, pos, (1, 1, 1), rot)
        self._add(t, mat, outline)

    def cyl(self, r, h, pos, rot=(0, 0, 0), scale=(1, 1, 1), mat='Body', hexv=None, outline=True, seg=16, r2=None):
        """세운 원기둥(y축). r2를 주면 위쪽 반지름."""
        if hexv is not None:
            self.slot(mat, hexv)
        t = bmesh.new()
        bmesh.ops.create_cone(t, cap_ends=True, segments=seg, radius1=r * S, radius2=(r if r2 is None else r2) * S,
                              depth=h * S)
        bmesh.ops.rotate(t, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, 'X'), verts=t.verts[:])
        self._xf(t, pos, scale, rot)
        self._add(t, mat, outline)

    def box(self, size, pos, rot=(0, 0, 0), mat='Body', hexv=None, outline=True):
        if hexv is not None:
            self.slot(mat, hexv)
        t = bmesh.new()
        bmesh.ops.create_cube(t, size=1.0)
        self._xf(t, pos, (size[0] * S, size[1] * S, size[2] * S), rot)
        self._add(t, mat, outline)

    def torus_arc(self, R, r, pos, a0, a1, mat='Body', hexv=None, outline=True, major=22, minor=10):
        """XY 평면의 호(고리 일부). 각도는 라디안. 단면 원 r."""
        if hexv is not None:
            self.slot(mat, hexv)
        t = bmesh.new()
        rings = []
        for i in range(major + 1):
            a = a0 + (a1 - a0) * i / major
            c = Vector((math.cos(a) * R, math.sin(a) * R, 0))
            radial = Vector((math.cos(a), math.sin(a), 0))
            ring = []
            for j in range(minor):
                b = 2 * math.pi * j / minor
                p = c + radial * (math.cos(b) * r) + Vector((0, 0, 1)) * (math.sin(b) * r)
                ring.append(t.verts.new(p))
            rings.append(ring)
        for i in range(major):
            for j in range(minor):
                t.faces.new((rings[i][j], rings[i][(j + 1) % minor], rings[i + 1][(j + 1) % minor], rings[i + 1][j]))
        for ring in (rings[0], rings[-1]):
            c = sum((v.co for v in ring), Vector()) / len(ring)
            cv = t.verts.new(c)
            for j in range(minor):
                t.faces.new((cv, ring[j], ring[(j + 1) % minor]))
        self._xf(t, pos, (S, S, S), (0, 0, 0))
        self._add(t, mat, outline)

    def face(self, eyes):
        """눈 둘: 흰자 + 동공(앞쪽으로). eyes = [(x,y,z),(x,y,z)], 외곽선 없음."""
        for (x, y, z) in eyes:
            self.sphere(0.95, (x, y, z), (1, 1, 0.6), 'Eye', outline=False, seg=10)
            self.sphere(0.5, (x, y - 0.05, z + 0.55), (1, 1, 0.5), 'Pupil', outline=False, seg=8)

    def feet(self, y=0.45, x=2.8, z=1.0):
        for sd in (-1, 1):
            self.sphere(1.0, (sd * x, y, z), (1.5, 1.0, 1.3), 'Body')


# ---------------------------------------------------------------- 7종 (시안 좌표 기준, 원점 = 발바닥)

def cat():
    p = Part('Cat', 0xF4A259)
    p.sphere(4.4, (0, 4.6, 0), (1.15, 0.95, 0.9))
    p.cone(1.7, 3.6, (-3, 8.7, 0), rot=(0, 0, 0.4))
    p.cone(1.7, 3.6, (3, 8.7, 0), rot=(0, 0, -0.4))
    p.cone(0.9, 1.8, (-2.9, 8.5, 0.9), rot=(0, 0, 0.4), mat='Inner', hexv=0xFF7FA8, outline=False)
    p.cone(0.9, 1.8, (2.9, 8.5, 0.9), rot=(0, 0, -0.4), mat='Inner', outline=False)
    p.sphere(0.6, (0, 4.1, 4.2), (1, 0.8, 1), 'Inner', outline=False, seg=8)
    for sd in (-1, 1):
        for k in (-0.18, 0.18):
            p.cyl(0.13, 4.4, (sd * 3.6, 3.8 + k * 2, 4.0), rot=(0, 0, math.pi / 2 + k * sd), mat='Whisker', hexv=0x1A1A1A,
                  outline=False, seg=4)
    p.face([(-1.7, 5.4, 3.7), (1.7, 5.4, 3.7)])
    p.feet(0.5, 2.8, 1.0)
    return p


def dog():
    p = Part('Dog', 0xC68B59)
    p.sphere(4.2, (0, 4.8, 0))
    p.sphere(1.5, (-4.4, 4.0, 0), (0.75, 2, 1), 'Ear', hexv=0x2A1D1D)
    p.sphere(1.5, (4.4, 4.0, 0), (0.75, 2, 1), 'Ear')
    p.sphere(2.1, (0, 3.0, 3.0), (1.25, 0.85, 1.1), 'Snout', hexv=0xF5DEB3)
    p.sphere(0.85, (0, 3.7, 5.2), (1.1, 0.85, 1), 'Nose', hexv=0x111111, outline=False, seg=8)
    p.face([(-1.6, 6.0, 3.5), (1.6, 6.0, 3.5)])
    p.feet(0.5, 2.8, 1.0)
    return p


def pig():
    p = Part('Pig', 0xFF9EBB)
    p.sphere(4.6, (0, 4.4, 0), (1.12, 0.92, 0.85))
    p.cone(1.4, 2.6, (-3, 8.6, 0), rot=(0, 0, 0.5))
    p.cone(1.4, 2.6, (3, 8.6, 0), rot=(0, 0, -0.5))
    p.cyl(1.9, 1.6, (0, 3.4, 4.0), rot=(math.pi / 2, 0, 0), mat='Snout', hexv=0xFF7FA8)
    for sd in (-1, 1):
        p.sphere(0.45, (sd * 0.75, 3.4, 4.85), (1, 1, 0.5), 'Nostril', hexv=0x6B1D3A, outline=False, seg=8)
    p.face([(-1.9, 6.0, 3.3), (1.9, 6.0, 3.3)])
    p.feet(0.5, 2.8, 1.0)
    return p


def frog():
    p = Part('Frog', 0x6FCF5F)
    p.sphere(4.8, (0, 3.6, 0), (1.3, 0.75, 0.8))
    p.sphere(1.9, (-2.5, 6.8, 0.6))
    p.sphere(1.9, (2.5, 6.8, 0.6))
    p.torus_arc(3.2, 0.32, (0, 3.9, 3.7), math.pi * 1.1, math.pi * 1.9, 'Mouth', 0x1A1A1A, outline=False, major=14, minor=5)
    for sd in (-1, 1):
        p.sphere(0.8, (sd * 4.2, 3.2, 2.6), (1, 1, 0.8), 'Cheek', hexv=0xFF7FA8, outline=False, seg=8)
    p.face([(-2.5, 7.0, 2.1), (2.5, 7.0, 2.1)])
    p.feet(0.5, 3.4, 1.4)
    return p


def banana():
    p = Part('Banana', 0xFFE066)
    p.torus_arc(4.8, 1.8, (0, 6.6, 0), math.pi * 1.04 - math.pi * 2, math.pi * 1.96 - math.pi * 2, 'Body', major=22, minor=10)
    p.sphere(0.95, (math.cos(math.pi * 1.04) * 4.8, 6.6 + math.sin(math.pi * 1.04) * 4.8, 0), mat='Tip', hexv=0x5A3A1E)
    p.sphere(0.95, (math.cos(math.pi * 1.96) * 4.8, 6.6 + math.sin(math.pi * 1.96) * 4.8, 0), mat='Tip')
    p.face([(-1.3, 2.7, 1.9), (1.3, 2.7, 1.9)])
    return p


def sock():
    p = Part('Sock', 0xF2F2F2)
    p.cyl(2.3, 7, (-1.6, 5.5, 0), mat='Body')
    p.cyl(2.45, 1.4, (-1.6, 8.3, 0), mat='Band', hexv=0xFF4D4D, outline=False)
    p.sphere(2.5, (1.4, 2.4, 0), (1.7, 0.95, 0.95))
    p.sphere(1.25, (4.6, 2.4, 0), mat='Toe', hexv=0xFF4D4D, outline=False, seg=10)
    p.sphere(1.25, (-2.6, 2.1, 0.6), mat='Toe', outline=False, seg=10)
    p.face([(-2.5, 6.2, 2.1), (-0.7, 6.2, 2.1)])
    return p


def toilet():
    p = Part('Toilet', 0xF2F2F2)
    p.box((7.4, 4.4, 3.0), (0, 7.4, -1.0))
    p.cyl(3.6, 4.0, (0, 2.2, 0.4), scale=(1, 1, 1.1), r2=3.6, seg=18)
    p.cyl(3.5, 0.6, (0, 4.5, 0.4), scale=(1, 1, 1.1), mat='Seat', hexv=0xCCCCCC, outline=False, seg=18)
    p.cyl(0.7, 0.4, (2.4, 9.8, -1.0), mat='Button', hexv=0x999999, outline=False, seg=10)
    p.face([(-1.7, 7.6, 0.6), (1.7, 7.6, 0.6)])
    return p


PARTS = [cat, dog, pig, frog, banana, sock, toilet]


# ---------------------------------------------------------------- 내보내기·그림

def build_object(part):
    """게임 좌표(x,y,z) bmesh -> 블렌더 좌표(x,z,y)로 바꿔 개체로 만든다. 원점 = 발바닥 가운데."""
    bm = part.bm
    lo = min(v.co.y for v in bm.verts)
    cx = (min(v.co.x for v in bm.verts) + max(v.co.x for v in bm.verts)) / 2
    cz = (min(v.co.z for v in bm.verts) + max(v.co.z for v in bm.verts)) / 2
    for v in bm.verts:
        v.co = Vector((v.co.x - cx, v.co.z - cz, v.co.y - lo))  # 블렌더: (x, 앞=+y, 위=z)
    # 높이를 1.0에 맞춘다
    hi = max(v.co.z for v in bm.verts)
    k = 1.0 / hi
    for v in bm.verts:
        v.co *= k
    bm.normal_update()
    # 축을 바꾸면 면 방향이 뒤집힌다 — 몸은 바깥으로 다시 맞추고, 셸은 몸의 반대(안쪽)로 맞춘다
    oi = part.slots.index('Outline')
    bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if f.material_index != oi])
    bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if f.material_index == oi])
    bmesh.ops.reverse_faces(bm, faces=[f for f in bm.faces if f.material_index == oi])
    me = bpy.data.meshes.new(part.name)
    bm.to_mesh(me)
    tris = sum(len(f.verts) - 2 for f in bm.faces)
    bm.free()
    for s in part.slots:
        m = bpy.data.materials.new(s)
        m.use_nodes = True
        bsdf = m.node_tree.nodes.get('Principled BSDF')
        col = rgb(part.colors.get(s, 0xFF00FF))
        bsdf.inputs['Base Color'].default_value = col
        bsdf.inputs['Roughness'].default_value = 1.0
        m.diffuse_color = col
        if s == 'Outline':
            m.use_backface_culling = True
        me.materials.append(m)
    ob = bpy.data.objects.new(part.name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob, tris


def export_fbx(ob, path):
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'},
                             axis_forward=AXIS_FORWARD, axis_up=AXIS_UP, apply_scale_options='FBX_SCALE_ALL',
                             bake_space_transform=True, use_mesh_modifiers=False, mesh_smooth_type='FACE',
                             add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False)


def render_png(ob, path):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = 256
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.view_settings.view_transform = 'Standard'
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'MATERIAL'
    sh.show_backface_culling = True
    sh.show_object_outline = False
    sh.show_specular_highlight = False

    cam_d = bpy.data.cameras.new('cam')
    cam_d.type = 'ORTHO'
    cam = bpy.data.objects.new('cam', cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    elev = math.radians(52)  # 위에서 약간 앞 — 얼굴이 보이게
    cam.rotation_euler = (math.pi / 2 - elev, 0, math.pi)
    dirv = Vector((0, math.cos(elev), math.sin(elev)))
    right = Vector((-1, 0, 0))
    upv = Vector((0, -math.sin(elev), math.cos(elev)))
    pts = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    xs = [p.dot(right) for p in pts]
    ys = [p.dot(upv) for p in pts]
    w, h = max(xs) - min(xs), max(ys) - min(ys)
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    cam.location = right * cx + upv * cy + dirv * 10
    cam_d.ortho_scale = max(w, h) / 0.85
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def main():
    os.makedirs(OUT, exist_ok=True)
    for make in PARTS:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        part = make()
        if ONLY and part.name not in ONLY:
            part.bm.free()
            continue
        ob, tris = build_object(part)
        export_fbx(ob, os.path.join(OUT, part.name + '.fbx'))
        render_png(ob, os.path.join(OUT, part.name + '.png'))
        print('TRIS', part.name, tris)


main()
