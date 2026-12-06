# 12 NOV – Analysis of 3D Objects

For this exercise I used the scan of the wooden monkey from the photogrammetry exercise (18,341 triangles). I analysed it in Python with PyVista [1], with Open3D [2] and Trimesh for a few checks (`Analysis3D/monkey_analysis.py`).

## Mesh quality

![Quality metrics](07_MeshAnalysis_12Nov_1_quality_metrics.png)

*The monkey coloured by triangle aspect ratio, smallest angle, triangle area and mean curvature.*

First I wanted to see how good the scan actually is, so I coloured the mesh by different quality measures from PyVista. Most triangles are fine, but there are 388 thin slivers with an angle under 10°. The area map shows that RealityCapture kept big triangles on the flat belly and head and small ones on the thin arms and legs. The mesh is also not closed: there are holes underneath, where the monkey was standing on the table and the camera could not see.

## Cutting the mesh

![Sphere cut](07_MeshAnalysis_12Nov_6_cut_sphere.png)

*A sphere cutting through the monkey. The pink line is where it intersects the surface.*

Next I cut the monkey with a plane and with a sphere. For the plane I used `slice()` at different heights to get cross-sections, a bit like a CT scan. For the sphere I stored each point's distance to the sphere centre and clipped at the radius, so the cut is smooth instead of removing whole triangles. Because the scan is only a surface, you look into a hollow shell when it is cut open.

I also made a small Unity scene (`07_MeshAnalysis_12Nov`) where you can switch between the analyses and move the cuts in real time.

The hardest part was that the OBJ from RealityCapture stores every triangle with its own vertices, so I had to merge them first before curvature and hole detection worked.

## References

[1] https://pyvista.org/
[2] https://www.open3d.org/
