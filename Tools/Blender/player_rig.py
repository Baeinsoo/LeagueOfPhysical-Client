"""선수(소년·소녀)를 뼈대 하나에 심어 게임용 FBX로 낸다. 몸·머리·머리카락·옷이 저마다 따로 된 메시다.

실행:  blender -b --factory-startup -P Tools/Blender/player_rig.py -- <출력.fbx> [가중치.npz]
       게임에 들어간 모델은 Assets/Art/Characters/Player/Player.fbx 이고, 넣는 것은 에디터 메뉴 LOP/Chibi/Import Player Model 이 한다.
옷과 살: 몸(body)은 목에서 발까지 이어진 하나다. 옷이 늘 덮는 살은 covered 표시가 돼 있고, 여기서 뺀다
       — 그리지 않아도 되고 옷을 뚫고 나올 일도 없다. 옷이 바뀌면 covered만 새로 잰다(Source~/make/README.md).
재료:  (만드는 법은 Source~/make/README.md)
       Assets/Art/Characters/Player/Source~/player_mesh.npz      부위별 점·면·결·그림 자리(모양은 여기서 고정)
       Assets/Art/Characters/Player/Source~/player_skeleton.json  뼈 이름·부모·자리
       Assets/Art/Characters/Player/Source~/player_weights.npz    뼈 가중치. 다른 가중치.npz를 주면 그것을 대신 쓴다(비교할 때).
좌표:  블렌더 세상 좌표(+x 캐릭터의 왼쪽, -y 앞, +z 위), 키 0.475 m. 게임에서 3배로 쓴다.
"""
import bpy, sys, os, json
import numpy as np
from mathutils import Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
SOURCE = os.path.join(HERE, '../../Assets/Art/Characters/Player/Source~')
args = sys.argv[sys.argv.index('--') + 1:]

mesh = np.load(os.path.join(SOURCE, 'player_mesh.npz'))
skeleton = json.load(open(os.path.join(SOURCE, 'player_skeleton.json')))
z = np.load(args[1] if len(args) > 1 else os.path.join(SOURCE, 'player_weights.npz'))
weights = {k[:-2]: (z[k[:-2] + '/names'], z[k]) for k in z if k.endswith('/W')}

# 게임 메시 하나 = 재료 부위 몇 개
GROUPS = dict(Skin=('body',), Top=('top',), Bottom=('shorts',),
              Shoes=('shoes', 'socks'), Goggles=('goggles',), Head=('head',), Hair=('hair',))

bpy.ops.wm.read_factory_settings(use_empty=True)
arm = bpy.data.armatures.new('SM_Chibi_Character')
rig = bpy.data.objects.new('SM_Chibi_Character', arm)
bpy.context.scene.collection.objects.link(rig)
world = Matrix(skeleton['world'])
rig.matrix_world = world
bpy.context.view_layer.objects.active = rig
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
for b in skeleton['bones']:
    e = arm.edit_bones.new(b['name'])
    e.head, e.tail = (0, 0, 0), (0, b['length'], 0)
    e.matrix = Matrix(b['matrix'])
    e.length = b['length']
    if b['parent']:
        e.parent = arm.edit_bones[b['parent']]
        e.use_connect = False
bpy.ops.object.mode_set(mode='OBJECT')
bpy.context.view_layer.update()


def part(name):
    P, F, N = (mesh[f'{name}/{k}'] for k in 'PFN')
    show = ~mesh[f'{name}/covered'] if f'{name}/covered' in mesh else np.ones(len(F), bool)
    used, F = np.unique(F[show], return_inverse=True)
    P, F, N = P[used], F.reshape(-1, 3), N[show]
    me = bpy.data.meshes.new(name)
    me.from_pydata(P.tolist(), [], F.tolist())
    for uv in ('UVMap', 'Face'):
        if f'{name}/{uv}' in mesh:
            me.uv_layers.new(name=uv).data.foreach_set('uv', mesh[f'{name}/{uv}'][show].ravel())
    me.polygons.foreach_set('use_smooth', [True] * len(F))
    me.normals_split_custom_set(N.reshape(-1, 3).tolist())
    me.transform(world.inverted())
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    names, W = weights[name]
    W = W[used]
    for i, bone in enumerate(names):
        k = np.nonzero(W[:, i])[0]
        if len(k):
            g = o.vertex_groups.new(name=str(bone))
            for j in k:
                g.add([int(j)], float(W[j, i]), 'REPLACE')
    return o


out = []
for style in ('_Boy', '_Girl'):
    for group, parts in GROUPS.items():
        objects = [part(p + style) for p in parts if f'{p}{style}/P' in mesh]
        if not objects:
            continue
        bpy.ops.object.select_all(action='DESELECT')
        for o in objects:
            o.select_set(True)
        bpy.context.view_layer.objects.active = objects[0]
        if len(objects) > 1:
            bpy.ops.object.join()
        o = objects[0]
        o.name = o.data.name = group + style
        o.parent = rig
        o.modifiers.new('Armature', 'ARMATURE').object = rig
        out.append(o)
        print('메시', o.name, '면', len(o.data.polygons))

bpy.ops.object.select_all(action='DESELECT')
for o in [rig] + out:
    o.select_set(True)
bpy.ops.export_scene.fbx(filepath=args[0], use_selection=True, object_types={'ARMATURE', 'MESH'},
                         add_leaf_bones=False, bake_anim=False, path_mode='STRIP', mesh_smooth_type='OFF')
