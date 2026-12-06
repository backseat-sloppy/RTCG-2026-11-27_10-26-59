"""Builds Pictorial/RTCG_Pictorial.docx (landscape A4, three columns) from the captures in Pictorial/.

Run:  C:\\Users\\mariu\\miniconda3\\envs\\rtcg3d\\python.exe Pictorial\\build_pictorial.py
Needs python-docx and pillow. Text marked TODO (yellow) still has to be written by hand.
"""
from pathlib import Path
import tempfile

from PIL import Image
from docx import Document
from docx.enum.section import WD_ORIENT, WD_SECTION
from docx.enum.table import WD_TABLE_ALIGNMENT
from docx.enum.text import WD_ALIGN_PARAGRAPH, WD_COLOR_INDEX
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Cm, Pt, RGBColor

HERE = Path(__file__).resolve().parent
SEL = HERE / "Selected"
OUT = HERE / "RTCG_Pictorial.docx"
TMP = Path(tempfile.mkdtemp(prefix="pictorial_"))

FONT = "Arial"
GREY = RGBColor(0x80, 0x80, 0x80)
COL_W = Cm(8.2)          # (29.7 - 2 * 1.5 margin - 2 * 1.0 gap) / 3

doc = Document()


# ------------------------------------------------------------------ helpers

def setup():
    s = doc.sections[0]
    s.orientation = WD_ORIENT.LANDSCAPE
    s.page_width, s.page_height = Cm(29.7), Cm(21.0)
    for side in ("left_margin", "right_margin", "top_margin", "bottom_margin"):
        setattr(s, side, Cm(1.5))
    normal = doc.styles["Normal"]
    normal.font.name, normal.font.size = FONT, Pt(10)
    normal.element.rPr.rFonts.set(qn("w:eastAsia"), FONT)
    normal.paragraph_format.space_after = Pt(5)
    normal.paragraph_format.line_spacing = 1.1
    for name, size in (("Title", 28), ("Heading 1", 15), ("Heading 2", 11)):
        st = doc.styles[name]
        st.font.name, st.font.size, st.font.bold = FONT, Pt(size), True
        st.font.color.rgb = RGBColor(0x1A, 0x1A, 0x1A)
        st.element.rPr.rFonts.set(qn("w:asciiTheme"), "")    # drop the theme font so Arial is used
        st.paragraph_format.space_before = Pt(10 if name != "Title" else 0)
        st.paragraph_format.space_after = Pt(4)
        st.paragraph_format.keep_with_next = True
    footer = s.footer.paragraphs[0]
    footer.alignment = WD_ALIGN_PARAGRAPH.RIGHT
    run = footer.add_run()
    for tag, text in (("begin", None), (None, "PAGE"), ("end", None)):
        if tag:
            el = OxmlElement("w:fldChar"); el.set(qn("w:fldCharType"), tag)
        else:
            el = OxmlElement("w:instrText"); el.set(qn("xml:space"), "preserve"); el.text = text
        run._r.append(el)
    run.font.size = Pt(9)


def columns(section, n):
    cols = section._sectPr.find(qn("w:cols"))
    if cols is None:
        cols = OxmlElement("w:cols"); section._sectPr.append(cols)
    cols.set(qn("w:num"), str(n)); cols.set(qn("w:space"), str(int(Cm(1.0).twips)))


def h1(text):
    doc.add_heading(text, level=1)


def p(*parts):
    """A paragraph. Parts are strings, or ('b', text) for bold, or ('todo', text) for a yellow TODO."""
    par = doc.add_paragraph()
    for part in parts:
        kind, text = part if isinstance(part, tuple) else ("", part)
        run = par.add_run(text)
        run.bold = kind == "b"
        if kind == "todo":
            run.font.highlight_color = WD_COLOR_INDEX.YELLOW
    return par


def todo(text):
    return p(("todo", "TODO: " + text))


def caption(text):
    par = doc.add_paragraph()
    run = par.add_run(text)
    run.font.size, run.font.color.rgb, run.italic = Pt(8.5), GREY, True
    par.alignment = WD_ALIGN_PARAGRAPH.CENTER
    par.paragraph_format.space_after = Pt(8)


def jpg(path, max_w=1600):
    """Shrinks a capture to a JPEG so the .docx stays small."""
    im = Image.open(path).convert("RGB")
    im.thumbnail((max_w, max_w))
    out = TMP / (Path(path).stem + ".jpg")
    im.save(out, quality=85)
    return out


def side_by_side(paths, name, gap=12):
    ims = [Image.open(x).convert("RGB") for x in paths]
    h = min(i.height for i in ims)
    ims = [i.resize((round(i.width * h / i.height), h)) for i in ims]
    sheet = Image.new("RGB", (sum(i.width for i in ims) + gap * (len(ims) - 1), h), "white")
    x = 0
    for i in ims:
        sheet.paste(i, (x, 0)); x += i.width + gap
    out = TMP / f"{name}.png"
    sheet.save(out)
    return out


def figure(path, text, width=COL_W):
    par = doc.add_paragraph()
    par.alignment = WD_ALIGN_PARAGRAPH.CENTER
    par.paragraph_format.space_after = Pt(2)
    par.paragraph_format.keep_with_next = True
    par.add_run().add_picture(str(jpg(path)), width=width)
    caption(text)


def placeholder(text):
    """A grey box where a picture still has to go (a shaded paragraph, so it stays inside the column)."""
    par = doc.add_paragraph()
    par.alignment = WD_ALIGN_PARAGRAPH.CENTER
    par.paragraph_format.space_after = Pt(10)
    shd = OxmlElement("w:shd"); shd.set(qn("w:val"), "clear"); shd.set(qn("w:fill"), "E6E6E6")
    par._p.get_or_add_pPr().append(shd)
    r = par.add_run(" \n\n[ picture: " + text + " ]\n\n ")
    r.font.size, r.font.color.rgb = Pt(9), GREY


def table(rows, widths):
    t = doc.add_table(rows=len(rows), cols=len(rows[0]))
    t.alignment = WD_TABLE_ALIGNMENT.CENTER
    t.autofit = False
    grid = t._tbl.tblGrid                       # LibreOffice sizes columns from the grid, not the cells
    for col, w in zip(grid.findall(qn("w:gridCol")), widths):
        col.set(qn("w:w"), str(int(w.twips)))
    for r, row in enumerate(rows):
        for c, value in enumerate(row):
            cell = t.rows[r].cells[c]
            cell.width = widths[c]
            cp = cell.paragraphs[0]
            cp.text = ""
            run = cp.add_run(str(value))
            run.font.size, run.bold = Pt(8.5), r == 0
            cp.paragraph_format.space_after = Pt(1)
            if c > 0:
                cp.alignment = WD_ALIGN_PARAGRAPH.RIGHT
            # thin rule under the header and at the bottom
            if r in (0, len(rows) - 1):
                borders = OxmlElement("w:tcBorders")
                b = OxmlElement("w:bottom"); b.set(qn("w:val"), "single"); b.set(qn("w:sz"), "6"); b.set(qn("w:color"), "808080")
                borders.append(b)
                cell._tc.get_or_add_tcPr().append(borders)
    doc.add_paragraph().paragraph_format.space_after = Pt(2)


# ------------------------------------------------------------------ content

setup()

doc.add_paragraph("Real-Time Computer Graphics: Pictorial", style="Title")
p(("b", "Marius Qvarnstrøm"), "  ·  Mini-project 2026")
p(("b", "Abstract  "),
  "This pictorial presents the exercises from the Real-Time Computer Graphics course. All of them use the same "
  "object: a wooden toy monkey that I scanned with photogrammetry. The monkey is lit as a product photo, filmed "
  "with a virtual camera, turned into a hologram and a comic-book drawing with shaders, multiplied 900 times to "
  "test optimisation, lit by environment maps and finally analysed as a mesh. The work was made with "
  "Unity 6 (HDRP), RealityCapture and Python.")
p(("b", "Keywords  "),
  "Real-time computer graphics, Unity, photogrammetry, lighting, camera, Shader Graph, HLSL, optimisation, "
  "image-based lighting, mesh analysis, Python")

body = doc.add_section(WD_SECTION.CONTINUOUS)
columns(body, 3)

# 3 SEP
h1("Intro to Unity")
todo("what you made in the 3 Sep exercise (the rotating cubes) and what you changed. Add a screenshot, or delete "
     "this section.")

# 10 SEP
h1("Capturing the monkey")
p("For the object I chose a wooden toy monkey. It has a matte surface and a clear wood grain, which "
  "photogrammetry likes, and its thin arms and legs make it a bit of a challenge. I processed the photos in "
  "RealityCapture. The final mesh has 18,341 triangles and an 8192 × 8192 texture. The underside, where the "
  "monkey stood on the table, was never seen by the camera, so the mesh has holes there (see Analysis of 3D Objects).")
todo("number of photos, how you took them, problems in the scan, and the Gaussian splat (Postshot).")
placeholder("the scan in RealityCapture and the Gaussian splat")

# 17 SEP
h1("Product photo")
p("In Unity I put the monkey on a black turntable and made four lighting setups that can be switched with the "
  "number keys:")
for line in ("three-point lighting with area lights: a large warm key, a dim cool fill and a spot as rim light,",
             "a hard directional sun with a bounce card,",
             "coloured point lights, where the falloff is easy to see on the backdrop,",
             "an overhead softbox with a warm rim light."):
    doc.add_paragraph(line, style="List Number")
figure(SEL / "17Sep_1_three_point_area_lights.png", "Three-point lighting with area lights.")
figure(SEL / "17Sep_3_coloured_point_lights.png", "Coloured point lights.")
p("The area lights give the soft, even look of a product photo. The hard sun and the coloured lights are more "
  "dramatic, but they hide parts of the monkey in shadow.")
todo("the ray-traced version (Blender or similar) and how it compares to Unity.")

# 24 SEP
h1("Camera")
p("For the camera exercise I put the monkey outside, on a rocky hill with grass, lit by a low afternoon sun and the "
  "physically based sky (HDRP, with the sun at 100,000 lux). The idea was to treat the Unity camera like a real camera: aperture, shutter speed and ISO are the "
  "only exposure controls, and each one also has its side effect. The aperture changes the depth of field, the "
  "shutter speed changes the motion blur and a higher ISO adds noise (film grain).")
figure(HERE / "24Sep_CameraLab_6_portrait_viewfinder.png",
       "The portrait preset with the viewfinder: aperture priority, 1/1912 s, f/2, ISO 100, 70 mm.")
p("HDRP has a physical camera mode, where the exposure comes straight from aperture, shutter and ISO. Its own "
  "auto exposure keeps the measured value on the GPU, so I wrote a small light meter: a second camera renders the "
  "same view into a tiny HDR texture with exposure off, so it sees the real luminance in cd/m². The script "
  "turns that into aperture or shutter priority like on a real camera, and the exposure adapts slowly, like eyes. "
  "At night more than half of the frame is black, so an average meter overexposed the monkey by several stops; "
  "like a photographer, that preset spot-meters the subject instead. Five presets show the effects:")
for line in ("portrait at 70 mm and f/2, with the background out of focus,",
             "landscape at 35 mm and f/11, where everything is sharp,",
             "into the sun at 18 mm, with bloom and lens flare,",
             "a slow 1/15 s shutter while the camera orbits, giving motion blur,",
             "night, where the sky is about 13 stops darker and a lantern is the main light."):
    doc.add_paragraph(line, style="List Bullet")
figure(side_by_side([HERE / "24Sep_CameraLab_1_portrait_f2.png", HERE / "24Sep_CameraLab_2_landscape_f11.png"], "dof"),
       "f/2 against f/11: shallow and deep depth of field.")
figure(side_by_side([HERE / "24Sep_CameraLab_3_into_the_sun.png", HERE / "24Sep_CameraLab_5_night_lantern.png"],
                    "light"),
       "Into the sun, and the night with the lantern.")
p("White balance works like on a camera too: Kelvin presets, or automatic \"grey world\" balance, which assumes "
  "the picture should average out to grey.")

# 8 OCT
h1("Shader Graph: hologram")
p("I made a sci-fi hologram shader in Shader Graph. It is built from a few simple ideas:")
for line in ("a Fresnel node makes the edges glow,",
             "scanlines from the world height: frac(y × density + time × speed) through a Step node,",
             "the scan texture is mixed in faintly, so the wood detail still shows,",
             "the brightness flickers with a Random Range node on every glitch tick,",
             "in the vertex stage, random horizontal slices of the model jump sideways (Floor + Random Range on the "
             "object position)."):
    doc.add_paragraph(line, style="List Bullet")
figure(SEL / "08Oct_1_hologram_vs_original.png", "The hologram next to the original scan.")
figure(SEL / "08Oct_3_shader_graph_overview.png", "The graph, split into groups for each effect.")
todo("what inspired the effect and what the hardest part was.")

# 15 OCT
h1("Shader code: comic monkey")
p("For the code exercise I combined two shaders: Halftone Shading from Ronja Tutorials [1] and the Camera Based "
  "Outline from Adrian Miasik [2]. Together they make the monkey look like a printed comic panel.")
figure(HERE / "04_ComicShaders_15Oct_1_overview.png",
       "Left: halftone only. Middle: both combined. Right: outline and cel shading only.")
p("The halftone shader draws shadows as a grid of dots: the darker a pixel is, the bigger its dot. The outline "
  "is an inverted hull: the mesh is drawn a second time, pushed out along the normals and with front faces culled, "
  "so only a dark rim shows around the model. Its width is multiplied by the distance to the camera, so the line "
  "stays the same thickness on screen.")
p(("b", "Quirks. "),
  "Both shaders were made for the built-in pipeline, so I rewrote them for HDRP. HDRP has no simple "
  "main-light function for hand-written shaders, so a small script passes the sun's direction and colour in as "
  "global values, and the outline only draws with the SRPDefaultUnlit tag. The cost is that the dots no longer "
  "show cast shadows, because HDRP's shadow maps can't be read from a custom unlit pass. The outline also cracked open along the scan's UV seams, so I "
  "baked smoothed normals into a UV channel. Finally, the screen-space dots slid over the monkey when the camera "
  "moved, so I anchored them to the monkey's position on screen.")
figure(HERE / "04_ComicShaders_15Oct_3_combined.png", "The combined shader up close.")

# 29 OCT
h1("Optimisation")
p("I placed 900 monkeys in a field and compared GPU instancing (Graphics.RenderMeshInstanced) and level of detail. "
  "For the LODs I made two simplified meshes: 7,827 and 933 triangles, against 18,338 for the full scan.")
figure(SEL / "29Oct_5_field_clean.png", "900 monkeys in the test field.")
table([["Mode", "FPS", "Triangles"],
       ["GameObjects", "105", "56.0 M"],
       ["GameObjects + LODGroup", "222", "7.8 M"],
       ["GPU instancing", "85", "99.0 M"],
       ["Instancing + LOD", "247", "10.9 M"]],
      [Cm(4.4), Cm(1.5), Cm(2.3)])
p("LOD made the biggest difference: about 7× fewer triangles and twice the frame rate. GPU instancing on its own "
  "was actually slower. My guess is that Unity already batches the GameObjects automatically (the GPU Resident "
  "Drawer), and that my instanced monkeys are not culled, so more triangles get drawn. Together with LOD, "
  "instancing gave the best result. Unity's draw call counter showed 0 in every mode, so I compared FPS and "
  "triangles instead.")

# 5 NOV
h1("Image-based lighting")
p("For this exercise I made two HDR environment maps myself, a studio and a sunset, rendered procedurally. In "
  "the scene the HDRI is the only light: it is the background, the soft diffuse light and the reflections. "
  "Next to the monkey are three reference spheres: gold, white and glossy black.")
figure(side_by_side([SEL / "05Nov_1_studio_HDRI_wood.png", SEL / "05Nov_6_sunset_HDRI_chrome.png"], "ibl"),
       "Studio HDRI with the wooden monkey, sunset HDRI with a chrome monkey.")
p("The chrome monkey shows the environment directly. The wooden one only picks up its colour: warm and orange at "
  "sunset, neutral in the studio. Even with the background hidden, the HDRI still lights the scene.")
figure(SEL / "05Nov_7_background_hidden_HUD.png", "Background hidden: the HDRI still lights the monkey.")

# 12 NOV
h1("Analysis of 3D objects")
p("I analysed the scan in Python with PyVista [3], and used Open3D [4] and Trimesh for a few checks. First I "
  "coloured the mesh by quality measures. Most triangles are fine, but 388 are thin slivers with an angle under "
  "10°. RealityCapture kept big triangles on the flat belly and head and small ones on the thin limbs.")
figure(HERE / "07_MeshAnalysis_12Nov_1_quality_metrics.png",
       "Aspect ratio, smallest angle, triangle area and mean curvature.")
p("Then I cut the monkey with a plane and a sphere. The sphere cut is smooth because I clip on the distance to "
  "the sphere centre instead of removing whole triangles. Because the scan is only a surface, the cut opens a "
  "hollow shell. In a small Unity scene the same cuts run in real time.")
figure(HERE / "07_MeshAnalysis_12Nov_6_cut_sphere.png", "A sphere cutting through the monkey.")

# VIRTUAL PRODUCTION
h1("Virtual production")
todo("the virtual production exercise (the physical monkey in front of a screen with a Unity scene), or delete "
     "this section.")
placeholder("still from the virtual production video")

# END
h1("Conclusion")
p("Using one object for every exercise made it easy to compare the techniques. The same monkey went from a "
  "product photo to a hologram, a comic drawing and a field of 900 copies. The scan's problems, like the holes "
  "and the seams in the mesh, came back in almost every exercise and taught me as much as the effects themselves.")

h1("References")
for ref in ("[1] Ronja Böhringer, Halftone Shading. https://www.ronja-tutorials.com/post/040-halftone-shading/",
            "[2] Adrian Miasik, Unity Shaders. https://github.com/adrian-miasik/unity-shaders",
            "[3] PyVista. https://pyvista.org/",
            "[4] Open3D. https://www.open3d.org/"):
    r = doc.add_paragraph().add_run(ref)
    r.font.size = Pt(8.5)

doc.save(OUT)
print("saved", OUT)
