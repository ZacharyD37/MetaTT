"""A small software renderer, to look at the generated meshes without opening Unity.

It follows Unity's conventions (left-handed space, back faces culled, front faces are those whose
(b - a) x (c - a) points at the camera), so a mesh that looks right here is wound right for Unity.
Lighting is one key light, one fill light and ambient: enough to judge shape, colour and texture.

Used by build_blade.py; nothing here writes files.
"""
from dataclasses import dataclass

import cv2
import numpy as np

from blade_meshes import Mesh

# ---- Scene description ----

SUPERSAMPLING = 2                     # render at this multiple of the output size, then shrink
BACKGROUND_TOP = (0.30, 0.31, 0.33)   # linear RGB
BACKGROUND_BOTTOM = (0.12, 0.12, 0.13)
AMBIENT = 0.32
KEY_LIGHT = (np.array([0.35, 0.80, -0.45]), 0.80)     # (direction towards the light, strength)
FILL_LIGHT = (np.array([-0.60, 0.25, 0.70]), 0.25)


@dataclass
class Surface:
    """How one material slot is shaded: a flat colour or a texture, both sRGB 0-255."""

    colour: tuple[int, int, int] = (200, 200, 200)
    texture: np.ndarray | None = None      # (h, w, 3) uint8, row 0 is V = 1 (image top)
    shine: float = 0.0                     # strength of the highlight, 0 for wood


@dataclass
class Camera:
    eye: np.ndarray
    target: np.ndarray
    up: np.ndarray
    vertical_fov_degrees: float = 30.0


@dataclass
class Item:
    mesh: Mesh
    surfaces: list[Surface]
    offset: tuple[float, float, float] = (0.0, 0.0, 0.0)


# ---- Rendering ----


def _srgb_to_linear(values: np.ndarray) -> np.ndarray:
    return (np.asarray(values, dtype=np.float32) / 255.0) ** 2.2


def _camera_axes(camera: Camera) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Right, up and forward unit vectors of the camera (Unity's LookRotation)."""
    forward = camera.target - camera.eye
    forward = forward / np.linalg.norm(forward)
    right = np.cross(camera.up, forward)
    right = right / np.linalg.norm(right)
    return right, np.cross(forward, right), forward


def _sample(surface: Surface, uv: np.ndarray) -> np.ndarray:
    """Linear RGB albedo at texture coordinates uv (k, 2). Returns (k, 3)."""
    if surface.texture is None:
        return np.broadcast_to(_srgb_to_linear(surface.colour), (len(uv), 3))
    height, width = surface.texture.shape[:2]
    column = np.clip((uv[:, 0] % 1.0) * width, 0, width - 1).astype(int)
    row = np.clip((1.0 - uv[:, 1] % 1.0) * height, 0, height - 1).astype(int)
    return _srgb_to_linear(surface.texture[row, column])


def _shade(albedo: np.ndarray, normal: np.ndarray, to_eye: np.ndarray, shine: float) -> np.ndarray:
    """Lit colour. albedo, normal, to_eye: (k, 3). Returns (k, 3) linear RGB."""
    normal = normal / np.maximum(np.linalg.norm(normal, axis=1, keepdims=True), 1e-9)
    light = np.full(len(albedo), AMBIENT, dtype=np.float32)
    highlight = np.zeros(len(albedo), dtype=np.float32)
    for direction, strength in (KEY_LIGHT, FILL_LIGHT):
        direction = direction / np.linalg.norm(direction)
        light += strength * np.clip(normal @ direction, 0, None)
        halfway = to_eye + direction
        halfway /= np.maximum(np.linalg.norm(halfway, axis=1, keepdims=True), 1e-9)
        highlight += strength * np.clip(np.einsum('ij,ij->i', normal, halfway), 0, None) ** 40
    return albedo * light[:, None] + shine * highlight[:, None]


def render(items: list[Item], camera: Camera, size: tuple[int, int]) -> np.ndarray:
    """Render the items. size: (width, height) of the result. Returns (height, width, 3) uint8 sRGB."""
    width, height = size[0] * SUPERSAMPLING, size[1] * SUPERSAMPLING
    right, up, forward = _camera_axes(camera)
    focal = 0.5 * height / np.tan(np.radians(camera.vertical_fov_degrees) / 2)
    rows = np.linspace(0, 1, height, dtype=np.float32)[:, None, None]
    image = (1 - rows) * np.array(BACKGROUND_TOP, dtype=np.float32) + rows * np.array(BACKGROUND_BOTTOM, dtype=np.float32)
    image = np.broadcast_to(image, (height, width, 3)).copy()
    depth = np.full((height, width), np.inf, dtype=np.float32)

    for item in items:
        world = item.mesh.vertices + np.array(item.offset)
        seen_from = world - camera.eye
        view = np.column_stack([seen_from @ right, seen_from @ up, seen_from @ forward])      # (n, 3) camera space
        screen = np.column_stack([width / 2 + focal * view[:, 0] / view[:, 2], height / 2 - focal * view[:, 1] / view[:, 2]])
        for surface, triangles in zip(item.surfaces, item.mesh.submeshes):
            for triangle in triangles:
                _draw_triangle(image, depth, item.mesh, world, view, screen, triangle, surface, camera.eye)

    small = cv2.resize(image, size, interpolation=cv2.INTER_AREA)
    return (np.clip(small, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)


def _draw_triangle(image, depth, mesh: Mesh, world, view, screen, triangle, surface: Surface, eye) -> None:
    """Rasterise one triangle into `image` and `depth` (both modified in place)."""
    a, b, c = world[triangle]
    if np.dot(np.cross(b - a, c - a), eye - a) <= 0 or (view[triangle, 2] <= 0.01).any():
        return                                                          # back face, or behind the camera
    points = screen[triangle]                                           # (3, 2)
    low = np.maximum(np.floor(points.min(axis=0)).astype(int), 0)
    high = np.minimum(np.ceil(points.max(axis=0)).astype(int) + 1, [image.shape[1], image.shape[0]])
    if (high <= low).any():
        return
    xs, ys = np.meshgrid(np.arange(low[0], high[0]) + 0.5, np.arange(low[1], high[1]) + 0.5)
    (x0, y0), (x1, y1), (x2, y2) = points
    area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)
    if abs(area) < 1e-9:
        return
    w0 = ((x1 - xs) * (y2 - ys) - (x2 - xs) * (y1 - ys)) / area         # barycentric weights on screen
    w1 = ((x2 - xs) * (y0 - ys) - (x0 - xs) * (y2 - ys)) / area
    w2 = 1 - w0 - w1
    inside = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
    if not inside.any():
        return
    # Perspective-correct weights: interpolate attribute / depth, then divide by interpolated 1 / depth.
    inverse_depth = np.stack([w0, w1, w2], axis=-1)[inside] / view[triangle, 2]          # (k, 3)
    pixel_depth = 1.0 / inverse_depth.sum(axis=1)
    weights = inverse_depth * pixel_depth[:, None]
    pixel_rows, pixel_columns = ys[inside].astype(int), xs[inside].astype(int)
    nearer = pixel_depth < depth[pixel_rows, pixel_columns]
    if not nearer.any():
        return
    weights, pixel_rows, pixel_columns = weights[nearer], pixel_rows[nearer], pixel_columns[nearer]
    position = weights @ world[triangle]
    to_eye = eye - position
    to_eye /= np.linalg.norm(to_eye, axis=1, keepdims=True)
    colour = _shade(_sample(surface, weights @ mesh.uv[triangle]), weights @ mesh.normals[triangle], to_eye, surface.shine)
    image[pixel_rows, pixel_columns] = colour
    depth[pixel_rows, pixel_columns] = pixel_depth[nearer]
