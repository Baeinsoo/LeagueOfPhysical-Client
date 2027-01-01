"""장독 와장창 경기장(도깨비 마을 리그 경기)의 그림과 돌문 모델을 만든다.

실행:  blender -b -P Tools/Blender/brickwall_stage.py
원본:  Tools/Blender/brickwall_stage_src/ (하늘, 돌문과 높이 지도, 받침대 무늬, 리그 로고)
출력:  Assets/Resources/TriGrab/Stage/

리그 로고를 바꾸려면 원본 emblem.png만 바꾸고 다시 돌린다 — 깃발, 전광판, 돌문의 로고가 함께 바뀐다.
"""
import bpy, bmesh, math, os
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, 'brickwall_stage_src')
RES = os.path.join(HERE, '..', '..', 'Assets', 'Resources')
OUT = os.path.join(RES, 'TriGrab', 'Stage')
FONT = os.path.join(HERE, '..', '..', 'Assets', 'UI', 'Theme', 'Fonts', 'BlackHanSans-Regular.ttf')

NAVY, YELLOW, WHITE = (35, 52, 120), (240, 186, 74), (244, 246, 255)
#  TriGrabPalette의 좌석 색과 같은 값(시험이 맞는지 본다).
SEATS = ['FF9F1C', 'C77DFF', '4CC9F0', 'F15BB5', '90BE6D', 'E9C46A', 'FF6B6B', 'F8F9FA']


def load(name):
    """(높이, 너비, 3) 0~1, 첫 줄이 맨 위."""
    im = bpy.data.images.load(os.path.join(SRC, name))
    w, h = im.size
    a = np.empty(w * h * 4, np.float32)
    im.pixels.foreach_get(a)
    return a.reshape(h, w, 4)[::-1, :, :3].copy()


def save(path, a, quality=90):
    h, w = a.shape[:2]
    if a.shape[2] == 3:
        a = np.concatenate([a, np.ones((h, w, 1), a.dtype)], 2)
    im = bpy.data.images.new('out', w, h, alpha=True)
    im.pixels.foreach_set(np.clip(a[::-1], 0, 1).astype(np.float32).ravel())
    im.filepath_raw = path
    im.file_format = 'JPEG' if path.endswith('.jpg') else 'PNG'
    im.save(quality=quality)


def resize(a, w, h):
    """넓이 평균에 가까운 줄이기: 먼저 흐리고 두 방향 보간으로 뽑는다."""
    sh, sw = a.shape[:2]
    for axis, scale in ((0, sh / h), (1, sw / w)):
        r = int(scale)
        if r > 1:
            a = sum(np.roll(a, k - r // 2, axis) for k in range(r)) / r
    y = np.clip((np.arange(h) + .5) * sh / h - .5, 0, sh - 1)
    x = np.clip((np.arange(w) + .5) * sw / w - .5, 0, sw - 1)
    y0, x0 = y.astype(int), x.astype(int)
    y1, x1 = np.minimum(y0 + 1, sh - 1), np.minimum(x0 + 1, sw - 1)
    fy, fx = (y - y0)[:, None, None], (x - x0)[None, :, None]
    return ((a[y0][:, x0] * (1 - fx) + a[y0][:, x1] * fx) * (1 - fy)
            + (a[y1][:, x0] * (1 - fx) + a[y1][:, x1] * fx) * fy)


def rgb(c):
    if isinstance(c, str):
        c = [int(c[i:i + 2], 16) for i in (0, 2, 4)]
    return np.array(c, np.float32) / 255


def calm(a, keep):
    """채도를 keep배로 낮춘다."""
    grey = (a * np.array([.3, .59, .11], np.float32)).sum(2, keepdims=True)
    return grey + (a - grey) * keep


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def paste(canvas, mask, cx, cy, width, color):
    """로고 마스크를 (cx, cy) 가운데, 너비 width로 찍는다."""
    rows = np.where(mask.max(1) > .5)[0]
    mask = mask[rows[0]:rows[-1] + 1]
    m = resize(mask[:, :, None], width, int(width * mask.shape[0] / mask.shape[1]))
    h = m.shape[0]
    y, x = int(cy - h / 2), int(cx - width / 2)
    part = canvas[y:y + h, x:x + width]
    part[:] = part * (1 - m) + rgb(color) * m


def emblem_mask():
    m = load('emblem.png')[:, :, 0]
    return smooth(.25, .75, m)


# ── 그림 ─────────────────────────────────────────────

def sky():
    a = calm(load('sky.jpg'), .78)
    #  옆으로 이어 붙일 때 이음매가 안 보이게 양 끝을 서로 섞는다.
    w, k = a.shape[1], 60
    t = np.linspace(.5, 1, k)[None, :, None]
    left, right = a[:, :k].copy(), a[:, w - k:].copy()
    a[:, :k] = left * t + right[:, ::-1] * (1 - t)
    a[:, w - k:] = right * t[:, ::-1] + left[:, ::-1] * (1 - t[:, ::-1])
    save(os.path.join(OUT, 'Sky.jpg'), resize(a, 2048, 1024), 92)


def stone():
    save(os.path.join(OUT, 'Carve.jpg'), resize(calm(load('carve.jpg'), .8) * 1.12, 1024, 512))


def floor():
    """판석(사방으로 이어진다): 칸마다 점 하나를 흩뿌리고 가장 가까운 점의 땅으로 나눈다."""
    n, cells = 1024, 10
    rng = np.random.default_rng(7)
    jitter = rng.uniform(.14, .86, (cells, cells, 2))
    shade = rng.uniform(-1, 1, (cells, cells))
    warm = rng.uniform(-1, 1, (cells, cells))
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32) / n * cells
    cy, cx = yy.astype(int), xx.astype(int)
    d1 = np.full((n, n), 9., np.float32)
    d2, tone, hue = d1.copy(), np.zeros((n, n)), np.zeros((n, n))
    for oy in (-1, 0, 1):
        for ox in (-1, 0, 1):
            gy, gx = (cy + oy) % cells, (cx + ox) % cells
            p = jitter[gy, gx]
            d = np.hypot(yy - (cy + oy + p[:, :, 0]), xx - (cx + ox + p[:, :, 1]))
            near = d < d1
            d2 = np.where(near, d1, np.minimum(d2, d))
            tone, hue = np.where(near, shade[gy, gx], tone), np.where(near, warm[gy, gx], hue)
            d1 = np.minimum(d1, d)
    edge = d2 - d1
    wave = np.arange(n) / n * 2 * math.pi
    blotch = np.sin(3 * wave)[:, None] * np.sin(2 * wave + 1)[None] + .6 * np.sin(5 * wave + 2)[:, None] * np.sin(7 * wave)[None]
    base = rgb((139, 150, 188))[None, None] * (1 + .055 * tone + .03 * blotch)[:, :, None]
    base = base + hue[:, :, None] * np.array([.012, 0, -.012])
    line = (1 - smooth(.012, .045, edge))[:, :, None]
    bevel = (smooth(.035, .07, edge) - smooth(.07, .14, edge))[:, :, None]
    a = base * (1 + .05 * bevel) * (1 - line) + rgb((96, 104, 146)) * line
    save(os.path.join(OUT, 'Floor.jpg'), a)


def cloth(mask):
    """깃발 두 칸: 왼쪽 남색, 오른쪽 노랑."""
    a = np.zeros((512, 512, 3), np.float32)
    for i, (ground, mark, trim) in enumerate(((NAVY, WHITE, YELLOW), (YELLOW, NAVY, NAVY))):
        part = a[:, i * 256:(i + 1) * 256]
        part[:] = rgb(ground)
        part[:] *= np.linspace(1.06, .94, 512)[:, None, None]
        part[:, :12] = part[:, -12:] = rgb(trim)
        part[:22] = rgb(trim)
        paste(a, mask, i * 256 + 128, 200, 200, mark)
    save(os.path.join(OUT, 'Cloth.png'), a)


def board(mask):
    a = np.zeros((512, 1024, 3), np.float32)
    yy, xx = np.mgrid[0:512, 0:1024].astype(np.float32)
    glow = np.exp(-(((xx - 512) / 420) ** 2 + ((yy - 250) / 260) ** 2))[:, :, None]
    a[:] = rgb((26, 40, 104)) * (1 - glow) + rgb((52, 78, 168)) * glow
    for side in (-1, 1):
        for k, color in enumerate(((240, 186, 74), (226, 132, 74), (150, 110, 190))):
            u = (xx - 512) * side
            along = u - (512 - yy) * .5
            band = (along > 250 + k * 58) & (along < 292 + k * 58) & (yy > 330)
            a[band] = rgb(color) * .9
    paste(a, mask, 512, 236, 560, WHITE)
    a[(np.arange(512) % 6) == 0] *= .93
    save(os.path.join(OUT, 'Board.png'), a)


def digits():
    """숫자 1~8을 하나씩 그려 마스크로 돌려준다."""
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'FLAT'
    sc.display.shading.color_type = 'SINGLE'
    sc.display.shading.single_color = (1, 1, 1)
    sc.view_settings.view_transform = 'Standard'
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = 256
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
    cam.data.type, cam.data.ortho_scale = 'ORTHO', 1
    cam.location = (0, 0, 5)
    sc.collection.objects.link(cam)
    sc.camera = cam
    font = bpy.data.fonts.load(FONT)
    out = []
    for i in range(8):
        cu = bpy.data.curves.new('d', 'FONT')
        cu.body, cu.font, cu.size = str(i + 1), font, .82
        ob = bpy.data.objects.new('d', cu)
        sc.collection.objects.link(ob)
        bpy.context.view_layer.update()
        box = np.array(ob.bound_box)
        ob.location = (-(box[:, 0].min() + box[:, 0].max()) / 2, -(box[:, 1].min() + box[:, 1].max()) / 2, 0)
        path = os.path.join(bpy.app.tempdir, 'd%d.png' % i)
        sc.render.filepath = path
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(path)
        a = np.array(im.pixels[:], np.float32).reshape(256, 256, 4)[::-1, :, 3]
        out.append(a)
        bpy.data.objects.remove(ob)
    return out


def seats():
    """자리 번호 판 여덟 칸(4 x 2, 왼쪽 위가 1번). 흰 테두리는 둥근 판 가장자리까지."""
    a = np.zeros((512, 1024, 3), np.float32)
    yy, xx = np.mgrid[0:256, 0:256].astype(np.float32)
    r = np.hypot(xx - 127.5, yy - 127.5) / 128
    inside = (1 - smooth(.83, .85, r))[:, :, None]
    for i, mask in enumerate(digits()):
        cell = rgb(WHITE) * (1 - inside) + rgb(SEATS[i]) * inside
        #  밝은 판(8번)에서도 숫자가 보이게 남색으로 쓴다.
        ink = NAVY if i in (5, 7) else WHITE
        cell = cell * (1 - mask[:, :, None]) + rgb(ink) * mask[:, :, None]
        y, x = i // 4 * 256, i % 4 * 256
        a[y:y + 256, x:x + 256] = cell
    save(os.path.join(OUT, 'Seats.png'), a)


# ── 돌문 ─────────────────────────────────────────────

GATE_SIZE, GATE_RELIEF, GATE_BACK, GRID = 3.2, .44, .6, 120


def gate(mask):
    pic, depth = load('gate.jpg'), load('gate_depth.jpg')[:, :, 0]
    green = (pic[:, :, 1] > pic[:, :, 0] + .25) & (pic[:, :, 1] > pic[:, :, 2] + .25)
    solid = ~green
    #  문에 그려진 로고를 지우고(널빤지는 세로 무늬라 아래쪽을 옮겨 온다) 리그 로고를 찍는다.
    h, w = solid.shape
    y0, y1, x0, x1 = int(.56 * h), int(.74 * h), int(.35 * w), int(.65 * w)
    span = y1 - y0
    slit = np.zeros((h, w), bool)
    slit[:, int(.494 * w):int(.508 * w)] = True
    from_y = slice(int(.75 * h), int(.9 * h))
    pic[y0:y1, x0:x1] = resize(pic[from_y, x0:x1], x1 - x0, span)
    paste(pic, mask, w * .5, h * .655, int(.34 * w), YELLOW)
    pic[y0:y1][slit[y0:y1]] = rgb((255, 214, 96))
    depth[y0:y1, x0:x1] = resize(depth[from_y, x0:x1, None], x1 - x0, span)[:, :, 0]
    #  초록 바탕으로 색이 번지지 않게 가장자리 색을 바깥으로 넓힌다.
    a = calm(pic, .86)
    known = solid.copy()
    for _ in range(3):
        known &= np.roll(known, 1, 0) & np.roll(known, -1, 0) & np.roll(known, 1, 1) & np.roll(known, -1, 1)
    for _ in range(26):
        total, count = np.zeros_like(a), np.zeros((h, w, 1))
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            k = np.roll(known, (dy, dx), (0, 1))[:, :, None]
            total += np.roll(a, (dy, dx), (0, 1)) * k
            count += k
        fill = (~known) & (count[:, :, 0] > 0)
        a[fill] = (total / np.maximum(count, 1))[fill]
        known |= fill
    a[~known] = rgb((110, 120, 165))
    save(os.path.join(OUT, 'Gate.jpg'), resize(a, 1024, 1024))

    #  높이 지도를 격자로 떠서 부조를 만들고, 가장자리를 뒤로 내려 두께를 준다.
    step = w / GRID
    bottom = np.where(solid.any(1))[0].max()
    soft = depth.copy()
    for axis in (0, 1):
        soft = sum(np.roll(soft, k, axis) for k in range(-3, 4)) / 7
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new('UVMap')
    verts = {}

    def vert(i, j):
        if (i, j) not in verts:
            px, py = min(i * step, w - 1), min(j * step, h - 1)
            z = soft[int(py), int(px)] * GATE_RELIEF
            verts[i, j] = bm.verts.new((-(px / w - .5) * GATE_SIZE, (bottom - py) / h * GATE_SIZE, z))
        return verts[i, j]

    for j in range(GRID):
        for i in range(GRID):
            if solid[int((j + .5) * step), int((i + .5) * step)]:
                bm.faces.new((vert(i + 1, j), vert(i + 1, j + 1), vert(i, j + 1), vert(i, j)))
    rim = [e for e in bm.edges if e.is_boundary]
    loop = {v: [e.other_vert(v) for e in rim if v in e.verts] for v in {v for e in rim for v in e.verts}}
    for _ in range(4):
        moved = {v: (v.co + sum((o.co for o in near), v.co * 0) / len(near)) / 2 for v, near in loop.items()}
        for v, co in moved.items():
            v.co = co
    for v in bm.verts:
        v.co.y = max(0, v.co.y)
    back = bmesh.ops.extrude_edge_only(bm, edges=rim)['geom']
    for v in back:
        if isinstance(v, bmesh.types.BMVert):
            v.co.z = -GATE_BACK
    bm.normal_update()
    for f in bm.faces:
        f.smooth = True
        for l in f.loops:
            l[uv].uv = (.5 - l.vert.co.x / GATE_SIZE, 1 - (bottom / h - l.vert.co.y / GATE_SIZE))
    me = bpy.data.meshes.new('Gate')
    bm.to_mesh(me)
    ob = bpy.data.objects.new('Gate', me)
    bpy.context.scene.collection.objects.link(ob)
    mod = ob.modifiers.new('less', 'DECIMATE')
    mod.ratio = .3
    dg = bpy.context.evaluated_depsgraph_get()
    thin = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    ob.modifiers.clear()
    ob.data = thin
    me = thin
    for p in me.polygons:
        p.use_smooth = True
    me.materials.append(bpy.data.materials.new('Gate'))
    front = sum(1 for p in me.polygons if p.normal.z > .3)
    print('GATE tris', sum(len(p.vertices) - 2 for p in me.polygons), 'front', front, 'of', len(me.polygons))
    return ob


def export(ob):
    #  유니티에서 높이가 y, 앞이 +z가 되게 눕힌 뒤 내보낸다.
    for v in ob.data.vertices:
        x, y, z = v.co
        v.co = (-x, z, y)
    ob.data.update()
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, 'Gate.fbx'), use_selection=True, object_types={'MESH'},
                             axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
                             use_mesh_modifiers=False, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False,
                             path_mode='STRIP', embed_textures=False)


def preview(ob, path):
    """돌문 회색 모델을 정면과 45도에서 본다."""
    sc = bpy.context.scene
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.single_color = (.6, .62, .7)
    sc.display.shading.show_cavity = True
    sc.render.resolution_x = sc.render.resolution_y = 700
    sc.camera.data.ortho_scale = 4
    shots = []
    for yaw in (0, 45, 80):
        r = math.radians(yaw)
        from mathutils import Matrix, Vector
        eye = Vector((math.sin(r) * 9, 2.4, math.cos(r) * 9))
        to = Vector((0, 1.55, 0))
        z = (eye - to).normalized()
        x = Vector((0, 1, 0)).cross(z).normalized()
        y = z.cross(x)
        sc.camera.matrix_world = Matrix((x, y, z)).transposed().to_4x4()
        sc.camera.location = eye
        sc.render.filepath = path % yaw
        bpy.ops.render.render(write_still=True)


for o in list(bpy.data.objects):
    bpy.data.objects.remove(o)
os.makedirs(OUT, exist_ok=True)
mark = emblem_mask()
sky(); stone(); floor(); cloth(mark); board(mark); seats()
model = gate(mark)
if os.environ.get('PREVIEW'):
    preview(model, os.environ['PREVIEW'] + '/gate_%d.png')
export(model)
