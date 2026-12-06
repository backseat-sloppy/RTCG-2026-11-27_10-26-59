"""
12 NOV - Point cloud and voxel pictures of the scanned wooden monkey, for the pictorial.

  1. point cloud of the surface, coloured by elevation (height)
  2. voxelisations at three precision levels, side by side

Run with the rtcg3d conda environment:  python monkey_pointcloud_voxels.py
"""
from pathlib import Path

import numpy as np
import pyvista as pv
import trimesh

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
OBJ = ROOT / "Assets/Monkey/Monkey.obj"
OUT = ROOT / "Pictorial"

pv.global_theme.font.family = "arial"
pv.global_theme.font.color = "black"


def load():
    """The scan as one welded triangle mesh (the UV seams split it into several vertices per corner)."""
    tm = trimesh.load(OBJ, force="mesh", process=False)
    tm.merge_vertices(merge_tex=True, merge_norm=True)
    return tm


def look(pl, bounds, azimuth=-30, elevation=15, zoom=1.0):
    """The scan is Y-up and faces +Z."""
    pl.camera_position = "xy"
    pl.camera.up = (0, 1, 0)
    pl.reset_camera(bounds=bounds)
    pl.camera.azimuth = azimuth
    pl.camera.elevation = elevation
    pl.camera.zoom(zoom)


def point_cloud(tm):
    # Points sampled evenly over the surface, so the density shows the shape, not the scan's triangle sizes.
    pts, _ = trimesh.sample.sample_surface_even(tm, 12000, seed=1)
    cloud = pv.PolyData(np.asarray(pts))
    cloud["elevation"] = cloud.points[:, 1] - cloud.points[:, 1].min()

    pl = pv.Plotter(off_screen=True, window_size=(1200, 1200))
    pl.set_background("white")
    pl.add_mesh(cloud, scalars="elevation", cmap="viridis", point_size=4, render_points_as_spheres=True,
                scalar_bar_args=dict(title="elevation", vertical=False, position_x=0.2, position_y=0.04,
                                     width=0.6, height=0.05, title_font_size=16, label_font_size=13,
                                     n_labels=5, fmt="%.2f", color="black"))
    look(pl, cloud.bounds, zoom=1.15)
    path = OUT / "12Nov_PointCloud_elevation.png"
    pl.screenshot(str(path))
    pl.close()
    print("saved", path.name)


def voxels(tm, levels=(6, 24, 64)):
    """Each level divides the monkey's height into that many voxels."""
    height = tm.extents[1]
    cloud = pv.PolyData(np.asarray(trimesh.sample.sample_surface_even(tm, 6000, seed=2)[0]))

    pl = pv.Plotter(off_screen=True, window_size=(1800, 800), shape=(1, len(levels)), border=False)
    pl.set_background("white")
    for i, n in enumerate(levels):
        pitch = height / n
        grid = tm.voxelized(pitch).fill()                       # surface voxels, then fill the inside
        centres = grid.points
        boxes = pv.PolyData(centres).glyph(geom=pv.Cube(x_length=pitch, y_length=pitch, z_length=pitch),
                                           scale=False, orient=False)
        pl.subplot(0, i)
        pl.add_mesh(boxes, color="#c8c8c8", show_edges=True, edge_color="#3a3a3a",
                    line_width=1 if n < 40 else 0.5, smooth_shading=False)
        pl.add_mesh(cloud, color="#9fd6ec", point_size=2, render_points_as_spheres=True)
        pl.add_text(f"{n} voxels high, {len(centres)} voxels", position="lower_edge", font_size=11, color="#555555")
        look(pl, tuple(tm.bounds.T.ravel()), zoom=1.05)
        print(f"level {n}: pitch {pitch:.4f}, {len(centres)} voxels")
    path = OUT / "12Nov_Voxels_3_levels.png"
    pl.screenshot(str(path))
    pl.close()
    print("saved", path.name)


if __name__ == "__main__":
    mesh = load()
    point_cloud(mesh)
    voxels(mesh)
