"""플래피 날개 탈것(새) — 몸통 하나 + 날개 둘을 FBX 하나로 뽑는다.

실행:  blender -b -P Tools/Blender/wing_mount.py -- <출력 폴더 절대경로>
출력:  <폴더>/WingBird.fbx , <폴더>/WingBird.png (확인용 옆모습)

좌표는 게임(유니티) 좌표로 짠다: +x = 앞(나는 쪽), y 위, z 화면 앞뒤. 단위 m.
원점 = 판정 공(지름 0.9 m)의 중심. 몸통 외곽이 그 공을 채우고, 부리·꼬리만 앞뒤로 조금 나온다.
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

    def blob(self, mat, pos, radii, rot=(0, 0, 0), seg=24):
        t = bmesh.new()
        bmesh.ops.create_uvsphere(t, u_segments=seg, v_segments=seg // 2, radius=1.0)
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
    parts['Body'].blob('Body', (0, 0, 0), (0.46, 0.41, 0.40))
    parts['Belly'].blob('Belly', (0.15, -0.10, 0), (0.30, 0.27, 0.37))
    # 안장 — 등에 납작하게 얹힌 가죽 깔개(치비가 엎드리는 자리)
    parts['SaddlePad'].blob('Saddle', (-0.10, 0.36, 0), (0.22, 0.07, 0.24))
    # 부리 — 위아래 두 쪽
    parts['Beak'].cone('Beak', (0.40, 0.02, 0), (0.60, 0.01, 0), 0.085)
    parts['Beak'].cone('Beak', (0.40, -0.05, 0), (0.55, -0.05, 0), 0.06)
    # 눈·볼 (양쪽)
    for z in (0.27, -0.27):
        s = 1 if z > 0 else -1
        parts['Eye'].blob('Eye', (0.27, 0.13, z), (0.085, 0.095, 0.06))
        parts['Pupil'].blob('Pupil', (0.30, 0.13, z + s * 0.045), (0.045, 0.055, 0.025))
        parts['Cheek'].blob('Cheek', (0.25, -0.02, z + s * 0.05), (0.06, 0.035, 0.03))
    # 머리 깃 — 앞쪽에 작게(기수 머리보다 낮게), 꼬리 — 뒤로 세 갈래. 날개 색.
    parts['Plume'].cone('Wing', (0.18, 0.36, 0), (0.30, 0.50, 0), 0.05)
    parts['Plume'].cone('Wing', (0.12, 0.37, 0), (0.18, 0.52, 0), 0.04)
    for y, ang in ((0.08, 0.35), (0.0, 0.0), (-0.07, -0.3)):
        tip = (-0.66, y + math.sin(ang) * 0.12, 0)
        parts['Plume'].cone('Wing', (-0.36, y * 0.5, 0), tip, 0.07)
    return [m.build() for m in parts.values()]


def wing(name, z):
    w = Mesh(name)
    # 어깨(원점)에서 뒤로 뻗은 납작한 날개. 끝이 살짝 아래로.
    w.blob('Wing', (-0.17, -0.02, 0), (0.24, 0.12, 0.05), rot=(0, 0, math.radians(-12)))
    return w.build(location=(0.05, 0.04, z))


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
    objs = body() + [wing('WingL', 0.40), wing('WingR', -0.40)]
    export_fbx(objs, os.path.join(OUT, 'WingBird.fbx'))
    render_side(os.path.join(OUT, 'WingBird.png'))
    for o in objs:
        pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
        print('BOUNDS', o.name, [round(min(p[i] for p in pts), 3) for i in range(3)],
              [round(max(p[i] for p in pts), 3) for i in range(3)])


main()
