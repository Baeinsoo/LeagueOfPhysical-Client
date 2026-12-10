"""플래피 날개 탈것(새) — 몸통 하나 + 날개 둘을 FBX 하나로 뽑는다.

실행:  blender -b -P Tools/Blender/wing_mount.py -- <출력 폴더 절대경로>
출력:  <폴더>/WingBird.fbx , <폴더>/WingBird.png (확인용 옆모습)

좌표는 게임(유니티) 좌표로 짠다: +x = 앞(나는 쪽), y 위, z 화면 앞뒤. 단위 m.
원점 = 판정 공(지름 0.9 m)의 중심. 몸통 외곽이 그 공을 채우고, 부리·꼬리만 앞뒤로 조금 나온다.
등 가운데를 파서 안장을 깔았다 — 기수가 그 홈에 걸터앉아 반쯤 묻힌다(엉덩이 자리 = 유니티 프리팹의 Saddle, (-0.10, 0.25, 0)).
날개는 따로 떼어 둔다(WingL·WingR) — 원점이 어깨라 z축으로 돌리면 위아래로 퍼덕인다.
색은 재질 슬롯 이름으로만 나뉜다(Body·Belly·Beak·Wing·Eye·Pupil·Cheek·Saddle). 실제 색은 유니티 재질이 정한다.
외곽선은 툰 셰이더가 그리므로 여기서 껍질을 만들지 않는다.
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = ARGS[0] if ARGS else None
if not OUT:
    raise SystemExit('usage: blender -b -P wing_mount.py -- <출력 폴더>')

# 게임 좌표(x 앞, y 위, z 화면 쪽) → 블렌더 좌표. FBX 내보내기(axis_forward='Z', axis_up='Y')가
# 유니티로 넘길 때 (-bx, bz, -by)로 바꾸므로, 그 역을 미리 걸어 두면 유니티에서 게임 좌표 그대로 나온다.
# 거울 변환이라 면 방향을 다시 계산한다(_put).
CONV = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))

PREVIEW = {'Body': (0.96, 0.77, 0.26), 'Belly': (0.98, 0.91, 0.66), 'Beak': (0.94, 0.49, 0.16),
           'Wing': (0.91, 0.66, 0.23), 'Eye': (1, 1, 1), 'Pupil': (0.1, 0.09, 0.08),
           'Cheek': (0.94, 0.47, 0.47), 'Saddle': (0.55, 0.35, 0.17)}


class Mesh:
    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.slots = []

    def _slot(self, mat):
        if mat not in self.slots:
            self.slots.append(mat)
        return self.slots.index(mat)

    def _put(self, tmp, matrix, mat):
        bmesh.ops.transform(tmp, matrix=CONV @ matrix, verts=tmp.verts[:])
        bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces[:])
        idx = self._slot(mat)
        for f in tmp.faces:
            f.material_index = idx
            f.smooth = True
        me = bpy.data.meshes.new('tmp')
        tmp.to_mesh(me)
        tmp.free()
        self.bm.from_mesh(me)
        bpy.data.meshes.remove(me)

    def blob(self, mat, pos, radii, rot=(0, 0, 0), seg=24, deform=None):
        t = bmesh.new()
        bmesh.ops.create_uvsphere(t, u_segments=seg, v_segments=seg // 2, radius=1.0)
        if deform:
            m0 = Matrix.Translation(Vector(pos)) @ Matrix.Diagonal(Vector((radii[0], radii[1], radii[2], 1.0)))
            for v in t.verts:
                v.co = deform(m0 @ v.co)
            pos, radii = (0, 0, 0), (1, 1, 1)
        m = (Matrix.Translation(Vector(pos)) @ Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Rotation(rot[1], 4, 'Y')
             @ Matrix.Rotation(rot[0], 4, 'X') @ Matrix.Diagonal(Vector((radii[0], radii[1], radii[2], 1.0))))
        self._put(t, m, mat)

    def cone(self, mat, base, tip, r, seg=12):
        """base 중심에서 tip 쪽으로 뾰족한 원뿔."""
        t = bmesh.new()
        d = Vector(tip) - Vector(base)
        bmesh.ops.create_cone(t, cap_ends=True, segments=seg, radius1=r, radius2=0.0, depth=d.length)
        # create_cone은 z축 방향, 가운데 원점 → z축을 d로 돌리고 가운데를 base+d/2로
        rot = Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
        m = Matrix.Translation(Vector(base) + d / 2) @ rot
        self._put(t, m, mat)

    def build(self, location=(0, 0, 0)):
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        for s in self.slots:
            m = bpy.data.materials.get(s) or bpy.data.materials.new(s)
            m.diffuse_color = (*PREVIEW[s], 1.0)
            me.materials.append(m)
        ob = bpy.data.objects.new(self.name, me)
        ob.location = (CONV @ Vector(location).to_4d()).to_3d()
        bpy.context.scene.collection.objects.link(ob)
        return ob


def body():
    """재질마다 물체 하나 — 기절 깜빡임(StunAppearance)이 렌더러마다 재질 하나만 갈아 끼우기 때문이다."""
    parts = {n: Mesh(n) for n in ('Body', 'Belly', 'SaddlePad', 'Beak', 'Eye', 'Pupil', 'Cheek', 'Plume')}
    # 등 파임 — 기수가 걸터앉아 반쯤 묻히는 홈. 위쪽 정점만 아래로 누른다(가운데가 가장 깊고 가장자리로 갈수록 0).
    TX, TL, TW, TD = -0.06, 0.34, 0.24, 0.17
    def trough(p):
        r2 = ((p.x - TX) / TL) ** 2 + (p.z / TW) ** 2
        if p.y <= 0 or r2 >= 1:
            return p
        w = (1 - r2) ** 1.5 * min(1.0, p.y / 0.30)
        return Vector((p.x, p.y - TD * w, p.z))
    parts['Body'].blob('Body', (0, 0, 0), (0.46, 0.41, 0.40), seg=48, deform=trough)
    parts['Belly'].blob('Belly', (0.16, -0.14, 0), (0.31, 0.27, 0.33))
    # 안장 — 초코보·로프트윙처럼: 홈에 깔린 앉는 자리 + 앞 손잡이(기수가 잡음) + 뒤 등받이 + 몸통을 두르는 띠.
    parts['SaddlePad'].blob('Saddle', (TX - 0.02, 0.41 - TD + 0.01, 0), (0.25, 0.045, 0.20))
    parts['SaddlePad'].blob('Saddle', (TX + 0.20, 0.33, 0), (0.05, 0.08, 0.09))            # 앞 턱
    parts['SaddlePad'].cone('Saddle', (TX + 0.21, 0.38, 0), (TX + 0.25, 0.47, 0), 0.035)   # 손잡이
    parts['SaddlePad'].blob('Saddle', (TX - 0.24, 0.27, 0), (0.06, 0.07, 0.17))            # 등받이
    parts['SaddlePad'].blob('Saddle', (TX + 0.04, -0.02, 0), (0.05, 0.418, 0.408))        # 배띠
    # 얼굴 — 눈을 앞쪽으로 모아 정면을 보게(옆에서도, 앞에서도 두 눈이 보인다), 눈동자에 반짝임, 부리는 짧고 두툼하게.
    def on_body(x, y, z):
        n = Vector((x / 0.46 ** 2, y / 0.41 ** 2, z / 0.40 ** 2)).normalized()
        return n, -math.atan2(n.z, n.x)
    for z in (0.17, -0.17):
        s = 1 if z > 0 else -1
        n, yaw = on_body(0.36, 0.12, z)
        e = Vector((0.36, 0.12, z))
        parts['Eye'].blob('Eye', e, (0.05, 0.105, 0.085), rot=(0, yaw, 0))
        parts['Pupil'].blob('Pupil', e + n * 0.035 + Vector((0, -0.005, 0)), (0.03, 0.075, 0.058), rot=(0, yaw, 0))
        parts['Eye'].blob('Eye', e + n * 0.06 + Vector((0, 0.03, s * 0.012)), (0.012, 0.022, 0.02), rot=(0, yaw, 0))
        nc, yc = on_body(0.33, -0.04, z * 1.45)
        parts['Cheek'].blob('Cheek', Vector((0.33, -0.04, z * 1.45)) + nc * 0.005, (0.02, 0.04, 0.055), rot=(0, yc, 0))
    # 부리 — 두 눈 사이 조금 아래, 짧은 위아래 두 쪽
    parts['Beak'].blob('Beak', (0.44, 0.02, 0), (0.08, 0.045, 0.075))
    parts['Beak'].blob('Beak', (0.43, -0.025, 0), (0.06, 0.03, 0.055))
    parts['Plume'].cone('Wing', (0.22, 0.34, 0), (0.30, 0.48, 0), 0.05)
    parts['Plume'].cone('Wing', (0.16, 0.36, 0), (0.20, 0.50, 0), 0.04)
    # 꼬리 — 위로 말아 올려 기수 머리 뒤를 감싼다(새와 기수를 합친 옆모습이 동그랗게).
    for base, tip, r in (((-0.30, 0.22, 0), (-0.40, 0.52, 0), 0.075), ((-0.36, 0.12, 0), (-0.54, 0.40, 0), 0.075),
                         ((-0.40, 0.00, 0), (-0.62, 0.20, 0), 0.065)):
        parts['Plume'].cone('Wing', base, tip, r)
    return [m.build() for m in parts.values()]


def wing(name, z):
    w = Mesh(name)
    # 어깨(원점)에서 뒤로 뻗은 납작한 날개. 끝이 살짝 아래로.
    w.blob('Wing', (-0.19, -0.02, 0), (0.28, 0.14, 0.05), rot=(0, 0, math.radians(-8)))
    return w.build(location=(0.04, 0.07, z))


def export_fbx(objs, path):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'},
                             axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL',
                             bake_space_transform=True, use_mesh_modifiers=False, mesh_smooth_type='FACE',
                             add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False)


def render_side(path):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = 512
    sc.render.image_settings.file_format = 'PNG'
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'MATERIAL'
    sh.show_object_outline = True
    cam_d = bpy.data.cameras.new('cam')
    cam_d.type = 'ORTHO'
    cam_d.ortho_scale = 1.8
    cam = bpy.data.objects.new('cam', cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    # 게임의 화면 쪽(+z)은 블렌더 -y다(CONV) — -y에서 +y를 본다. 블렌더에선 새가 왼쪽을 본다.
    cam.location = (0, -5, 0.1)
    cam.rotation_euler = (math.pi / 2, 0, 0)
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def main():
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    objs = body() + [wing('WingL', 0.355), wing('WingR', -0.355)]
    export_fbx(objs, os.path.join(OUT, 'WingBird.fbx'))
    render_side(os.path.join(OUT, 'WingBird.png'))
    for o in objs:
        pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
        print('BOUNDS', o.name, [round(min(p[i] for p in pts), 3) for i in range(3)],
              [round(max(p[i] for p in pts), 3) for i in range(3)])


main()
