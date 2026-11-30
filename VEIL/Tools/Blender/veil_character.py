# VEIL — personagem 3D do jogador + animações (Blender em modo background, sem interface)
#   blender -b --factory-startup --python veil_character.py -- <pasta de saída> [pasta de pré-visualizações] [clips,separados,por,vírgula]
# Gera: Character.fbx (malha com pele + esqueleto Humanoid com nomes Mixamo), um FBX por animação
# (só esqueleto, "in place") e VEIL_rig.json (velocidades nativas, para os pés não deslizarem no Unity).
import bpy, math, json, os, sys
from mathutils import Vector, Quaternion, Matrix

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = argv[0]
PREVIEW = argv[1] if len(argv) > 1 else ''
ONLY = set(a for a in argv[2].split(',') if a) if len(argv) > 2 else None
FPS = 30

# =====================================================================================  espaço da personagem
# Blender: a personagem olha para -Y, Z para cima, a esquerda dela é +X.
RIGHT = Vector((-1.0, 0.0, 0.0)); FWD = Vector((0.0, -1.0, 0.0)); UP = Vector((0.0, 0.0, 1.0))
def rad(d): return math.radians(d)
def fwd_tilt(d): return Quaternion(RIGHT, -rad(d))   # inclina "cima" para a frente (e "frente" para baixo)
def yaw_left(d): return Quaternion(UP, rad(d))        # roda para a esquerda
def roll_right(d): return Quaternion(FWD, rad(d))     # inclina "cima" para a direita da personagem
def eul(p=0.0, y=0.0, r=0.0): return yaw_left(y) @ fwd_tilt(p) @ roll_right(r)
def twist(s, d): return Quaternion(Vector((float(s), 0.0, 0.0)), rad(d))
def smooth(x): x = max(0.0, min(1.0, x)); return x * x * (3 - 2 * x)

# =====================================================================================  esqueleto (T-pose, metros)
def side_bones(s, n):
    X = lambda x: x * s
    return [
        (n + 'Shoulder', 'Spine2', (X(0.035), 0.0, 1.445), (X(0.165), 0.01, 1.455)),
        (n + 'Arm', n + 'Shoulder', (X(0.165), 0.01, 1.455), (X(0.445), 0.01, 1.455)),
        (n + 'ForeArm', n + 'Arm', (X(0.445), 0.01, 1.455), (X(0.705), 0.0, 1.455)),
        (n + 'Hand', n + 'ForeArm', (X(0.705), 0.0, 1.455), (X(0.79), -0.005, 1.455)),
        (n + 'UpLeg', 'Hips', (X(0.092), 0.0, 0.94), (X(0.10), -0.005, 0.515)),
        (n + 'Leg', n + 'UpLeg', (X(0.10), -0.005, 0.515), (X(0.102), 0.015, 0.09)),
        (n + 'Foot', n + 'Leg', (X(0.102), 0.015, 0.09), (X(0.105), -0.115, 0.025)),
        (n + 'ToeBase', n + 'Foot', (X(0.105), -0.115, 0.025), (X(0.107), -0.19, 0.02)),
    ]

BONES = [
    ('Hips', None, (0, 0, 0.985), (0, 0, 1.085)),
    ('Spine', 'Hips', (0, 0, 1.085), (0, 0.005, 1.205)),
    ('Spine1', 'Spine', (0, 0.005, 1.205), (0, 0.01, 1.325)),
    ('Spine2', 'Spine1', (0, 0.01, 1.325), (0, 0.012, 1.47)),
    ('Neck', 'Spine2', (0, 0.012, 1.47), (0, 0.0, 1.575)),
    ('Head', 'Neck', (0, 0.0, 1.575), (0, -0.01, 1.80)),
] + side_bones(1, 'Left') + side_bones(-1, 'Right')
BONE = {b[0]: b for b in BONES}
SIDES = ((1, 'Left', 'L'), (-1, 'Right', 'R'))

# Segmentos usados para os pesos da pele (a anca "cobre" a bacia toda)
WSEG = {b[0]: (Vector(b[2]), Vector(b[3])) for b in BONES}
WSEG['Hips'] = (Vector((0, 0.01, 0.86)), Vector((0, 0.0, 1.085)))
WSEG['Head'] = (Vector((0, 0.0, 1.60)), Vector((0, -0.01, 1.76)))

# =====================================================================================  materiais
MATS = {
    'VEIL_Suit':    ((0.085, 0.095, 0.115, 1), 0.85, 0.0),
    'VEIL_Vest':    ((0.16, 0.165, 0.15, 1), 0.75, 0.0),
    'VEIL_Gear':    ((0.055, 0.058, 0.06, 1), 0.6, 0.0),
    'VEIL_Boots':   ((0.065, 0.055, 0.048, 1), 0.55, 0.0),
    'VEIL_Sole':    ((0.025, 0.025, 0.027, 1), 0.9, 0.0),
    'VEIL_Gloves':  ((0.045, 0.045, 0.05, 1), 0.5, 0.0),
    'VEIL_Mask':    ((0.05, 0.053, 0.06, 1), 0.9, 0.0),
    'VEIL_Skin':    ((0.78, 0.58, 0.46, 1), 0.55, 0.0),
    'VEIL_Accent':  ((0.72, 0.07, 0.07, 1), 0.7, 0.0),
    'VEIL_Eyes':    ((0.02, 0.02, 0.025, 1), 0.15, 0.0),
    'VEIL_Metal':   ((0.55, 0.56, 0.58, 1), 0.3, 1.0),
}

# =====================================================================================  construção da malha
class MeshBuilder:
    def __init__(self):
        self.verts, self.faces, self.parts, self.mats = [], [], [], []

    def mat(self, name):
        if name not in self.mats: self.mats.append(name)
        return self.mats.index(name)

    def part(self, rule, fn):
        start = len(self.verts)
        fn()
        self.parts.append((start, len(self.verts), rule))

    def loft(self, rings, segs, mat, cap0=True, cap1=True, bulge=0.35):
        """rings: (centro, eixo_u, eixo_v, raio_u, raio_v, expoente superelipse)."""
        m = self.mat(mat)
        t = (rings[-1][0] - rings[0][0]).normalized()
        flip = rings[0][1].cross(rings[0][2]).dot(t) < 0
        rows = []
        for (c, au, av, ru, rv, e) in rings:
            row = []
            for j in range(segs):
                a = 2 * math.pi * j / segs
                ca, sa = math.cos(a), math.sin(a)
                x = math.copysign(abs(ca) ** (2.0 / e), ca)
                y = math.copysign(abs(sa) ** (2.0 / e), sa)
                row.append(len(self.verts))
                self.verts.append(c + au * (ru * x) + av * (rv * y))
            rows.append(row)
        L = [0.0]
        for i in range(1, len(rings)): L.append(L[-1] + (rings[i][0] - rings[i - 1][0]).length)
        for i in range(len(rings) - 1):
            for j in range(segs):
                j2 = (j + 1) % segs
                q = [rows[i][j], rows[i][j2], rows[i + 1][j2], rows[i + 1][j]]
                uv = [(j / segs, L[i]), ((j + 1) / segs, L[i]), ((j + 1) / segs, L[i + 1]), (j / segs, L[i + 1])]
                if flip: q.reverse(); uv.reverse()
                self.faces.append((q, m, uv))

        def cap(ri, outward):
            c, au, av, ru, rv, e = rings[ri]
            ci = len(self.verts)
            self.verts.append(c + outward * (bulge * min(ru, rv)))
            row = rows[ri]
            for j in range(segs):
                j2 = (j + 1) % segs
                tri = [ci, row[j], row[j2]]
                # normal de (c, j, j2) ~ au x av  → tem de apontar para "outward"
                if (au.cross(av)).dot(outward) < 0: tri = [ci, row[j2], row[j]]
                a1 = 2 * math.pi * j / segs; a2 = 2 * math.pi * (j + 1) / segs
                uvm = {ci: (0.5, 0.5), row[j]: (0.5 + 0.5 * math.cos(a1), 0.5 + 0.5 * math.sin(a1)),
                       row[j2]: (0.5 + 0.5 * math.cos(a2), 0.5 + 0.5 * math.sin(a2))}
                self.faces.append((tri, m, [uvm[v] for v in tri]))
        if cap0: cap(0, -t)
        if cap1: cap(len(rings) - 1, t)

    def rbox(self, center, size, mat, ax=None, ay=None, az=None, r=0.012, e=6.0, segs=16):
        """Caixa de cantos arredondados (bolsas, placas, fivelas)."""
        ax = (ax or Vector((1, 0, 0))).normalized(); ay = (ay or Vector((0, 1, 0))).normalized(); az = (az or Vector((0, 0, 1))).normalized()
        hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
        r = min(r, hx * 0.8, hy * 0.8, hz * 0.8)
        c = Vector(center)
        rings = [(c - az * hz, ax, ay, hx - r, hy - r, e), (c - az * (hz - r), ax, ay, hx, hy, e),
                 (c + az * (hz - r), ax, ay, hx, hy, e), (c + az * hz, ax, ay, hx - r, hy - r, e)]
        self.loft(rings, segs, mat, bulge=0.0)

    def ellipsoid(self, center, radii, mat, rings_n=8, segs=12):
        c = Vector(center); rings = []
        for i in range(1, rings_n):
            a = math.pi * i / rings_n
            z = -math.cos(a) * radii[2]; k = math.sin(a)
            rings.append((c + Vector((0, 0, z)), Vector((1, 0, 0)), Vector((0, 1, 0)), radii[0] * k, radii[1] * k, 2.0))
        self.loft(rings, segs, mat, bulge=0.9)


def V(x, y, z): return Vector((x, y, z))

def build_body(mb):
    X, Y, Z = V(1, 0, 0), V(0, 1, 0), V(0, 0, 1)

    # ---------------- Tronco (camisola tática)
    TORSO = [  # z, meia-largura, meia-profundidade, centro y, expoente
        (0.845, 0.120, 0.090, 0.012, 2.2), (0.880, 0.158, 0.110, 0.014, 2.4), (0.940, 0.172, 0.118, 0.012, 2.5),
        (1.000, 0.169, 0.112, 0.006, 2.5), (1.060, 0.157, 0.104, 0.002, 2.4), (1.120, 0.149, 0.100, -0.002, 2.4),
        (1.190, 0.155, 0.104, -0.006, 2.4), (1.260, 0.169, 0.112, -0.010, 2.5), (1.330, 0.181, 0.118, -0.012, 2.6),
        (1.390, 0.187, 0.115, -0.008, 2.7), (1.432, 0.180, 0.102, -0.002, 2.6), (1.465, 0.152, 0.082, 0.006, 2.4),
        (1.495, 0.092, 0.066, 0.008, 2.2), (1.520, 0.062, 0.056, 0.008, 2.0)]
    TORSO = [(z, hw * 1.05, hd * 1.12, yc, e) for z, hw, hd, yc, e in TORSO]
    torso_rule = ('dist', {'Hips': 1, 'Spine': 1, 'Spine1': 1, 'Spine2': 1, 'Neck': 0.6, 'LeftShoulder': 0.55,
                           'RightShoulder': 0.55, 'LeftUpLeg': 0.2, 'RightUpLeg': 0.2}, 3.5)
    mb.part(torso_rule, lambda: mb.loft([(V(0, yc, z), X, Y, hw, hd, e) for z, hw, hd, yc, e in TORSO], 28, 'VEIL_Suit', cap1=False))

    # ---------------- Pescoço e cabeça (balaclava com abertura nos olhos)
    mb.part(('dist', {'Spine2': 0.5, 'Neck': 1, 'Head': 0.7}, 3), lambda: mb.loft(
        [(V(0, 0.01, z), X, Y, r, r * 1.05, 2.0) for z, r in ((1.47, 0.072), (1.53, 0.064), (1.58, 0.060), (1.63, 0.056))],
        16, 'VEIL_Mask', cap0=False, cap1=False))
    HEAD = [(1.585, 0.040, 0.045, 0.004), (1.605, 0.058, 0.066, -0.006), (1.630, 0.068, 0.082, -0.010),
            (1.660, 0.074, 0.092, -0.006), (1.690, 0.078, 0.098, 0.000), (1.720, 0.080, 0.100, 0.004),
            (1.750, 0.078, 0.097, 0.008), (1.775, 0.070, 0.086, 0.010), (1.795, 0.052, 0.064, 0.012), (1.808, 0.026, 0.032, 0.012)]
    def head():
        start_face = len(mb.faces)
        mb.loft([(V(0, yc, z), X, Y, hw * 1.07, hd * 1.05, 2.3) for z, hw, hd, yc in HEAD], 24, 'VEIL_Mask', bulge=0.8)
        skin = mb.mat('VEIL_Skin')
        for k in range(start_face, len(mb.faces)):   # faixa da cara à altura dos olhos fica com pele
            idx, m, uv = mb.faces[k]
            c = sum((mb.verts[i] for i in idx), Vector()) / len(idx)
            if 1.688 < c.z < 1.728 and c.y < -0.04 and abs(c.x) < 0.068:
                mb.faces[k] = (idx, skin, uv)
        mb.rbox((0, -0.098, 1.678), (0.022, 0.02, 0.034), 'VEIL_Mask', r=0.009, e=3)   # nariz por baixo do tecido
        for s in (1, -1):
            mb.ellipsoid((s * 0.031, -0.092, 1.708), (0.011, 0.006, 0.0075), 'VEIL_Eyes', 6, 10)
    mb.part(('dist', {'Neck': 0.45, 'Head': 1}, 4), head)

    # Bandana vermelha (identidade do jogador) com as pontas atrás
    def bandana():
        mb.loft([(V(0, 0.006, z), X, Y, 0.083 * k, 0.103 * k, 2.3) for z, k in ((1.728, 1.035), (1.745, 1.045), (1.762, 1.03))],
                24, 'VEIL_Accent', cap0=False, cap1=False)
        mb.rbox((0, 0.108, 1.742), (0.03, 0.02, 0.03), 'VEIL_Accent', r=0.008)
        for s in (1, -1):
            d = V(s * 0.25, 0.45, -1.0).normalized()
            mb.rbox(V(0, 0.112, 1.742) + d * 0.07, (0.026, 0.006, 0.13), 'VEIL_Accent', ax=V(1, 0, 0), ay=d.cross(V(1, 0, 0)), az=d, r=0.003)
    mb.part(('rigid', 'Head'), bandana)

    # ---------------- Braços (mangas) e luvas
    ARM = [(0.095, 0.056, 0.060, -0.006), (0.15, 0.062, 0.068, -0.004), (0.20, 0.060, 0.064, -0.006), (0.26, 0.054, 0.056, -0.006),
           (0.33, 0.050, 0.050, -0.004), (0.40, 0.045, 0.045, -0.002), (0.445, 0.042, 0.041, 0.0), (0.49, 0.044, 0.043, 0.0),
           (0.55, 0.043, 0.040, 0.0), (0.62, 0.037, 0.033, 0.0), (0.69, 0.031, 0.027, 0.0), (0.715, 0.031, 0.027, 0.0)]
    GLOVE = [(0.69, 0.034, 0.029), (0.725, 0.042, 0.032), (0.765, 0.047, 0.031), (0.80, 0.046, 0.029), (0.83, 0.040, 0.026), (0.848, 0.028, 0.019)]
    for s, n, _ in SIDES:
        mb.part(('dist', {n + 'Shoulder': 0.8, n + 'Arm': 1, n + 'ForeArm': 1, n + 'Hand': 0.7, 'Spine2': 0.35}, 3.5),
                lambda s=s: mb.loft([(V(s * x, 0.01 if x < 0.45 else 0.0, 1.455 + zc), Y, Z, ry * 1.2, rz * 1.2, 2.2) for x, ry, rz, zc in ARM],
                                    16, 'VEIL_Suit', cap0=False, cap1=False))
        def glove(s=s):
            mb.loft([(V(s * x, -0.004, 1.452), Y, Z, ry * 1.12, rz * 1.15, 2.6) for x, ry, rz in GLOVE], 14, 'VEIL_Gloves', cap0=False, bulge=0.5)
            mb.loft([(V(s * 0.722, -0.034, 1.449), X, Z, 0.016, 0.014, 2.0), (V(s * 0.75, -0.055, 1.447), X, Z, 0.014, 0.012, 2.0),
                     (V(s * 0.772, -0.064, 1.446), X, Z, 0.011, 0.010, 2.0)], 8, 'VEIL_Gloves', bulge=0.8)
        mb.part(('dist', {n + 'ForeArm': 0.45, n + 'Hand': 1}, 4), glove)

    # ---------------- Pernas (calças), joelheiras, botas
    LEG = [(0.99, 0.098, 0.100, 0.088, 0.004), (0.93, 0.094, 0.098, 0.092, 0.0), (0.85, 0.086, 0.090, 0.095, -0.002),
           (0.75, 0.077, 0.080, 0.097, -0.002), (0.64, 0.067, 0.070, 0.099, -0.004), (0.555, 0.060, 0.062, 0.100, -0.006),
           (0.515, 0.058, 0.062, 0.100, -0.008), (0.47, 0.057, 0.062, 0.100, -0.002), (0.40, 0.057, 0.066, 0.101, 0.012),
           (0.32, 0.052, 0.060, 0.101, 0.012), (0.24, 0.046, 0.050, 0.102, 0.010), (0.19, 0.044, 0.047, 0.102, 0.012)]
    BOOT = [(0.075, 0.040, 0.100), (0.040, 0.047, 0.118), (0.0, 0.049, 0.112), (-0.05, 0.050, 0.086), (-0.10, 0.050, 0.068),
            (-0.15, 0.047, 0.058), (-0.19, 0.040, 0.050), (-0.212, 0.028, 0.040)]
    for s, n, _ in SIDES:
        mb.part(('dist', {'Hips': 0.75, n + 'UpLeg': 1, n + 'Leg': 1, n + 'Foot': 0.5}, 3.5),
                lambda s=s: mb.loft([(V(s * xc, yc, z), X, Y, rx * (1.14 if z > 0.5 else 1.1), ry * (1.14 if z > 0.5 else 1.1), 2.2) for z, rx, ry, xc, yc in LEG], 16, 'VEIL_Suit', cap0=False, cap1=False))
        mb.part(('dist', {n + 'UpLeg': 0.6, n + 'Leg': 1}, 3),
                lambda s=s: mb.rbox((s * 0.101, -0.071, 0.52), (0.084, 0.03, 0.095), 'VEIL_Gear', r=0.012, e=3))
        def boot(s=s):
            mb.loft([(V(s * 0.102, 0.012, z), X, Y, rx, ry, 2.4) for z, rx, ry in ((0.255, 0.058, 0.063), (0.20, 0.055, 0.06), (0.14, 0.053, 0.06), (0.10, 0.054, 0.065))],
                    16, 'VEIL_Boots', cap0=False)
            mb.loft([(V(s * (0.103 + max(0, -y) * 0.02), y, h / 2), X, Z, hw, h / 2, 3.2) for y, hw, h in BOOT], 16, 'VEIL_Boots', bulge=0.4)
            mb.loft([(V(s * (0.103 + max(0, -y) * 0.02), y, 0.013), X, Z, hw + 0.005, 0.014, 5.0) for y, hw, h in BOOT], 16, 'VEIL_Sole', bulge=0.3)
        mb.part(('dist', {n + 'Leg': 0.8, n + 'Foot': 1, n + 'ToeBase': 0.8}, 4), boot)

    # ---------------- Colete tático, bolsas, mochila, cinto
    VEST = [(1.13, 1.075, 1.16), (1.20, 1.08, 1.20), (1.30, 1.075, 1.22), (1.38, 1.06, 1.22), (1.44, 0.92, 1.18)]
    def tor(z):
        for i in range(len(TORSO) - 1):
            z0, z1 = TORSO[i][0], TORSO[i + 1][0]
            if z0 <= z <= z1:
                k = (z - z0) / (z1 - z0)
                return [TORSO[i][j] + (TORSO[i + 1][j] - TORSO[i][j]) * k for j in range(5)]
        return TORSO[-1]
    def vest():
        rings = []
        for z, kx, ky in VEST:
            _, hw, hd, yc, _ = tor(z)
            rings.append((V(0, yc, z), X, Y, hw * kx, hd * ky, 4.0))
        mb.loft(rings, 28, 'VEIL_Vest', cap0=False, cap1=False)
        for x in (-0.068, 0.0, 0.068):   # carregadores à frente
            mb.rbox((x, -0.158, 1.215), (0.058, 0.034, 0.10), 'VEIL_Gear', r=0.008, e=5)
        mb.rbox((0.105, -0.147, 1.375), (0.048, 0.03, 0.07), 'VEIL_Gear', r=0.007, e=5)   # rádio
        mb.rbox((0.105, -0.164, 1.40), (0.012, 0.01, 0.06), 'VEIL_Metal', r=0.003)
        for s in (1, -1):   # alças nos ombros
            mb.rbox((s * 0.098, 0.0, 1.462), (0.05, 0.25, 0.022), 'VEIL_Vest', r=0.008, e=5)
    mb.part(('dist', {'Spine': 0.6, 'Spine1': 1, 'Spine2': 1, 'LeftShoulder': 0.3, 'RightShoulder': 0.3}, 3), vest)
    mb.part(('rigid', 'Spine2'), lambda: (mb.rbox((0, 0.168, 1.30), (0.23, 0.075, 0.27), 'VEIL_Gear', r=0.025, e=4),
                                          mb.rbox((0, 0.205, 1.24), (0.17, 0.02, 0.10), 'VEIL_Vest', r=0.008, e=4)))
    def belt():
        rings = []
        for z, k in ((0.952, 1.055), (0.978, 1.07), (1.004, 1.055)):
            _, hw, hd, yc, _ = tor(z)
            rings.append((V(0, yc, z), X, Y, hw * k, hd * k * 1.04, 2.6))
        mb.loft(rings, 28, 'VEIL_Gear', cap0=False, cap1=False)
        mb.rbox((0, -0.128, 0.978), (0.055, 0.012, 0.04), 'VEIL_Metal', r=0.004)
        mb.rbox((0.172, 0.03, 0.93), (0.03, 0.05, 0.17), 'VEIL_Gear', r=0.008, e=4)   # bainha da faca (anca esquerda)
        mb.rbox((-0.16, 0.06, 0.975), (0.035, 0.07, 0.06), 'VEIL_Gear', r=0.008, e=4)
    mb.part(('dist', {'Hips': 1, 'Spine': 0.45}, 3), belt)
    mb.part(('rigid', 'RightUpLeg'), lambda: mb.rbox((-0.168, -0.005, 0.80), (0.035, 0.10, 0.12), 'VEIL_Gear', r=0.01, e=4))


def seg_dist(p, a, b):
    ab = b - a
    t = max(0.0, min(1.0, (p - a).dot(ab) / max(1e-9, ab.dot(ab))))
    return (p - (a + ab * t)).length

def compute_weights(mb):
    weights = [None] * len(mb.verts)
    for start, end, rule in mb.parts:
        for i in range(start, end):
            p = mb.verts[i]
            if rule[0] == 'rigid':
                weights[i] = [(rule[1], 1.0)]
                continue
            bones, k = rule[1], rule[2]
            ws = []
            for b, f in bones.items():
                a, c = WSEG[b]
                d = seg_dist(p, a, c) / f
                ws.append((b, (1.0 / (d + 0.004)) ** k))
            ws.sort(key=lambda x: -x[1]); ws = ws[:3]
            tot = sum(w for _, w in ws)
            weights[i] = [(b, w / tot) for b, w in ws if w / tot > 0.01]
    return weights

# =====================================================================================  cena
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = FPS
scene.unit_settings.system = 'METRIC'

arm_data = bpy.data.armatures.new('Armature')
arm = bpy.data.objects.new('Armature', arm_data)
scene.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
for name, parent, head, tail in BONES:
    eb = arm_data.edit_bones.new(name)
    eb.head = head; eb.tail = tail; eb.roll = 0.0
    if parent:
        eb.parent = arm_data.edit_bones[parent]
        eb.use_connect = (Vector(BONE[parent][3]) - Vector(head)).length < 1e-6
bpy.ops.object.mode_set(mode='OBJECT')

REST = {}
for b in arm_data.bones:
    REST[b.name] = dict(head=b.head_local.copy(), tail=b.tail_local.copy(), mat=b.matrix_local.copy(),
                        rot=b.matrix_local.to_3x3().normalized(), parent=b.parent.name if b.parent else None)
ORDER = [b[0] for b in BONES]

mb = MeshBuilder()
build_body(mb)
me = bpy.data.meshes.new('VEIL_Operative')
me.from_pydata([tuple(v) for v in mb.verts], [], [f[0] for f in mb.faces])
for name in mb.mats:
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    col, rough, metal = MATS[name]
    m.diffuse_color = col; m.roughness = rough; m.metallic = metal
    bsdf = m.node_tree.nodes.get('Principled BSDF') if m.node_tree else None
    if bsdf:
        bsdf.inputs['Base Color'].default_value = col
        bsdf.inputs['Roughness'].default_value = rough
        bsdf.inputs['Metallic'].default_value = metal
    me.materials.append(m)
uvl = me.uv_layers.new(name='UVMap')
li = 0
for pi, poly in enumerate(me.polygons):
    poly.material_index = mb.faces[pi][1]
    poly.use_smooth = True
    for k, loop_index in enumerate(poly.loop_indices):
        uvl.data[loop_index].uv = mb.faces[pi][2][k]
me.validate(); me.update()
body = bpy.data.objects.new('VEIL_Operative', me)
scene.collection.objects.link(body)
for b in ORDER: body.vertex_groups.new(name=b)
for i, ws in enumerate(compute_weights(mb)):
    for b, w in ws: body.vertex_groups[b].add([i], w, 'REPLACE')
body.parent = arm
mod = body.modifiers.new('Armature', 'ARMATURE'); mod.object = arm
print(f'[VEIL] malha: {len(me.vertices)} vértices, {sum(len(p.vertices) - 2 for p in me.polygons)} triângulos, {len(mb.mats)} materiais')

for pb in arm.pose.bones: pb.rotation_mode = 'QUATERNION'

# =====================================================================================  pose → ossos
LEG_L1 = {s: (REST[n + 'Leg']['head'] - REST[n + 'UpLeg']['head']).length for s, n, _ in SIDES}
LEG_L2 = {s: (REST[n + 'Foot']['head'] - REST[n + 'Leg']['head']).length for s, n, _ in SIDES}
ANKLE_REST = {s: REST[n + 'Foot']['head'].copy() for s, n, _ in SIDES}
BALL_REST = {s: REST[n + 'ToeBase']['head'].copy() for s, n, _ in SIDES}
HEEL_REST = {s: Vector((s * 0.102, 0.065, 0.0)) for s, n, _ in SIDES}

DEFAULT = dict(hx=0.0, hy=0.0, hz=0.0, hp=0.0, hyaw=0.0, hr=0.0, sp=0.0, syaw=0.0, sr=0.0,
               np=0.0, nyaw=0.0, nr=0.0, hdp=0.0, hdyaw=0.0, hdr=0.0)
for _, _, k in SIDES:
    DEFAULT.update({f'shf{k}': 0.0, f'shu{k}': 0.0, f'ad{k}': 78.0, f'af{k}': 6.0, f'ai{k}': 0.0, f'at{k}': 0.0,
                    f'e{k}': 14.0, f'ft{k}': 0.0, f'wf{k}': 0.0, f'wd{k}': 0.0,
                    f'fo{k}': 0.105, f'ff{k}': 0.0, f'fz{k}': 0.0, f'fp{k}': 0.0, f'fy{k}': 5.0, f'tb{k}': 0.0,
                    f'fk{k}': 0.0, f'st{k}': 1.0, f'lh{k}': 0.0, f'la{k}': 0.0, f'lk{k}': 0.0, f'lfa{k}': 0.0, f'lr{k}': 0.0})
DEFAULT['eR'] = 24.0; DEFAULT['afR'] = 10.0   # mão da faca ligeiramente à frente

def P(**kw):
    p = dict(DEFAULT); p.update(kw); return p

STATS = {'overshoot': 0.0, 'swing': 0.0}

def solve(p):
    D, POS = {}, {}
    def fk(name, d):
        par = REST[name]['parent']
        D[name] = D[par] @ d
        POS[name] = POS[par] + D[par] @ (REST[name]['head'] - REST[par]['head'])

    POS['Hips'] = REST['Hips']['head'] + Vector((-p['hx'], -p['hy'], p['hz']))
    D['Hips'] = eul(p['hp'], p['hyaw'], p['hr'])
    for name, w in (('Spine', 0.3), ('Spine1', 0.35), ('Spine2', 0.35)):
        fk(name, eul(p['sp'] * w, p['syaw'] * w, p['sr'] * w))
    fk('Neck', eul(p['np'], p['nyaw'], p['nr']))
    fk('Head', eul(p['hdp'], p['hdyaw'], p['hdr']))
    for s, n, k in SIDES:
        fk(n + 'Shoulder', yaw_left(-s * p['shf' + k]) @ roll_right(s * p['shu' + k]))
        fk(n + 'Arm', yaw_left(-s * p['ai' + k]) @ fwd_tilt(-p['af' + k]) @ roll_right(-s * p['ad' + k]) @ twist(s, p['at' + k]))
        fk(n + 'ForeArm', yaw_left(-s * p['e' + k]) @ twist(s, p['ft' + k]))
        fk(n + 'Hand', roll_right(-s * p['wf' + k]) @ yaw_left(-s * p['wd' + k]))

        hip = POS['Hips'] + D['Hips'] @ (REST[n + 'UpLeg']['head'] - REST['Hips']['head'])
        if p['fk' + k] > 0.5:
            POS[n + 'UpLeg'] = hip
            D[n + 'UpLeg'] = D['Hips'] @ yaw_left(s * p['lr' + k]) @ roll_right(s * p['la' + k]) @ fwd_tilt(-p['lh' + k])
            fk(n + 'Leg', fwd_tilt(p['lk' + k]))
            fk(n + 'Foot', fwd_tilt(p['lfa' + k]))
            fk(n + 'ToeBase', fwd_tilt(-p['tb' + k]))
            continue
        # ---- IK de duas articulações: anca → joelho → tornozelo (alvo), joelho para a frente
        target = Vector((s * p['fo' + k], ANKLE_REST[s].y - p['ff' + k], ANKLE_REST[s].z + p['fz' + k]))
        L1, L2 = LEG_L1[s], LEG_L2[s]
        d = target - hip
        dist = d.length
        reach = (L1 + L2) * 0.9995
        if dist > reach:
            key = 'overshoot' if p['st' + k] > 0.5 else 'swing'
            STATS[key] = max(STATS[key], dist - reach)
            dist = reach
        dist = max(dist, abs(L1 - L2) + 0.02)
        u = d.normalized()
        target = hip + u * dist
        pole = (D['Hips'] @ (yaw_left(s * p['fy' + k] * 0.5) @ FWD)) + Vector((s * 0.12, 0, 0))
        pole = (pole - u * pole.dot(u)).normalized()
        ca = max(-1.0, min(1.0, (L1 * L1 + dist * dist - L2 * L2) / (2 * L1 * dist)))
        a = math.acos(ca)
        knee = hip + (u * math.cos(a) + pole * math.sin(a)) * L1
        lat = pole.cross(u).normalized()
        def frame_rot(name, y_dir):
            r = REST[name]['rot']
            yr = r.col[1].normalized()
            lr = Vector((1, 0, 0)); lr = (lr - yr * lr.dot(yr)).normalized()
            Br = Matrix((lr, yr, lr.cross(yr))).transposed()
            yd = y_dir.normalized(); ld = (lat - yd * lat.dot(yd)).normalized()
            Bd = Matrix((ld, yd, ld.cross(yd))).transposed()
            return (Bd @ Br.transposed()).to_quaternion()
        POS[n + 'UpLeg'] = hip; D[n + 'UpLeg'] = frame_rot(n + 'UpLeg', knee - hip)
        POS[n + 'Leg'] = knee; D[n + 'Leg'] = frame_rot(n + 'Leg', target - knee)
        POS[n + 'Foot'] = target
        D[n + 'Foot'] = yaw_left(s * p['fy' + k]) @ fwd_tilt(p['fp' + k])
        POS[n + 'ToeBase'] = target + D[n + 'Foot'] @ (REST[n + 'ToeBase']['head'] - REST[n + 'Foot']['head'])
        D[n + 'ToeBase'] = D[n + 'Foot'] @ fwd_tilt(-p['tb' + k])

    M = {}
    for name in ORDER:
        M[name] = Matrix.Translation(POS[name]) @ (D[name].to_matrix() @ REST[name]['rot']).to_4x4()
    return M

_prev_q = {}
def key_pose(p, frame):
    M = solve(p)
    for name in ORDER:
        pb = arm.pose.bones[name]
        par = REST[name]['parent']
        if par: basis = (REST[par]['mat'].inverted() @ REST[name]['mat']).inverted() @ M[par].inverted() @ M[name]
        else: basis = REST[name]['mat'].inverted() @ M[name]
        loc, q, _ = basis.decompose()
        if name in _prev_q and _prev_q[name].dot(q) < 0: q = -q
        _prev_q[name] = q
        pb.rotation_quaternion = q
        pb.keyframe_insert('rotation_quaternion', frame=frame, group=name)
        if not par:
            pb.location = loc
            pb.keyframe_insert('location', frame=frame, group=name)

# =====================================================================================  interpolação
def lerp(a, b, t): return a + (b - a) * t
def blend(pa, pb, t): return {k: lerp(pa[k], pb[k], t) for k in pa}
def add(p, **delta):
    q = dict(p)
    for k, v in delta.items(): q[k] = q[k] + v
    return q

def catmull(keys, t, loop=None):
    """keys: [(tempo, pose)] — Catmull-Rom (movimento fluido a passar pelas poses-chave)."""
    ts = [k[0] for k in keys]
    if loop is None:
        if t <= ts[0]: return dict(keys[0][1])
        if t >= ts[-1]: return dict(keys[-1][1])
    else:
        t = t % loop
    n = len(keys)
    i = max(j for j in range(n) if ts[j] <= t) if t >= ts[0] else n - 1
    def K(j):
        if loop is None:
            j = max(0, min(n - 1, j)); return keys[j][0], keys[j][1]
        tt = keys[j % n][0] + loop * (j // n)
        return tt, keys[j % n][1]
    t1, p1 = K(i); t2, p2 = K(i + 1)
    if loop is not None and t < t1: t += loop
    t0, p0 = K(i - 1); t3, p3 = K(i + 2)
    u = 0.0 if t2 == t1 else (t - t1) / (t2 - t1)
    out = {}
    for k in p1:
        a, b, c, d = p0[k], p1[k], p2[k], p3[k]
        m1 = (c - a) * 0.5; m2 = (d - b) * 0.5
        u2, u3 = u * u, u * u * u
        out[k] = (2 * u3 - 3 * u2 + 1) * b + (u3 - 2 * u2 + u) * m1 + (-2 * u3 + 3 * u2) * c + (u3 - u2) * m2
    return out

# =====================================================================================  marcha (pés presos ao chão)
def foot_point(s, pitch, yaw, pivot_rest, pivot_world):
    R = yaw_left(s * yaw) @ fwd_tilt(pitch)
    return pivot_world + R @ (ANKLE_REST[s] - pivot_rest)

def stance_ankle(s, g, st):
    """Tornozelo e inclinação do pé durante o apoio (st 0..1). O ponto de apoio está preso ao chão."""
    S = g['S']
    ball_fwd = g['strike'] - S * st
    yaw = g['yaw']
    G = Vector((s * g['out'], -ball_fwd, BALL_REST[s].z))
    R0 = yaw_left(s * yaw)
    hs, s1, s2, to = g['hs'], g['s1'], g['s2'], g['to']
    if st < s1:
        k = (1 - st / s1) ** 2
        if hs >= 0:   # calcanhar primeiro (andar): roda sobre o calcanhar
            heel_w = G + R0 @ (HEEL_REST[s] - BALL_REST[s])
            pitch = -hs * k
            return foot_point(s, pitch, yaw, HEEL_REST[s], heel_w), pitch, 0.0
        pitch = -hs * k  # ponta primeiro (correr): roda sobre a planta
        return foot_point(s, pitch, yaw, BALL_REST[s], G), pitch, pitch
    if st < s2:
        return foot_point(s, 0.0, yaw, BALL_REST[s], G), 0.0, 0.0
    pitch = to * ((st - s2) / (1 - s2)) ** 1.6
    return foot_point(s, pitch, yaw, BALL_REST[s], G), pitch, pitch

def hermite(p0, v0, p1, v1, t):
    t2, t3 = t * t, t * t * t
    return p0 * (2 * t3 - 3 * t2 + 1) + v0 * (t3 - 2 * t2 + t) + p1 * (-2 * t3 + 3 * t2) + v1 * (t3 - t2)

def gait_feet(s, g, phase):
    duty = g['duty']
    ph = (phase - (0.0 if s == 1 else 0.5)) % 1.0
    if ph < duty:
        a, pitch, tb = stance_ankle(s, g, ph / duty)
        return a, pitch, tb, -1.0
    w = (ph - duty) / (1 - duty)
    eps = 1e-3
    a0, p0, _ = stance_ankle(s, g, 1.0)
    a0b, _, _ = stance_ankle(s, g, 1.0 - eps)
    a1, p1, _ = stance_ankle(s, g, 0.0)
    a1b, _, _ = stance_ankle(s, g, eps)
    scale = (1 - duty) / duty / eps
    v0 = (a0 - a0b) * scale; v1 = (a1b - a1) * scale
    a = hermite(a0, v0, a1, v1, w)
    ws = w ** g['skew']
    bump = math.sin(math.pi * ws) ** 2
    a = a + Vector((0, 0, g['lift'] * bump)) + Vector((0, g['kick'] * bump * (1 - w), 0))
    pitch = catmull([(0.0, {'v': p0}), (0.25, {'v': p0 + g['swing_pf']}), (0.72, {'v': g['pre']}), (1.0, {'v': p1})], w)['v']
    return a, pitch, -g['toe_ext'] * bump, w

def gait(g, phase, extra=None):
    """Pose de uma marcha "in place" na fase 0..1 (pé esquerdo a pousar em 0, direito em 0.5)."""
    duty = g['duty']; c = math.cos; tau = 2 * math.pi
    p = P()
    mid = duty * 0.5
    bob = g['bob'] * c(2 * tau * (phase - mid))
    p['hz'] = g['drop'] + (bob if g['walk'] else -bob)
    p['hx'] = -g['sway'] * c(tau * (phase - mid))
    p['hyaw'] = -g['pyaw'] * c(tau * phase)
    p['hr'] = g['proll'] * c(tau * (phase - mid))
    p['hp'] = g['ppitch']
    p['sp'] = g['lean'] + g['lean_bob'] * c(2 * tau * (phase - mid))
    p['syaw'] = (g['pyaw'] + g['cyaw']) * c(tau * phase)
    p['sr'] = -g['proll'] * 0.8 * c(tau * (phase - mid))
    p['np'] = -g['lean'] * 0.35
    p['hdp'] = -g['lean'] * 0.45 - g['ppitch'] + g['look']
    p['nyaw'] = -g['cyaw'] * 0.5 * c(tau * phase)
    p['hdyaw'] = -g['cyaw'] * 0.3 * c(tau * phase)
    for s, n, k in SIDES:
        x = c(tau * (phase - g['lag']))
        sw = -x if s == 1 else x          # braço oposto à perna
        amp = g['afw'] if sw > 0 else g['abk']
        p['af' + k] = g['af0'] + sw * amp
        p['ad' + k] = g['ad']
        p['ai' + k] = g['ain'] * max(0.0, sw)
        p['e' + k] = g['e0'] + g['eamp'] * max(0.0, sw)
        p['shf' + k] = g['shf'] * sw
        a, pitch, tb, sw_w = gait_feet(s, g, phase)
        p['fo' + k] = s * a.x; p['ff' + k] = ANKLE_REST[s].y - a.y; p['fz' + k] = a.z - ANKLE_REST[s].z
        p['fp' + k] = pitch; p['tb' + k] = tb; p['fy' + k] = g['yaw']; p['st' + k] = 1.0 if sw_w < 0 else 0.0
    p['eR'] += g.get('knife_e', 0.0); p['afR'] += g.get('knife_f', 0.0); p['aiR'] += g.get('knife_in', 0.0)
    if extra: p.update(extra)
    return p

def gait_def(v, frames, strike, toeoff, **kw):
    T = frames / FPS
    S = strike - toeoff
    g = dict(v=v, frames=frames, strike=strike, S=S, duty=S / (v * T), walk=False, hs=-6.0, s1=0.25, s2=0.45, to=36.0,
             lift=0.25, skew=0.75, kick=0.10, out=0.08, yaw=4.0, drop=-0.06, bob=0.04, sway=0.012, pyaw=8.0,
             proll=4.0, ppitch=5.0, lean=12.0, lean_bob=2.0, cyaw=10.0, look=6.0, lag=0.05, af0=0.0, afw=36.0,
             abk=32.0, ad=76.0, ain=14.0, e0=80.0, eamp=16.0, shf=6.0, swing_pf=8.0, pre=-4.0, toe_ext=8.0)
    g.update(kw)
    assert 0.1 < g['duty'] < 0.8, ('duty', g['duty'])
    return g

RUN = gait_def(6.5, 19, 0.38, -0.32, drop=-0.075, knife_e=8.0, knife_f=4.0)
SNEAK = gait_def(6.5, 18, 0.42, -0.38, drop=-0.22, lean=30.0, ppitch=12.0, bob=0.03, lift=0.2, out=0.11, kick=0.06,
                 af0=-2.0, afw=24.0, abk=20.0, ad=70.0, e0=62.0, eamp=12.0, look=18.0, knife_e=-6.0, knife_f=10.0, knife_in=10.0, cyaw=6.0, pyaw=6.0)
WALK = gait_def(1.5, 25, 0.40, -0.34, walk=True, hs=14.0, s1=0.15, s2=0.55, to=28.0, lift=0.065, skew=1.0, kick=0.0,
                out=0.095, drop=-0.03, bob=0.022, sway=0.022, pyaw=6.0, proll=4.0, ppitch=2.0, lean=3.0, lean_bob=0.5,
                cyaw=6.0, look=4.0, lag=0.02, af0=4.0, afw=16.0, abk=14.0, ad=82.0, ain=6.0, e0=16.0, eamp=14.0, shf=3.0,
                swing_pf=6.0, pre=-10.0, toe_ext=4.0)
CROUCH = gait_def(1.3, 30, 0.42, -0.36, walk=True, hs=8.0, s1=0.18, s2=0.5, to=30.0, lift=0.08, skew=0.9, kick=0.0,
                  out=0.12, drop=-0.26, bob=0.015, sway=0.03, pyaw=5.0, proll=3.0, ppitch=12.0, lean=28.0, lean_bob=0.5,
                  cyaw=5.0, look=16.0, lag=0.02, af0=0.0, afw=10.0, abk=10.0, ad=72.0, ain=8.0, e0=52.0, eamp=10.0,
                  shf=2.0, swing_pf=4.0, pre=-6.0, toe_ext=4.0, knife_e=6.0, knife_f=8.0, knife_in=8.0)

# =====================================================================================  poses base
IDLE = P(hz=-0.012, hx=0.0, sp=2.0, np=-1.0, hdp=2.0, foL=0.11, ffL=0.015, foR=0.11, ffR=-0.02, fyL=8.0, fyR=10.0,
         adL=80.0, afL=4.0, eL=16.0, wfL=6.0, adR=76.0, afR=12.0, eR=30.0, aiR=6.0, atL=-8.0, atR=-12.0)
ALERT = P(hz=-0.11, hyaw=-14.0, hp=6.0, sp=12.0, syaw=10.0, np=-4.0, hdp=-6.0, hdyaw=4.0,
          foL=0.13, ffL=0.15, fyL=10.0, foR=0.13, ffR=-0.16, fyR=28.0, fpR=8.0, tbR=8.0,
          adL=62.0, afL=34.0, eL=64.0, aiL=12.0, wfL=-10.0, adR=64.0, afR=28.0, eR=72.0, aiR=14.0, wfR=10.0, shuL=4.0, shuR=4.0)
CROUCH_IDLE = P(hz=-0.30, hp=14.0, sp=26.0, np=-10.0, hdp=-14.0, foL=0.14, ffL=0.10, fyL=10.0, foR=0.14, ffR=-0.08, fyR=16.0,
                fpR=10.0, tbR=10.0, adL=72.0, afL=10.0, eL=40.0, adR=68.0, afR=14.0, eR=56.0, aiR=12.0)

def static_loop(base, frames, breath=1.0, sway=1.0, cycles=(2, 1), extra=None):
    out = []
    for f in range(frames + 1):
        t = f / frames; tau = 2 * math.pi
        b = math.sin(tau * cycles[0] * t); w = math.sin(tau * cycles[1] * t)
        p = add(base, sp=-1.2 * b * breath, np=0.8 * b * breath, hdp=0.4 * b * breath, shuL=1.2 * b * breath, shuR=1.2 * b * breath,
                hx=0.012 * w * sway, hr=-1.2 * w * sway, sr=1.0 * w * sway, nr=0.3 * w * sway, hz=-0.004 * abs(w) * sway,
                afL=1.5 * b * breath, afR=1.0 * b * breath)
        if extra: p = extra(p, t)
        out.append(p)
    return out

# =====================================================================================  clipes
CLIPS = {}   # nome → (poses por frame, loop)

def clip(name, poses, loop):
    CLIPS[name] = (poses, loop)

def gait_clip(name, g):
    N = g['frames']
    clip(name, [gait(g, f / N) for f in range(N + 1)], True)

gait_clip('Run', RUN)
gait_clip('SneakRun', SNEAK)
gait_clip('Walk', WALK)
gait_clip('CrouchWalk', CROUCH)

clip('Idle', static_loop(IDLE, 300, cycles=(3, 1)), True)
clip('AlertIdle', static_loop(ALERT, 90, breath=1.6, sway=0.5, cycles=(2, 1),
                              extra=lambda p, t: add(p, hz=-0.006 * math.sin(4 * math.pi * t), hdyaw=10 * math.sin(2 * math.pi * t))), True)
clip('CrouchIdle', static_loop(CROUCH_IDLE, 120, breath=1.3, sway=0.4, cycles=(2, 1),
                               extra=lambda p, t: add(p, hdyaw=14 * math.sin(2 * math.pi * t))), True)

# Olhar à volta (variação de Idle)
def idle_look():
    keys = [(0.0, IDLE), (1.2, add(IDLE, hdyaw=48, nyaw=10, syaw=14, hyaw=4, hx=0.01)), (2.2, add(IDLE, hdyaw=44, nyaw=8, syaw=12, hdp=-4)),
            (3.4, add(IDLE, hdyaw=-46, nyaw=-10, syaw=-14, hyaw=-4, hx=-0.01)), (4.3, add(IDLE, hdyaw=-40, nyaw=-8, syaw=-10, hdp=6)), (5.4, IDLE)]
    return [catmull(keys, f / FPS) for f in range(int(5.4 * FPS) + 1)]
clip('IdleLook', idle_look(), False)

# Ajustar a postura: passa o peso, encolhe os ombros, verifica a faca
def idle_shift():
    k1 = add(IDLE, hx=-0.035, hr=3, sr=-3, foR=0.03, fyR=4)
    keys = [(0.0, IDLE), (0.7, k1), (1.2, add(k1, shuL=8, shuR=8, sp=-3, np=4)), (1.8, add(k1, shuL=0, shuR=0)),
            (2.4, add(k1, afR=26, eR=60, aiR=16, wfR=-18, hdp=14, hdyaw=-14, nyaw=-6)),
            (3.2, add(k1, afR=20, eR=54, aiR=14, hdp=10, hdyaw=-10)), (4.1, add(IDLE, hdr=6, nr=4)), (4.8, IDLE)]
    return [catmull(keys, f / FPS) for f in range(int(4.8 * FPS) + 1)]
clip('IdleShift', idle_shift(), False)

# Arrancar: segmento da corrida com postura de aceleração (o corpo já se desloca à velocidade máxima)
def start_run():
    N = 11; out = []
    for f in range(N + 1):
        t = f / N
        ph = 0.45 + 0.55 * t
        g = gait(RUN, ph % 1.0)
        boost = math.sin(math.pi * min(1.0, t * 1.3)) * (1 - t * 0.4)
        g = add(g, sp=10 * boost, hp=6 * boost, hz=-0.04 * boost, afL=10 * boost, afR=8 * boost)
        w = smooth(t / 0.35)
        out.append(blend(IDLE, g, w) if w < 1 else g)
    return out
clip('StartWalk', start_run(), False)

def ov(base, **kw):
    """Pose = base com estes valores ABSOLUTOS (add() soma deltas)."""
    q = dict(base); q.update(kw); return q

# Parar: trava, o pé de trás passa para junto do outro e o corpo assenta (sem deslizar: tudo parado no chão)
def stop_run():
    base = gait(RUN, 0.02)
    planted_L = dict(foL=base['foL'], ffL=base['ffL'], fzL=0.0, fpL=0.0, tbL=0.0)
    k1 = ov(IDLE, **planted_L, hz=-0.10, hp=-2, sp=-4, ffR=-0.30, fzR=0.12, fpR=20, afL=-8, afR=26, eR=60, eL=36, hy=0.03)
    k2 = ov(IDLE, **planted_L, hz=-0.07, sp=0, ffR=0.0, afR=18, eR=40, hy=0.04)
    k3 = ov(IDLE, ffL=0.07, fzL=0.06, hz=-0.025)
    keys = [(0.0, base), (0.10, k1), (0.22, k2), (0.36, k3), (0.55, IDLE)]
    return [catmull(keys, f / FPS) for f in range(int(0.55 * FPS) + 1)]
clip('StopWalk', stop_run(), False)

# Rodar no sítio: passos curtos alternados, o tronco e a cabeça lideram a rotação
def turn(sign):
    N = 20; out = []
    for f in range(N + 1):
        t = f / N; tau = 2 * math.pi
        liftL = max(0.0, math.sin(tau * t)); liftR = max(0.0, -math.sin(tau * t))
        out.append(add(IDLE, syaw=12 * sign, hdyaw=18 * sign, nyaw=6 * sign, hyaw=4 * sign, hz=-0.02,
                       fzL=0.05 * liftL, ffL=0.03 * liftL * sign, fpL=-6 * liftL, fzR=0.05 * liftR, ffR=-0.03 * liftR * sign,
                       fpR=-6 * liftR, afL=4 * sign, afR=-4 * sign))
    return out
clip('TurnLeft', turn(1), True)
clip('TurnRight', turn(-1), True)

# Inclinação (camada aditiva): frame 0 = referência neutra, frames 1-2 = inclinado
def lean_clip(sign):
    k = add(IDLE, hr=-5 * sign, sr=-9 * sign, nr=4 * sign, hdr=3 * sign, hx=0.02 * sign)
    return [IDLE, k, k]
clip('LeanLeft', lean_clip(1), True)
clip('LeanRight', lean_clip(-1), True)
clip('LeanNeutral', [IDLE, IDLE, IDLE], True)

# Eliminação de frente: puxa a faca atrás, investe e crava em estocada (impacto ~0,16 s)
def stab_front():
    wind = ov(ALERT, syaw=-14, hyaw=-20, sp=16, hz=-0.13, afR=-16, adR=72, eR=104, aiR=0, shfR=-8,
              afL=40, eL=28, adL=66, aiL=10, ffL=0.27, fzL=0.07, fpL=-8)
    strike = ov(ALERT, syaw=20, hyaw=10, sp=22, hy=0.10, hz=-0.17, afR=56, adR=80, eR=10, aiR=16, shfR=14, wfR=-6,
                afL=26, eL=64, adL=62, aiL=20, ffL=0.36, fzL=0.0, fpL=0.0, ffR=-0.30, fpR=26, tbR=26)
    keys = [(0.0, ALERT), (0.09, wind), (0.17, strike), (0.27, add(strike, afR=-6, eR=10)), (0.50, IDLE)]
    return [catmull(keys, f / FPS) for f in range(int(0.5 * FPS) + 1)]
clip('StabFront', stab_front(), False)

# Eliminação pelas costas: tapa a boca com a mão esquerda e crava a faca de cima
def stab_back():
    grab = ov(ALERT, sp=14, hz=-0.06, hy=0.06, afL=78, adL=70, eL=50, aiL=26, afR=112, adR=62, eR=92, aiR=8, shuR=10, ffL=0.24)
    stab = ov(ALERT, sp=30, hy=0.10, hz=-0.14, hdp=10, afL=62, adL=72, eL=58, aiL=28, afR=34, adR=80, eR=24, aiR=22, wfR=24,
              ffL=0.30, ffR=-0.26, fpR=22, tbR=22)
    keys = [(0.0, ALERT), (0.10, grab), (0.18, stab), (0.32, add(stab, sp=-4, afR=-4)), (0.60, IDLE)]
    return [catmull(keys, f / FPS) for f in range(int(0.6 * FPS) + 1)]
clip('StabBack', stab_back(), False)

def loop_keys(keys, length):
    N = int(round(length * FPS))
    return [catmull(keys, f / FPS, loop=length) for f in range(N + 1)]

# Hackear um terminal (teclar, mãos à altura da consola)
TYPE = ov(IDLE, sp=12, np=6, hdp=16, hz=-0.02, adL=74, afL=28, eL=40, aiL=20, wfL=18, adR=72, afR=26, eR=42, aiR=20, wfR=18,
          foL=0.12, foR=0.12, ffR=0.0)
clip('Typing', loop_keys([(0.0, TYPE), (0.25, add(TYPE, eL=8, wfL=8, wfR=-6)), (0.5, add(TYPE, eR=8, wfR=8, wfL=-6, hdyaw=4)),
                          (0.75, add(TYPE, eL=6, wfL=6, hdyaw=-3)), (1.0, add(TYPE, eR=6, wfR=6)), (1.3, add(TYPE, hdyaw=6, hdp=-4)),
                          (1.6, add(TYPE, eL=8, wfL=8))], 2.0), True)
# Revistar / apanhar (agachado a vasculhar)
SEARCH = ov(CROUCH_IDLE, sp=34, hdp=8, afR=20, adR=74, eR=26, aiR=6, afL=8, adL=76, eL=50, aiL=18)
clip('Search', loop_keys([(0.0, SEARCH), (0.35, add(SEARCH, afR=10, eR=-10, aiR=-8, syaw=-6)), (0.7, add(SEARCH, afR=-6, eR=12, aiR=14, syaw=6)),
                          (1.05, add(SEARCH, afR=8, eR=-6, afL=6, eL=-8)), (1.4, add(SEARCH, hdyaw=10))], 1.8), True)
# Sabotar (ajoelhado, as duas mãos a trabalhar em baixo)
KNEEL = P(hz=-0.44, hp=8, sp=22, np=-4, hdp=2, foL=0.13, ffL=0.30, fyL=8, foR=0.12, ffR=-0.36, fzR=0.0, fpR=58, tbR=58, fyR=4,
          adL=72, afL=22, eL=40, aiL=20, wfL=16, adR=72, afR=22, eR=40, aiR=20, wfR=16)
clip('Sabotage', loop_keys([(0.0, KNEEL), (0.4, add(KNEEL, eL=12, atL=14, wfL=-6)), (0.8, add(KNEEL, eR=12, atR=-14, wfR=-6, syaw=4)),
                            (1.2, add(KNEEL, afL=8, eL=-6, afR=-6)), (1.6, add(KNEEL, hdyaw=-8, sp=4)), (2.0, add(KNEEL, eR=8))], 2.4), True)
# Usar leitor de cartões / porta (mão esquerda à altura do peito)
DOOR = ov(IDLE, sp=5, hdp=6, hz=-0.015, afL=50, adL=76, eL=40, aiL=14, wfL=-10)
clip('UseDoor', loop_keys([(0.0, DOOR), (0.3, add(DOOR, afL=6, eL=-10, sp=2)), (0.6, DOOR), (0.95, add(DOOR, afL=4, eL=-8, hdyaw=-6)), (1.3, DOOR)], 1.5), True)

# Levar um tiro: o tronco é empurrado para trás e recupera
def hit():
    k1 = ov(ALERT, sp=-6, syaw=22, hp=-8, hy=-0.06, np=-6, hdp=-16, hdyaw=10, adL=58, adR=60, afL=10, afR=14, eL=40, eR=50,
            ffR=-0.26, fzR=0.0, hz=-0.10)
    keys = [(0.0, ALERT), (0.06, k1), (0.18, add(k1, sp=8, hdp=10, syaw=-8)), (0.40, ALERT)]
    return [catmull(keys, f / FPS) for f in range(int(0.4 * FPS) + 1)]
clip('HitReaction', hit(), False)

# Morte: dobra os joelhos e cai de frente, de cara para o chão (pernas em FK)
def death():
    stand = ov(IDLE, fkL=1.0, fkR=1.0, lhL=0.0, lhR=0.0, lkL=2.0, lkR=2.0, lrL=4.0, lrR=4.0)
    k_hit = ov(stand, sp=-14, hp=-6, np=-10, hdp=-16, syaw=14, adL=62, adR=64, afL=-6, afR=4, eL=30, eR=40, hy=-0.05, lhL=6, lkL=10)
    k_buckle = ov(stand, hz=-0.36, hp=20, sp=16, np=10, hdp=12, syaw=-8, lhL=62, lkL=104, lfaL=-30, lhR=40, lkR=96, lfaR=-28,
                  adL=76, adR=74, afL=16, afR=20, eL=30, eR=36, hy=0.06)
    k_fall = ov(stand, hz=-0.64, hp=58, sp=22, hdp=-8, hy=0.42, hyaw=-10, lhL=40, lkL=60, lhR=22, lkR=40, lfaL=10, lfaR=14,
                adL=50, afL=70, eL=20, adR=56, afR=60, eR=30)
    k_ground = ov(stand, hz=-0.83, hp=88, hr=-10, sp=4, sr=6, np=-6, hdp=-20, hdyaw=-62, hy=0.80, hyaw=-14,
                  lhL=18, lkL=26, laL=8, lhR=4, lkR=14, laR=4, lfaL=36, lfaR=40,
                  adL=20, afL=120, eL=34, aiL=-20, adR=40, afR=96, eR=18, aiR=-10)
    k_settle = add(k_ground, hz=0.015, sp=-2, hdyaw=-4, eL=4, lkL=-4)
    keys = [(0.0, stand), (0.12, k_hit), (0.42, k_buckle), (0.70, k_fall), (0.86, k_ground), (0.98, k_settle), (1.30, k_ground)]
    return [catmull(keys, f / FPS) for f in range(int(1.3 * FPS) + 1)]
clip('Death', death(), False)

# =====================================================================================  pré-visualização (render headless)
def setup_preview():
    sc = scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'MATERIAL'; sh.show_shadows = True; sh.show_cavity = True
    sc.render.resolution_x = 300; sc.render.resolution_y = 340
    sc.render.film_transparent = False
    gm = bpy.data.materials.new('Ground'); gm.diffuse_color = (0.35, 0.36, 0.38, 1)
    bpy.ops.mesh.primitive_plane_add(size=8)
    g = bpy.context.active_object; g.data.materials.append(gm)
    lm = bpy.data.materials.new('Line'); lm.diffuse_color = (0.2, 0.2, 0.22, 1)
    for i in range(-8, 9):
        bpy.ops.mesh.primitive_cube_add(size=1, location=(0, i * 0.25, 0.001)); o = bpy.context.active_object
        o.scale = (8, 0.006, 0.001); o.data.materials.append(lm)
    cam = bpy.data.objects.new('PreviewCam', bpy.data.cameras.new('PreviewCam'))
    sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.3
    return cam

def look(cam, pos, target):
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()

def render_sheet(name, frames, path):
    import numpy as np
    cam = bpy.data.objects['PreviewCam']
    views = [((-6, 0, 0.95), (0, 0, 0.95), 2.3), ((-4.2, -4.2, 2.6), (0, 0, 0.8), 2.4), ((0, 6.5, 10.0), (0, 0, 0.6), 2.6)]
    W, H = scene.render.resolution_x, scene.render.resolution_y
    sheet = np.zeros((H * len(views), W * len(frames), 4), dtype=np.float32)
    tmp = os.path.join(PREVIEW, '_tmp.png')
    for fi, f in enumerate(frames):
        scene.frame_set(f)
        for vi, (pos, tgt, sc_) in enumerate(views):
            look(cam, pos, tgt); cam.data.ortho_scale = sc_
            scene.render.filepath = tmp
            bpy.ops.render.render(write_still=True)
            img = bpy.data.images.load(tmp, check_existing=False)
            px = np.empty(W * H * 4, dtype=np.float32); img.pixels.foreach_get(px)
            bpy.data.images.remove(img)
            sheet[(len(views) - 1 - vi) * H:(len(views) - vi) * H, fi * W:(fi + 1) * W] = px.reshape(H, W, 4)
    out = bpy.data.images.new(name + '_sheet', W * len(frames), H * len(views))
    out.pixels.foreach_set(sheet.ravel())
    out.filepath_raw = path; out.file_format = 'PNG'; out.save()
    bpy.data.images.remove(out)

# =====================================================================================  exportação
def select_only(objs):
    for o in bpy.context.view_layer.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]

def export_fbx(path, objs, anim):
    select_only(objs)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                             apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', primary_bone_axis='Y',
                             secondary_bone_axis='X', armature_nodetype='NULL', use_armature_deform_only=True, mesh_smooth_type='FACE',
                             bake_anim=anim, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
                             bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0, bake_anim_step=1.0,
                             use_mesh_modifiers=False, path_mode='STRIP')

def reset_pose():
    arm.animation_data_clear()
    for pb in arm.pose.bones:
        pb.rotation_quaternion = Quaternion(); pb.location = Vector(); pb.scale = Vector((1, 1, 1))

os.makedirs(OUT, exist_ok=True)
if PREVIEW: os.makedirs(PREVIEW, exist_ok=True)

reset_pose()
if ONLY is None or 'Character' in ONLY:
    export_fbx(os.path.join(OUT, 'Character.fbx'), [arm, body], False)
    print('[VEIL] Character.fbx')

if PREVIEW: setup_preview()
report = {}
for name, (poses, loop) in CLIPS.items():
    if ONLY is not None and name not in ONLY and 'all' not in ONLY: continue
    reset_pose(); _prev_q.clear()
    STATS['overshoot'] = 0.0
    for f, p in enumerate(poses): key_pose(p, f)
    arm.animation_data.action.name = name
    scene.frame_start = 0; scene.frame_end = len(poses) - 1
    export_fbx(os.path.join(OUT, name + '.fbx'), [arm], True)
    report[name] = dict(frames=len(poses), seconds=round((len(poses) - 1) / FPS, 3), loop=loop, overshoot_cm=round(STATS['overshoot'] * 100, 2))
    print(f"[VEIL] {name}.fbx  {len(poses)} frames  IK além do alcance: {STATS['overshoot'] * 100:.2f} cm")
    if PREVIEW:
        n = len(poses) - 1
        fr = sorted(set(int(round(n * i / 7)) for i in range(8)))
        render_sheet(name, fr, os.path.join(PREVIEW, name + '.png'))

# Velocidades nativas (m/s) e dados para o Unity
rig = {
    'source': 'VEIL procedural (Blender ' + bpy.app.version_string + ')',
    'speeds': {'Walk': WALK['v'], 'Run': RUN['v'], 'CrouchWalk': CROUCH['v'], 'SneakRun': SNEAK['v']},
    'additive': ['LeanLeft', 'LeanRight', 'LeanNeutral'],
    'oneShot': ['IdleLook', 'IdleShift', 'StartWalk', 'StopWalk', 'StabFront', 'StabBack', 'HitReaction', 'Death'],
    'clips': report,
}
if ONLY is None:
    with open(os.path.join(OUT, 'VEIL_rig.json'), 'w', encoding='utf-8') as fh: json.dump(rig, fh, indent=2, ensure_ascii=False)
print('[VEIL] concluído')
