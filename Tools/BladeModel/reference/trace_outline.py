"""Trace the outline of a table tennis blade from one face-on video frame.

Input:   a frame in which the blade's face points straight at the camera, tip up, the whole head in
         view, on a background darker or more colourful than the pale wood.
Output:  head_profile.csv: the plate's half-width against the distance from the tip, in millimetres,
         mirrored left/right and scaled to the head size given below.

Run:     ffmpeg -i blade.mp4 -vf fps=10 frames/a_%04d.jpg
         python trace_outline.py --frame frames/a_0145.jpg --out head_profile.csv
Needs:   numpy, scipy, opencv-python

NOTE: there is no ruler in the video, so the size comes from the published head size of the blade
(STIGA Defensive Classic: 165 x 156 mm, tip to the top of the handle). A frame is face-on enough
when the two scales printed at the end agree within about 2 %.
"""
import argparse
from pathlib import Path

import cv2
import numpy as np
from scipy.signal import savgol_filter

# ---- Configuration ----

HEAD_LENGTH_MM = 165.0                # tip to the top of the handle scales
HEAD_WIDTH_MM = 156.0
HANDLE_HALF_WIDTH_MM = 14.5           # below the neck the plate is as wide as the handle
STEP_MM = 0.5                         # spacing of the profile samples
PROFILE_LENGTH_MM = 200.0             # how far below the tip the profile is written
SMOOTHING_WINDOW = 21                 # samples (10 mm); removes the 0.26 mm pixel steps

# ---- Segmentation ----


def pale_wood_mask(frame: np.ndarray) -> np.ndarray:
    """Pixels of the pale blade face. frame: (h, w, 3) BGR. Returns (h, w) uint8, 255 inside."""
    hue, saturation, value = [channel.astype(int) for channel in cv2.split(cv2.cvtColor(frame, cv2.COLOR_BGR2HSV))]
    mask = ((value > 150) & (saturation > 15) & (saturation < 95) & (hue > 8) & (hue < 32)).astype(np.uint8) * 255
    mask = cv2.morphologyEx(mask, cv2.MORPH_OPEN, np.ones((5, 5), np.uint8))
    mask = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, np.ones((15, 15), np.uint8))
    count, labels, stats, _ = cv2.connectedComponentsWithStats(mask)
    if count < 2:
        raise ValueError('No pale wood found in the frame; check the lighting or the colour thresholds.')
    largest = 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))
    mask = (labels == largest).astype(np.uint8) * 255
    filled = mask.copy()
    cv2.floodFill(filled, None, (0, 0), 255)                          # everything reachable from the corner
    return mask | cv2.bitwise_not(filled)                             # so holes (glare) count as wood


def dark_handle_mask(frame: np.ndarray) -> np.ndarray:
    """Pixels of the dark, slightly red handle scales. Returns (h, w) uint8, 255 inside."""
    value = cv2.cvtColor(frame, cv2.COLOR_BGR2HSV)[..., 2].astype(int)
    lab = cv2.cvtColor(frame, cv2.COLOR_BGR2LAB).astype(int)
    mask = ((value > 45) & (value < 135) & (lab[..., 1] > 130) & (lab[..., 2] < 142)).astype(np.uint8) * 255
    return cv2.morphologyEx(mask, cv2.MORPH_OPEN, np.ones((7, 7), np.uint8))


# ---- Geometry ----


def _rotate(image: np.ndarray, degrees: float, centre: tuple[float, float], interpolation: int) -> np.ndarray:
    matrix = cv2.getRotationMatrix2D(centre, degrees, 1.0)
    return cv2.warpAffine(image, matrix, (image.shape[1], image.shape[0]), flags=interpolation)


def _mirror_error(mask: np.ndarray) -> tuple[float, float]:
    """How far the head is from left/right symmetric about a vertical line.

    Returns (mean distance of the row centres from their median, that median column), in pixels.
    Only the head counts: rows wider than 55 % of the widest row.
    """
    widths = (mask > 0).sum(axis=1)
    rows = np.where(widths > 0.55 * widths.max())[0]
    columns = np.arange(mask.shape[1])
    centres = np.array([columns[mask[row] > 0].mean() for row in rows])
    axis = float(np.median(centres))
    return float(np.abs(centres - axis).mean()), axis


def upright(frame: np.ndarray) -> tuple[np.ndarray, np.ndarray, float]:
    """Rotate the frame so the blade's mirror axis is vertical.

    Returns (rotated frame, rotated wood mask, column of the axis).
    """
    mask = pale_wood_mask(frame)
    moments = cv2.moments(mask, binaryImage=True)
    centre = (moments['m10'] / moments['m00'], moments['m01'] / moments['m00'])
    angles = np.arange(-25, 25.01, 0.25)
    errors = [_mirror_error(_rotate(mask, angle, centre, cv2.INTER_NEAREST))[0] for angle in angles]
    best = float(angles[int(np.argmin(errors))])
    rotated_mask = _rotate(mask, best, centre, cv2.INTER_NEAREST)
    return _rotate(frame, best, centre, cv2.INTER_LINEAR), rotated_mask, _mirror_error(rotated_mask)[1]


def half_widths_mm(frame: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Measure the plate on both sides of the axis.

    Returns (distance from the tip, left half-width, right half-width), each (n,) in millimetres.
    """
    frame, mask, axis = upright(frame)
    height, width = mask.shape
    occupied = np.where(mask.any(axis=1))[0]
    tip = int(occupied[0])
    # The handle top is the first row below the middle of the head where the axis runs over dark wood.
    on_axis = dark_handle_mask(frame)[:, int(axis) - 12:int(axis) + 12].mean(axis=1) / 255
    middle = tip + (occupied[-1] - tip) // 2
    handle_top = next(row for row in range(middle, height) if on_axis[row:row + 6].mean() > 0.6)

    left = np.array([axis - np.argmax(row > 0) if row.any() else 0.0 for row in mask])
    right = np.array([(width - 1 - np.argmax(row[::-1] > 0)) - axis if row.any() else 0.0 for row in mask])
    pixels_per_mm_along = (handle_top - tip) / HEAD_LENGTH_MM
    pixels_per_mm_across = (left[tip:handle_top] + right[tip:handle_top]).max() / HEAD_WIDTH_MM
    print(f'Scale along the blade {pixels_per_mm_along:.3f} px/mm, across {pixels_per_mm_across:.3f} px/mm '
          f'({100 * abs(pixels_per_mm_along / pixels_per_mm_across - 1):.1f} % apart)')

    distance = np.arange(0, PROFILE_LENGTH_MM + 15, STEP_MM)
    rows = tip + distance * pixels_per_mm_along
    visible = rows < height - 1
    sample = lambda side: np.where(visible, np.interp(rows, np.arange(height), side), 0.0) / pixels_per_mm_across
    return distance, sample(left), sample(right)


def symmetric_profile(distance: np.ndarray, left: np.ndarray, right: np.ndarray) -> np.ndarray:
    """One smooth half-width profile from the two measured sides. All (n,) in millimetres."""
    # Where a hand covers one side of the neck only the other side is measured.
    width = np.where((left > 0) & (right > 0), (left + right) / 2, np.maximum(left, right))
    neck_end = int(np.argmax((distance > HEAD_LENGTH_MM + 5) & (width < HANDLE_HALF_WIDTH_MM + 0.3)))
    width[neck_end:] = HANDLE_HALF_WIDTH_MM

    # Near the tip the half-width grows like a square root, which a polynomial filter rounds off
    # badly; its square is nearly linear there, so smooth the square near the tip and blend.
    from_square = np.sqrt(np.clip(savgol_filter(width ** 2, SMOOTHING_WINDOW, 3), 0, None))
    direct = savgol_filter(width, SMOOTHING_WINDOW, 3)
    blend = np.clip((distance - 12) / 10, 0, 1)
    smooth = from_square * (1 - blend) + direct * blend
    smooth[0] = 0.0
    smooth[neck_end + 6:] = HANDLE_HALF_WIDTH_MM
    return smooth * (HEAD_WIDTH_MM / 2 / smooth.max())


# ---- Entry point ----


def main() -> None:
    parser = argparse.ArgumentParser(description='Trace a blade outline from a face-on frame.')
    parser.add_argument('--frame', type=Path, required=True, help='image file of the face-on frame')
    parser.add_argument('--out', type=Path, default=Path(__file__).resolve().parent / 'head_profile.csv')
    arguments = parser.parse_args()
    frame = cv2.imread(str(arguments.frame))
    if frame is None:
        raise FileNotFoundError(f'{arguments.frame} could not be read as an image')

    distance, left, right = half_widths_mm(frame)
    profile = symmetric_profile(distance, left, right)
    keep = distance <= PROFILE_LENGTH_MM
    header = ('Half-width of the blade plate against distance from the head tip, both in millimetres.\n'
              f'Traced from {arguments.frame.name} by trace_outline.py, mirrored left/right,\n'
              f'scaled to the published head size {HEAD_LENGTH_MM:.0f} x {HEAD_WIDTH_MM:.0f} mm (tip to handle top).\n')
    with open(arguments.out, 'w') as file:
        file.write(''.join('# ' + line + '\n' for line in header.splitlines()))
        file.write('distance_from_tip_mm,half_width_mm\n')
        for at, half in zip(distance[keep], profile[keep]):
            file.write(f'{at:.1f},{half:.3f}\n')
    print(f'Done. {keep.sum()} samples, widest {2 * profile.max():.1f} mm at {distance[int(np.argmax(profile))]:.1f} mm from the tip.')
    print('Written to', arguments.out)


if __name__ == '__main__':
    main()
