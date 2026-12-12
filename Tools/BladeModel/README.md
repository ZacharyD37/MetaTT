# Blade model

Builds the table tennis blade used in the assembly room: the plate, the handle, and every part
that has to follow the head outline (trimmed rubber, offcuts, trim marks, colliders, glue area).

## Where the shape comes from

- `reference/head_profile.csv` is the head outline, traced by `reference/trace_outline.py` from one
  face-on frame (frame 145 at 10 fps) of a phone video of a STIGA Defensive Classic blade.
- The video has no ruler in it. The size is the published head size, 165 x 156 mm, with a 100 mm
  straight handle, 29 x 23 mm.
- Handle shape, the sloped cut at its top and the wood colours were read from the same video. The
  wood grain is generated; the video is too compressed to copy it.
- The real blade's badges (the oval on the handle and the round inlay in the butt) and its logos
  are left out on purpose.
- The plate is 6 mm thick here (the real one is 5.2 mm), so the rubbers, glue film and jig from the
  midterm keep fitting.

## The second blade (Xiom Aigis AL)

A second blade the player can choose, from Zack's second video. What was taken from the video:

- **Head**: measured in three face-on frames and compared with the STIGA profile
  (`reference/compare_second_blade.py`). The two follow each other: 0.4 mm apart on average, at
  most 1.2-1.7 mm in the two best frames, from the tip to 145 mm; lower down a hand and the wooden
  floor hide the edge. So the Aigis is built from the same `head_profile.csv` and head length, and
  the rubbers, glue area and trim marks made for the first blade fit it too. The head size found
  online (166 x 157 mm) is for the Xiom Aigis; none was found for the AL version.
- **Handle**: straight, 104 x 28 mm (measured 104-107 mm long in a frame that enlarges the handle
  a little), 23 mm thick, squarer in cross-section than the STIGA's. Painted along its length: a
  narrow off-white stripe on one edge, then grey fading into purple; the cut at the top is a
  lighter purple. Seen face-on with the tip up the white stripe is on the left on both faces.
- **Wood**: face veneer paler and greyer than the STIGA's, with stronger streaks; two thin grey
  lines on the edge for its fibre layers (the blade is sold as 5 wood plies + 2 fibre layers, 5.7 mm).
- **Left out**: all printed lettering and logos on the faces, the badges on the handle and the
  emblem on the butt end.

`AIGIS_DIMENSIONS` in `blade_shape.py`, the `AIGIS_*` colours in `blade_textures.py` and at the top
of `build_blade.py`. In Unity: **MetaTT > Models > Import Second Blade**
(`Assets/TableTennis/Editor/SecondBladeImporter.cs`), which makes the second blade as a copy of the
first with its own plate, handle and materials. Result in `ProjectNotes/second-blade-import-report.txt`.

## Rebuilding

    pip install numpy scipy opencv-python
    python build_blade.py

This writes `out/blade_model.json`, `out/aigis_blade.json`, the previews (`out/previews`,
`out/previews_aigis`) and the four textures in `Assets/TableTennis/Models/Blade`. Then, in Unity:
**MetaTT > Models > Import Blade Model** for the first blade, **Import Second Blade** for the second.
The importer replaces the mesh assets in `Assets/TableTennis/Completion` in place and updates the
AssemblyRoom scene; its result is in `ProjectNotes/blade-import-report.txt`.

## Files

| File | What it holds |
|---|---|
| `blade_shape.py` | Sizes (`BladeDimensions`), the outline, trim mark and collider positions |
| `blade_meshes.py` | Mesh builders: plate, handle, trimmed rubber, offcuts, glue film |
| `blade_textures.py` | Generated veneer and handle textures; the colours are at the top |
| `preview.py` | Small software renderer for the preview pictures |
| `build_blade.py` | Runs everything and writes the outputs |
| `reference/trace_outline.py` | Makes `head_profile.csv` from a video frame |
| `reference/compare_second_blade.py` | Plots another blade's head, from video frames, against `head_profile.csv` |

To change the blade: sizes in `blade_shape.py`, colours in `blade_textures.py` and at the top of
`build_blade.py`, the outline by tracing another frame.
