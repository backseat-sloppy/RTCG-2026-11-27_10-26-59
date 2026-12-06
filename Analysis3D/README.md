# 12 NOV – Analysis of 3D objects

The script `monkey_analysis.py` analyses the scanned wooden monkey (`Assets/Monkey/Monkey.obj` and its 8K texture) with Python 3D libraries. It writes the images and GIFs straight into `Pictorial/` as `07_MeshAnalysis_12Nov_*`.

| Step | What it does | Library |
|---|---|---|
| `quality` | Triangle aspect ratio, smallest angle, area, mean curvature; holes and degenerate triangles | PyVista (VTK), Trimesh |
| `don` | Difference of Normals: plane-fit normals at two KD-tree radii, then their difference | Open3D, NumPy |
| `cut` | An animated plane sweep with cross-sections, and a moving sphere that carves the mesh | PyVista |
| `colour` | Vertex colours as a point cloud in RGB and HSV space, plus a morph from the monkey into the RGB cube | PyVista, NumPy |
| `export` | Writes the results for the Unity viewer scene `07_MeshAnalysis_12Nov` into `Assets/RTCG/Generated/MeshAnalysis/` | NumPy, Open3D, SciPy |

## Setup (once)

```powershell
C:\Users\mariu\miniconda3\Scripts\conda.exe create -y -n rtcg3d --override-channels -c conda-forge python=3.11
```

```powershell
C:\Users\mariu\miniconda3\envs\rtcg3d\python.exe -m pip install -r Analysis3D\requirements.txt
```

## Run

```powershell
C:\Users\mariu\miniconda3\envs\rtcg3d\python.exe Analysis3D\monkey_analysis.py
```

To run only some of the steps, name them: `... monkey_analysis.py don cut`.
