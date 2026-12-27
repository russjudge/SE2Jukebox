"""Turns Starline-Jukebox.glb into the Jukebox's game files. Runs inside Blender:
blender -b --factory-startup --python build_jukebox.py -- <work folder> <Content/Jukebox folder>

The model's own axes are the game's (x right, y up, the front looks along +z), in metres. It stands on the floor of
a 2.5 m cell with its back to the cell's rear side.

  block  the parts that never move, as FBX for Art/ModelBuilder: one material of our own ("JukeboxBody") and the
         game's clear glass for the window. The game draws it.
  life   the parts that move, and everything that glows: a mesh with one bone per moving part (JukeboxLife.mesh) and
         the model's two animations, sampled 30 times a second (JukeboxLife.anim). The plugin draws it.

The model's materials are flat colours and one picture. All of it goes onto one texture: the picture in the upper
part, one swatch per colour below it."""
import json, os, struct, sys
import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import game_files as gf

F = np.float32
WORK, CONTENT = sys.argv[sys.argv.index("--") + 1:][:2]
GLB = os.path.join(HERE, "..", "Starline-Jukebox.glb")
NAME, LIFE, BODY, GLASS, FRAME, SCREEN = "Jukebox250", "JukeboxLife", "JukeboxBody", "ClearGlass", "BrushedMetal", "JukeboxScreen"
PLACE = np.array([0.125, -1.125, -0.836], F)      # the model's origin in the block: on the floor, back to the rear side
MOVING = [4, 6, 7, 9, 10, 12, 13]             # nodes the animations move; bone 0 is everything else
WINDOW, GLOW, PICTURE = 1, {8, 10, 15}, {14, 17}  # material numbers: the acrylic pane, the lamps, the printed artwork
SIZE, ART, COLUMNS, SWATCH = 1024, 896, 9, 64     # texture: the picture in the top 896 rows, swatches in two rows below
FPS = 30
CLIPS = {"SelectAndLoad": "load", "PlayLoop": "play"}


# ---------------------------------------------------------------- the .glb
raw = open(GLB, "rb").read()
n = struct.unpack_from("<I", raw, 12)[0]
J, BIN = json.loads(raw[20:20 + n]), raw[20 + n + 8:]


def acc(i):
    a = J["accessors"][i]
    bv = J["bufferViews"][a["bufferView"]]
    comp = {5126: "f4", 5123: "u2", 5125: "u4", 5121: "u1"}[a["componentType"]]
    k = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[a["type"]]
    assert not bv.get("byteStride") or bv["byteStride"] == np.dtype(comp).itemsize * k
    return np.frombuffer(BIN, "<" + comp, a["count"] * k, bv.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(-1, k)


def matrix(t, r, s):
    x, y, z, w = r
    m = np.eye(4)
    m[:3, :3] = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                          [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                          [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]) * np.asarray(s)
    m[:3, 3] = t
    return m


def rest(node):
    return np.array(node.get("translation", (0, 0, 0)), float), np.array(node.get("rotation", (0, 0, 0, 1)), float), np.array(node.get("scale", (1, 1, 1)), float)


def uv_of(material, uv, count):
    """Where a vertex is on our texture (v runs down from the top)."""
    if material in PICTURE and uv is not None:
        return np.stack([uv[:, 0], uv[:, 1] * ART / SIZE], 1)
    c, r = material % COLUMNS, material // COLUMNS
    return np.tile(np.array([(c + 0.5) / COLUMNS, (ART + (r + 0.5) * SWATCH) / SIZE], F), (count, 1))


class Mesh:
    def __init__(self):
        self.co, self.nrm, self.uv, self.bone, self.tri, self.count = [], [], [], [], [], 0

    def add(self, co, nrm, uv, tri, bone=0):
        self.co.append(co), self.nrm.append(nrm), self.uv.append(uv), self.tri.append(tri + self.count)
        self.bone.append(np.full(len(co), bone, np.int32))
        self.count += len(co)

    def done(self):
        return [np.concatenate(x) for x in (self.co, self.nrm, self.uv, self.tri, self.bone)]


def pieces(co, tri):
    """The separate objects in one mesh: lists of triangle numbers. Corners at the same place count as joined."""
    _, where = np.unique(np.round(co, 5), axis=0, return_inverse=True)
    where = where.reshape(-1)
    group = np.arange(where.max() + 1)

    def top(i):
        while group[i] != i:
            group[i] = group[group[i]]
            i = group[i]
        return i
    for a, b, c in where[tri]:
        group[top(b)] = group[top(c)] = top(a)
    found = {}
    for n, corner in enumerate(where[tri[:, 0]]):
        found.setdefault(top(corner), []).append(n)
    return list(found.values())


# The selector keys on the front: each is a part of the model of its own, so that it lights up alone when the player
# aims at it. Key A1 (node 0) is pressed in by the model's animation; here it stays still like the other seven.
KEY_NODES, KEY_COLOURS, KEY_ROW = {0, 5}, {0, 12}, (-0.35, -0.305)       # red and blue; the height of the row in the block
keys = []
body, glass, life = Mesh(), Mesh(), Mesh()
for ni, node in enumerate(J["nodes"]):
    W = matrix(*rest(node))
    turn = np.linalg.inv(W[:3, :3]).T
    for pr in J["meshes"][node["mesh"]]["primitives"]:
        a = pr["attributes"]
        co = acc(a["POSITION"]) @ W[:3, :3].T + W[:3, 3] + PLACE
        nrm = acc(a["NORMAL"]) @ turn.T
        nrm /= np.linalg.norm(nrm, axis=1, keepdims=True) + 1e-12
        tri = acc(pr["indices"]).reshape(-1, 3).astype(np.int32)
        m = pr["material"]
        uv = uv_of(m, acc(a["TEXCOORD_0"]) if "TEXCOORD_0" in a else None, len(co))
        if ni in KEY_NODES and m in KEY_COLOURS:
            for piece in pieces(co, tri):
                used = np.unique(tri[piece])
                if KEY_ROW[0] < co[used, 1].min() and co[used, 1].max() < KEY_ROW[1]:
                    one = Mesh()
                    one.add(co[used], nrm[used], uv[used], np.searchsorted(used, tri[piece]).astype(np.int32))
                    keys.append(one.done())
                else:
                    body.add(co[used], nrm[used], uv[used], np.searchsorted(used, tri[piece]).astype(np.int32))
        elif m == WINDOW:
            glass.add(co, nrm, np.stack([co[:, 0] * 0.4 + 0.5, 0.5 - co[:, 1] * 0.4], 1), tri)
        elif ni in MOVING or m in GLOW:
            life.add(co, nrm, uv, tri, MOVING.index(ni) + 1 if ni in MOVING else 0)
        else:
            body.add(co, nrm, uv, tri)
body, glass, life = body.done(), glass.done(), life.done()


# ---------------------------------------------------------------- the display
# Not in the .glb: a small screen that says what is playing, on the deck to the left of the turntable. It leans back so
# that somebody standing in front of the jukebox looks straight at it. The game draws on the part named SCREEN, whose
# texture runs from edge to edge: u to the viewer's right, v down. 4 : 1, as its 512 x 128 pixels.
DISPLAY_X, DISPLAY_Z, DISPLAY_BACK = (-0.150, 0.080), -0.582, 0.010      # from, to; its front foot; how thick it is behind the top
SCREEN_W, SCREEN_H, RIM, LEAN, HOUSING = 0.22, 0.055, 0.005, np.radians(40), 5      # HOUSING: the material it borrows its colour from


def quad(mesh, corners, normal, uv):
    corners, normal = np.array(corners, F), np.array(normal, F)
    if np.dot(np.cross(corners[1] - corners[0], corners[2] - corners[0]), normal) < 0:
        corners, uv = corners[::-1], uv[::-1]
    mesh.add(corners, np.tile(normal, (4, 1)), np.array(uv, F), np.array([(0, 1, 2), (0, 2, 3)], np.int32))


def display(deck, low):
    """The housing (for the body) and the screen, as mesh arrays, and the box round both. deck: what its front foot
    stands on (the lip along the deck's front edge); low: the deck behind that, which its sides and back reach down to."""
    s, c = np.sin(LEAN), np.cos(LEAN)
    x0, x1 = DISPLAY_X
    up = lambda d: (deck + d * c, DISPLAY_Z - d * s)             # (y, z) at a distance up the leaning face
    (ty, tz), zb = up(SCREEN_H + 2 * RIM), up(SCREEN_H + 2 * RIM)[1] - DISPLAY_BACK
    dark = uv_of(HOUSING, None, 4)
    house, glass_ = Mesh(), Mesh()
    quad(house, [(x0, deck, DISPLAY_Z), (x1, deck, DISPLAY_Z), (x1, ty, tz), (x0, ty, tz)], (0, s, c), dark)        # the face
    quad(house, [(x0, ty, tz), (x1, ty, tz), (x1, ty, zb), (x0, ty, zb)], (0, 1, 0), dark)                          # top
    quad(house, [(x0, low, zb), (x1, low, zb), (x1, ty, zb), (x0, ty, zb)], (0, 0, -1), dark)                       # back
    for x, n in ((x0, -1), (x1, 1)):                                                                                # sides
        quad(house, [(x, deck, DISPLAY_Z), (x, ty, tz), (x, ty, zb), (x, deck, zb)], (n, 0, 0), dark)
        quad(house, [(x, low, DISPLAY_Z), (x, deck, DISPLAY_Z), (x, deck, zb), (x, low, zb)], (n, 0, 0), dark)
    out = np.array([0, s, c], F) * 0.0008                        # the screen lies just proud of the face
    (by, bz), (uy, uz) = up(RIM), up(RIM + SCREEN_H)
    quad(glass_, np.array([(x0 + RIM, by, bz), (x1 - RIM, by, bz), (x1 - RIM, uy, uz), (x0 + RIM, uy, uz)], F) + out, (0, s, c), [(0, 1), (1, 1), (1, 0), (0, 0)])
    return house.done(), glass_.done(), (np.array([x0, low, zb], F), np.array([x1, ty, DISPLAY_Z], F))


def surface_under(x, z, below):
    """The height of the highest face of the body that lies under a point and looks up."""
    co, tri = body[0], body[3]
    a, b, c = co[tri[:, 0]], co[tri[:, 1]], co[tri[:, 2]]
    n = np.cross(b - a, c - a)
    side = lambda p, q: (q[:, 0] - p[:, 0]) * (z - p[:, 2]) - (q[:, 2] - p[:, 2]) * (x - p[:, 0])
    s0, s1, s2 = side(a, b), side(b, c), side(c, a)
    inside = ((s0 >= 0) & (s1 >= 0) & (s2 >= 0)) | ((s0 <= 0) & (s1 <= 0) & (s2 <= 0))
    flat = np.abs(n[:, 1]) > 0.9 * np.linalg.norm(n, axis=1) + 1e-12
    y = (a[:, 1] + b[:, 1] + c[:, 1]) / 3
    found = y[inside & flat & (y < below)]
    if not len(found):
        raise SystemExit("no deck under the display")
    return float(found.max())


# the deck must be level under the whole display
DECKS = [surface_under(x, z, -0.05) for x in (DISPLAY_X[0] + 0.005, sum(DISPLAY_X) / 2, DISPLAY_X[1] - 0.005) for z in (DISPLAY_Z - 0.002, DISPLAY_Z - 0.05)]
print("DISPLAY deck heights", np.round(DECKS, 4).tolist())
DECK = max(DECKS)
housing, screen, DISPLAY_BOX = display(DECK, min(DECKS))
body = [np.concatenate([body[0], housing[0]]), np.concatenate([body[1], housing[1]]), np.concatenate([body[2], housing[2]]),
        np.concatenate([body[3], housing[3] + len(body[0])]), None]
print("DISPLAY on the deck at", round(DECK, 4), "box", DISPLAY_BOX[0].round(3), DISPLAY_BOX[1].round(3))
keys.sort(key=lambda k: k[0][:, 0].mean())
if len(keys) != 8:
    raise SystemExit("expected the 8 selector keys, found %d" % len(keys))
with open(os.path.join(WORK, "keys.json"), "w") as f:      # for make_definitions.py: where the player aims
    json.dump([{"lo": k[0].min(0).tolist(), "hi": k[0].max(0).tolist()} for k in keys], f)
print("KEYS", [(np.round(k[0].min(0), 3).tolist(), np.round(k[0].max(0), 3).tolist(), len(k[3])) for k in keys])
lo, hi = np.concatenate([body[0], life[0]]).min(0), np.concatenate([body[0], life[0]]).max(0)
print("BLOCK box", lo.round(3), hi.round(3), "triangles: body", len(body[3]), "glass", len(glass[3]), "life", len(life[3]))


# ---------------------------------------------------------------- textures
def srgb(c):
    c = np.asarray(c, F)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.maximum(c, 1e-6) ** (1 / 2.4) - 0.055)


def textures():
    png = os.path.join(WORK, "starline-atlas.png")
    bv = J["bufferViews"][J["images"][0]["bufferView"]]
    open(png, "wb").write(BIN[bv.get("byteOffset", 0):bv.get("byteOffset", 0) + bv["byteLength"]])
    img = bpy.data.images.load(png)
    w, h = img.size
    art = np.array(img.pixels[:], F).reshape(h, w, 4)[::-1]          # row 0 is the top
    rows = (np.arange(ART) + 0.5) * h / ART - 0.5
    a, k = np.clip(np.floor(rows).astype(int), 0, h - 1), (rows - np.floor(rows))[:, None, None].astype(F)
    art = art[a] * (1 - k) + art[np.clip(a + 1, 0, h - 1)] * k
    cols = (np.arange(SIZE) + 0.5) * w / SIZE - 0.5
    art = art[:, np.clip(np.round(cols).astype(int), 0, w - 1)]
    cm, nr = np.zeros((SIZE, SIZE, 4), F), np.tile(np.array([0.498, 0.498, 1, 0.5], F), (SIZE, SIZE, 1))
    glow = np.zeros((SIZE, SIZE), F)
    paper = J["materials"][14]["pbrMetallicRoughness"]
    cm[:ART, :, :3], cm[:ART, :, 3], nr[:ART, :, 3] = art[..., :3], paper["metallicFactor"], paper["roughnessFactor"]
    for i, m in enumerate(J["materials"]):
        p = m["pbrMetallicRoughness"]
        c, r = i % COLUMNS, i // COLUMNS
        y, x0, x1 = ART + r * SWATCH, round(c * SIZE / COLUMNS), round((c + 1) * SIZE / COLUMNS)
        cm[y:y + SWATCH, x0:x1, :3] = srgb(p.get("baseColorFactor", (1, 1, 1, 1))[:3])
        cm[y:y + SWATCH, x0:x1, 3] = p.get("metallicFactor", 1)
        nr[y:y + SWATCH, x0:x1, 3] = p.get("roughnessFactor", 1)
        if i in GLOW:
            glow[y:y + SWATCH, x0:x1] = 1
    one, none = np.ones_like(glow), np.zeros_like(glow)
    out = os.path.join(CONTENT, "Textures")
    os.makedirs(out, exist_ok=True)
    gf.write_dds(os.path.join(out, "Jukebox_cm.dds"), cm, True)
    gf.write_dds(os.path.join(out, "Jukebox_nr.dds"), nr, False)
    # red: no shadowing of its own, green: glow, blue: nothing takes the ship's paint, alpha: solid
    gf.write_dds(os.path.join(out, "Jukebox_on_add.dds"), np.stack([one, glow, none, one], -1), False)
    gf.write_dds(os.path.join(out, "Jukebox_off_add.dds"), np.stack([one, none, none, one], -1), False)
    return cm, nr, glow


# ---------------------------------------------------------------- Blender objects (for the FBX files and the pictures)
def B(v):       # the game's axes -> Blender's (z up, the front looks along -y)
    v = np.asarray(v)
    return np.stack([v[..., 0], -v[..., 2], v[..., 1]], -1)


def blender_mesh(name, parts):
    """parts: (mesh arrays, material). One object, one material slot per part."""
    co = np.concatenate([p[0][0] for p in parts])
    nrm = np.concatenate([p[0][1] for p in parts])
    uv = np.concatenate([p[0][2] for p in parts])
    tris, slot, at = [], [], 0
    for i, (p, _) in enumerate(parts):
        tris.append(p[3] + at), slot.append(np.full(len(p[3]), i, np.int32))
        at += len(p[0])
    tris, slot = np.concatenate(tris), np.concatenate(slot)
    me = bpy.data.meshes.new(name)
    me.from_pydata(B(co).tolist(), [], tris.tolist())
    for _, material in parts:
        me.materials.append(material)
    me.polygons.foreach_set("material_index", slot)
    me.polygons.foreach_set("use_smooth", np.ones(len(tris), bool))
    layer = me.uv_layers.new(name="UVMap")
    loops = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", loops)
    layer.uv.foreach_set("vector", np.stack([uv[loops, 0], 1 - uv[loops, 1]], 1).astype(F).reshape(-1))
    me.normals_split_custom_set_from_vertices(B(nrm).tolist())
    me.update()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def box(lo, hi):
    """A box with flat sides, as mesh arrays in the game's axes."""
    lo, hi = np.asarray(lo, F), np.asarray(hi, F)
    co, nrm, tri = [], [], []
    for axis in range(3):
        for side in (0, 1):
            u, v = (axis + 1) % 3, (axis + 2) % 3
            corners = []
            for a, b in ((0, 0), (1, 0), (1, 1), (0, 1)):
                c = np.zeros(3, F)
                c[axis], c[u], c[v] = (hi if side else lo)[axis], (hi if a else lo)[u], (hi if b else lo)[v]
                corners.append(c)
            if not side:
                corners.reverse()
            k = len(co)
            co += corners
            normal = np.zeros(3, F)
            normal[axis] = 1 if side else -1
            nrm += [normal] * 4
            tri += [(k, k + 1, k + 2), (k, k + 2, k + 3)]
    co = np.array(co)
    return [co, np.array(nrm), np.stack([co[:, 0] + co[:, 2], co[:, 1] + co[:, 2]], 1) * 0.8, np.array(tri, np.int32), None]


def scaffold():
    """The frame shown while the jukebox is being built: the edges of the box around it."""
    w, parts = 0.022, []
    for axis in range(3):
        u, v = (axis + 1) % 3, (axis + 2) % 3
        for a in (lo[u], hi[u] - w):
            for b in (lo[v], hi[v] - w):
                p, q = lo.copy(), hi.copy()
                p[u], q[u], p[v], q[v] = a, a + w, b, b + w
                parts.append(box(p, q))
    m = Mesh()
    for p in parts:
        m.add(p[0], p[1], p[2], p[3])
    return m.done()


def image(name, pixels, data):
    h, w = pixels.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.colorspace_settings.name = "Non-Color" if data else "sRGB"
    px = np.ones((h, w, 4), F)
    px[..., :pixels.shape[2]] = pixels
    img.pixels.foreach_set(px[::-1].reshape(-1))
    img.pack()
    return img


def materials(cm, nr, glow):
    """For the pictures only: the game uses its own materials, found by these names."""
    def new(name):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        m.use_backface_culling = True       # as the game draws it
        return m, next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED")

    def tex(m, img):
        t = m.node_tree.nodes.new("ShaderNodeTexImage")
        t.image, t.interpolation = img, "Closest"
        return t
    made = {}
    for name, lit in ((BODY, 0), (LIFE, 1)):
        m, b = new(name)
        link = m.node_tree.links.new
        c = tex(m, image(name + " colour", cm[..., :3], False))
        link(c.outputs[0], b.inputs["Base Color"])
        link(tex(m, image(name + " metal", cm[..., 3:].repeat(3, -1), True)).outputs[0], b.inputs["Metallic"])
        link(tex(m, image(name + " rough", nr[..., 3:].repeat(3, -1), True)).outputs[0], b.inputs["Roughness"])
        if lit:
            link(c.outputs[0], b.inputs["Emission Color"])
            times = m.node_tree.nodes.new("ShaderNodeMath")
            times.operation, times.inputs[1].default_value = "MULTIPLY", 4
            link(tex(m, image(name + " glow", glow[..., None].repeat(3, -1), True)).outputs[0], times.inputs[0])
            link(times.outputs[0], b.inputs["Emission Strength"])
        made[name] = m
    m, b = new(GLASS)
    b.inputs["Base Color"].default_value, b.inputs["Alpha"].default_value, b.inputs["Roughness"].default_value = (0.27, 0.71, 0.63, 1), 0.1, 0.1
    m.surface_render_method = "BLENDED"
    made[GLASS] = m
    m, b = new(SCREEN)
    b.inputs["Base Color"].default_value, b.inputs["Emission Color"].default_value, b.inputs["Emission Strength"].default_value = (0.02, 0.02, 0.02, 1), (1, 0.6, 0.15, 1), 0.6
    made[SCREEN] = m
    m, b = new(FRAME)
    b.inputs["Base Color"].default_value, b.inputs["Metallic"].default_value = (0.55, 0.56, 0.58, 1), 1
    made[FRAME] = m
    return made


def export(path, objects):
    bpy.context.view_layer.update()
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for o in bpy.context.view_layer.objects:
        o.select_set(o in objects)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(filepath=path, check_existing=False, use_selection=True, object_types={"MESH"}, use_custom_props=True,
                             apply_scale_options="FBX_SCALE_ALL", use_mesh_modifiers=True, mesh_smooth_type="OFF", add_leaf_bones=False, bake_anim=False)


# ---------------------------------------------------------------- the moving parts
def sample(anim):
    """Every bone's matrix in the block's space, frame by frame: where a vertex of the still model goes."""
    tracks, end = {}, 0.0
    for ch in anim["channels"]:
        s = anim["samplers"][ch["sampler"]]
        times, values = acc(s["input"])[:, 0].astype(float), acc(s["output"]).astype(float)
        tracks[(ch["target"]["node"], ch["target"]["path"])] = (times, values)
        end = max(end, times[-1])
    frames = int(round(end * FPS)) + 1

    def at(node, path, t, otherwise):
        if (node, path) not in tracks:
            return otherwise
        times, values = tracks[(node, path)]
        if len(times) == 1:
            return values[0]
        i = int(np.clip(np.searchsorted(times, t, "right") - 1, 0, len(times) - 2))
        k = float(np.clip((t - times[i]) / (times[i + 1] - times[i]), 0, 1))
        a, b = values[i], values[i + 1]
        if path == "rotation":
            if np.dot(a, b) < 0:
                b = -b
            q = a * (1 - k) + b * k
            return q / np.linalg.norm(q)
        return a * (1 - k) + b * k

    move, back = np.eye(4), np.eye(4)
    move[:3, 3], back[:3, 3] = PLACE, -PLACE
    out = np.zeros((frames, len(MOVING) + 1, 12), F)
    for f in range(frames):
        out[f, 0] = np.eye(4)[:3].reshape(-1)
        for b, ni in enumerate(MOVING):
            t0, r0, s0 = rest(J["nodes"][ni])
            now = matrix(at(ni, "translation", f / FPS, t0), at(ni, "rotation", f / FPS, r0), at(ni, "scale", f / FPS, s0))
            out[f, b + 1] = (move @ now @ np.linalg.inv(matrix(t0, r0, s0)) @ back)[:3].reshape(-1)
    return frames, out


def write_life(clips):
    co, nrm, uv, tri, bone = life
    tan = np.cross(nrm, [0.3, 0.5, 0.81])
    tan /= np.linalg.norm(tan, axis=1, keepdims=True)
    weights = np.zeros((len(co), 8), F)
    weights[:, 0], weights[:, 4] = bone, 1
    rows = np.concatenate([co, nrm, tan, np.ones((len(co), 1)), uv, weights], 1).astype("<f4")
    names = ["Cabinet"] + [J["nodes"][i]["name"] for i in MOVING]
    with open(os.path.join(WORK, LIFE + ".mesh"), "wb") as f:
        f.write(struct.pack("<2i", len(names), 1))
        for name in names:      # every bone starts at the block's origin, so a bone's matrix is the whole movement
            s = name.encode()
            f.write(struct.pack("<i", len(s)) + s + struct.pack("<i3f", -1, 0, 0, 0))
        idx = tri[:, [0, 2, 1]].astype("<i4")      # the game winds its triangles clockwise
        f.write(struct.pack("<2i", len(rows), idx.size))
        f.write(rows.tobytes())
        f.write(idx.tobytes())
    with open(os.path.join(CONTENT, LIFE + ".anim"), "wb") as f:
        f.write(struct.pack("<2if", len(names), len(clips), FPS))
        for name, (frames, data) in clips.items():
            s = name.encode()
            f.write(struct.pack("<i", len(s)) + s + struct.pack("<i", frames))
            f.write(data.astype("<f4").tobytes())
    print("LIFE bones", len(names), "triangles", len(tri), "clips", {k: v[0] for k, v in clips.items()})


def posed(pose):
    """The moving parts as one frame of a clip puts them."""
    co, nrm, uv, tri, bone = life
    m = pose.reshape(-1, 3, 4)[bone]
    return [np.einsum("nij,nj->ni", m[:, :, :3], co) + m[:, :, 3], np.einsum("nij,nj->ni", m[:, :, :3], nrm), uv, tri, bone]


# ---------------------------------------------------------------- pictures
def studio(scene, middle, reach):
    from mathutils import Vector
    cam = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    cam.data.lens = 85
    scene.collection.objects.link(cam)
    scene.camera = cam
    for at, power, size, colour in (((-0.5, -1.1, 0.9), 14, 0.5, (1, 0.97, 0.93)), ((1.2, -0.2, 0.5), 9, 0.6, (0.9, 0.95, 1)), ((0.1, 0.4, 1.3), 9, 0.6, (1, 1, 1)), ((0.2, 1.2, 0.4), 8, 0.6, (1, 1, 1))):
        li = bpy.data.lights.new("Light", "AREA")
        li.energy, li.size, li.color = power * reach * reach * 6, size * reach * 4, colour
        o = bpy.data.objects.new("Light", li)
        o.location = Vector(middle) + Vector(at) * reach * 1.3
        o.rotation_euler = (-Vector(at)).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(o)
    world = bpy.data.worlds.new("World")
    world.use_nodes = True
    for x in world.node_tree.nodes:
        if x.type == "BACKGROUND":
            x.inputs[0].default_value, x.inputs[1].default_value = (0.5, 0.55, 0.62, 1), 0.55
    scene.world = world
    return cam


def shoot(scene, cam, middle, view, reach, path, w, h):
    from mathutils import Vector
    v = Vector(view).normalized()
    cam.location, cam.rotation_euler = Vector(middle) + v * reach, (-v).to_track_quat("-Z", "Y").to_euler()
    r = scene.render
    r.engine, r.film_transparent, r.resolution_x, r.resolution_y, r.resolution_percentage = "BLENDER_EEVEE", True, w, h, 100
    r.image_settings.file_format, r.image_settings.color_mode, r.filepath = "PNG", "RGBA", path
    scene.view_settings.view_transform = "Standard"
    bpy.ops.render.render(write_still=True)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    os.makedirs(WORK, exist_ok=True)
    cm, nr, glow = textures()
    mats = materials(cm, nr, glow)

    whole = blender_mesh(NAME, [(body, mats[BODY]), (glass, mats[GLASS]), (screen, mats[SCREEN])])
    whole["SECTION"] = "Jukebox"
    buttons = []
    for i, k in enumerate(keys):
        b = blender_mesh("Key%d" % (i + 1), [(k, mats[BODY])])
        b["SECTION"] = "Key%d" % (i + 1)     # what lights up when the player aims at this key
        buttons.append(b)
    frame = blender_mesh("Scaffold", [(scaffold(), mats[FRAME])])
    frame["GROUP"] = "Scaffold"
    for sub, suffix, objects in (("NonFractured", "", [whole] + buttons), ("Fractured", "_Fractured", [whole, frame] + buttons), ("Deformed", "_Deformed", [whole] + buttons)):
        export(os.path.join(WORK, "fbx", sub, NAME + suffix + ".fbx"), objects)

    clips = {CLIPS[a["name"]]: sample(a) for a in J["animations"]}
    write_life(clips)
    # Nothing that moves may pass through the display. If something does, say where the deck is free.
    swept = np.concatenate([posed(data[f])[0] for frames, data in clips.values() for f in range(frames)])
    low = swept[(swept[:, 1] < DISPLAY_BOX[1][1] + 0.004) & (swept[:, 1] > DISPLAY_BOX[0][1] + 0.004)]
    if np.all((low > DISPLAY_BOX[0] - 0.004) & (low < DISPLAY_BOX[1] + 0.004), axis=1).any():
        print("DISPLAY free deck (. free, # passed through), x from -0.17 to 0.42 in steps of 2 cm, rows z from -0.54 back to -0.80:")
        for z in np.arange(-0.54, -0.80, -0.02):
            print("DISPLAY %.2f " % z + "".join("#" if ((low[:, 0] >= x) & (low[:, 0] < x + 0.02) & (low[:, 2] <= z) & (low[:, 2] > z - 0.02)).any() else "." for x in np.arange(-0.17, 0.42, 0.02)))
        raise SystemExit("the display is in the way of the mechanism")
    print("DISPLAY clear of the mechanism")

    # Pictures: as it stands idle, while it loads, and playing; from the front, and from behind to look for holes.
    preview = os.path.join(WORK, "preview")
    os.makedirs(preview, exist_ok=True)
    middle = B((lo + hi) / 2)
    cam = studio(scene, middle, 1.0)
    frame.hide_render = True
    shots = [("idle", clips["load"][1][0]), ("loading", clips["load"][1][clips["load"][0] * 2 // 3]), ("playing", clips["play"][1][0])]
    for name, pose in shots:
        ob = blender_mesh("pose", [(posed(pose), mats[LIFE])])
        shoot(scene, cam, middle, (0.45, -0.95, 0.3), 7.5, os.path.join(preview, name + ".png"), 700, 900)
        if name == "playing":
            shoot(scene, cam, middle + B((0, 0.35, 0)), (0.25, -0.95, 0.35), 3.2, os.path.join(preview, "mechanism.png"), 900, 700)
            shoot(scene, cam, middle, (-0.5, 0.9, 0.35), 7.5, os.path.join(preview, "back.png"), 700, 900)
            shoot(scene, cam, middle, (0.62, -0.93, 0.5), 8.2, os.path.join(preview, "icon.png"), 200, 200)
        else:
            bpy.data.objects.remove(ob)
    img = bpy.data.images.load(os.path.join(preview, "icon.png"))
    px = np.array(img.pixels[:], F).reshape(200, 200, 4)[::-1]
    open(os.path.join(WORK, "icon.raw"), "wb").write(np.clip(np.round(px * 255), 0, 255).astype(np.uint8).tobytes())
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(WORK, NAME + ".blend"))


main()
