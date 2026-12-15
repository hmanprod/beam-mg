#!/usr/bin/env python3
"""Convertit un tracé TORCS (XML) en données de circuit pour beam-mg.

Entrée  : fichier XML de tracé TORCS (ex. palmela.xml, dépôt torcs-track-editor).
          La source n'est PAS versionnée (dépôt sans licence explicite) : elle vit
          dans Reference/torcs-track-editor/tracks/ (lab gitignoré, ADR 0005).
Sortie  : Assets/_Project/Data/SurfaceCircuit/palmela-derived.json, consommé par
          SurfaceCircuitBootstrap (Unity, JsonUtility).

Ce que fait le script (aucune dépendance à Unity) :
  1. parse les segments TORCS (str / lft / rgt, arc, radius, end radius) ;
  2. intègre le tracé au sol (cap initial +Z, droite = +yaw Unity), avec une
     correction de fermeture lisse (cap réparti puis position résiduelle) ;
  3. applique l'échelle et recentre la boîte englobante sur l'origine ;
  4. découpe le tour en 4 secteurs de surface (Asphalte, Humide, Gravier, Terre)
     aux joints de segments TORCS, et force un segment split-μ (la plus longue
     droite du secteur Terre : moitié gauche Asphalte / moitié droite Terre) ;
  5. génère les zones physiques orientées (OBB yaw, largeur × longueur), les
     rubans visuels par surface (couleur de surface = surface physique) et des
     points sondes (probes) pour les tests ;
  6. vérifie hors Unity la couverture de la piste (échantillonnage 1 m sur toute
     la largeur), le hors-piste, l'absence d'auto-intersection et les sondes.

Conventions (identiques au runtime C#) :
  - 1 unité = 1 mètre ; X à droite, Z avant, Y haut (Unity).
  - cap theta : direction = (sin theta, 0, cos theta) ; yawDeg = degrees(theta).
  - droite du parcours : (cos theta, 0, -sin theta).
  - zone OBB : centre (centerX, centerZ), yawDeg, `width` selon l'axe X local,
    `length` selon l'axe Z local. SurfaceZone.Contains projette le delta dans le
    repère local (rotation Y inverse) puis compare |x| <= width/2, |z| <= length/2.
  - ordre de résolution : les zones sont testées dans l'ordre du JSON (premier
    match gagne) ; le bootstrap ajoute EN DERNIER une zone hors-piste Terre
    groundSize × groundSize, qui ne sert que si aucune zone de piste ne matche.

Usage :
  python3 tools/track-conversion/convert_torcs_palmela.py \
      [--source Reference/torcs-track-editor/tracks/palmela.xml] \
      [--output Assets/_Project/Data/SurfaceCircuit/palmela-derived.json] \
      [--no-verify]
"""

from __future__ import annotations

import argparse
import json
import math
import xml.etree.ElementTree as ET
from dataclasses import dataclass
from pathlib import Path

# --- Paramètres de conversion -------------------------------------------------
SCALE = 2.0                 # échelle du tracé (×2 : tour ~2,8 km, tient dans 700 m)
WIDTH = 12.0                 # largeur de la piste (m), conservée de TORCS
ARC_STEP_DEG = 4.0           # sous-division max des virages : débord de coin ≤ (W/2)·δ
ARC_SIDE_MARGIN = 0.3        # élargissement latéral des sous-zones d'arc (m)
FINE_ARC_STEP_DEG = 0.05     # pas d'intégration angulaire (deg)
FINE_STR_STEP_M = 0.25       # pas d'intégration sur les droites (m, unités TORCS)
RENDER_ARC_STEP_DEG = 2.0    # pas des points de ruban visuel dans les virages (deg)
RENDER_STR_STEP_M = 4.0      # pas des points de ruban visuel dans les droites (m)
SPAWN_DISTANCE = 15.0        # spawn : distance depuis la ligne de départ (m)
GROUND_SIZE = 700.0          # sol visuel + zone hors-piste (m, centrés à l'origine)

# Indices = ordre de l'enum C# BeamMG.Runtime.Vehicle.SurfaceType
# (Asphalt, Gravel, Dirt, Wet) — ne pas reordonner sans modifier l'enum.
SURFACE_ASPHALT, SURFACE_GRAVEL, SURFACE_DIRT, SURFACE_WET = 0, 1, 2, 3
SURFACE_NAMES = {
    SURFACE_ASPHALT: "Asphalt",
    SURFACE_GRAVEL: "Gravel",
    SURFACE_DIRT: "Dirt",
    SURFACE_WET: "Wet",
}
# Ordre des secteurs dans le sens de parcours (quarts du tour).
SECTOR_SURFACES = (SURFACE_ASPHALT, SURFACE_WET, SURFACE_GRAVEL, SURFACE_DIRT)
SPLIT_ENABLED = True

SOURCE_URL = (
    "https://github.com/JosePedroDias/torcs-track-editor"
    "/blob/master/tracks/palmela.xml"
)


# --- Lecture du XML TORCS -----------------------------------------------------
@dataclass
class TorcsSegment:
    kind: str          # 'str' | 'lft' | 'rgt'
    length: float      # longueur (m, TORCS) — droites uniquement
    arc_deg: float     # angle positif (deg) — virages uniquement
    radius: float      # rayon de départ (m, TORCS)
    end_radius: float  # rayon de fin (m, TORCS) ; = radius si constant

    @property
    def signed_arc_deg(self) -> float:
        if self.kind == "rgt":
            return self.arc_deg
        if self.kind == "lft":
            return -self.arc_deg
        return 0.0

    @property
    def walk_length(self) -> float:
        """Longueur de ligne médiane (m, TORCS)."""
        if self.kind == "str":
            return self.length
        return math.radians(self.arc_deg) * 0.5 * (self.radius + self.end_radius)


def _local_name(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def _find_section(parent: ET.Element, name: str) -> ET.Element:
    for child in parent:
        if _local_name(child.tag) == "section" and child.get("name") == name:
            return child
    raise ValueError(f"Section TORCS introuvable : {name!r}")


def _read_attributes(section: ET.Element) -> dict[str, str]:
    attrs: dict[str, str] = {}
    for child in section:
        tag = _local_name(child.tag)
        if tag in ("attstr", "attnum"):
            attrs[child.get("name", "")] = (child.get("val") or "").strip()
    return attrs


def parse_torcs_segments(xml_path: Path) -> tuple[list[TorcsSegment], float]:
    """Lit Track Segments ; retourne (segments, largeur déclarée par le fichier)."""
    root = ET.parse(xml_path).getroot()
    main_track = _find_section(root, "Main Track")
    declared_width = WIDTH
    for child in main_track:
        if _local_name(child.tag) == "attnum" and child.get("name") == "width":
            declared_width = float(child.get("val") or declared_width)

    track_segments = _find_section(main_track, "Track Segments")
    segments: list[TorcsSegment] = []
    for section in track_segments:
        if _local_name(section.tag) != "section":
            continue
        attrs = _read_attributes(section)
        kind = attrs.get("type", "")
        if kind == "str":
            length = float(attrs["lg"])
            if length <= 0.0:
                raise ValueError("Segment droit de longueur nulle.")
            segments.append(TorcsSegment("str", length, 0.0, 0.0, 0.0))
        elif kind in ("lft", "rgt"):
            arc_deg = float(attrs["arc"])
            radius = float(attrs["radius"])
            end_text = attrs.get("end radius", "")
            end_radius = float(end_text) if end_text else radius
            if arc_deg <= 0.0 or radius <= 0.0 or end_radius <= 0.0:
                raise ValueError(f"Virage invalide : {attrs}")
            segments.append(TorcsSegment(kind, 0.0, arc_deg, radius, end_radius))
        else:
            raise ValueError(f"Type de segment TORCS inconnu : {kind!r}")

    if not segments:
        raise ValueError("Aucun segment dans Track Segments.")
    return segments, declared_width


# --- Intégration du tracé -----------------------------------------------------
def _build_steps(segments: list[TorcsSegment]) -> list[list[tuple[float, float]]]:
    """Pas fins d'intégration : (dtheta signé [rad], ds [m, unités TORCS]).

    Les rayons sont interpolés linéairement en fonction de l'angle (hypothèse
    qui ferme le mieux le tracé TORCS). Les pas d'un même virage sont
    réguliers en angle (u = fraction angulaire).
    """
    steps_per_segment: list[list[tuple[float, float]]] = []
    for seg in segments:
        if seg.kind == "str":
            n = max(1, int(round(seg.length / FINE_STR_STEP_M)))
            ds = seg.length / n
            steps_per_segment.append([(0.0, ds)] * n)
        else:
            n = max(2, int(round(seg.arc_deg / FINE_ARC_STEP_DEG)))
            signed_arc = math.radians(seg.signed_arc_deg)
            dphi = signed_arc / n
            steps: list[tuple[float, float]] = []
            for i in range(n):
                u_mid = (i + 0.5) / n
                radius_mid = seg.radius + (seg.end_radius - seg.radius) * u_mid
                steps.append((dphi, radius_mid * abs(dphi)))
            steps_per_segment.append(steps)
    return steps_per_segment


def _walk(
    segments: list[TorcsSegment],
    steps_per_segment: list[list[tuple[float, float]]],
    total_arc_length: float,
    cap_error: float,
):
    """Intègre le tracé ; correction de cap -f·cap_error réservée aux virages.

    f = fraction de la longueur cumulée des virages (0 au départ, 1 à la fin).
    f n'évolue que pendant les pas d'arc : dans une droite, f est constante,
    donc le cap est constant et la droite reste parfaitement rectiligne.

    Retourne (trace, cap_final_brut, x_final, z_final) en unités TORCS.
    Chaque point de trace : (u, x, z, theta_corrige, dist, f).
    u = fraction angulaire dans un virage, fraction de longueur dans une droite.
    """
    theta_raw = 0.0
    x = z = dist = arc_done = 0.0
    trace = []
    for seg, steps in zip(segments, steps_per_segment):
        seg_length = sum(ds for _, ds in steps)
        arc_steps = sum(1 for dtheta, _ in steps if dtheta != 0.0)
        cum, k_arc = 0.0, 0
        f = 0.0 if total_arc_length <= 1e-9 else arc_done / total_arc_length
        points = [(0.0, x, z, theta_raw - f * cap_error, dist, f)]
        for dtheta, ds in steps:
            f_before = 0.0 if total_arc_length <= 1e-9 else arc_done / total_arc_length
            if dtheta != 0.0:
                arc_done += ds
            f_after = 0.0 if total_arc_length <= 1e-9 else arc_done / total_arc_length
            f_mid = 0.5 * (f_before + f_after)
            cap_mid = theta_raw + 0.5 * dtheta - f_mid * cap_error
            x += math.sin(cap_mid) * ds
            z += math.cos(cap_mid) * ds
            theta_raw += dtheta
            dist += ds
            cum += ds
            if seg.kind == "str":
                u = cum / seg_length
            else:
                k_arc += 1
                u = k_arc / arc_steps
            cap_after = theta_raw - f_after * cap_error
            points.append((u, x, z, cap_after, dist, f_after))
        # Dernier point : u = 1 exactement (évite 0.9999999).
        last = points[-1]
        points[-1] = (1.0, last[1], last[2], last[3], last[4], last[5])
        trace.append({"seg": seg, "Points": points})
    return trace, theta_raw, x, z


def _sample(info: dict, u: float) -> tuple[float, float, float, float]:
    """Interpole (x, z, theta, dist) à la fraction u d'un segment tracé."""
    pts = info["Points"]
    if u <= 0.0:
        p = pts[0]
        return p[1], p[2], p[3], p[4]
    if u >= 1.0:
        p = pts[-1]
        return p[1], p[2], p[3], p[4]
    # Recherche dichotomique de l'intervalle [pts[i], pts[i+1]].
    lo, hi = 0, len(pts) - 1
    while hi - lo > 1:
        mid = (lo + hi) // 2
        if pts[mid][0] <= u:
            lo = mid
        else:
            hi = mid
    a, b = pts[lo], pts[hi]
    span = b[0] - a[0]
    f = 0.0 if span <= 1e-12 else (u - a[0]) / span
    return (
        a[1] + (b[1] - a[1]) * f,
        a[2] + (b[2] - a[2]) * f,
        a[3] + (b[3] - a[3]) * f,
        a[4] + (b[4] - a[4]) * f,
    )


def _right(theta: float) -> tuple[float, float]:
    """Vecteur « droite du parcours » pour un cap theta : (cos, -sin) en (X, Z)."""
    return math.cos(theta), -math.sin(theta)


def _round(value: float, digits: int = 3) -> float:
    rounded = round(float(value), digits)
    return 0.0 if rounded == 0.0 else rounded


def _yaw_deg(theta_rad: float) -> float:
    """Cap en degres, ramene dans (-180, 180] (equivalent a 360 deg pres)."""
    deg = (math.degrees(theta_rad) + 180.0) % 360.0 - 180.0
    return 180.0 if deg <= -180.0 else deg


# --- Génération du circuit ----------------------------------------------------
def build_circuit(
    segments: list[TorcsSegment],
    trace: list[dict],
    total_length: float,
    source_label: str,
) -> tuple[dict, list[dict]]:
    """Construit le dictionnaire JSON (valeurs arrondies) et la trace de contrôle."""
    seg_infos: list[dict] = []
    for index, (seg, tr) in enumerate(zip(segments, trace)):
        pts = tr["Points"]
        seg_infos.append(
            {
                "index": index,
                "seg": seg,
                "Points": pts,
                "start": pts[0][4],
                "end": pts[-1][4],
                "Length": pts[-1][4] - pts[0][4],
                "Surface": SURFACE_ASPHALT,
                "sector": 0,
                "split": False,
            }
        )

    sector_count = len(SECTOR_SURFACES)
    for info in seg_infos:
        d_mid = 0.5 * (info["start"] + info["end"])
        sector = min(sector_count - 1, int(math.floor(sector_count * d_mid / total_length)))
        info["sector"] = sector
        info["Surface"] = SECTOR_SURFACES[sector]

    # Split-μ : plus longue droite du secteur Terre (repli : plus longue droite).
    split_info = None
    if SPLIT_ENABLED:
        candidates = [
            info for info in seg_infos
            if info["seg"].kind == "str" and info["Surface"] == SURFACE_DIRT
        ]
        if not candidates:
            candidates = [info for info in seg_infos if info["seg"].kind == "str"]
        if candidates:
            split_info = max(candidates, key=lambda info: info["Length"])
            split_info["split"] = True

    # --- Zones physiques -------------------------------------------------------
    zones: list[dict] = []

    def add_zone(surface: int, cx: float, cz: float, theta: float, length: float, width: float):
        zones.append(
            {
                "Surface": int(surface),
                "CenterX": _round(cx),
                "CenterZ": _round(cz),
                "YawDeg": _round(_yaw_deg(theta)),
                "Length": _round(length),
                "Width": _round(width),
            }
        )

    for info in seg_infos:
        seg = info["seg"]
        if seg.kind == "str":
            xm, zm, theta_m, _ = _sample(info, 0.5)
            if info["split"]:
                rx, rz = _right(theta_m)
                # Moitié gauche = Asphalte, moitié droite = Terre.
                for side, surface in ((-1.0, SURFACE_ASPHALT), (1.0, SURFACE_DIRT)):
                    off = side * WIDTH * 0.25
                    add_zone(
                        surface, xm + rx * off, zm + rz * off, theta_m,
                        info["Length"], WIDTH * 0.5,
                    )
            else:
                add_zone(info["Surface"], xm, zm, theta_m, info["Length"], WIDTH)
        else:
            # Sous-arcs réguliers en angle ; u est la fraction angulaire.
            n = max(1, int(math.ceil(seg.arc_deg / ARC_STEP_DEG)))
            dphi = math.radians(seg.arc_deg) / n
            for j in range(n):
                u_mid = (j + 0.5) / n
                xm, zm, theta_m, _ = _sample(info, u_mid)
                radius_mid = (seg.radius + (seg.end_radius - seg.radius) * u_mid) * SCALE
                length = (radius_mid + WIDTH * 0.5) * dphi
                add_zone(
                    info["Surface"], xm, zm, theta_m,
                    length, WIDTH + ARC_SIDE_MARGIN,
                )

    # --- Rubans visuels ---------------------------------------------------------
    groups: list[dict] = []
    current = None
    for info in seg_infos:
        seg = info["seg"]
        if seg.kind == "str":
            n = max(1, int(round(info["Length"] / (RENDER_STR_STEP_M * SCALE))))
        else:
            n = max(2, int(math.ceil(seg.arc_deg / RENDER_ARC_STEP_DEG)))
        rpts: list[tuple[float, float, float]] = []
        for k in range(n + 1):
            x, z, theta, _ = _sample(info, k / n)
            rpts.append((x, z, theta))

        if info["split"]:
            current = None
            for side, surface in ((-1.0, SURFACE_ASPHALT), (1.0, SURFACE_DIRT)):
                off = side * WIDTH * 0.25
                pts = [
                    (x + math.cos(theta) * off, z - math.sin(theta) * off)
                    for (x, z, theta) in rpts
                ]
                groups.append(
                    {
                        "Surface": surface,
                        "Width": WIDTH * 0.5,
                        "LateralOffset": off,
                        "Points": pts,
                    }
                )
            continue

        if current is None or current["Surface"] != info["Surface"]:
            current = {
                "Surface": info["Surface"],
                "Width": WIDTH,
                "LateralOffset": 0.0,
                "Points": [],
            }
            groups.append(current)
            start_index = 0
        else:
            start_index = 1  # le point de joint est déjà le dernier du groupe
        current["Points"].extend((x, z) for (x, z, _) in rpts[start_index:])

    ribbons = [
        {
            "Surface": int(g["Surface"]),
            "Width": _round(g["Width"]),
            "LateralOffset": _round(g["LateralOffset"]),
            "Points": [
                {"X": _round(x), "Z": _round(z)} for (x, z) in g["Points"]
            ],
        }
        for g in groups
    ]

    # --- Sondes (probes) --------------------------------------------------------
    probes: list[dict] = []

    def add_probe(label: str, x: float, z: float, surface: int):
        probes.append(
            {
                "Label": label,
                "X": _round(x),
                "Z": _round(z),
                "Surface": int(surface),
            }
        )

    for sector, surface in enumerate(SECTOR_SURFACES):
        members = [
            info for info in seg_infos
            if info["sector"] == sector and not info["split"]
        ]
        if not members:
            continue
        longest = max(members, key=lambda info: info["Length"])
        x, z, _, _ = _sample(longest, 0.5)
        add_probe(f"sector_{sector}_{SURFACE_NAMES[surface].lower()}", x, z, surface)

    if split_info is not None:
        xm, zm, theta_m, _ = _sample(split_info, 0.5)
        rx, rz = _right(theta_m)
        add_probe("split_left_asphalt", xm + rx * (-WIDTH * 0.25), zm + rz * (-WIDTH * 0.25), SURFACE_ASPHALT)
        add_probe("split_right_dirt", xm + rx * (WIDTH * 0.25), zm + rz * (WIDTH * 0.25), SURFACE_DIRT)

    # Point hors-piste : coin du sol, à distance vérifiée de la piste.
    lane_points = _dense_lane(seg_infos, step=2.0)
    best_offtrack = None
    for gx, gz in ((GROUND_SIZE * 0.5 - 10.0, GROUND_SIZE * 0.5 - 10.0),
                   (-(GROUND_SIZE * 0.5 - 10.0), GROUND_SIZE * 0.5 - 10.0),
                   (GROUND_SIZE * 0.5 - 10.0, -(GROUND_SIZE * 0.5 - 10.0)),
                   (-(GROUND_SIZE * 0.5 - 10.0), -(GROUND_SIZE * 0.5 - 10.0))):
        if _min_distance_to_points(gx, gz, lane_points) > WIDTH + 20.0:
            best_offtrack = (gx, gz)
            break
    if best_offtrack is not None:
        add_probe("offtrack_dirt", best_offtrack[0], best_offtrack[1], SURFACE_DIRT)

    # --- Secteurs, spawn, ligne de départ, split --------------------------------
    sectors = []
    for sector, surface in enumerate(SECTOR_SURFACES):
        members = [info for info in seg_infos if info["sector"] == sector]
        start = min(info["start"] for info in members)
        length = sum(info["Length"] for info in members)
        sectors.append(
            {
                "Surface": int(surface),
                "StartDistance": _round(start),
                "Length": _round(length),
            }
        )

    x0, z0, theta0, _ = _sample(seg_infos[0], 0.0)
    sx, sz, stheta, _ = _sample(seg_infos[0], min(1.0, SPAWN_DISTANCE / seg_infos[0]["Length"]))

    split_data = {
        "Enabled": split_info is not None,
        "SurfaceLeft": SURFACE_ASPHALT,
        "SurfaceRight": SURFACE_DIRT,
        "CenterX": 0.0,
        "CenterZ": 0.0,
        "YawDeg": 0.0,
        "Length": 0.0,
        "HalfWidth": _round(WIDTH * 0.5),
        "StartDistance": 0.0,
        "EndDistance": 0.0,
    }
    if split_info is not None:
        xm, zm, theta_m, _ = _sample(split_info, 0.5)
        split_data.update(
            {
                "CenterX": _round(xm),
                "CenterZ": _round(zm),
                "YawDeg": _round(_yaw_deg(theta_m)),
                "Length": _round(split_info["Length"]),
                "StartDistance": _round(split_info["start"]),
                "EndDistance": _round(split_info["end"]),
            }
        )

    data = {
        "Name": "Surface Circuit - Palmela (derive TORCS)",
        "Source": f"{source_label} - {SOURCE_URL} (trace redessine, echelle x{SCALE:g})",
        "Scale": _round(SCALE),
        "Width": _round(WIDTH),
        "Length": _round(total_length),
        "GroundSize": _round(GROUND_SIZE),
        "Spawn": {
            "X": _round(sx),
            "Z": _round(sz),
            "YawDeg": _round(_yaw_deg(stheta)),
        },
        "StartLine": {
            "X": _round(x0),
            "Z": _round(z0),
            "YawDeg": _round(_yaw_deg(theta0)),
        },
        "SplitMu": split_data,
        "Sectors": sectors,
        "Zones": zones,
        "Ribbons": ribbons,
        "Probes": probes,
    }
    return data, seg_infos


def _u_at_distance(info: dict, dist: float) -> float:
    """Fraction u correspondant à une distance le long du segment.

    u est angulaire dans un virage et linéaire en longueur dans une droite :
    on interpole u en fonction de la distance sur les points fins de la trace.
    """
    pts = info["Points"]
    if dist <= pts[0][4]:
        return 0.0
    if dist >= pts[-1][4]:
        return 1.0
    lo, hi = 0, len(pts) - 1
    while hi - lo > 1:
        mid = (lo + hi) // 2
        if pts[mid][4] <= dist:
            lo = mid
        else:
            hi = mid
    a, b = pts[lo], pts[hi]
    span = b[4] - a[4]
    f = 0.0 if span <= 1e-12 else (dist - a[4]) / span
    return a[0] + (b[0] - a[0]) * f


def _dense_lane(seg_infos: list[dict], step: float = 1.0) -> list[tuple[float, float, float]]:
    """Échantillonne la ligne médiane : (x, z, dist) tous les `step` mètres."""
    total = seg_infos[-1]["end"]
    count = max(1, int(math.ceil(total / step)))
    samples: list[tuple[float, float, float]] = []
    idx = 0
    for k in range(count + 1):
        dist = min(total, k * total / count)
        while idx < len(seg_infos) - 1 and dist > seg_infos[idx]["end"]:
            idx += 1
        info = seg_infos[idx]
        u = _u_at_distance(info, dist)
        x, z, _, _ = _sample(info, u)
        samples.append((x, z, dist))
    return samples


def _min_distance_to_points(x: float, z: float, points: list[tuple[float, float, float]]) -> float:
    best = float("inf")
    for px, pz, _ in points:
        dx = x - px
        dz = z - pz
        d = dx * dx + dz * dz
        if d < best:
            best = d
    return math.sqrt(best)


# --- Vérification hors Unity --------------------------------------------------
def _contains_zone(zone: dict, x: float, z: float) -> bool:
    """Réplique exacte de SurfaceZone.Contains en repère local (yaw)."""
    yaw = math.radians(zone["YawDeg"])
    c, s = math.cos(yaw), math.sin(yaw)
    dx = x - zone["CenterX"]
    dz = z - zone["CenterZ"]
    local_x = dx * c - dz * s
    local_z = dx * s + dz * c
    return abs(local_x) <= abs(zone["Width"]) * 0.5 and abs(local_z) <= abs(zone["Length"]) * 0.5


def _resolve(data: dict, x: float, z: float) -> int | None:
    """Résolution runtime : première zone qui matche, puis hors-piste Terre."""
    for zone in data["Zones"]:
        if _contains_zone(zone, x, z):
            return zone["Surface"]
    half = data["GroundSize"] * 0.5
    if abs(x) <= half and abs(z) <= half:
        return SURFACE_DIRT
    return None


def verify(data: dict, seg_infos: list[dict]) -> int:
    """Vérifie la cohérence des données ; retourne le nombre d'échecs."""
    failures: list[str] = []

    def check(condition: bool, message: str):
        if not condition:
            failures.append(message)

    total = data["Length"]
    xs = [info["Points"][k][1] for info in seg_infos for k in range(len(info["Points"]))]
    zs = [info["Points"][k][2] for info in seg_infos for k in range(len(info["Points"]))]
    width_x, width_z = max(xs) - min(xs), max(zs) - min(zs)
    closure = math.hypot(seg_infos[-1]["Points"][-1][1] - seg_infos[0]["Points"][0][1],
                         seg_infos[-1]["Points"][-1][2] - seg_infos[0]["Points"][0][2])
    # Cap final ramene dans (-180, 180] : un tour complet (360 deg) equivaut a 0.
    final_cap = math.radians(((math.degrees(seg_infos[-1]["Points"][-1][3]) + 180.0) % 360.0) - 180.0)

    print(f"longueur          : {total:.1f} m ({len(seg_infos)} segments TORCS)")
    print(f"emprise           : {width_x:.1f} x {width_z:.1f} m "
          f"(sol {data['GroundSize']:.0f} x {data['GroundSize']:.0f} m)")
    print(f"fermeture         : {closure:.6f} m, cap final {math.degrees(final_cap):.6f} deg")
    print(f"spawn             : ({data['Spawn']['X']:.1f}, {data['Spawn']['Z']:.1f}) "
          f"yaw {data['Spawn']['YawDeg']:.2f} deg")
    print(f"ligne de depart   : ({data['StartLine']['X']:.1f}, {data['StartLine']['Z']:.1f})")
    for sector in data["Sectors"]:
        name = SURFACE_NAMES[sector["Surface"]]
        print(f"secteur {name:7s}      : debut {sector['StartDistance']:7.1f} m, "
              f"longueur {sector['Length']:6.1f} m ({100.0 * sector['Length'] / total:4.1f} %)")
    split = data["SplitMu"]
    if split["Enabled"]:
        print(f"split-mu          : ({split['CenterX']:.1f}, {split['CenterZ']:.1f}) "
              f"yaw {split['YawDeg']:.1f} deg, longueur {split['Length']:.1f} m "
              f"[{split['StartDistance']:.1f} -> {split['EndDistance']:.1f} m]")
    else:
        print("split-mu          : absent")
    print(f"zones physiques   : {len(data['Zones'])}")
    print(f"rubans visuels    : {len(data['Ribbons'])} "
          f"({sum(len(r['Points']) for r in data['Ribbons'])} points)")
    print(f"sondes            : {len(data['Probes'])}")

    # 1) Géométrie / fermeture / taille.
    check(closure < 1e-6, f"boucle non fermee ({closure:.6f} m)")
    check(abs(math.degrees(final_cap)) < 1e-4, f"cap final non nul ({math.degrees(final_cap):.6f} deg)")
    check(max(width_x, width_z) <= GROUND_SIZE - 2.0,
          f"emprise ({width_x:.1f} x {width_z:.1f}) trop grande pour le sol {GROUND_SIZE:.0f} m")
    check(len(data["Sectors"]) == len(SECTOR_SURFACES), "nombre de secteurs incorrect")
    check(all(s["Length"] > total / len(SECTOR_SURFACES) * 0.5 for s in data["Sectors"]),
          "secteur de surface trop petit (equilibre du decoupage en quarts)")

    # 2) Sondes.
    probe_ok = 0
    for probe in data["Probes"]:
        got = _resolve(data, probe["X"], probe["Z"])
        if got == probe["Surface"]:
            probe_ok += 1
        else:
            check(False, f"probe {probe['Label']}: attendu {SURFACE_NAMES[probe['Surface']]}, "
                         f"obtenu {SURFACE_NAMES.get(got, got)}")
    check(probe_ok == len(data["Probes"]) and len(data["Probes"]) >= 6,
          f"sondes : {probe_ok}/{len(data['Probes'])} valides")
    print(f"sondes valides    : {probe_ok}/{len(data['Probes'])}")

    # 3) Couverture de la piste : toute la largeur, tous les 1 m.
    #    Tolérance de joint : dans les 1,2 m autour d'un joint où la surface
    #    change, un point peut résoudre sur la surface du segment voisin
    #    (débord de coin d'une sous-zone de virage, <= (W/2) * delta).
    lane = _dense_lane(seg_infos, step=1.0)
    joint_tol = 1.2
    offsets = [-WIDTH * 0.5 + 0.05, -WIDTH * 0.25, -0.2, 0.2, WIDTH * 0.25, WIDTH * 0.5 - 0.05]
    total_checks = 0
    edge_checks = 0
    coverage_failures = 0
    offtrack_failures = 0
    joint_tolerated = 0
    worst_edge_excess = 0.0

    idx = 0
    for k in range(len(lane)):
        x_s, z_s, along = lane[k]
        while idx < len(seg_infos) - 1 and along > seg_infos[idx]["end"] + 1e-9:
            idx += 1
        info = seg_infos[idx]
        prev = seg_infos[(idx - 1) % len(seg_infos)]
        nxt = seg_infos[(idx + 1) % len(seg_infos)]
        to_start = along - info["start"]
        to_end = info["end"] - along
        near_joint = min(to_start, to_end) <= joint_tol
        u = _u_at_distance(info, along)
        _, _, theta, _ = _sample(info, u)
        rx, rz = _right(theta)
        for off in offsets:
            px = x_s + rx * off
            pz = z_s + rz * off
            if info["split"]:
                expected = SURFACE_ASPHALT if off < 0.0 else SURFACE_DIRT
            else:
                expected = info["Surface"]
            got = _resolve(data, px, pz)
            total_checks += 1
            if got == expected:
                continue
            # Débord de joint toléré (surface voisine uniquement).
            neighbours = {prev["Surface"], nxt["Surface"]}
            if info["split"]:
                neighbours |= {SURFACE_ASPHALT, SURFACE_DIRT}
            if near_joint and got in neighbours:
                joint_tolerated += 1
                worst_edge_excess = max(worst_edge_excess, min(to_start, to_end))
            else:
                coverage_failures += 1
                if coverage_failures <= 10:
                    print(f"  ECHEC couverture: ({px:.1f}, {pz:.1f}) seg {idx} {info['seg'].kind} "
                          f"off {off:+.2f} attendu {SURFACE_NAMES[expected]} obtenu {SURFACE_NAMES.get(got, got)}")
        # 4) Hors-piste : à 1,5 m au-delà du bord (point dans le sol visuel), si le
        #    point n'est pas à portée d'un autre tronçon de la piste (> 6,8 m).
        for off in (-(WIDTH * 0.5 + 1.5), WIDTH * 0.5 + 1.5):
            px = x_s + rx * off
            pz = z_s + rz * off
            inside_ground = abs(px) <= GROUND_SIZE * 0.5 and abs(pz) <= GROUND_SIZE * 0.5
            if inside_ground and _min_distance_to_points(px, pz, lane) > WIDTH * 0.5 + 0.8:
                edge_checks += 1
                if _resolve(data, px, pz) != SURFACE_DIRT:
                    offtrack_failures += 1
                    if offtrack_failures <= 10:
                        print(f"  ECHEC hors-piste: ({px:.1f}, {pz:.1f}) seg {idx}")

    check(coverage_failures == 0, f"couverture : {coverage_failures} echec(s) sur {total_checks} points")
    check(offtrack_failures == 0 and edge_checks > 500,
          f"hors-piste : {offtrack_failures} echec(s) sur {edge_checks} points")
    print(f"couverture piste  : {total_checks - coverage_failures - joint_tolerated}/{total_checks} points exacts, "
          f"{joint_tolerated} debord(s) de joint tolere(s) (<= {joint_tol:.1f} m), {coverage_failures} echec(s)")
    print(f"hors-piste        : {edge_checks - offtrack_failures}/{edge_checks} points a +1,5 m du bord = Terre")
    print(f"debord de joint   : {worst_edge_excess:.2f} m max (coin de zone de virage, surface voisine)")

    # 5) Auto-intersection : deux points distants de plus de 40 m le long de la
    #    piste ne doivent pas s'approcher à moins de WIDTH + 2 m.
    stride = 2
    sub = lane[::stride]
    min_clearance = float("inf")
    for a in range(len(sub)):
        xa, za, da = sub[a]
        for b in range(a + 1, len(sub)):
            xb, zb, db = sub[b]
            gap = abs(db - da)
            gap = min(gap, total - gap)
            if gap <= 40.0:
                continue
            d = math.hypot(xa - xb, za - zb)
            if d < min_clearance:
                min_clearance = d
    check(min_clearance > WIDTH + 2.0,
          f"passages trop proches : {min_clearance:.1f} m (minimum requis {WIDTH + 2.0:.1f} m)")
    print(f"garde au sol      : {min_clearance:.1f} m entre troncons non adjacents")

    # 6) Cohérence des rubans et de la ligne de départ.
    for i, ribbon in enumerate(data["Ribbons"]):
        check(ribbon["Width"] > 0.0 and len(ribbon["Points"]) >= 2,
              f"ruban {i} invalide ({len(ribbon['Points'])} points)")
    check(len(data["Ribbons"]) >= 4, "moins de 4 rubans visuels")
    spawn_surface = _resolve(data, data["Spawn"]["X"], data["Spawn"]["Z"])
    check(spawn_surface == SURFACE_ASPHALT,
          f"le spawn n'est pas sur l'asphalte ({SURFACE_NAMES.get(spawn_surface, spawn_surface)})")
    check(abs(data["Spawn"]["YawDeg"]) < 1.0, "le spawn n'est pas cap +Z")

    if failures:
        print(f"\nECHEC : {len(failures)} probleme(s)")
        for message in failures:
            print(f"  - {message}")
        return 1
    print("\nOK : circuit verifie hors Unity.")
    return 0


# --- Programme principal ------------------------------------------------------
def main() -> int:
    root = Path(__file__).resolve().parents[2]  # racine du projet Unity
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument(
        "--source", type=Path,
        default=root / "Reference/torcs-track-editor/tracks/palmela.xml",
    )
    parser.add_argument(
        "--output", type=Path,
        default=root / "Assets/_Project/Data/SurfaceCircuit/palmela-derived.json",
    )
    parser.add_argument("--no-verify", action="store_true", help="ne pas verifier apres generation")
    args = parser.parse_args()

    if not args.source.exists():
        print(f"Source introuvable : {args.source}")
        print("La recuperer (non versionnee) :")
        print(f"  mkdir -p {args.source.parent}")
        print(f"  curl -fsSL -o {args.source} {SOURCE_URL.replace('/blob/', '/raw/')}")
        return 2

    segments, declared_width = parse_torcs_segments(args.source)
    print(f"source            : {args.source.name} ({len(segments)} segments, largeur declaree {declared_width:g} m)")
    if abs(declared_width - WIDTH) > 1e-6:
        print(f"  note : largeur TORCS {declared_width:g} m -> {WIDTH:g} m conservee pour la conversion")

    steps = _build_steps(segments)
    total_torcs = sum(seg.walk_length for seg in segments)
    total_arc_length = sum(seg.walk_length for seg in segments if seg.kind != "str")

    # Passe 1 : cap brut. Un circuit ferme tourne d'un tour entier (+/-360 deg) :
    # l'erreur de cap a corriger est l'ecart au tour entier (ex. 361 deg -> +1 deg).
    _, raw_cap_end, raw_x_end, raw_z_end = _walk(segments, steps, total_arc_length, 0.0)
    turns = round(raw_cap_end / (2.0 * math.pi))
    cap_error = raw_cap_end - turns * 2.0 * math.pi
    # Passe 2 : correction de cap -f * cap_error concentree dans les virages ;
    # f est constant sur chaque droite, donc les droites restent rectilignes.
    trace, cap_end_2, x_end_2, z_end_2 = _walk(segments, steps, total_arc_length, cap_error)
    residual = math.hypot(x_end_2, z_end_2)
    print(f"fermeture brute   : cap {math.degrees(raw_cap_end):+.2f} deg "
          f"(erreur {math.degrees(cap_error):+.3f} deg), "
          f"derive {SCALE * math.hypot(raw_x_end, raw_z_end):.2f} m (avant correction)")
    print(f"correction lisse  : residu de position {SCALE * residual:.2f} m reparti dans les virages")

    # Correction du residu de position : translation f * (-residu). f est constant
    # sur chaque droite -> la droite est translatee en bloc, sans courbure ajoutee.
    flat_points = [p for tr in trace for p in tr["Points"]]
    corrected = [
        (x - f * x_end_2, z - f * z_end_2)
        for (_u, x, z, _theta, _dist, f) in flat_points
    ]
    min_x = min(p[0] for p in corrected)
    max_x = max(p[0] for p in corrected)
    min_z = min(p[1] for p in corrected)
    max_z = max(p[1] for p in corrected)
    shift_x = 0.5 * (min_x + max_x)
    shift_z = 0.5 * (min_z + max_z)

    k = 0
    for tr in trace:
        new_points = []
        for (u, _x, _z, theta, dist, f) in tr["Points"]:
            cx, cz = corrected[k]
            k += 1
            new_points.append(
                (u, (cx - shift_x) * SCALE, (cz - shift_z) * SCALE, theta, dist * SCALE, f)
            )
        tr["Points"] = new_points

    total_final = total_torcs * SCALE
    data, seg_infos = build_circuit(segments, trace, total_final, args.source.name)

    failures = 0 if args.no_verify else verify(data, seg_infos)
    if failures:
        print("JSON non ecrit (echecs de verification).")
        return failures

    args.output.parent.mkdir(parents=True, exist_ok=True)
    text = json.dumps(data, ensure_ascii=False, indent=1)
    args.output.write_text(text + "\n", encoding="utf-8")
    print(f"ecrit             : {args.output} ({len(text) + 1} octets)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
