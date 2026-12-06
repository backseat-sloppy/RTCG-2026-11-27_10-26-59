"""
12 NOV - Analysis of 3D objects, on my scanned wooden monkey (the course's "duck").

Four analyses, each rendered to stills / GIFs in ../Pictorial:
  1. quality  - mesh quality metrics (triangle shape, size, curvature, holes)       [PyVista / VTK, Trimesh]
  2. don      - Difference of Normals with KD-tree radius neighbourhoods             [Open3D]
  3. cut      - cutting the mesh with an animated plane and a moving sphere          [PyVista / VTK]
  4. colour   - the scan's colours as a point cloud in RGB and HSV space            [PyVista, NumPy]

Run with the rtcg3d conda environment:
  python monkey_analysis.py            (everything)
  python monkey_analysis.py don cut    (only some)
"""
import json
import sys
from pathlib import Path

import numpy as np
import open3d as o3d
import pyvista as pv
import trimesh
from PIL import Image

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
OBJ = ROOT / "Assets/Monkey/Monkey.obj"
TEX = ROOT / "Assets/Monkey/tex_u1_v1_diffuse.jpg"
OUT = ROOT / "Pictorial"
PREFIX = "07_MeshAnalysis_12Nov_"

WINDOW = (1920, 1080)
GIF_WINDOW = (720, 480)
BG_BOTTOM, BG_TOP = "#15171c", "#3a404d"
TEXT = "#e8e6e1"

pv.global_theme.font.family = "arial"
pv.global_theme.font.color = TEXT


# ---------------------------------------------------------------- loading

def load():
    """Textured scan as PyVista PolyData, plus per-vertex colours sampled from the 8K texture."""
    mesh = pv.read(OBJ)                                  # keeps the OBJ texture coordinates
    mesh = mesh.triangulate()
    tex_img = np.asarray(Image.open(TEX).convert("RGB"))
    uv = np.asarray(mesh.active_texture_coordinates)
    h, w, _ = tex_img.shape
    px = np.clip((uv[:, 0] * (w - 1)).astype(int), 0, w - 1)
    py = np.clip(((1 - uv[:, 1]) * (h - 1)).astype(int), 0, h - 1)
    mesh.point_data["rgb"] = tex_img[py, px]
    # Quirk: VTK's clip/cut filters merge coincident points. Every UV-seam vertex exists twice here
    # (same position, different texture coordinates), so after a clip, triangles picked up texture
    # coordinates from the wrong UV island: white/green zig-zags along every seam. Pulling each
    # triangle's corners 10 micrometres towards its own centre means no two vertices coincide.
    faces = mesh.regular_faces
    mesh.point_data["original"] = np.asarray(mesh.points).copy()   # for welding (geometry analysis)
    pts = np.asarray(mesh.points).copy()
    centroids = pts[faces].mean(axis=1)
    for k in range(3):
        d = centroids - pts[faces[:, k]]
        n = np.linalg.norm(d, axis=1, keepdims=True)
        pts[faces[:, k]] += d / np.maximum(n, 1e-12) * np.minimum(n, 1e-5)
    mesh.points = pts
    return mesh, pv.read_texture(TEX)


def welded(mesh):
    """The scan is split along its UV seams (same position, several vertices). For geometry
    analysis weld them back together; texture coordinates are dropped in the process."""
    clean = pv.PolyData(np.asarray(mesh.point_data["original"]).copy(), mesh.faces.copy()).clean(tolerance=1e-7)
    return clean.compute_normals(auto_orient_normals=True, split_vertices=False)


def plotter(size=WINDOW, shape=(1, 1)):
    pl = pv.Plotter(off_screen=True, window_size=size, shape=shape, border=False)
    pl.set_background(BG_BOTTOM, top=BG_TOP)
    return pl


def frame(pl, mesh, azimuth=0.0, elevation=12.0, zoom=1.0):
    """Look at the monkey's face. The scan is Y-up and faces +Z."""
    c = np.array(mesh.center)
    pl.camera.focal_point = c
    pl.camera.position = c + np.array([0, 0, 1.0])
    pl.camera.up = (0, 1, 0)
    pl.reset_camera(bounds=mesh.bounds)
    pl.camera.azimuth = azimuth
    pl.camera.elevation = elevation
    pl.camera.zoom(zoom)


def save(pl, name):
    path = OUT / f"{PREFIX}{name}.png"
    pl.screenshot(str(path))
    pl.close()
    print("saved", path.name)


def title(pl, text, sub=None):
    pl.add_text(text, position="upper_left", font_size=16, color=TEXT)
    if sub:
        pl.add_text(sub, position="lower_left", font_size=10, color="#a9a6a0")


def bar(title_text, **kw):
    args = dict(title=title_text, vertical=False, position_x=0.25, position_y=0.05, width=0.5,
                height=0.06, title_font_size=14, label_font_size=12, color=TEXT, n_labels=4, fmt="%.2g")
    args.update(kw)
    return args


# ---------------------------------------------------------------- 1. quality metrics

def cell_quality(mesh, measure):
    """PyVista renamed compute_cell_quality -> cell_quality; support both."""
    if hasattr(mesh, "cell_quality"):
        q = mesh.cell_quality(quality_measure=measure)
        return np.asarray(q.cell_data[measure])
    q = mesh.compute_cell_quality(quality_measure=measure)
    return np.asarray(q.cell_data["CellQuality"])


def quality(mesh, _tex):
    geo = welded(mesh)
    aspect = cell_quality(geo, "aspect_ratio")              # 1 = equilateral, large = sliver
    min_angle = cell_quality(geo, "min_angle")               # degrees; 60 is perfect
    area = np.asarray(geo.compute_cell_sizes(length=False, volume=False).cell_data["Area"])
    degenerate = area < 1e-12                                 # zero-area triangles (collapsed by the scanner)
    area_mm2 = np.maximum(area * 1e6, 1e-3)
    curv = np.asarray(geo.curvature("mean"))

    holes = geo.extract_feature_edges(boundary_edges=True, non_manifold_edges=False,
                                      feature_edges=False, manifold_edges=False)
    non_manifold = geo.extract_feature_edges(boundary_edges=False, non_manifold_edges=True,
                                             feature_edges=False, manifold_edges=False)
    tm = trimesh.Trimesh(geo.points, geo.regular_faces, process=False)

    stats = {
        "vertices (as exported, split at UV seams)": int(mesh.n_points),
        "vertices (welded)": int(geo.n_points),
        "triangles": int(geo.n_cells),
        "watertight": bool(tm.is_watertight),
        "boundary (hole) edges": int(holes.n_cells),
        "non-manifold edges": int(non_manifold.n_cells),
        "euler number": int(tm.euler_number),
        "aspect ratio median / 99th pct": [round(float(np.median(aspect)), 2), round(float(np.percentile(aspect, 99)), 2)],
        "slivers (min angle < 10 deg)": int((min_angle < 10).sum()),
        "triangle area min / median / max (mm^2)": [round(float(area.min() * 1e6), 4),
                                                    round(float(np.median(area) * 1e6), 3),
                                                    round(float(area.max() * 1e6), 2)],
        "degenerate (zero-area) triangles": int(degenerate.sum()),
        "area ratio max/min (non-degenerate)": round(float(area.max() / area[~degenerate].min()), 1),
        "size (mm)": [round(float(b * 1000), 1) for b in np.ptp(geo.points, axis=0)],
    }
    (OUT / f"{PREFIX}quality_stats.json").write_text(json.dumps(stats, indent=2))
    print(json.dumps(stats, indent=2))

    panels = [
        ("Triangle aspect ratio", aspect, "cell", (1, 4), "viridis", "aspect ratio (1 = equilateral)"),
        ("Smallest angle", min_angle, "cell", (0, 60), "magma", "degrees (60 = perfect)"),
        ("Triangle area", np.log10(area_mm2), "cell", (-0.4, 0.9), "cividis", "log10 area (mm^2)"),
        ("Mean curvature", np.clip(curv, -80, 80), "point", (-80, 80), "coolwarm", "mean curvature (1/m)"),
    ]
    pl = plotter(shape=(2, 2))
    for i, (name, values, where, clim, cmap, unit) in enumerate(panels):
        pl.subplot(i // 2, i % 2)
        m = geo.copy()
        (m.cell_data if where == "cell" else m.point_data)[name] = values
        pl.add_mesh(m, scalars=name, preference=where, cmap=cmap, clim=clim, smooth_shading=where == "point",
                    scalar_bar_args=bar(unit, position_x=0.62, position_y=0.08, width=0.34))
        if i == 0:
            pl.add_mesh(holes, color="#ff3b5c", line_width=4, render_lines_as_tubes=True)
        pl.add_text(name, position="upper_edge", font_size=14, color=TEXT)
        frame(pl, geo, azimuth=-25, zoom=1.35)
    save(pl, "1_quality_metrics")

    # Close-up where the scan is weakest: underside / between the legs, wireframe on top.
    worst = geo.copy()
    worst.cell_data["aspect"] = aspect
    pl = plotter()
    pl.add_mesh(worst, scalars="aspect", cmap="viridis", clim=(1, 4), show_edges=True, edge_color="#0b0c0e",
                line_width=0.6, scalar_bar_args=bar("triangle aspect ratio"))
    pl.add_mesh(holes, color="#ff3b5c", line_width=5, render_lines_as_tubes=True, label="hole edges")
    title(pl, "Where the scan is messy",
          f"{stats['slivers (min angle < 10 deg)']} sliver triangles, {stats['boundary (hole) edges']} hole edges (red), "
          f"{stats['degenerate (zero-area) triangles']} zero-area triangles; the open rims are where the monkey sat on the table, so the camera never saw it")
    frame(pl, geo, azimuth=-20, elevation=-70, zoom=1.05)
    save(pl, "2_quality_closeup")


# ---------------------------------------------------------------- 2. Difference of Normals

def normals_at_radius(pcd, tree, radius, reference):
    """Plane fit (PCA) over every neighbour within `radius`; flip to agree with the mesh normals."""
    pts = np.asarray(pcd.points)
    out = np.zeros_like(pts)
    for i, p in enumerate(pts):
        _, idx, _ = tree.search_radius_vector_3d(p, radius)
        nb = pts[idx]
        if len(nb) < 3:
            out[i] = reference[i]
            continue
        cov = np.cov((nb - nb.mean(0)).T)
        w, v = np.linalg.eigh(cov)
        n = v[:, 0]                                   # smallest eigenvalue = surface normal
        out[i] = n if np.dot(n, reference[i]) >= 0 else -n
    return out


def don(mesh, _tex):
    geo = welded(mesh)
    pcd = o3d.geometry.PointCloud(o3d.utility.Vector3dVector(np.asarray(geo.points)))
    tree = o3d.geometry.KDTreeFlann(pcd)
    diag = float(np.linalg.norm(np.ptp(geo.points, axis=0)))
    reference = np.asarray(geo.point_data["Normals"])
    r_small, r_large = 0.012 * diag, 0.06 * diag
    n_small = normals_at_radius(pcd, tree, r_small, reference)
    n_large = normals_at_radius(pcd, tree, r_large, reference)
    value = np.linalg.norm(n_small - n_large, axis=1) / 2.0    # 0 = flat at both scales, 1 = opposite
    geo.point_data["DoN"] = value
    print(f"DoN radii {r_small*1000:.2f} mm / {r_large*1000:.2f} mm, mean {value.mean():.3f}")

    hi = np.percentile(value, 97)
    pl = plotter(shape=(1, 3))
    pl.subplot(0, 0)
    small = geo.copy(); small.point_data["n"] = (n_small + 1) / 2
    pl.add_mesh(small, scalars="n", rgb=True, smooth_shading=True)
    pl.add_text(f"normals, r = {r_small*1000:.1f} mm", position="upper_edge", font_size=13, color=TEXT)
    frame(pl, geo, azimuth=-25, zoom=1.25)
    pl.subplot(0, 1)
    large = geo.copy(); large.point_data["n"] = (n_large + 1) / 2
    pl.add_mesh(large, scalars="n", rgb=True, smooth_shading=True)
    pl.add_text(f"normals, r = {r_large*1000:.1f} mm", position="upper_edge", font_size=13, color=TEXT)
    frame(pl, geo, azimuth=-25, zoom=1.25)
    pl.subplot(0, 2)
    pl.add_mesh(geo, scalars="DoN", cmap="inferno", clim=(0, hi), smooth_shading=True,
                scalar_bar_args=bar("|n_small - n_large| / 2", position_x=0.1, width=0.8))
    pl.add_text("Difference of Normals", position="upper_edge", font_size=13, color=TEXT)
    frame(pl, geo, azimuth=-25, zoom=1.25)
    save(pl, "3_don_scales")

    # Threshold: keep only the points where the two scales disagree = edges, grooves, joints.
    keep = value > np.percentile(value, 85)
    edges = pv.PolyData(np.asarray(geo.points)[keep])
    edges.point_data["DoN"] = value[keep]
    pl = plotter()
    pl.add_mesh(geo, color="#3a3f4a", smooth_shading=True, opacity=0.25)
    pl.add_mesh(edges, scalars="DoN", cmap="inferno", clim=(np.percentile(value, 85) * 0.7, hi),
                render_points_as_spheres=True, point_size=9, show_scalar_bar=False)
    title(pl, "Difference of Normals: the top 15% of points",
          "KD-tree radius search (Open3D) at two scales; where the small and large normals disagree "
          "there is an edge or a groove: the joints, ears, mouth and eyes")
    frame(pl, geo, azimuth=-40, elevation=20, zoom=1.35)
    save(pl, "4_don_features")

    # Turntable GIF of the DoN field.
    pl = plotter(GIF_WINDOW)
    pl.add_mesh(geo, scalars="DoN", cmap="inferno", clim=(0, hi), smooth_shading=True, show_scalar_bar=False)
    frame(pl, geo, azimuth=0, zoom=1.55)
    pl.open_gif(str(OUT / f"{PREFIX}don_turntable.gif"), fps=20)
    for _ in range(90):
        pl.camera.azimuth += 4
        pl.write_frame()
    pl.close()
    print("saved don_turntable.gif")


# ---------------------------------------------------------------- 3. cutting with primitives

def cut(mesh, tex):
    lo, hi = mesh.bounds[2], mesh.bounds[3]
    c = np.array(mesh.center)

    # Plane sweep: the top part is removed, the cross-section contour is drawn on the cut.
    pl = plotter(GIF_WINDOW)
    pl.open_gif(str(OUT / f"{PREFIX}cut_plane.gif"), fps=20)
    heights = np.concatenate([np.linspace(hi, lo, 70), np.linspace(lo, hi, 70)])
    for k, y in enumerate(heights):
        pl.clear()
        kept = mesh.clip(normal=(0, 1, 0), origin=(0, y, 0), invert=True)   # keep below the plane
        gone = mesh.clip(normal=(0, 1, 0), origin=(0, y, 0), invert=False)
        if kept.n_points:
            pl.add_mesh(kept, texture=tex, smooth_shading=True)
        if gone.n_points:
            pl.add_mesh(gone, color="#7fd3ff", opacity=0.08)
        section = mesh.slice(normal=(0, 1, 0), origin=(0, y, 0))
        if section.n_points:
            pl.add_mesh(section, color="#ffd23f", line_width=4, render_lines_as_tubes=True)
        plane = pv.Plane(center=(c[0], y, c[2]), direction=(0, 1, 0), i_size=0.22, j_size=0.22)
        pl.add_mesh(plane, color="#7fd3ff", opacity=0.15)
        frame(pl, mesh, azimuth=-35 + k * 0.5, elevation=25, zoom=1.45)
        pl.write_frame()
    pl.close()
    print("saved cut_plane.gif")

    # Still: several cross-sections stacked, like CT slices.
    pl = plotter()
    pl.add_mesh(mesh, texture=tex, opacity=0.18, smooth_shading=True)
    for y in np.linspace(lo, hi, 26)[1:-1]:
        s = mesh.slice(normal=(0, 1, 0), origin=(0, y, 0))
        if s.n_points:
            pl.add_mesh(s, color=pv.Color(np.array([1.0, 0.82, 0.25]) * (0.5 + 0.5 * (y - lo) / (hi - lo))),
                        line_width=3, render_lines_as_tubes=True)
    title(pl, "Horizontal cross-sections", "mesh.slice() at 24 heights: every contour is where a plane intersects the triangles")
    frame(pl, mesh, azimuth=-35, elevation=22, zoom=1.25)
    save(pl, "5_cut_sections")

    # Moving sphere carves the monkey: clip by the distance to the sphere centre (a scalar clip
    # cuts smoothly through triangles instead of just deleting whole ones).
    pl = plotter(GIF_WINDOW)
    pl.open_gif(str(OUT / f"{PREFIX}cut_sphere.gif"), fps=20)
    r = 0.035
    path = [c + np.array([0.05 * np.cos(t), (hi - lo) * 0.35 * np.sin(2 * t), 0.05 * np.sin(t)])
            for t in np.linspace(0, 2 * np.pi, 100)]
    for k, p in enumerate(path):
        pl.clear()
        m = mesh.copy()
        m.point_data["d"] = np.linalg.norm(m.points - p, axis=1)
        carved = m.clip_scalar(scalars="d", value=r, invert=False)            # keep outside the sphere
        pl.add_mesh(carved, texture=tex, smooth_shading=True)
        pl.add_mesh(pv.Sphere(radius=r, center=p), color="#ff5d8f", opacity=0.18, smooth_shading=True)
        rim = m.contour([r], scalars="d")
        if rim.n_points:
            pl.add_mesh(rim, color="#ff5d8f", line_width=4, render_lines_as_tubes=True)
        frame(pl, mesh, azimuth=-30 + k * 0.6, elevation=12, zoom=1.55)
        pl.write_frame()
    pl.close()
    print("saved cut_sphere.gif")

    # Still of the sphere bite.
    p = c + np.array([-0.02, 0.02, -0.03])
    m = mesh.copy()
    m.point_data["d"] = np.linalg.norm(m.points - p, axis=1)
    pl = plotter()
    pl.add_mesh(m.clip_scalar(scalars="d", value=0.045, invert=False), texture=tex, smooth_shading=True)
    pl.add_mesh(m.contour([0.045], scalars="d"), color="#ff5d8f", line_width=5, render_lines_as_tubes=True)
    title(pl, "Cut with a sphere", "clip_scalar on the distance to the sphere centre; the pink rim is the intersection curve "
          "(the scan is not watertight, so the cut stays an open shell)")
    frame(pl, mesh, azimuth=-30, elevation=15, zoom=1.3)
    save(pl, "6_cut_sphere")


# ---------------------------------------------------------------- 4. colour space

def colour(mesh, _tex):
    rgb = mesh.point_data["rgb"].astype(float) / 255.0
    pts = np.asarray(mesh.points)
    size = float(np.ptp(pts, axis=0).max())
    centre = np.array(mesh.center)

    import colorsys
    hsv = np.array([colorsys.rgb_to_hsv(*c) for c in rgb])
    ang = hsv[:, 0] * 2 * np.pi
    hsv_xyz = np.stack([hsv[:, 1] * np.cos(ang), hsv[:, 2] - 0.5, hsv[:, 1] * np.sin(ang)], 1)   # V is up

    rgb_xyz = (rgb - 0.5)                                         # cube centred on the origin
    to_world = lambda xyz: centre + xyz * size                    # same size as the monkey

    cloud = lambda xyz: pv.PolyData(xyz)

    # Still: monkey | RGB cube | HSV cylinder
    pl = plotter(shape=(1, 3))
    pl.subplot(0, 0)
    m = mesh.copy()
    pl.add_mesh(m, scalars="rgb", rgb=True, smooth_shading=True)
    pl.add_text("vertex colours from the 8K texture", position="upper_edge", font_size=13, color=TEXT)
    frame(pl, mesh, azimuth=-25, zoom=1.2)

    pl.subplot(0, 1)
    pc = cloud(rgb_xyz); pc.point_data["c"] = (rgb * 255).astype(np.uint8)
    pl.add_mesh(pc, scalars="c", rgb=True, render_points_as_spheres=True, point_size=5)
    pl.add_mesh(pv.Box(bounds=(-.5, .5, -.5, .5, -.5, .5)).extract_all_edges(), color="#8a8f99", line_width=1)
    for axis, col in ((0, "red"), (1, "green"), (2, "blue")):
        e = np.zeros(3); e[axis] = 1
        pl.add_mesh(pv.Line(-0.5 * np.ones(3), -0.5 * np.ones(3) + e), color=col, line_width=4)
    pl.add_text("RGB cube", position="upper_edge", font_size=13, color=TEXT)
    pl.camera_position = [(1.6, 1.1, 2.2), (0, 0, 0), (0, 1, 0)]
    pl.reset_camera(); pl.camera.zoom(1.15)

    pl.subplot(0, 2)
    pc = cloud(hsv_xyz); pc.point_data["c"] = (rgb * 255).astype(np.uint8)
    pl.add_mesh(pc, scalars="c", rgb=True, render_points_as_spheres=True, point_size=5)
    pl.add_mesh(pv.Cylinder(radius=1, height=1, direction=(0, 1, 0), resolution=64).extract_feature_edges(),
                color="#8a8f99", line_width=1)
    pl.add_text("HSV cylinder", position="upper_edge", font_size=13, color=TEXT)
    pl.add_text("hue = angle, saturation = radius, value = height", position="lower_edge", font_size=10, color="#a9a6a0")
    pl.camera_position = [(1.6, 2.2, 2.6), (0, 0, 0), (0, 1, 0)]
    pl.reset_camera(); pl.camera.zoom(1.15)
    save(pl, "7_colour_space")

    # GIF: every vertex flies from its place on the monkey into the RGB cube and back.
    start, end = pts, to_world(rgb_xyz)
    cube_edges = pv.Box(bounds=np.repeat(centre, 2) + np.tile([-.5, .5], 3) * size).extract_all_edges()
    pl = plotter(GIF_WINDOW)
    pl.open_gif(str(OUT / f"{PREFIX}colour_morph.gif"), fps=20)
    ease = lambda t: t * t * (3 - 2 * t)
    ts = np.concatenate([np.zeros(15), np.linspace(0, 1, 45), np.ones(30), np.linspace(1, 0, 45), np.zeros(10)])
    for k, t in enumerate(ts):
        pl.clear()
        pc = cloud(start + (end - start) * ease(t)); pc.point_data["c"] = (rgb * 255).astype(np.uint8)
        pl.add_mesh(pc, scalars="c", rgb=True, render_points_as_spheres=True, point_size=4)
        if t > 0.5:
            pl.add_mesh(cube_edges, color="#8a8f99", line_width=1, opacity=float(min(1, (t - .5) * 2)))
        pl.camera.focal_point = centre
        pl.camera.up = (0, 1, 0)
        a = np.radians(-30 + k * 1.0)
        pl.camera.position = centre + np.array([np.sin(a), 0.45, np.cos(a)]) * size * 2.3
        pl.write_frame()
    pl.close()
    print("saved colour_morph.gif")


# ---------------------------------------------------------------- 5. export to Unity

UNITY_DIR = ROOT / "Assets/RTCG/Generated/MeshAnalysis"


def triangle_metrics(p):
    """Per-triangle aspect ratio, smallest angle (deg) and area (m^2) with NumPy, straight from the
    corner positions, so they line up with the OBJ's own triangle order (VTK's clean() may reorder)."""
    a = np.linalg.norm(p[:, 1] - p[:, 2], axis=1)
    b = np.linalg.norm(p[:, 0] - p[:, 2], axis=1)
    c = np.linalg.norm(p[:, 0] - p[:, 1], axis=1)
    area = 0.5 * np.linalg.norm(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]), axis=1)
    safe = np.maximum(area, 1e-18)
    aspect = np.maximum(np.maximum(a, b), c) * (a + b + c) / (4 * np.sqrt(3) * safe)   # VTK definition, 1 = equilateral
    def angle(opp, s1, s2):
        return np.degrees(np.arccos(np.clip((s1 ** 2 + s2 ** 2 - opp ** 2) / np.maximum(2 * s1 * s2, 1e-18), -1, 1)))
    min_angle = np.minimum(np.minimum(angle(a, b, c), angle(b, a, c)), angle(c, a, b))
    return aspect, min_angle, area


def export(mesh, _tex):
    """Write everything the Unity viewer needs: per triangle corner its position, UV, smooth normal
    and one ready-made colour per analysis (same colour maps and ranges as the pictorial images)."""
    import matplotlib
    from scipy.spatial import cKDTree

    UNITY_DIR.mkdir(parents=True, exist_ok=True)
    faces = mesh.regular_faces                                 # (F, 3) indices into the per-corner points
    corners = faces.reshape(-1)
    pos = np.asarray(mesh.point_data["original"])[corners]     # un-nudged positions
    uv = np.asarray(mesh.active_texture_coordinates)[corners]
    rgb = np.asarray(mesh.point_data["rgb"])[corners].astype(np.uint8)

    geo = welded(mesh)                                         # connected surface for per-point analysis
    weld = cKDTree(np.asarray(geo.points)).query(pos)[1]       # corner -> welded vertex
    normals = np.asarray(geo.point_data["Normals"])[weld]
    curv = np.asarray(geo.curvature("mean"))[weld]

    pcd = o3d.geometry.PointCloud(o3d.utility.Vector3dVector(np.asarray(geo.points)))
    tree = o3d.geometry.KDTreeFlann(pcd)
    diag = float(np.linalg.norm(np.ptp(geo.points, axis=0)))
    reference = np.asarray(geo.point_data["Normals"])
    n_small = normals_at_radius(pcd, tree, 0.012 * diag, reference)
    n_large = normals_at_radius(pcd, tree, 0.06 * diag, reference)
    don_point = np.linalg.norm(n_small - n_large, axis=1) / 2.0
    don = don_point[weld]
    don_hi, don_cut = float(np.percentile(don_point, 97)), float(np.percentile(don_point, 85))

    aspect, min_angle, area = triangle_metrics(pos.reshape(-1, 3, 3))
    per_corner = lambda per_face: np.repeat(per_face, 3)

    def ramp(cmap, values, lo, hi):
        t = np.clip((values - lo) / (hi - lo), 0, 1)
        return (matplotlib.colormaps[cmap](t)[:, :3] * 255).astype(np.uint8)

    features = ramp("inferno", don, don_cut * 0.7, don_hi)
    features[don <= don_cut] = (40, 43, 52)
    modes = [  # name, unit, colormap, lo, hi, colours
        ("Triangle aspect ratio", "1 = equilateral", "viridis", 1, 4, ramp("viridis", per_corner(aspect), 1, 4)),
        ("Smallest angle", "degrees, 60 = perfect", "magma", 0, 60, ramp("magma", per_corner(min_angle), 0, 60)),
        ("Triangle area", "log10 mm^2", "cividis", -0.4, 0.9,
         ramp("cividis", per_corner(np.log10(np.maximum(area * 1e6, 1e-3))), -0.4, 0.9)),
        ("Mean curvature", "1/m", "coolwarm", -80, 80, ramp("coolwarm", curv, -80, 80)),
        ("Difference of Normals", "|n_small - n_large| / 2", "inferno", 0, don_hi, ramp("inferno", don, 0, don_hi)),
        ("DoN: top 15%", "edges and grooves", "inferno", don_cut * 0.7, don_hi, features),
        ("Vertex colour", "sampled from the 8K texture", None, 0, 1, rgb),
    ]

    n = len(pos)
    with open(UNITY_DIR / "monkey_analysis.bytes", "wb") as f:
        f.write(np.array([0x314E414D, n, len(modes)], dtype="<i4").tobytes())     # 'MAN1'
        f.write(pos.astype("<f4").tobytes())
        f.write(uv.astype("<f4").tobytes())
        f.write(normals.astype("<f4").tobytes())
        for *_, colours in modes:
            f.write(np.ascontiguousarray(colours, dtype=np.uint8).tobytes())
        for _, _, cmap, *_ in modes:                                              # 256-step legend ramps
            r = (matplotlib.colormaps[cmap](np.linspace(0, 1, 256))[:, :3] * 255).astype(np.uint8) if cmap \
                else np.zeros((256, 3), np.uint8)
            f.write(r.tobytes())

    stats = json.loads((OUT / f"{PREFIX}quality_stats.json").read_text()) \
        if (OUT / f"{PREFIX}quality_stats.json").exists() else {}
    info = {
        "modes": [{"name": m[0], "unit": m[1], "hasLegend": m[2] is not None, "min": float(m[3]), "max": float(m[4])}
                  for m in modes],
        "lines": [f"{k}: {v}" for k, v in stats.items()],
        "donRadiiMm": [round(0.012 * diag * 1000, 1), round(0.06 * diag * 1000, 1)],
    }
    (UNITY_DIR / "monkey_analysis.json").write_text(json.dumps(info, indent=2))
    print(f"exported {n} corners, {len(modes)} modes -> {UNITY_DIR.relative_to(ROOT)}")


STEPS = {"quality": quality, "don": don, "cut": cut, "colour": colour, "export": export}

if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    wanted = sys.argv[1:] or list(STEPS)
    mesh, tex = load()
    print(f"loaded {OBJ.name}: {mesh.n_points} points, {mesh.n_cells} triangles")
    for name in wanted:
        STEPS[name](mesh, tex)
