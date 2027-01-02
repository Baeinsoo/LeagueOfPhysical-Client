"""장독 와장창 관중 열 종을 빚어 Assets/Resources/TriGrab/Crowd/ 로 내보낸다.

  blender -b -P Tools/Blender/brickwall_crowd.py

생김새는 brickwall_crowd_shape.py 에 있다. 여기서는 종마다
  1. 촘촘한 겉면을 뜨고  2. 면을 줄이고  3. 줄인 면에 원래 색과 그늘을 그림으로 굽고
모두 모아 그림 한 장(Crowd.png)과 모델(Crowd.fbx)로 묶는다 — 열 종이 재질 하나로 그려진다.
이름은 <종>_<모양>_<Near|Mid|Far>. 앞줄, 둘째 줄, 그 뒤가 면 수만 다르고 같은 그림을 쓴다.
"""
import math
import os
import subprocess
import sys
import tempfile

import bpy
import numpy as np

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import brickwall_crowd_shape as shape  # noqa: E402

OUT = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'TriGrab', 'Crowd')
METRE = .0029            # 그림 1픽셀 = 2.9 mm (저승사자 키 1.05 m)
STEP = 2.2               # 겉면을 뜨는 눈금(픽셀)
#  삼각형 수(앞줄 Near, 둘째 줄 Mid, 그 뒤 Far). 단순한 몸에서 아낀 만큼 세부가 많은 몸에 준다.
TRIS = dict(Reaper=(3400, 0, 0), Imp=(3600, 1700, 700), Brute=(3900, 1800, 700), Fox=(3800, 1800, 780), Maiden=(3000, 1400, 600),
            Egg=(1600, 800, 340), Tiger=(3400, 1600, 680), Haetae=(3900, 1900, 780), Sage=(3900, 1900, 800), Toad=(2800, 1300, 540))
GRID, SHEET = 5, 2048    # 그림 한 장을 5x5 칸으로
CELL = SHEET // GRID
JOBS = 5


def skin(f):
    """촘촘한 겉면."""
    import openvdb as vdb
    lo = np.min([p[3] for p in f.parts], 0) + 18
    hi = np.max([p[4] for p in f.parts], 0) - 18
    lo[2] = -6
    dims = np.ceil((hi - lo) / STEP).astype(int) + 1
    axes = [lo[i] + STEP * np.arange(dims[i]) for i in range(3)]
    yz = np.stack(np.meshgrid(axes[1], axes[2], indexing='ij'), -1).reshape(-1, 2)
    d = np.empty(dims, np.float32)
    for s in range(0, dims[0], 16):
        xs = axes[0][s:s + 16]
        p = np.concatenate([np.repeat(xs, len(yz))[:, None], np.tile(yz, (len(xs), 1))], 1)
        d[s:s + 16] = f.dist(p).reshape(len(xs), dims[1], dims[2])
    grid = vdb.FloatGrid(60.)
    grid.copyFromArray(d)
    v, q = grid.convertToQuads(0.)
    v, q = np.asarray(v, float) * STEP + lo, np.asarray(q, int)
    #  이어진 덩어리마다 부피를 재어, 안에 갇힌 빈 방(부피가 음수)은 버린다.
    tag = np.arange(len(v))
    while True:
        low = tag[q].min(1)
        new = tag.copy()
        np.minimum.at(new, q.ravel(), np.repeat(low, 4))
        new = new[new]
        if (new == tag).all():
            break
        tag = new
    a, b, c, d = (v[q[:, i]] for i in range(4))
    size = np.einsum('ij,ij->i', a, np.cross(b, c)) + np.einsum('ij,ij->i', a, np.cross(c, d))
    total = np.zeros(len(v))
    np.add.at(total, tag[q[:, 0]], size)
    sign = np.sign(total[np.argmax(np.abs(total))])
    q = q[total[tag[q[:, 0]]] * sign > 0]
    used, q = np.unique(q, return_inverse=True)
    return v[used], [tuple(int(i) for i in a) for a in q.reshape(-1, 4)]


def slope(f, p, e=.8):
    n = np.stack([f.dist(p + np.eye(3)[i] * e) - f.dist(p - np.eye(3)[i] * e) for i in range(3)], 1)
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)


def settle(f, p, times=3):
    """점을 겉면 위로 당긴다."""
    for _ in range(times):
        p = p - slope(f, p) * np.clip(f.dist(p), -6, 6)[:, None]
    return p


def thin(ob, count):
    """면을 count개쯤으로 줄인다."""
    bpy.context.view_layer.objects.active = ob
    for o in bpy.data.objects:
        o.select_set(o == ob)
    m = ob.modifiers.new('thin', 'DECIMATE')
    m.ratio = count / sum(len(p.vertices) - 2 for p in ob.data.polygons)
    m.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier='thin')


def unwrap(ob):
    """펼치기. 카메라를 보는 앞쪽에 그림 자리를 더 준다."""
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(50), island_margin=.01, correct_aspect=False, scale_to_bounds=False)
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode='OBJECT')
    me = ob.data
    uv = np.array([d.uv[:] for d in me.uv_layers.active.data])
    #  펼친 조각 찾기: 같은 점이 같은 그림 자리를 쓰면 한 조각.
    parent = list(range(len(me.polygons)))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a
    seen = {}
    for p in me.polygons:
        for li in p.loop_indices:
            key = (me.loops[li].vertex_index, round(uv[li][0], 5), round(uv[li][1], 5))
            if key in seen:
                parent[find(p.index)] = find(seen[key])
            else:
                seen[key] = p.index
    groups = {}
    for p in me.polygons:
        groups.setdefault(find(p.index), []).append(p)
    for polys in groups.values():
        area = sum(p.area for p in polys)
        front = -sum(p.normal.y * p.area for p in polys) / max(area, 1e-9)
        k = 1.25 if front > .35 else .62 if front < -.35 else .85
        loops = [li for p in polys for li in p.loop_indices]
        mid = uv[loops].mean(0)
        uv[loops] = mid + (uv[loops] - mid) * k
    me.uv_layers.active.data.foreach_set('uv', uv.ravel())
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, scale=True, margin=.008)
    bpy.ops.object.mode_set(mode='OBJECT')


def bake(f, v, tri, n, uv):
    """줄인 면의 그림 자리마다 원래 겉면의 색을 칠한다. 두 배로 칠해 줄인다."""
    size = CELL * 2
    pos, nor, hit = np.zeros((size, size, 3)), np.zeros((size, size, 3)), np.zeros((size, size), bool)
    clash = 0
    for t, (a, b, c) in enumerate(tri):
        q = uv[t] * size
        x0, y0 = np.floor(q.min(0) - 1).astype(int).clip(0, size - 1)
        x1, y1 = np.ceil(q.max(0) + 1).astype(int).clip(0, size - 1)
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5)
        e0, e1 = q[1] - q[0], q[2] - q[0]
        det = e0[0] * e1[1] - e0[1] * e1[0]
        if abs(det) < 1e-9:
            continue
        dx, dy = gx - q[0][0], gy - q[0][1]
        w1, w2 = (dx * e1[1] - dy * e1[0]) / det, (e0[0] * dy - e0[1] * dx) / det
        w0 = 1 - w1 - w2
        ok = (w0 > -.02) & (w1 > -.02) & (w2 > -.02)
        iy, ix = gy[ok].astype(int), gx[ok].astype(int)
        w = np.stack([w0[ok], w1[ok], w2[ok]], 1)
        #  떨어진 두 곳이 같은 그림 자리를 쓰면 얼룩이 진다. 세어 두고 많으면 멈춘다.
        inner = (w.min(1) > .05) & hit[iy, ix]
        clash += int((np.linalg.norm(pos[iy, ix] - w @ v[[a, b, c]], axis=1)[inner] > 5).sum())
        pos[iy, ix], nor[iy, ix], hit[iy, ix] = w @ v[[a, b, c]], w @ n[[a, b, c]], True
    if clash > 60:
        sys.exit(f'그림 자리가 {clash}곳 겹쳤다')
    #  면의 결을 따라서만 겉면을 찾아간다. 가장 가까운 겉면으로 당기면 틈 근처에서 옆 부위로 튀어 경계가 찢어진다.
    p, way = pos[hit], nor[hit] / np.maximum(np.linalg.norm(nor[hit], axis=1, keepdims=True), 1e-9)
    gone = np.zeros(len(p))
    for _ in range(9):
        move = np.clip(gone - f.dist(p + way * gone[:, None]) * .9, -8, 8)
        gone = move
    p = p + way * gone[:, None]
    #  얇은 끝에서 겉면을 못 만난 점만 가까운 겉면으로 당긴다.
    lost = np.abs(f.dist(p)) > .8
    p[lost] = settle(f, pos[hit][lost], 5)
    img = np.zeros((size, size, 3))
    img[hit] = f.colour(p, slope(f, p, 3.))
    #  조각 바깥으로 색을 번지게 해 이음매가 비치지 않게.
    full = hit.copy()
    for _ in range(14):
        total, count = np.zeros_like(img), np.zeros((size, size))
        for ax, s in ((0, 1), (0, -1), (1, 1), (1, -1)):
            total += np.roll(img * full[..., None], s, ax)
            count += np.roll(full, s, ax)
        new = ~full & (count > 0)
        img[new] = total[new] / count[new][:, None]
        full |= new
    img[~full] = img[hit].mean(0)
    return img.reshape(CELL, 2, CELL, 2, 3).mean((1, 3))


def measure(ob, f):
    """모델 한 벌의 점·면·결·그림 자리."""
    me = ob.data
    v = settle(f, np.array([p.co[:] for p in me.vertices]), 2)
    tri = np.array([p.vertices[:] for p in me.polygons])
    uv = np.array([[me.uv_layers.active.data[li].uv[:] for li in p.loop_indices] for p in me.polygons])
    return v, tri, slope(f, v, 2.), uv


def make(kind, folder):
    """한 종을 만들어 folder에 남긴다."""
    poses = [shape.UP, shape.REST] + ([shape.CLAP] if kind == 'Reaper' else [])
    for pose in poses:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        f = shape.KINDS[kind](pose)
        v, q = skin(f)
        me = bpy.data.meshes.new('m')
        me.from_pydata(v.tolist(), [], q)
        ob = bpy.data.objects.new('m', me)
        bpy.context.collection.objects.link(ob)
        thin(ob, TRIS[kind][0])
        unwrap(ob)
        near = measure(ob, f)
        out = dict(zip(('v', 't', 'n', 'uv'), near), img=bake(f, *near))
        for tag, count in zip('mf', TRIS[kind][1:]):
            if count and (tag == 'm' or pose == shape.UP):
                thin(ob, count)
                out.update(zip((tag + 'v', tag + 't', tag + 'n', tag + 'uv'), measure(ob, f)))
        np.savez(os.path.join(folder, f'{kind}_{pose}.npz'), **out)
        print('CROWD', kind, pose, len(near[1]), 'high', round(near[0][:, 2].max() * METRE, 2), flush=True)


def gather(folder):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sheet, made = np.ones((SHEET, SHEET, 4), np.float32), []
    sheet[..., :3] = .5
    mat = bpy.data.materials.new('Crowd')

    def put(name, v, t, n, uv, cell):
        me = bpy.data.meshes.new(name)
        #  유니티에서 앞이 +z가 되게 반 바퀴 돌린다.
        turn = np.array([-1, -1, 1.])
        me.from_pydata((v * turn * METRE).tolist(), [], t.tolist())
        layer = me.uv_layers.new(name='UVMap')
        layer.data.foreach_set('uv', ((uv.reshape(-1, 2) + cell) * CELL / SHEET).ravel())
        me.shade_smooth()
        me.normals_split_custom_set_from_vertices((n * turn).tolist())
        me.materials.append(mat)
        ob = bpy.data.objects.new(name, me)
        bpy.context.collection.objects.link(ob)
        made.append(ob)
    files = sorted(os.listdir(folder))
    for i, file in enumerate(files):
        d = np.load(os.path.join(folder, file))
        cx, cy = i % GRID, i // GRID
        sheet[cy * CELL:(cy + 1) * CELL, cx * CELL:(cx + 1) * CELL, :3] = d['img']
        put(file[:-4] + '_Near', d['v'], d['t'], d['n'], d['uv'], (cx, cy))
        for tag, name in (('m', '_Mid'), ('f', '_Far')):
            if tag + 'v' in d:
                put(file[:-4] + name, d[tag + 'v'], d[tag + 't'], d[tag + 'n'], d[tag + 'uv'], (cx, cy))
    os.makedirs(OUT, exist_ok=True)
    img = bpy.data.images.new('Crowd', SHEET, SHEET)
    img.pixels.foreach_set(sheet.ravel())
    img.filepath_raw, img.file_format = os.path.join(OUT, 'Crowd.png'), 'PNG'
    img.save()
    for ob in made:
        ob.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, 'Crowd.fbx'), use_selection=True, object_types={'MESH'}, axis_forward='Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, use_mesh_modifiers=False, mesh_smooth_type='OFF',
                             add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False)
    print('CROWD', len(made), '벌', flush=True)


def main():
    args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    if args:
        make(args[0], args[1])
        return
    with tempfile.TemporaryDirectory() as folder:
        todo, running = list(shape.KINDS), []
        while todo or running:
            while todo and len(running) < JOBS:
                running.append(subprocess.Popen([bpy.app.binary_path, '-b', '--python-exit-code', '1', '-P', os.path.abspath(__file__), '--', todo.pop(0), folder]))
            if running.pop(0).wait():
                sys.exit('관중 만들기 실패')
        gather(folder)


main()
