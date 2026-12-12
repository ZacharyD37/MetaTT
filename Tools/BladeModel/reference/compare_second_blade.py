"""Compare the head of a second blade, seen in a few video frames, with the traced head profile.

Used once, for the Xiom Aigis AL: its head, measured in face-on frames and scaled to the size
published for the Xiom Aigis (166 x 157 mm), follows the STIGA profile in head_profile.csv: 0.4 mm
apart on average and at most 1.2-1.7 mm in the two best frames (front_005, front_006), from the tip
to 145 mm. That is why the second blade is built from the same profile (see AIGIS_DIMENSIONS in
blade_shape.py).

Input:   frames extracted from the video, e.g.  ffmpeg -ss 0 -t 2 -i aigis.mp4 -vf fps=6 frames/front_%03d.jpg
Output:  profiles.png   half-width against distance from the tip, each frame's left and right side,
                        with the STIGA profile in black
Run:     python compare_second_blade.py frames/front_005.jpg frames/front_006.jpg
Needs:   numpy, opencv-python, matplotlib

NOTE: the floor in that video is wood of nearly the blade's colour, so the mask leaks into the floor
beside the neck. Only the part of each curve above the neck (up to about 150 mm from the tip) is
trustworthy; the hand hides the left side lower down.
"""
import sys
from pathlib import Path

import cv2
import matplotlib
import numpy as np

matplotlib.use('Agg')
import matplotlib.pyplot as plt

# ---- Configuration ----

HEAD_LENGTH_MM, HEAD_WIDTH_MM = 166.0, 157.0      # published for the Xiom Aigis
PROFILE_FILE = Path(__file__).resolve().parent / 'head_profile.csv'
OUTPUT_FILE = Path('profiles.png')

# ---- Segmentation ----


def blade_and_handle_masks(frame: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Masks of the pale blade face and of the purple handle. frame: (h, w, 3) BGR. Both (h, w) uint8."""
    height, width = frame.shape[:2]
    hsv = cv2.cvtColor(frame, cv2.COLOR_BGR2HSV).astype(int)
    lab = cv2.cvtColor(frame, cv2.COLOR_BGR2LAB).astype(int)
    # The colour of the face is taken from a patch in the middle of the head.
    patch = (slice(int(height * .25), int(height * .40)), slice(int(width * .35), int(width * .60)))
    lab_middle = np.median(lab[patch].reshape(-1, 3), axis=0)
    saturation_middle = np.median(hsv[patch][..., 1])
    wood = ((np.abs(lab[..., 0] - lab_middle[0]) < 38) & (np.abs(lab[..., 1] - lab_middle[1]) < 6)
            & (np.abs(lab[..., 2] - lab_middle[2]) < 6) & (np.abs(hsv[..., 1] - saturation_middle) < 22)).astype(np.uint8) * 255
    wood = cv2.morphologyEx(wood, cv2.MORPH_OPEN, np.ones((7, 7), np.uint8))
    _, labels, stats, _ = cv2.connectedComponentsWithStats(wood)
    wood = (labels == 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))).astype(np.uint8) * 255
    wood = cv2.morphologyEx(wood, cv2.MORPH_CLOSE, np.ones((25, 25), np.uint8))
    filled = wood.copy()
    cv2.floodFill(filled, None, (0, 0), 255)
    wood |= cv2.bitwise_not(filled)                                   # printed lettering counts as wood
    purple = ((hsv[..., 0] > 120) & (hsv[..., 0] < 160) & (hsv[..., 1] > 60) & (hsv[..., 2] > 70)).astype(np.uint8) * 255
    return wood, cv2.morphologyEx(purple, cv2.MORPH_OPEN, np.ones((5, 5), np.uint8))


# ---- Geometry ----


def _rotate(image: np.ndarray, degrees: float, centre: tuple[float, float]) -> np.ndarray:
    matrix = cv2.getRotationMatrix2D(centre, degrees, 1.0)
    return cv2.warpAffine(image, matrix, (image.shape[1], image.shape[0]), flags=cv2.INTER_NEAREST)


def _mirror_error(mask: np.ndarray) -> tuple[float, float]:
    """(mean distance of the wide rows' centres from their median, that median column), in pixels."""
    widths = (mask > 0).sum(axis=1)
    rows = np.where(widths > 0.8 * widths.max())[0]
    columns = np.arange(mask.shape[1])
    centres = np.array([columns[mask[row] > 0].mean() for row in rows])
    axis = float(np.median(centres))
    return float(np.abs(centres - axis).mean()), axis


def half_widths_mm(frame: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Distance from the tip, left and right half-width, each (n,) in millimetres at the published size."""
    wood, purple = blade_and_handle_masks(frame)
    moments = cv2.moments(wood, binaryImage=True)
    centre = (moments['m10'] / moments['m00'], moments['m01'] / moments['m00'])
    angles = np.arange(-20, 20.01, 0.25)
    best = float(angles[int(np.argmin([_mirror_error(_rotate(wood, angle, centre))[0] for angle in angles]))])
    wood, purple = _rotate(wood, best, centre), _rotate(purple, best, centre)
    axis = _mirror_error(wood)[1]
    height, width = wood.shape
    occupied = np.where(wood.any(axis=1))[0]
    tip = int(occupied[0])
    # The handle top is the first row in the lower part of the head where the axis runs over purple.
    on_axis = purple[:, int(axis) - 25:int(axis) + 25].mean(axis=1) / 255
    start = tip + int((occupied[-1] - tip) * 0.6)
    handle_top = next(row for row in range(start, height) if on_axis[row:row + 6].mean() > 0.35)
    left = np.array([axis - np.argmax(row > 0) if row.any() else 0.0 for row in wood])
    right = np.array([(width - 1 - np.argmax(row[::-1] > 0)) - axis if row.any() else 0.0 for row in wood])
    along = (handle_top - tip) / HEAD_LENGTH_MM
    across = (left[tip:handle_top] + right[tip:handle_top]).max() / HEAD_WIDTH_MM
    print(f'  turned {best:+.2f} degrees; {along:.3f} px/mm along, {across:.3f} px/mm across '
          f'({100 * abs(along / across - 1):.1f} % apart: under 2 % means face-on)')
    distance = np.arange(0, 190, 0.5)
    rows = tip + distance * along
    return distance, np.interp(rows, np.arange(height), left) / across, np.interp(rows, np.arange(height), right) / across


# ---- Entry point ----


def main() -> None:
    frames = [Path(name) for name in sys.argv[1:]]
    if not frames:
        raise SystemExit('Give one or more frame images to measure.')
    reference = np.loadtxt(PROFILE_FILE, delimiter=',', comments='#', skiprows=4)
    figure, axes = plt.subplots(figsize=(9, 7))
    for number, path in enumerate(frames, start=1):
        print(f'[{number}/{len(frames)}] {path.name}')
        frame = cv2.imread(str(path))
        if frame is None:
            raise FileNotFoundError(f'{path} could not be read as an image')
        distance, left, right = half_widths_mm(frame)
        axes.plot(distance, left, label=f'{path.stem} left')
        axes.plot(distance, right, '--', label=f'{path.stem} right')
    axes.plot(reference[:, 0], reference[:, 1], 'k', linewidth=2, label='head_profile.csv (STIGA)')
    axes.set_xlabel('distance from the tip (mm)')
    axes.set_ylabel('half-width (mm)')
    axes.grid(True)
    axes.legend(fontsize=7)
    figure.savefig(OUTPUT_FILE, dpi=90)
    print('Done. Plot written to', OUTPUT_FILE)


if __name__ == '__main__':
    main()
