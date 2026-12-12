"""Meshes of the blade and of the parts that follow its outline, in blade space (see blade_shape.py).

Every builder returns a Mesh: vertices, normals, texture coordinates and one triangle list per
material slot. Triangles are wound for Unity: seen from the side the normal points to, the cross
product (b - a) x (c - a) of a triangle points at the viewer.

Used by build_blade.py; nothing here writes files.
"""
from dataclasses import dataclass, field

import numpy as np

from blade_shape import BladeDimensions, head_edge, TRIM_SEGMENTS

# ---- Mesh container ----


@dataclass
class Mesh:
    name: str
    vertices: np.ndarray                    # (n, 3) metres
    normals: np.ndarray                     # (n, 3) unit vectors
    uv: np.ndarray                          # (n, 2)
    submeshes: list[np.ndarray]             # one (m, 3) int array of triangles per material slot

    @property
    def triangle_count(self) -> int:
        return sum(len(triangles) for triangles in self.submeshes)


@dataclass
class MeshBuilder:
    """Collects vertices and triangles, then fixes the winding from the vertex normals."""

    name: str
    slots: int = 1
    _vertices: list = field(default_factory=list)
    _normals: list = field(default_factory=list)
    _uv: list = field(default_factory=list)
    _triangles: list = field(default_factory=list)

    def __post_init__(self) -> None:
        self._triangles = [[] for _ in range(self.slots)]

    def add_vertices(self, positions, normals, uv=None) -> np.ndarray:
        """Append vertices. positions, normals: (k, 3); uv: (k, 2) or None. Returns their indices (k,)."""
        positions = np.atleast_2d(np.asarray(positions, dtype=float))
        normals = np.broadcast_to(np.asarray(normals, dtype=float), positions.shape)
        uv = np.zeros((len(positions), 2)) if uv is None else np.broadcast_to(np.asarray(uv, dtype=float), (len(positions), 2))
        first = len(self._vertices)
        self._vertices.extend(positions)
        self._normals.extend(normals)
        self._uv.extend(uv)
        return np.arange(first, first + len(positions))

    def add_triangles(self, triangles, slot: int = 0) -> None:
        self._triangles[slot].extend(np.asarray(triangles, dtype=int).reshape(-1, 3))

    def add_strip(self, row_a: np.ndarray, row_b: np.ndarray, slot: int = 0) -> None:
        """Quads between two equally long rows of vertex indices."""
        quads = np.column_stack([row_a[:-1], row_a[1:], row_b[1:], row_b[:-1]])
        self.add_triangles(np.vstack([quads[:, [0, 1, 2]], quads[:, [0, 2, 3]]]), slot)

    def add_fan(self, centre: int, ring: np.ndarray, slot: int = 0, closed: bool = True) -> None:
        nxt = np.roll(ring, -1) if closed else ring[1:]
        cur = ring if closed else ring[:-1]
        self.add_triangles(np.column_stack([np.full(len(cur), centre), cur, nxt]), slot)

    def build(self) -> Mesh:
        vertices = np.array(self._vertices)
        normals = np.array(self._normals)
        normals = normals / np.maximum(np.linalg.norm(normals, axis=1, keepdims=True), 1e-12)
        submeshes = [_wind_to_normals(vertices, normals, np.array(t, dtype=int).reshape(-1, 3)) for t in self._triangles]
        return Mesh(self.name, vertices, normals, np.array(self._uv), submeshes)


def _wind_to_normals(vertices: np.ndarray, normals: np.ndarray, triangles: np.ndarray) -> np.ndarray:
    """Drop zero-area triangles and flip those that face away from their vertex normals."""
    a, b, c = (vertices[triangles[:, k]] for k in range(3))
    face = np.cross(b - a, c - a)                                    # (m, 3), length = 2 x area
    keep = np.linalg.norm(face, axis=1) > 1e-12
    triangles, face = triangles[keep], face[keep]
    facing = np.einsum('ij,ij->i', face, normals[triangles].sum(axis=1))
    flipped = triangles[:, [0, 2, 1]]
    return np.where(facing[:, None] < 0, flipped, triangles)


# ---- Polygon helpers (2-D, in the X-Z plane) ----


def _outward_normals(points: np.ndarray, inside: np.ndarray) -> np.ndarray:
    """Unit normals of an open polyline, pointing away from the reference points `inside`. Both (n, 2)."""
    tangent = np.gradient(points, axis=0)
    normal = np.column_stack([tangent[:, 1], -tangent[:, 0]])
    normal /= np.maximum(np.linalg.norm(normal, axis=1, keepdims=True), 1e-12)
    away = np.einsum('ij,ij->i', normal, points - inside) < 0
    normal[away] *= -1
    return normal


def _triangulate_polygon(points: np.ndarray) -> np.ndarray:
    """Ear clipping for a simple polygon. points: (n, 2), any orientation. Returns (n - 2, 3) indices."""
    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])

    left = list(range(len(points))) if _signed_area(points) > 0 else list(range(len(points)))[::-1]   # counter-clockwise
    triangles = []
    while len(left) > 3:
        for k in range(len(left)):
            a, b, c = left[k - 1], left[k], left[(k + 1) % len(left)]
            if cross(points[a], points[b], points[c]) <= 1e-14:
                continue                                                                 # reflex or flat corner
            others = points[[q for q in left if q not in (a, b, c)]]                     # (r, 2)
            # Strictly inside: a corner that only touches the ear's border does not block it.
            inside = ((cross(points[a], points[b], others.T) > 1e-14) & (cross(points[b], points[c], others.T) > 1e-14)
                      & (cross(points[c], points[a], others.T) > 1e-14))
            if inside.any():
                continue                                                                 # another corner lies in this ear
            triangles.append([a, b, c])
            left.pop(k)
            break
        else:
            raise ValueError('The polygon could not be triangulated; it may cross itself.')
    triangles.append(left)
    return np.array(triangles)


def _signed_area(points: np.ndarray) -> float:
    """Area of a polygon (n, 2); positive when the points run counter-clockwise."""
    return 0.5 * float(np.sum(points[:, 0] * np.roll(points[:, 1], -1) - np.roll(points[:, 0], -1) * points[:, 1]))


def extrude_outline(name: str, outline: np.ndarray, half_thickness: float) -> Mesh:
    """A flat slab: the polygon `outline` (m, 2) in X-Z, from -half_thickness to +half_thickness in Y."""
    builder = MeshBuilder(name)
    triangles = _triangulate_polygon(outline)
    flat = np.column_stack([outline[:, 0], np.zeros(len(outline)), outline[:, 1]])
    for side in (1.0, -1.0):
        cap = builder.add_vertices(flat + [0, side * half_thickness, 0], [0, side, 0])
        builder.add_triangles(cap[triangles])
    # Each wall quad gets its own vertices so the rim stays sharp.
    nxt = np.roll(flat, -1, axis=0)
    outward = 1.0 if _signed_area(outline) > 0 else -1.0
    for a, b in zip(flat, nxt):
        edge = b - a
        normal = outward * np.array([edge[2], 0.0, -edge[0]])
        quad = builder.add_vertices([a + [0, half_thickness, 0], b + [0, half_thickness, 0],
                                     b - [0, half_thickness, 0], a - [0, half_thickness, 0]], normal)
        builder.add_triangles([[quad[0], quad[1], quad[2]], [quad[0], quad[2], quad[3]]])
    return builder.build()


# ---- The plate ----

FACE_SLOT, PALE_PLY_SLOT, DARK_PLY_SLOT = 0, 1, 2
FACE_TEXTURE_WIDTH = 0.160            # metres of blade covered by the face texture, across and along
FACE_TEXTURE_LENGTH = 0.265


def _face_uv(dim: BladeDimensions, points: np.ndarray) -> np.ndarray:
    """Texture coordinates of points (n, 2) = (x, z) on a face: grain runs along the texture's V."""
    return np.column_stack([points[:, 1] / FACE_TEXTURE_WIDTH + 0.5, (points[:, 0] - dim.butt_x) / FACE_TEXTURE_LENGTH])


def build_plate(dim: BladeDimensions, boundary: np.ndarray, name: str = 'Assembly laminated blade') -> Mesh:
    """The laminated plate: two veneer faces, a softened rim and the five plies showing on the edge.

    boundary: (n, 2) one side of the outline, tip to butt corner (see blade_shape.plate_boundary).
    Material slots: 0 faces, 1 pale plies and rim, 2 dark cross plies.
    """
    builder = MeshBuilder(name, slots=3)
    inside = np.column_stack([np.minimum(boundary[:, 0], dim.rubber_centre_x), np.zeros(len(boundary))])
    out2 = _outward_normals(boundary, inside)                          # (n, 2)
    out2[0] = [1.0, 0.0]                                               # exactly forward at the tip, for symmetry
    inset = boundary - out2 * dim.edge_bevel
    inset[0, 1] = 0.0                                                  # the tip stays on the centre line

    half = dim.half_plate
    rim = half - dim.edge_bevel
    under_veneer = half - dim.outer_ply
    core = under_veneer - dim.inner_ply
    # Heights of the rings around the edge, top to bottom, and the material of each band between them.
    ring_heights = [rim, under_veneer, core, -core, -under_veneer, -rim]
    band_slots = [PALE_PLY_SLOT, DARK_PLY_SLOT, PALE_PLY_SLOT, DARK_PLY_SLOT, PALE_PLY_SLOT]

    for mirror in (1.0, -1.0):                                         # the +Z side, then the -Z side
        side = boundary * [1, mirror]
        side_inset = inset * [1, mirror]
        out3 = np.column_stack([out2[:, 0], np.zeros(len(out2)), out2[:, 1] * mirror])
        wall = np.column_stack([side[:, 0], np.zeros(len(side)), side[:, 1]])
        top = np.column_stack([side_inset[:, 0], np.full(len(side), half), side_inset[:, 1]])
        for face in (1.0, -1.0):
            # Softened rim between a face and the edge.
            upper = builder.add_vertices(top * [1, face, 1], out3 * 0.35 + [0, face, 0])
            lower = builder.add_vertices(wall + [0, face * rim, 0], out3 + [0, face * 0.35, 0])
            builder.add_strip(upper, lower, PALE_PLY_SLOT)
        rings = [builder.add_vertices(wall + [0, height, 0], out3) for height in ring_heights]
        for upper, lower, slot in zip(rings[:-1], rings[1:], band_slots):
            builder.add_strip(upper, lower, slot)

    # Faces: a strip of quads between the two sides, tip to butt.
    for face in (1.0, -1.0):
        right = builder.add_vertices(np.column_stack([inset[:, 0], np.full(len(inset), face * half), inset[:, 1]]),
                                     [0, face, 0], _face_uv(dim, inset))
        left = builder.add_vertices(np.column_stack([inset[:, 0], np.full(len(inset), face * half), -inset[:, 1]]),
                                    [0, face, 0], _face_uv(dim, inset * [1, -1]))
        builder.add_strip(right, left, FACE_SLOT)

    _add_butt_wall(builder, dim, [half] + ring_heights[1:-1] + [-half], band_slots)
    return builder.build()


def _add_butt_wall(builder: MeshBuilder, dim: BladeDimensions, heights: list[float], band_slots: list[int]) -> None:
    """The end of the plate at the butt, showing the same plies as the edge."""
    for upper, lower, slot in zip(heights[:-1], heights[1:], band_slots):
        corners = [[dim.butt_x, upper, -dim.half_handle], [dim.butt_x, upper, dim.half_handle],
                   [dim.butt_x, lower, dim.half_handle], [dim.butt_x, lower, -dim.half_handle]]
        quad = builder.add_vertices(corners, [-1, 0, 0])
        builder.add_triangles([[quad[0], quad[1], quad[2]], [quad[0], quad[2], quad[3]]], slot)


# ---- The handle ----

WOOD_SLOT = 0
SCALE_COLUMNS = 28                    # points across one handle scale
SCALE_ROWS = 6                        # segments along it
# The handle texture is an atlas: long grain on the left, end grain (facet and butt) on the right.
LONG_GRAIN_U = (0.02, 0.72)
END_GRAIN_U = (0.78, 0.98)


def _scale_section(dim: BladeDimensions) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Cross-section of one handle scale: a superellipse arch standing on the plate face.

    Returns z (k,), height above the plate face (k,), and unit normals (k, 2) as (ny, nz).
    """
    exponent = dim.scale_roundness
    phi = np.linspace(-np.pi / 2, np.pi / 2, SCALE_COLUMNS + 1)
    z = dim.half_handle * np.sign(np.sin(phi)) * np.abs(np.sin(phi)) ** (2 / exponent)
    height = dim.scale_height * np.abs(np.cos(phi)) ** (2 / exponent)
    # Gradient of |z/a|^n + (y/b)^n = 1.
    nz = np.sign(z) * np.abs(z / dim.half_handle) ** (exponent - 1) / dim.half_handle
    ny = (height / dim.scale_height) ** (exponent - 1) / dim.scale_height
    normal = np.column_stack([ny, nz])
    return z, height, normal / np.linalg.norm(normal, axis=1, keepdims=True)


def build_handle(dim: BladeDimensions, name: str = 'Assembly shaped handle') -> Mesh:
    """Both handle scales with their sloped top facets. The real blade's badges are left out.

    One material slot: wood (atlas texture).
    """
    builder = MeshBuilder(name)
    for face in (1.0, -1.0):
        _add_scale(builder, dim, face)
    return builder.build()


def _add_scale(builder: MeshBuilder, dim: BladeDimensions, face: float) -> None:
    """One handle scale on the +Y (face = 1) or -Y (face = -1) side of the plate."""
    z, height, section_normal = _scale_section(dim)
    columns = len(z)
    base = dim.half_plate
    slope = dim.scale_height / dim.facet_length                       # rise of the facet per metre along -X
    crease_x = dim.handle_top_x - height / slope                      # where the facet meets the arch
    chamfer_x = dim.butt_x + dim.butt_chamfer
    if dim.striped_handle:
        # Stripes must land at their true place across the width, and on the same side seen from either face.
        # Seen face-on with the tip up, the first stripe of the texture is on the left on both faces.
        across = (z + dim.half_handle) / dim.handle_width
        if face > 0:
            across = 1 - across
    else:
        across = np.linspace(0, 1, columns)

    def place(x, h):                                                  # (k,) arrays -> (k, 3) points on this side
        return np.column_stack([x, face * (base + h), z])

    arch_normal = np.column_stack([np.zeros(columns), face * section_normal[:, 0], section_normal[:, 1]])
    long_u = LONG_GRAIN_U[0] + across * (LONG_GRAIN_U[1] - LONG_GRAIN_U[0])
    end_u = END_GRAIN_U[0] + across * (END_GRAIN_U[1] - END_GRAIN_U[0])

    # Arch, from the crease down to where the butt chamfer starts.
    rows = []
    for step in np.linspace(0, 1, SCALE_ROWS + 1):
        x = crease_x + (chamfer_x - crease_x) * step
        rows.append(builder.add_vertices(place(x, height), arch_normal, np.column_stack([long_u, (x - dim.butt_x) / dim.handle_length])))
    for upper, lower in zip(rows[:-1], rows[1:]):
        builder.add_strip(upper, lower, WOOD_SLOT)

    # Butt chamfer and the flat end.
    lowered = height * (dim.scale_height - dim.butt_chamfer) / dim.scale_height
    chamfer_normal = arch_normal + [-0.7, 0, 0]
    start = builder.add_vertices(place(np.full(columns, chamfer_x), height), chamfer_normal, np.column_stack([long_u, np.full(columns, 0.01)]))
    end = builder.add_vertices(place(np.full(columns, dim.butt_x), lowered), chamfer_normal, np.column_stack([long_u, np.zeros(columns)]))
    builder.add_strip(start, end, WOOD_SLOT)
    cap_top = builder.add_vertices(place(np.full(columns, dim.butt_x), lowered), [-1, 0, 0], np.column_stack([end_u, 0.52 + 0.46 * lowered / dim.scale_height]))
    cap_base = builder.add_vertices(place(np.full(columns, dim.butt_x), np.zeros(columns)), [-1, 0, 0], np.column_stack([end_u, np.full(columns, 0.52)]))
    builder.add_strip(cap_top, cap_base, WOOD_SLOT)

    # Sloped facet at the top: flat, so one normal; it shows end grain.
    facet_normal = np.array([slope, face, 0.0])
    on_plate = builder.add_vertices(place(np.full(columns, dim.handle_top_x), np.zeros(columns)), facet_normal, np.column_stack([end_u, np.full(columns, 0.02)]))
    on_crease = builder.add_vertices(place(crease_x, height), facet_normal, np.column_stack([end_u, 0.02 + 0.46 * height / dim.scale_height]))
    builder.add_strip(on_plate, on_crease, WOOD_SLOT)


# ---- Parts that follow the head outline ----

FITTED_RUBBER_HALF_THICKNESS = 0.0015
SHEET_HALF_THICKNESS = 0.002


def build_trim_wedge(dim: BladeDimensions, outline: np.ndarray, index: int) -> Mesh:
    """Offcut number `index`: the piece of the square sheet between the head outline and the sheet edge.

    outline: (m, 2) rubber outline around the sheet centre. The wedge shares the outline's exact
    points, so there is no gap between an offcut and the trimmed rubber.
    """
    start = index * 2 * np.pi / TRIM_SEGMENTS
    stop = (index + 1) * 2 * np.pi / TRIM_SEGMENTS

    def on_sheet_edge(angle: float) -> np.ndarray:
        direction = np.array([np.cos(angle), np.sin(angle)])
        return direction * (dim.sheet_size / 2) / np.abs(direction).max()

    corner_angle = np.mod(np.arctan2(outline[:, 1], outline[:, 0]), 2 * np.pi)
    between = (corner_angle > start + 1e-5) & (corner_angle < stop - 1e-5)
    corners = outline[between][np.argsort(-corner_angle[between])]        # walking back along the head
    points = np.vstack([head_edge(outline, start), on_sheet_edge(start), on_sheet_edge(stop), head_edge(outline, stop), corners])
    return extrude_outline(f'Trim wedge {index}', points, SHEET_HALF_THICKNESS)


def build_glue_film(outline: np.ndarray, sheet_size: float) -> Mesh:
    """The flat surface the glue is painted on: the head outline, facing +Y, mapped onto the glue texture."""
    builder = MeshBuilder('Blade glue film')
    flat = np.column_stack([outline[:, 0], np.zeros(len(outline)), outline[:, 1]])
    ring = builder.add_vertices(flat, [0, 1, 0], outline / sheet_size + 0.5)
    builder.add_triangles(ring[_triangulate_polygon(outline)])
    return builder.build()
