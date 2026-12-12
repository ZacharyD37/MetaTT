"""Build the table tennis blade models for MetaTT from the traced head profile.

Two blades: the STIGA Defensive Classic (the blade the assembly station was built around) and a
Xiom Aigis AL as a second choice. They share the head outline (see AIGIS_DIMENSIONS in
blade_shape.py), so the second blade only needs its own plate, handle, textures and colours.

Inputs:   reference/head_profile.csv   half-width of the plate against distance from the tip,
                                       traced from the reference video (see reference/trace_outline.py)
Outputs, under the Unity project folder:
          Tools/BladeModel/out/blade_model.json     meshes, outline, trim marks, colliders and ply colours;
                                                    read by Assets/TableTennis/Editor/BladeModelImporter.cs
          Tools/BladeModel/out/previews/*.png       renders of the result, to check it without Unity
          Assets/TableTennis/Models/Blade/Blade veneer.png        texture of the plate faces
          Assets/TableTennis/Models/Blade/Blade handle wood.png   texture atlas of the handle scales
          Tools/BladeModel/out/aigis_blade.json     the second blade: plate and handle meshes, handle
                                                    collider, ply colours; read by SecondBladeImporter.cs
          Tools/BladeModel/out/previews_aigis/*.png
          Assets/TableTennis/Models/Blade/Aigis veneer.png, Aigis handle.png

Run:      python build_blade.py                (from Tools/BladeModel inside the Unity project)
Needs:    numpy, opencv-python

To change a blade, edit its dimensions in blade_shape.py (sizes), the colours at the top of
blade_textures.py, or replace reference/head_profile.csv (outline), then run this again and use
MetaTT > Models > Import Blade Model (first blade) or Import Second Blade in Unity.
"""
import argparse
import json
from pathlib import Path

import cv2
import numpy as np

import blade_meshes as meshes
import blade_shape as shape
import blade_textures as textures
from preview import Camera, Item, Surface, render

# ---- Configuration ----

HERE = Path(__file__).resolve().parent
PROFILE_FILE = HERE / 'reference' / 'head_profile.csv'
PROJECT_ROOT = HERE.parent.parent                       # Tools/BladeModel -> the Unity project
MODEL_FOLDER = Path('Tools') / 'BladeModel' / 'out'     # relative to the project
TEXTURE_FOLDER = Path('Assets') / 'TableTennis' / 'Models' / 'Blade'
FACE_TEXTURE_NAME = 'Blade veneer.png'
HANDLE_TEXTURE_NAME = 'Blade handle wood.png'

# Colours of the plies on the plate's edge (sRGB, 0-255).
PALE_PLY = (214, 193, 160)
DARK_PLY = (178, 149, 114)

# The second blade.
AIGIS_MODEL_NAME = 'aigis_blade.json'
AIGIS_FACE_TEXTURE_NAME = 'Aigis veneer.png'
AIGIS_HANDLE_TEXTURE_NAME = 'Aigis handle.png'
AIGIS_PLATE_MESH = 'Aigis laminated blade'
AIGIS_HANDLE_MESH = 'Aigis shaped handle'
AIGIS_PALE_PLY = (220, 206, 184)
AIGIS_DARK_PLY = (132, 124, 130)      # its fibre layers show on the edge as thin grey lines
RED_RUBBER = (186, 32, 40)            # previews only; the game has its own rubber materials
BLACK_RUBBER = (26, 26, 28)

PREVIEW_SIZE = (720, 960)             # (width, height) pixels
FITTED_RUBBER_Y = 0.0045              # height of a fitted rubber's centre above the blade's mid-plane

# ---- Building ----


def build_everything(dim: shape.BladeDimensions) -> dict:
    """All meshes and the data derived from the outline.

    Returns a dict with 'plate', 'handle', 'fitted_rubber', 'sheet_centre', 'glue_film' (Mesh),
    'wedges' (list of Mesh), 'outline' (m, 2), 'trim_marks' (24, 3), 'head_boxes', 'grip_box'.
    """
    boundary = shape.plate_boundary(dim, shape.load_head_profile(PROFILE_FILE))
    outline = shape.rubber_outline(dim, boundary)
    return {
        'plate': meshes.build_plate(dim, boundary),
        'handle': meshes.build_handle(dim),
        'fitted_rubber': meshes.extrude_outline('Assembly fitted rubber', outline, meshes.FITTED_RUBBER_HALF_THICKNESS),
        'sheet_centre': meshes.extrude_outline('Assembly sheet centre', outline, meshes.SHEET_HALF_THICKNESS),
        'glue_film': meshes.build_glue_film(outline, dim.sheet_size),
        'wedges': [meshes.build_trim_wedge(dim, outline, index) for index in range(shape.TRIM_SEGMENTS)],
        'outline': outline,
        'trim_marks': shape.trim_mark_positions(outline),
        'head_boxes': shape.head_collider_boxes(dim, outline),
        'grip_box': shape.grip_collider_box(dim),
    }


def build_second_blade(dim: shape.BladeDimensions, first_outline: np.ndarray) -> dict:
    """Plate and handle of the second blade, which shares the first blade's head outline.

    Returns a dict with 'plate', 'handle' (Mesh) and 'grip_box'.
    """
    boundary = shape.plate_boundary(dim, shape.load_head_profile(PROFILE_FILE))
    outline = shape.rubber_outline(dim, boundary)
    # The rubbers, glue area and trim marks are built once, for the first blade. They only fit the
    # second one if both outlines are the same.
    if outline.shape != first_outline.shape or np.abs(outline - first_outline).max() > 1e-4:
        raise ValueError('The second blade no longer has the first blade\'s head outline; parts cut to the '
                         'outline would not fit it. Keep head_length, handle_top_x and rubber_centre_x equal.')
    return {
        'plate': meshes.build_plate(dim, boundary, AIGIS_PLATE_MESH),
        'handle': meshes.build_handle(dim, AIGIS_HANDLE_MESH),
        'grip_box': shape.grip_collider_box(dim),
    }


# ---- Export for Unity ----


def _flat(array: np.ndarray, decimals: int = 6) -> list[float]:
    return np.round(np.asarray(array, dtype=float).ravel(), decimals).tolist()


def _mesh_record(mesh: meshes.Mesh) -> dict:
    return {'name': mesh.name, 'vertices': _flat(mesh.vertices), 'normals': _flat(mesh.normals, 4), 'uv': _flat(mesh.uv, 5),
            'submeshes': [{'triangles': triangles.ravel().tolist()} for triangles in mesh.submeshes]}


def _colour_record(colour: tuple[int, int, int]) -> list[float]:
    return [round(channel / 255.0, 4) for channel in colour]


def write_model_file(parts: dict, dim: shape.BladeDimensions, path: Path) -> None:
    """Write everything the Unity importer needs as one JSON file."""
    all_meshes = [parts['plate'], parts['handle'], parts['fitted_rubber'], parts['sheet_centre'], parts['glue_film']] + parts['wedges']
    record = {
        'meshes': [_mesh_record(mesh) for mesh in all_meshes],
        'rubberOutline': _flat(parts['outline']),
        'trimMarks': _flat(parts['trim_marks']),
        'headBoxes': parts['head_boxes'],
        'gripBox': parts['grip_box'],
        'sheetSize': dim.sheet_size,
        'palePlyColour': _colour_record(PALE_PLY),
        'darkPlyColour': _colour_record(DARK_PLY),
    }
    path.write_text(json.dumps(record, separators=(',', ':')))


def write_second_blade_file(parts: dict, path: Path) -> None:
    """Write what the Unity importer needs for the second blade as one JSON file."""
    record = {
        'meshes': [_mesh_record(parts['plate']), _mesh_record(parts['handle'])],
        'gripBox': parts['grip_box'],
        'palePlyColour': _colour_record(AIGIS_PALE_PLY),
        'darkPlyColour': _colour_record(AIGIS_DARK_PLY),
    }
    path.write_text(json.dumps(record, separators=(',', ':')))


# ---- Previews ----


def _preview_items(parts: dict, dim: shape.BladeDimensions, face_texture: np.ndarray, handle_atlas: np.ndarray, with_rubbers: bool,
                   plies: tuple = (PALE_PLY, DARK_PLY)) -> list[Item]:
    plate_surfaces = [Surface(texture=face_texture), Surface(colour=plies[0]), Surface(colour=plies[1])]
    handle_surfaces = [Surface(texture=handle_atlas)]
    items = [Item(parts['plate'], plate_surfaces), Item(parts['handle'], handle_surfaces)]
    if with_rubbers:
        items.append(Item(parts['fitted_rubber'], [Surface(colour=RED_RUBBER)], (dim.rubber_centre_x, FITTED_RUBBER_Y, 0)))
        items.append(Item(parts['fitted_rubber'], [Surface(colour=BLACK_RUBBER)], (dim.rubber_centre_x, -FITTED_RUBBER_Y, 0)))
    return items


def preview_cameras(dim: shape.BladeDimensions) -> dict[str, Camera]:
    """Named viewpoints around the blade. The blade's +X (tip) points up in the face views."""
    middle = np.array([(dim.butt_x + dim.tip_x) / 2, 0.0, 0.0])
    handle = np.array([dim.butt_x + 0.03, 0.0, 0.0])
    tip_up = np.array([1.0, 0.0, 0.0])
    return {
        'forehand': Camera(middle + [0, 0.62, 0], middle, tip_up),
        'backhand': Camera(middle + [0, -0.62, 0], middle, tip_up),
        'edge': Camera(middle + [0, 0.02, 0.62], middle, tip_up),
        'three_quarter': Camera(middle + [-0.16, 0.36, 0.34], middle, tip_up),
        'handle_top': Camera(handle + [0.02, 0.17, 0.10], handle + [0.03, 0, 0], tip_up, 24.0),
        'butt': Camera(handle + [-0.20, 0.09, 0.10], handle, np.array([0.0, 1.0, 0.0]), 20.0),
    }


def write_previews(parts: dict, dim: shape.BladeDimensions, face_texture: np.ndarray, handle_atlas: np.ndarray, folder: Path,
                   plies: tuple = (PALE_PLY, DARK_PLY)) -> list[Path]:
    """Render every preview view of the bare blade, plus two with the rubbers on. Returns the files written."""
    folder.mkdir(parents=True, exist_ok=True)
    cameras = preview_cameras(dim)
    jobs = [(name, False) for name in cameras] + [('forehand', True), ('three_quarter', True)]
    written = []
    for number, (view, with_rubbers) in enumerate(jobs, start=1):
        print(f'  [{number}/{len(jobs)}] preview {view}{" with rubbers" if with_rubbers else ""}')
        items = _preview_items(parts, dim, face_texture, handle_atlas, with_rubbers, plies)
        picture = render(items, cameras[view], PREVIEW_SIZE)
        path = folder / f'{view}{"_rubbers" if with_rubbers else ""}.png'
        cv2.imwrite(str(path), cv2.cvtColor(picture, cv2.COLOR_RGB2BGR))
        written.append(path)
    return written


# ---- Entry point ----


def main() -> None:
    parser = argparse.ArgumentParser(description='Build the MetaTT blade model.')
    parser.add_argument('--project', type=Path, default=PROJECT_ROOT, help='the Unity project folder to write into')
    parser.add_argument('--no-previews', action='store_true', help='skip the preview renders')
    arguments = parser.parse_args()
    model_folder: Path = arguments.project / MODEL_FOLDER
    texture_folder: Path = arguments.project / TEXTURE_FOLDER
    model_folder.mkdir(parents=True, exist_ok=True)
    texture_folder.mkdir(parents=True, exist_ok=True)
    dim = shape.BladeDimensions()

    print('[1/6] Building meshes from', PROFILE_FILE.name)
    parts = build_everything(dim)
    print('[2/6] Generating textures')
    face_texture = textures.limba_face_texture()
    handle_atlas = textures.handle_texture()
    cv2.imwrite(str(texture_folder / FACE_TEXTURE_NAME), cv2.cvtColor(face_texture, cv2.COLOR_RGB2BGR))
    cv2.imwrite(str(texture_folder / HANDLE_TEXTURE_NAME), cv2.cvtColor(handle_atlas, cv2.COLOR_RGB2BGR))
    print('[3/6] Writing the model file')
    write_model_file(parts, dim, model_folder / 'blade_model.json')
    if not arguments.no_previews:
        print('[4/6] Rendering previews')
        write_previews(parts, dim, face_texture, handle_atlas, model_folder / 'previews')

    print('[5/6] Building the second blade (Aigis AL)')
    aigis_dim = shape.AIGIS_DIMENSIONS
    aigis = build_second_blade(aigis_dim, parts['outline'])
    aigis_face, aigis_handle = textures.aigis_face_texture(), textures.aigis_handle_texture()
    cv2.imwrite(str(texture_folder / AIGIS_FACE_TEXTURE_NAME), cv2.cvtColor(aigis_face, cv2.COLOR_RGB2BGR))
    cv2.imwrite(str(texture_folder / AIGIS_HANDLE_TEXTURE_NAME), cv2.cvtColor(aigis_handle, cv2.COLOR_RGB2BGR))
    write_second_blade_file(aigis, model_folder / AIGIS_MODEL_NAME)
    if not arguments.no_previews:
        print('[6/6] Rendering previews of the second blade')
        # The fitted rubbers are the first blade's: the previews show that they fit this one too.
        write_previews({**parts, **aigis}, aigis_dim, aigis_face, aigis_handle, model_folder / 'previews_aigis', (AIGIS_PALE_PLY, AIGIS_DARK_PLY))

    plate, handle = parts['plate'], parts['handle']
    print(f'Done. Blade {1000 * (dim.tip_x - dim.butt_x):.0f} mm long, head {1000 * dim.head_length:.0f} x '
          f'{2000 * np.abs(parts["outline"][:, 1]).max():.0f} mm; plate {plate.triangle_count} triangles, handle {handle.triangle_count}.')
    print(f'Second blade {1000 * (aigis_dim.tip_x - aigis_dim.butt_x):.0f} mm long; plate {aigis["plate"].triangle_count} triangles, '
          f'handle {aigis["handle"].triangle_count}.')
    print('Model files and previews in', model_folder)
    print('Textures in', texture_folder)


if __name__ == '__main__':
    main()
