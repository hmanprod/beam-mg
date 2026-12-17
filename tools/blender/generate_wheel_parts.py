"""Génère les sous-parties originales de roue (2C) pour beam-mg.

Utilisation (headless, reproductible) :
    Blender -b --python tools/blender/generate_wheel_parts.py

Produit quatre OBJ normalisés dans Assets/_Project/Resources/BeamMG/Wheel/ :
  - tire.obj        pneu (rayon 1, largeur 1 le long de l'axe Y)
  - rim.obj         jante 5 branches (rayon 0.66, largeur 1.04)
  - brake_disc.obj  disque de frein (rayon 0.58, épaisseur 0.12)
  - caliper.obj     étrier en arc (rayon 0.43..0.68, épaisseur 0.30)

Aucune texture externe, aucun asset tiers : géométrie procédurale originale.
Convention de repère Blender : axe de roue = Z, rayons dans le plan XY.
L'export OBJ (forward -Z, up Y) place l'axe de roue sur Y dans Unity.
"""

import math
import os
import sys

import bpy

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT_DIR = os.path.join(ROOT, "Assets", "_Project", "Resources", "BeamMG", "Wheel")


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_material(name, color):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf is not None:
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
        if "Metallic" in bsdf.inputs:
            bsdf.inputs["Metallic"].default_value = 0.0
    return mat


def finish_mesh(name, verts, faces, uvs=None, smooth=False, color=(0.5, 0.5, 0.5)):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    if uvs is not None:
        layer = mesh.uv_layers.new(name="UVMap")
        for poly in mesh.polygons:
            for loop_index in poly.loop_indices:
                layer.data[loop_index].uv = uvs[mesh.loops[loop_index].vertex_index]
    if smooth:
        for poly in mesh.polygons:
            poly.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.data.materials.append(make_material(name + "_mat", color))
    # Normales cohérentes (faces fermées).
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    obj.select_set(False)
    if uvs is None:
        apply_box_uv(obj)
    return obj


def apply_box_uv(obj, scale=1.0):
    """Projection boîte déterministe (UV par face selon l'axe dominant)."""
    mesh = obj.data
    mesh.update()
    if not mesh.uv_layers:
        mesh.uv_layers.new(name="UVMap")
    layer = mesh.uv_layers.active.data
    for poly in mesh.polygons:
        n = poly.normal
        ax = 0 if abs(n.x) >= abs(n.y) and abs(n.x) >= abs(n.z) else (
            1 if abs(n.y) >= abs(n.z) else 2)
        for loop_index in poly.loop_indices:
            co = mesh.vertices[mesh.loops[loop_index].vertex_index].co
            if ax == 0:
                u, v = co.y, co.z
            elif ax == 1:
                u, v = co.x, co.z
            else:
                u, v = co.x, co.y
            layer[loop_index].uv = (u * scale, v * scale)


def revolve(name, profile, segments=40, smooth=True, color=(0.5, 0.5, 0.5),
            radius_wave=None, u_repeats=1.0):
    """Révolutionne un profil fermé [(r, z), ...] autour de l'axe Z Blender.

    UV : u = tour / repeats, v = longueur d'arc le long de la section
    (0..1), ce qui donne un vrai repère pour les textures de pneu/disque.
    """
    n = len(profile)
    lengths = [0.0]
    for i in range(n):
        r0, z0 = profile[i]
        r1, z1 = profile[(i + 1) % n]
        lengths.append(lengths[-1] + math.hypot(r1 - r0, z1 - z0))
    total_length = max(lengths[-1], 1e-6)
    v_coords = [lengths[i] / total_length for i in range(n)]
    verts = []
    uvs = []
    for s in range(segments):
        angle = 2.0 * math.pi * s / segments
        ca = math.cos(angle)
        sa = math.sin(angle)
        wave = 1.0
        if radius_wave is not None:
            wave = radius_wave(s, angle)
        for i, (r, z) in enumerate(profile):
            rr = r * wave if r > 0.5 else r
            verts.append((rr * ca, rr * sa, z))
            uvs.append((s / segments * u_repeats, v_coords[i]))
    faces = []
    for s in range(segments):
        s_next = (s + 1) % segments
        for i in range(n):
            i_next = (i + 1) % n
            a = s * n + i
            b = s_next * n + i
            c = s_next * n + i_next
            d = s * n + i_next
            faces.append((a, b, c, d))
    return finish_mesh(name, verts, faces, uvs, smooth=smooth, color=color)


def add_box(verts, faces, center, size, rot_z=0.0):
    """Ajoute un pavé orienté (rotation autour de Z Blender)."""
    cx, cy, cz = center
    sx, sy, sz = size
    base = len(verts)
    cr = math.cos(rot_z)
    sr = math.sin(rot_z)
    for ix in (-1, 1):
        for iy in (-1, 1):
            for iz in (-1, 1):
                x = ix * sx * 0.5
                y = iy * sy * 0.5
                verts.append((cx + x * cr - y * sr,
                              cy + x * sr + y * cr,
                              cz + iz * sz * 0.5))
    # indices locaux : (ix,iy,iz) -> 0..7 dans l'ordre (-,-,-),(-,-,+),(-,+,-),(-,+,+),(+,-,-),(+,-,+),(+,+,-),(+,+,+)
    quads = [
        (0, 1, 3, 2), (4, 6, 7, 5),
        (0, 4, 5, 1), (2, 3, 7, 6),
        (0, 2, 6, 4), (1, 5, 7, 3),
    ]
    for q in quads:
        faces.append(tuple(base + i for i in q))


def add_prism_spoke(verts, faces, r_inner, r_outer, w_inner, w_outer, z_half,
                    angle):
    """Branche de jante : prisme trapezoidal entre r_inner et r_outer."""
    ca = math.cos(angle)
    sa = math.sin(angle)
    base = len(verts)
    for r, w, z in (
        (r_inner, w_inner, -z_half), (r_outer, w_outer, -z_half),
        (r_inner, w_inner, z_half), (r_outer, w_outer, z_half),
    ):
        # direction radiale (ca, sa), direction tangente (-sa, ca)
        for side in (-1, 1):
            x = r * ca + side * w * 0.5 * (-sa)
            y = r * sa + side * w * 0.5 * ca
            verts.append((x, y, z))
    # ordre : [r_in,-z,side-], [r_in,-z,side+], [r_out,-z,side-], [r_out,-z,side+],
    #          [r_in,+z,side-], [r_in,+z,side+], [r_out,+z,side-], [r_out,+z,side+]
    quads = [
        (0, 2, 3, 1),     # face -z
        (4, 5, 7, 6),     # face +z
        (0, 1, 5, 4),     # côté intérieur
        (2, 6, 7, 3),     # côté extérieur
        (0, 4, 6, 2),     # flanc side -
        (1, 3, 7, 5),     # flanc side +
    ]
    for q in quads:
        faces.append(tuple(base + i for i in q))


def build_tire():
    # Section de pneu : flancs arrondis, bande de roulement, rainure centrale.
    profile = [
        (0.620, -0.360), (0.620, -0.450), (0.760, -0.500),
        (0.930, -0.492), (0.992, -0.400), (1.000, -0.120),
        (0.985, -0.060), (0.985, 0.060), (1.000, 0.120),
        (0.992, 0.400), (0.930, 0.492), (0.760, 0.500),
        (0.620, 0.450), (0.620, 0.360),
    ]

    def tread_wave(segment, angle):
        # Légers pavés alternés sur la bande de roulement (32 segments).
        return 1.0 + (0.008 if segment % 2 == 0 else -0.006)

    return revolve("tire", profile, segments=40, smooth=True,
                   color=(0.03, 0.03, 0.035), radius_wave=tread_wave,
                   u_repeats=4.0)


def build_rim():
    verts = []
    faces = []
    # Tonneau : anneau extérieur (r 0.605..0.66) sur ±0.52.
    n = 40
    for s in range(n):
        a = 2.0 * math.pi * s / n
        ca, sa = math.cos(a), math.sin(a)
        for r, z in ((0.605, -0.52), (0.66, -0.52), (0.66, 0.52), (0.605, 0.52)):
            verts.append((r * ca, r * sa, z))
    for s in range(n):
        sn = (s + 1) % n
        for i in range(4):
            inext = (i + 1) % 4
            faces.append((s * 4 + i, sn * 4 + i, sn * 4 + inext, s * 4 + inext))
    # Moyeu central.
    hub_profile = [(0.0001, -0.20), (0.170, -0.20), (0.170, 0.22),
                   (0.120, 0.26), (0.0001, 0.26)]
    base = len(verts)
    hub_seg = 24
    for s in range(hub_seg):
        a = 2.0 * math.pi * s / hub_seg
        ca, sa = math.cos(a), math.sin(a)
        for r, z in hub_profile:
            verts.append((r * ca, r * sa, z))
    for s in range(hub_seg):
        sn = (s + 1) % hub_seg
        for i in range(len(hub_profile) - 1):
            faces.append((base + s * len(hub_profile) + i,
                          base + sn * len(hub_profile) + i,
                          base + sn * len(hub_profile) + i + 1,
                          base + s * len(hub_profile) + i + 1))
    # 5 branches (doubles branches fines façon jante rally).
    for k in range(5):
        angle = 2.0 * math.pi * k / 5.0
        for offset in (-0.15, 0.15):
            a = angle + offset
            add_prism_spoke(verts, faces, 0.155, 0.615, 0.075, 0.060,
                            0.075, a)
    # 5 écrous de roue sur la face avant.
    for k in range(5):
        a = 2.0 * math.pi * k / 5.0 + math.pi / 5.0
        lug_profile = [(0.0001, 0.255), (0.032, 0.255), (0.032, 0.315),
                       (0.0001, 0.315)]
        base = len(verts)
        seg = 6
        cx, cy = 0.105 * math.cos(a), 0.105 * math.sin(a)
        for s in range(seg):
            aa = 2.0 * math.pi * s / seg
            for r, z in lug_profile:
                verts.append((cx + r * math.cos(aa), cy + r * math.sin(aa), z))
        for s in range(seg):
            sn = (s + 1) % seg
            for i in range(len(lug_profile) - 1):
                faces.append((base + s * 4 + i, base + sn * 4 + i,
                              base + sn * 4 + i + 1, base + s * 4 + i + 1))
    return finish_mesh("rim", verts, faces, None, smooth=False,
                       color=(0.62, 0.63, 0.66))


def build_disc():
    profile = [
        (0.080, -0.060), (0.580, -0.060), (0.580, 0.060),
        (0.300, 0.060), (0.280, 0.140), (0.130, 0.140),
        (0.100, 0.100), (0.080, 0.060),
    ]
    return revolve("brake_disc", profile, segments=36, smooth=False,
                   color=(0.38, 0.39, 0.41), u_repeats=4.0)


def build_caliper():
    """Étrier en arc centré sur la direction -Y Blender (= +Z OBJ/Unity)."""
    verts = []
    faces = []
    segments = 8
    center_angle = -math.pi / 2.0
    half_span = math.radians(26.0)
    inner_r = 0.43
    outer_r = 0.68
    z_half = 0.15
    # Arc principal (deux couches z pour fermer le volume).
    for s in range(segments + 1):
        t = s / segments
        a = center_angle - half_span + 2.0 * half_span * t
        ca, sa = math.cos(a), math.sin(a)
        # Chanfrein : extrémités légèrement rentrées.
        shrink = 0.0 if 0 < s < segments else 0.035
        for r, z in ((inner_r + shrink, -z_half),
                     (outer_r - shrink, -z_half),
                     (outer_r - shrink, z_half),
                     (inner_r + shrink, z_half)):
            verts.append((r * ca, r * sa, z))
    for s in range(segments):
        a0 = s * 4
        a1 = (s + 1) * 4
        for i in range(4):
            inext = (i + 1) % 4
            faces.append((a0 + i, a1 + i, a1 + inext, a0 + inext))
    # Fermeture des deux extrémités.
    for s, flip in ((0, False), (segments, True)):
        base = s * 4
        quad = (base, base + 1, base + 2, base + 3)
        faces.append(quad if not flip else quad[::-1])
    return finish_mesh("caliper", verts, faces, None, smooth=False,
                       color=(0.68, 0.12, 0.08))


def export(obj, filepath):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.wm.obj_export(
        filepath=filepath,
        export_selected_objects=True,
        apply_modifiers=True,
        export_uv=True,
        export_normals=True,
        export_materials=True,
        export_triangulated_mesh=False,
        forward_axis="NEGATIVE_Z",
        up_axis="Y",
    )
    obj.select_set(False)


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    builders = [
        ("tire.obj", build_tire),
        ("rim.obj", build_rim),
        ("brake_disc.obj", build_disc),
        ("caliper.obj", build_caliper),
    ]
    for filename, builder in builders:
        reset_scene()
        obj = builder()
        path = os.path.join(OUT_DIR, filename)
        export(obj, path)
        bounds = [obj.dimensions.x, obj.dimensions.y, obj.dimensions.z]
        print(f"exported {filename}: verts={len(obj.data.vertices)} "
              f"faces={len(obj.data.polygons)} dims=({bounds[0]:.3f}, "
              f"{bounds[1]:.3f}, {bounds[2]:.3f})")
    print("wheel parts written to", OUT_DIR)


if __name__ == "__main__":
    main()
