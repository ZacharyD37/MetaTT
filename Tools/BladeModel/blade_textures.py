"""Wood textures for the blade, generated to match the colours sampled from the reference video.

The video is too compressed to lift the grain from it (0.26 mm per pixel, blocky), so the grain is
synthetic: straight, fine and low in contrast like the limba veneer in the footage, in its colours.

Used by build_blade.py; nothing here writes files.
"""
import cv2
import numpy as np

# ---- Colours (sRGB, 0-255) ----
# Sampled from frame 145 of the video and brightened to daylight level; the clip is underexposed
# (the face reads 169/155/134 there). Hue and saturation are kept.
LIMBA_FACE = (222, 204, 174)
HANDLE_WOOD = (62, 42, 39)            # dark stained scales
HANDLE_END_GRAIN = (110, 88, 88)      # the sloped facet and the butt show lighter, greyer end grain

# Xiom Aigis AL, sampled from its video (front_006) and brightened the same way.
AIGIS_FACE = (214, 200, 180)          # paler and greyer than the limba above, with stronger streaks
AIGIS_STRIPE_WHITE = (232, 228, 222)  # the handle: a narrow off-white stripe on one edge,
AIGIS_STRIPE_GREY = (124, 112, 116)   # then grey
AIGIS_STRIPE_PURPLE = (128, 88, 196)  # fading into purple, which covers the other half
AIGIS_FACET_PURPLE = (176, 156, 214)  # the cut at the top of the handle is a lighter purple
AIGIS_WHITE_STRIPE_WIDTH = 0.13       # share of the handle's width
AIGIS_GREY_UNTIL = 0.34               # share of the width up to which the grey holds
AIGIS_PURPLE_FROM = 0.56              # share of the width at which the fade reaches full purple

FACE_TEXTURE_SIZE = (1024, 1024)      # (width, height) pixels
HANDLE_TEXTURE_SIZE = (512, 1024)
END_GRAIN_STARTS_AT_U = 0.75          # right part of the handle atlas (see blade_meshes.END_GRAIN_U)


def _streaks(rng: np.random.Generator, size: tuple[int, int], across: int, along: int) -> np.ndarray:
    """Smooth random streaks that run along the image's vertical axis.

    size: (width, height) in pixels. across, along: number of random values across and along; many
    across and few along gives long thin lines. Returns (height, width) values around 0, unit spread.
    """
    coarse = rng.standard_normal((along, across)).astype(np.float32)
    streaks = cv2.resize(coarse, size, interpolation=cv2.INTER_CUBIC)
    return streaks / max(float(streaks.std()), 1e-6)


def _to_image(colour: tuple[int, int, int], shade: np.ndarray, warmth: np.ndarray | None = None) -> np.ndarray:
    """Multiply a base colour by a shade map. shade: (h, w) around 1. Returns (h, w, 3) uint8 sRGB."""
    image = np.asarray(colour, dtype=np.float32)[None, None, :] * shade[..., None]
    if warmth is not None:
        # Darker streaks in real veneer are also slightly redder: shift blue and red apart a little.
        image[..., 0] *= 1 + 0.5 * warmth
        image[..., 2] *= 1 - warmth
    return np.clip(image, 0, 255).astype(np.uint8)


def limba_face_texture(seed: int = 7) -> np.ndarray:
    """Pale limba veneer, grain running top to bottom. Returns (height, width, 3) uint8 sRGB.

    The texture covers 160 mm across and 265 mm along (see blade_meshes._face_uv).
    """
    return _veneer(LIMBA_FACE, seed, streak_strength=1.0)


def aigis_face_texture(seed: int = 23) -> np.ndarray:
    """Face veneer of the Aigis AL: the same kind of straight grain, greyer, with darker streaks."""
    return _veneer(AIGIS_FACE, seed, streak_strength=2.2)


def _veneer(colour: tuple[int, int, int], seed: int, streak_strength: float) -> np.ndarray:
    """Straight-grained veneer in a base colour. streak_strength scales the wider, darker streaks."""
    rng = np.random.default_rng(seed)
    size = FACE_TEXTURE_SIZE
    hairlines = _streaks(rng, size, across=700, along=10)           # about 0.25 mm apart
    fine = _streaks(rng, size, across=220, along=6)                 # about 0.7 mm
    bands = _streaks(rng, size, across=36, along=4)                 # 4-5 mm wide darker streaks
    tone = _streaks(rng, size, across=5, along=3)                   # slow drift across the sheet
    shade = 1 + 0.012 * hairlines + 0.020 * fine + 0.013 * streak_strength * bands + 0.010 * tone
    shade -= 0.05 * _pores(rng, size)
    warmth = 0.008 * bands + 0.005 * tone
    return _to_image(colour, shade, warmth)


def _pores(rng: np.random.Generator, size: tuple[int, int]) -> np.ndarray:
    """Short dark dashes along the grain: the open vessels of the veneer. Returns (h, w) in 0..1."""
    width, height = size
    dots = (rng.random((height, width)) > 0.9965).astype(np.float32)
    dashes = cv2.blur(dots, (1, 31)) * 31                           # stretch each dot 31 px along the grain
    return np.clip(cv2.GaussianBlur(dashes, (3, 1), 0), 0, 1)


def handle_texture(seed: int = 11) -> np.ndarray:
    """Atlas for the handle scales. Returns (height, width, 3) uint8 sRGB.

    Left three quarters: dark long grain running top to bottom. Right quarter: lighter end grain.
    """
    rng = np.random.default_rng(seed)
    size = HANDLE_TEXTURE_SIZE
    width, height = size
    fine = _streaks(rng, size, across=260, along=8)
    bands = _streaks(rng, size, across=40, along=5)
    tone = _streaks(rng, size, across=6, along=3)
    long_grain = _to_image(HANDLE_WOOD, 1 + 0.07 * fine + 0.11 * bands + 0.05 * tone, 0.02 * bands)

    speckle = cv2.GaussianBlur(rng.standard_normal((height, width)).astype(np.float32), (0, 0), 1.2)
    rings = _streaks(rng, size, across=4, along=60)                 # growth rings cross the end grain
    end_grain = _to_image(HANDLE_END_GRAIN, 1 + 0.10 * speckle / speckle.std() + 0.05 * rings)

    atlas = long_grain
    start = int(END_GRAIN_STARTS_AT_U * width)
    atlas[:, start:] = end_grain[:, start:]
    return atlas


def aigis_handle_texture(seed: int = 29) -> np.ndarray:
    """Atlas for the Aigis AL's handle scales. Returns (height, width, 3) uint8 sRGB.

    Left three quarters (the scale's surface, U across the handle's width): an off-white stripe,
    then grey fading into purple. Right quarter: the lighter purple of the cut at the top (lower
    half of the image) and the same stripes again for the butt end (upper half).
    The real handle's badges and lettering are left out.
    """
    rng = np.random.default_rng(seed)
    width, height = HANDLE_TEXTURE_SIZE
    start = int(END_GRAIN_STARTS_AT_U * width)
    grain = 1 + 0.03 * _streaks(rng, HANDLE_TEXTURE_SIZE, across=200, along=8)        # faint: the scales are painted

    atlas = np.empty((height, width, 3), dtype=np.float32)
    atlas[:, :start] = _aigis_stripes(start)[None, :, :]
    atlas[: height // 2, start:] = _aigis_stripes(width - start)[None, :, :]          # butt end (V > 0.5)
    atlas[height // 2:, start:] = AIGIS_FACET_PURPLE                                  # top cut (V < 0.5)
    return np.clip(atlas * grain[..., None], 0, 255).astype(np.uint8)


def _aigis_stripes(columns: int) -> np.ndarray:
    """Colours across the handle's width, (columns, 3) float sRGB: white stripe, grey, fade to purple."""
    across = (np.arange(columns) + 0.5) / columns
    grey, purple = np.array(AIGIS_STRIPE_GREY, dtype=np.float32), np.array(AIGIS_STRIPE_PURPLE, dtype=np.float32)
    fade = np.clip((across - AIGIS_GREY_UNTIL) / (AIGIS_PURPLE_FROM - AIGIS_GREY_UNTIL), 0, 1)
    colours = grey[None, :] * (1 - fade[:, None]) + purple[None, :] * fade[:, None]
    colours[across < AIGIS_WHITE_STRIPE_WIDTH] = AIGIS_STRIPE_WHITE
    return colours
