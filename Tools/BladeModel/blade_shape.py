"""Shape of the table tennis blade, in blade space, and everything derived from its outline.

Blade space is the local space of the blade object in the Unity scene (metres):
    +X  from the handle towards the head tip
    +Y  out of the forehand face (the thickness direction)
    +Z  across the blade (the width direction)
The origin and the positions along X are those of the midterm blade, so that the jig, the grab
poses, the fitted rubbers and the assembly logic keep working unchanged.

Used by build_blade.py; nothing here writes files.
"""
from dataclasses import dataclass
from pathlib import Path

import numpy as np

# ---- Dimensions ----


@dataclass(frozen=True)
class BladeDimensions:
    """Sizes of the blade in metres. Head and handle sizes follow the real blade."""

    head_length: float = 0.165        # tip to the top of the handle scales (published: 165 mm)
    handle_length: float = 0.100      # straight "Classic" handle
    handle_width: float = 0.029
    handle_thickness: float = 0.023
    # NOTE: the real plate is 5.2 mm thick. 6 mm is kept from the midterm blade because the
    # rubbers, glue film and jig are placed for that thickness; 0.8 mm is not visible in the headset.
    plate_thickness: float = 0.006
    edge_bevel: float = 0.0005        # softened rim of the plate
    outer_ply: float = 0.0007         # the pale limba veneer on each face
    inner_ply: float = 0.0008         # the darker cross ply under it
    handle_top_x: float = 0.070       # X of the handle top, as in the midterm blade
    rubber_centre_x: float = 0.150    # X of the rubber sheet centre, as in the midterm blade
    scale_roundness: float = 3.0      # superellipse exponent of the handle cross-section (2 = oval)
    facet_length: float = 0.015       # sloped cut at the top of each handle scale, along X at the crown
    butt_chamfer: float = 0.001
    sheet_size: float = 0.180         # side of the uncut square rubber sheet
    # A handle painted in stripes along its length: the texture then follows the true width, and
    # the stripes sit on the same side whichever face is looked at (the back scale is mirrored).
    striped_handle: bool = False

    @property
    def tip_x(self) -> float:
        return self.handle_top_x + self.head_length

    @property
    def butt_x(self) -> float:
        return self.handle_top_x - self.handle_length

    @property
    def half_plate(self) -> float:
        return self.plate_thickness / 2

    @property
    def half_handle(self) -> float:
        return self.handle_width / 2

    @property
    def scale_height(self) -> float:
        """Height of one handle scale above the plate face."""
        return (self.handle_thickness - self.plate_thickness) / 2


# The second blade, a Xiom Aigis AL, from its own reference video.
# Its head, measured the same way, follows the STIGA's profile: 0.4 mm apart on average and at most
# 1.2-1.7 mm in the two best frames, from the tip to 145 mm (below that a hand and the floor hide the
# edge). The published sizes are 166 x 157 mm against 165 x 156 mm. Differences this small are below
# what the tracing resolves, so this blade uses the same head profile and head length, and every part
# cut to the outline (rubbers, glue area, trim marks) fits both blades. What differs is the handle
# and the look. See reference/compare_second_blade.py.
AIGIS_DIMENSIONS = BladeDimensions(
    handle_length=0.104,              # measured 104-107 mm in a face-on frame that enlarges the handle a little
    handle_width=0.028,
    scale_roundness=4.0,              # squarer cross-section, seen on the butt end
    striped_handle=True,
)


# ---- Outline ----


def load_head_profile(path: Path) -> tuple[np.ndarray, np.ndarray]:
    """Read the traced profile.

    Returns (distance_from_tip, half_width), both (n,) in metres.
    """
    table = np.loadtxt(path, delimiter=',', comments='#', skiprows=4)
    return table[:, 0] / 1000.0, table[:, 1] / 1000.0


def plate_boundary(dim: BladeDimensions, profile: tuple[np.ndarray, np.ndarray], spacing: float = 0.0025) -> np.ndarray:
    """One side (Z >= 0) of the plate outline, from the head tip to the butt corner.

    The traced profile covers the head and the neck; below it the plate is as wide as the handle.
    Points are spread evenly along the curve so the round tip gets as many as the straight sides.

    Returns (n, 2) points (x, z) in blade space.
    """
    distance, half_width = profile
    # Dense samples first: a parameter that is fine near the tip, where the width changes fastest.
    fine = np.linspace(0.0, 1.0, 4000) ** 2 * distance[-1]
    x = dim.tip_x - fine
    # Interpolate the squared half-width: near the tip the outline is an arc, whose half-width grows
    # like the square root of the distance, so its square is close to linear between samples.
    z = np.sqrt(np.maximum(np.interp(fine, distance, half_width ** 2), 0.0))
    below_neck = z <= dim.half_handle
    below_neck[: len(z) // 2] = False                      # the tip is narrow too; only the neck counts
    z[below_neck] = dim.half_handle
    dense = np.column_stack([x, z])
    dense = np.vstack([dense, [dim.butt_x, dim.half_handle]])

    step = np.linalg.norm(np.diff(dense, axis=0), axis=1)
    along = np.concatenate([[0.0], np.cumsum(step)])        # (n,) arc length from the tip
    targets = np.arange(0.0, along[-1], spacing)
    points = np.column_stack([np.interp(targets, along, dense[:, 0]), np.interp(targets, along, dense[:, 1])])
    points[0] = [dim.tip_x, 0.0]
    return np.vstack([points, [dim.butt_x, dim.half_handle]])


def rubber_outline(dim: BladeDimensions, boundary: np.ndarray) -> np.ndarray:
    """Outline of a rubber trimmed to the blade: the head, closed straight across at the handle top.

    Returns (m, 2) points (x, z) relative to the rubber centre. They run from the -Z end of the
    handle-top line around the tip to its +Z end, which is counter-clockwise in the (x, z) plane.
    """
    head = boundary[boundary[:, 0] > dim.handle_top_x]
    # Where the boundary crosses the handle-top line.
    z_at_top = float(np.interp(dim.handle_top_x, boundary[::-1, 0], boundary[::-1, 1]))
    right = np.vstack([head, [dim.handle_top_x, z_at_top]])            # tip -> handle top, Z >= 0
    left = right[::-1].copy()
    left[:, 1] *= -1                                                    # handle top -> tip, Z <= 0
    outline = np.vstack([left[:-1], right])                             # the tip appears once
    return outline - np.array([dim.rubber_centre_x, 0.0])


def head_edge(outline: np.ndarray, angle: float) -> np.ndarray:
    """Point where a ray from the rubber centre meets the outline.

    outline: (m, 2) closed polygon around the origin. angle: radians from +X towards +Z.
    Returns (2,) point (x, z).
    """
    direction = np.array([np.cos(angle), np.sin(angle)])
    start = outline
    edge = np.roll(outline, -1, axis=0) - outline
    denominator = direction[0] * edge[:, 1] - direction[1] * edge[:, 0]
    usable = np.abs(denominator) > 1e-12
    safe = np.where(usable, denominator, 1.0)
    along_ray = (start[:, 0] * edge[:, 1] - start[:, 1] * edge[:, 0]) / safe
    along_edge = (start[:, 0] * direction[1] - start[:, 1] * direction[0]) / safe
    hits = usable & (along_ray >= 0) & (along_edge >= 0) & (along_edge <= 1)
    if not hits.any():
        raise ValueError(f'The outline has no point in direction {np.degrees(angle):.1f} degrees; is it closed around the centre?')
    return direction * along_ray[hits].min()


# ---- Things the assembly station places along the outline ----

TRIM_SEGMENTS = 24                    # the gold trim marks and the removable edge pieces
TRIM_MARK_HEIGHT = 0.005              # above the rubber surface, as in the midterm
COLLIDER_SLICES = 7                   # the head is covered by box colliders, one per slice across Z,
COLLIDER_SLICE_SPACING = 0.021        # at the same Z positions as on the midterm blade
COLLIDER_SLICE_WIDTH = 0.022
COLLIDER_THICKNESS = 0.012


def trim_mark_positions(outline: np.ndarray) -> np.ndarray:
    """Local positions of the trim marks: evenly spaced directions around the rubber centre.

    Returns (TRIM_SEGMENTS, 3) points (x, y, z) relative to the rubber centre.
    """
    marks = []
    for index in range(TRIM_SEGMENTS):
        x, z = head_edge(outline, index * 2 * np.pi / TRIM_SEGMENTS)
        marks.append([x, TRIM_MARK_HEIGHT, z])
    return np.array(marks)


def head_collider_boxes(dim: BladeDimensions, outline: np.ndarray) -> list[dict]:
    """Box colliders that cover the head: one per slice across the width.

    Returns dicts with 'center' and 'size' (x, y, z) in blade space.
    """
    boxes = []
    closed = np.vstack([outline, outline[:1]]) + np.array([dim.rubber_centre_x, 0.0])
    first = -(COLLIDER_SLICES - 1) / 2 * COLLIDER_SLICE_SPACING
    for index in range(COLLIDER_SLICES):
        z = first + index * COLLIDER_SLICE_SPACING
        a, b = closed[:-1], closed[1:]
        crosses = ((a[:, 1] <= z) & (b[:, 1] > z)) | ((b[:, 1] <= z) & (a[:, 1] > z))
        fraction = (z - a[crosses, 1]) / (b[crosses, 1] - a[crosses, 1])
        xs = a[crosses, 0] + fraction * (b[crosses, 0] - a[crosses, 0])
        if len(xs) < 2:
            raise ValueError(f'The head outline does not reach z = {z * 1000:.0f} mm; check the profile width.')
        boxes.append({'center': [float((xs.min() + xs.max()) / 2), 0.0, float(z)],
                      'size': [float(xs.max() - xs.min()), COLLIDER_THICKNESS, COLLIDER_SLICE_WIDTH]})
    return boxes


def grip_collider_box(dim: BladeDimensions) -> dict:
    """The box collider around the handle."""
    return {'center': [float((dim.butt_x + dim.handle_top_x) / 2), 0.0, 0.0],
            'size': [dim.handle_length, dim.handle_thickness, dim.handle_width]}
