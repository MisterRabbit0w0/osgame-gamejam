#!/usr/bin/env python3
"""
Reusable Gemini image asset generator for 守望小铺 (Watchful Shopkeeper).

Reads GEMINI_API_KEY from .env (or environment) at runtime. Never prints or logs the key.
Generates cohesive 1990s warm-toned anime backgrounds, character portraits, and flat-shaded item icons.

Usage:
  python tools/generate_assets.py --probe
  python tools/generate_assets.py --all --skip-existing
  python tools/generate_assets.py --category items --skip-existing
  python tools/generate_assets.py --only shop_bg oldman enamel_mug
"""

from __future__ import annotations

import argparse
import base64
import concurrent.futures
import io
import json
import os
import sys
import time
import urllib.error
import urllib.request
from collections import deque
from dataclasses import dataclass
from pathlib import Path
from typing import Dict, List, Optional, Tuple

try:
    from PIL import Image
except ImportError:
    Image = None  # type: ignore

REPO_ROOT = Path(__file__).resolve().parent.parent

DEFAULT_MODELS = [
    "gemini-2.5-flash-image",
    "gemini-3.1-flash-image-preview",
    "gemini-3.1-flash-image",
    "gemini-3.1-flash-lite-image",
]

BG_STYLE = (
    "Warm nostalgic 1990s Chinese small-town slice-of-life 2D anime background illustration, "
    "soft golden-amber and honey-wood color palette, cozy hand-painted anime scenery with clean lighting, "
    "warm nostalgic mood, rich atmosphere, NO people, NO characters, NO text, NO Chinese letters, "
    "NO signage text, NO watermarks, NO UI elements."
)

CHAR_STYLE = (
    "Warm 1990s Chinese rural town slice-of-life 2D anime character portrait (bust-up), "
    "clean fine dark-brown ink lineart, soft warm cel-shading, expressive kind anime eyes, "
    "facing slightly toward viewer, soft warm golden-cream painterly wooden shop interior blur behind character, "
    "cohesive warm earthy color palette (amber, cream, terracotta, muted indigo, sage), "
    "NO text, NO letters, NO border, NO frame, NO watermark."
)

ITEM_STYLE = (
    "Flat-shaded 2D anime game item icon, clean dark-brown outline, crisp flat color fills with minimal "
    "two-tone cel shading, single centered nostalgic 1990s Chinese everyday object with generous padding "
    "on a completely flat solid uniform warm cream background (#FBF2E1), clean icon silhouette, "
    "warm retro palette, NO text, NO Chinese characters, NO letters, NO numbers, NO border, NO floor shadow."
)

COUNTER_PROP_STYLE = (
    "Flat-shaded 2D anime game UI prop cluster seen from a gentle high three-quarter tabletop angle, "
    "clean dark-brown ink outline, crisp flat warm color fills with minimal two-tone cel shading, "
    "a cozy grouped arrangement of nostalgic 1990s Chinese rural general-store counter supplies "
    "centered with comfortable padding on a completely flat solid uniform warm cream background (#FBF2E1), "
    "cohesive warm wood, kraft brown, cream, muted red, and bamboo palette, "
    "NO wooden table slab underneath, NO cast floor shadow, NO border, NO frame, NO text, NO Chinese characters, NO letters, NO numbers."
)


@dataclass(frozen=True)
class AssetSpec:
    category: str  # backgrounds | characters | items
    name: str
    rel_path: str
    aspect_ratio: str
    target_size: Tuple[int, int]
    prompt: str


def build_asset_specs() -> List[AssetSpec]:
    specs: List[AssetSpec] = []

    # Backgrounds (2)
    backgrounds = [
        (
            "shop_bg",
            "First-person POV standing behind the shopkeeper's wooden counter looking outward toward the front entrance of a cozy 1990s Chinese rural town general store. "
            "At the very bottom foreground edge (bottom 15% of the frame), only the smooth worn honey-wood tabletop surface of the counter right beneath the camera is visible, clean and unobstructed in the middle, with a small vintage wooden abacus tucked at the far bottom-left corner. "
            "Looking forward across the counter into the customer area: aged wooden plank floor bathed in warm afternoon sunlight, leading to wide-open folding wooden storefront doors in the center background opening out onto a quiet 1990s stone-paved Chinese small-town lane with potted green plants by the threshold and sunlit whitewashed tile-roof houses across the quiet empty street. "
            "Flanking the far left and far right walls (keeping the center clear): rustic dark wooden side shelves stocked with retro glass candy jars, red thermoses, white enamel mugs, and woven baskets, with a wooden lattice window on the left wall casting warm golden afternoon sunbeams across the shop floor. "
            "Overhead: warm timber ceiling beams and a hanging tungsten pendant lamp with a vintage enamel shade.",
        ),
        (
            "title_bg",
            "Exterior-to-interior twilight view of a cozy 1990s Chinese rural town corner general store on a quiet stone lane, "
            "open folding wooden shopfront doors glowing with warm inviting yellow tungsten light spilling onto the street, "
            "glimpse of wooden counter and stocked shelves inside, potted green plants and an old vintage black bicycle parked beside the wall, "
            "warm amber-pink sunset fading into soft dusk sky.",
        ),
    ]
    for name, desc in backgrounds:
        specs.append(
            AssetSpec(
                category="backgrounds",
                name=name,
                rel_path=f"assets/sprites/backgrounds/{name}.png",
                aspect_ratio="16:9",
                target_size=(1280, 720),
                prompt=f"{desc} {BG_STYLE}",
            )
        )

    # Story character portraits (8) matching data/customers.json story portraitKeys
    # (replaced in-repo with simple silhouette placeholders pending hand-drawn art);
    # ordinary customer portraits (npc_*) are hand-drawn assets.
    characters = [
        (
            "oldman",
            "Kind elderly 1990s Chinese rural grandfather in his 70s, gentle crinkled smiling eyes, soft white hair, "
            "wearing a traditional dark brown buttoned cotton jacket over a warm cream shirt, calm affectionate demeanor.",
        ),
        (
            "oldman_son",
            "Earnest middle-aged 1990s Chinese rural man in his late 40s, sincere weathered face with a quiet respectful bittersweet smile, "
            "short dark hair with slight silver at the temples, wearing a tidy grey-blue collared shirt and simple dark cotton jacket.",
        ),
        (
            "neighbor_li",
            "Tired yet kind-hearted 1990s Chinese factory worker in his early 40s, slightly weary eyes and faint stubble, "
            "slightly tousled short black hair, wearing a faded navy-blue cotton work jacket over a white undershirt, wistful honest expression.",
        ),
        (
            "t3",
            "Bright curious 1990s Chinese elementary schoolgirl around 9 years old, warm expressive dark eyes, "
            "neat dark hair, wearing a tidy retro patterned cotton sweater and simple school satchel strap, cheerful earnest expression.",
        ),
        (
            "t4",
            "Cheerful observant young 1990s Chinese town painter woman in her early 20s, warm expressive eyes, "
            "relaxed creative small-town artist attire in warm cream and sage-olive tones, carrying a small wooden sketchbook or carved wooden charm.",
        ),
        (
            "reader_chen",
            "Friendly older 1990s Chinese townsman in his late 50s, warm curious smile with thin round spectacles, "
            "neatly combed salt-and-pepper hair, wearing a sage-brown knit cardigan over a collared shirt, holding a folded newspaper.",
        ),
        (
            "town_aunt",
            "Warm cheerful 1990s Chinese neighborhood auntie in her late 40s, friendly rosy smile, dark hair tied in a neat low bun, "
            "wearing a cozy muted terracotta patterned cotton blouse and simple beige apron, carrying a woven bamboo basket.",
        ),
        (
            "town_uncle",
            "Hearty dependable 1990s Chinese transport truck driver in his mid 40s, tanned jovial face with broad warm smile, "
            "short cropped black hair, wearing a sturdy khaki canvas work jacket over a striped cotton shirt.",
        ),
    ]
    for name, desc in characters:
        specs.append(
            AssetSpec(
                category="characters",
                name=name,
                rel_path=f"assets/sprites/characters/{name}.png",
                aspect_ratio="3:4",
                target_size=(600, 800),
                prompt=f"{desc} {CHAR_STYLE}",
            )
        )

    # Items (19) matching data/items.json id
    items = [
        (
            "enamel_mug",
            "A vintage 1990s Chinese white enamel tea mug with dark navy rim trim and a simple red vintage floral emblem on the front (no letters or words).",
        ),
        (
            "thermos",
            "A classic 1990s Chinese red tin-cased vacuum thermos flask with a wooden cork stopper, curved handle, and golden vintage peony motif.",
        ),
        (
            "flashlight",
            "A retro 1990s Chinese silver-chrome cylindrical metal flashlight with ribbed barrel grip, flared glass lens head, and a small red thumb switch.",
        ),
        (
            "milk_candy",
            "A nostalgic 1990s round painted tin box of Chinese milk candies, lid slightly open showing white-and-blue twisted paper-wrapped milk candies inside.",
        ),
        (
            "malted_milk",
            "A vintage 1990s Chinese cylindrical cream-and-terracotta metal tin of malted milk powder with a warm gold lid and decorative retro stripes (no text).",
        ),
        (
            "kerosene_lamp",
            "A traditional 1990s glass-chimney kerosene lamp with a warm brass oil base, small adjuster wheel, and a tiny cozy yellow flame inside the clear glass chimney.",
        ),
        (
            "comic_book",
            "A vintage 1990s pocket-sized Chinese illustrated picture storybook with slightly worn warm yellow and red adventure artwork on the cover (no text).",
        ),
        (
            "tin_frog",
            "A retro 1990s Chinese wind-up green painted tin toy frog with bright yellow spots, cute red eyes, and a brass winding key on its side.",
        ),
        (
            "stamp_album",
            "A vintage 1990s burgundy cloth-bound stamp collector album slightly opened showing neat rows of colorful postage stamps inside.",
        ),
        (
            "broken_radio",
            "An old worn 1990s brown-and-cream portable transistor radio with a slightly bent silver telescopic antenna, dusty speaker grille, and one tilted tuning knob.",
        ),
        (
            "radio_parts",
            "A neat small bundle of 1990s electronic repair parts: a coil of shiny copper wire, a few colorful small capacitors and resistors resting beside a small kraft paper pouch.",
        ),
        (
            "working_radio",
            "A gleaming restored 1990s classic red-and-cream vintage transistor radio with polished brass speaker trim, warm glowing amber tuning dial, and straight antenna.",
        ),
        (
            "cloth_bundle",
            "A neatly rolled bolt of warm beige natural coarse cotton cloth tied with a spool of brown hemp twine.",
        ),
        (
            "cloth_shoes",
            "A pair of handmade traditional Chinese black cotton cloth shoes with thick crisp white multi-layer stitched soles.",
        ),
        (
            "memorial_pocket_watch",
            "A cherished antique warm brass pocket watch with its hinged lid open showing a cream clock face with delicate hands and a fine brass chain.",
        ),
        (
            "memorial_teacup",
            "A delicate traditional Chinese blue-and-white porcelain small teacup with gentle cobalt blue floral brushstroke ornament and warm porcelain glaze.",
        ),
        (
            "wooden_toy",
            "A charming nostalgic 1990s Chinese hand-carved wooden toy (a small painted warm-oak wooden bird/horse figurine with smooth rounded edges and simple red-and-blue folk accents).",
        ),
        (
            "rubiks_cube",
            "A classic nostalgic 1990s colorful 3x3 plastic Rubik's cube puzzle toy shown at a neat isometric three-quarter angle, bright flat retro red, blue, yellow, green, orange, and white square tiles separated by clean dark plastic grooves (no text, no logo, no letters).",
        ),
        (
            "encyclopedia",
            "A thick nostalgic 1990s hardcover illustrated encyclopedia volume closed and angled slightly to show its sturdy navy-and-burgundy cloth spine with gold decorative bands, thick cream page block, and a purely pictorial vintage globe and stars emblem on the front cover (strictly NO text, NO title banner, NO Chinese characters, NO letters, NO numbers).",
        ),
    ]
    for name, desc in items:
        specs.append(
            AssetSpec(
                category="items",
                name=name,
                rel_path=f"assets/sprites/items/{name}.png",
                aspect_ratio="1:1",
                target_size=(256, 256),
                prompt=f"{desc} {ITEM_STYLE}",
            )
        )

    counter_props = [
        (
            "counter_props_left",
            "A cozy tight tabletop cluster for the left side of a 1990s Chinese small-town general store counter: "
            "a vintage dark-wood bead abacus placed at a slight angle, two neatly stacked old cloth-bound ledger notebooks "
            "with a red ribbon bookmark, two small kraft paper wrapped parcels tied neatly with brown hemp twine, "
            "and a small round woven bamboo tray holding a few brass coins.",
        ),
        (
            "counter_props_right",
            "A cozy tight tabletop cluster for the right side of a 1990s Chinese small-town general store counter: "
            "a tidy roll of brown kraft wrapping paper sheets, a wooden spool of hemp twine resting beside small retro metal shears, "
            "a traditional carved wooden shop stamp next to a small round red lacquer inkpad box, "
            "and a small clear glass jar holding colorful twisted paper-wrapped candies.",
        ),
    ]
    for name, desc in counter_props:
        specs.append(
            AssetSpec(
                category="counter",
                name=name,
                rel_path=f"assets/sprites/counter/{name}.png",
                aspect_ratio="4:3",
                target_size=(320, 240),
                prompt=f"{desc} {COUNTER_PROP_STYLE}",
            )
        )

    return specs


def load_api_key() -> str:
    env_key = os.environ.get("GEMINI_API_KEY", "").strip()
    if env_key:
        return env_key

    env_path = REPO_ROOT / ".env"
    if env_path.exists():
        for raw_line in env_path.read_text(encoding="utf-8").splitlines():
            line = raw_line.strip()
            if not line or line.startswith("#"):
                continue
            if line.startswith("GEMINI_API_KEY="):
                return line.split("=", 1)[1].strip().strip('"').strip("'")
    return ""


def call_gemini_image(
    api_key: str,
    model: str,
    prompt: str,
    aspect_ratio: str,
    timeout: int = 90,
) -> Tuple[bytes, str]:
    url = f"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent"
    payload = {
        "contents": [{"parts": [{"text": prompt}]}],
        "generationConfig": {
            "responseModalities": ["IMAGE"],
            "imageConfig": {
                "aspectRatio": aspect_ratio,
            },
        },
    }
    body = json.dumps(payload).encode("utf-8")
    req = urllib.request.Request(
        url,
        data=body,
        headers={
            "Content-Type": "application/json",
            "x-goog-api-key": api_key,
        },
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        raw = json.loads(resp.read().decode("utf-8"))

    for cand in raw.get("candidates", []):
        content = cand.get("content", {})
        for part in content.get("parts", []):
            inline = part.get("inlineData") or part.get("inline_data")
            if inline and inline.get("data"):
                mime = inline.get("mimeType") or inline.get("mime_type") or "image/png"
                return base64.b64decode(inline["data"]), mime

    raise RuntimeError(f"No image data returned by {model}: {json.dumps(raw)[:300]}")


def remove_solid_background_rgba(img: "Image.Image", tol_flood: float = 40.0, tol_edge: float = 105.0) -> "Image.Image":
    """Flood-fill remove exterior uniform cream background and unmix anti-aliased outline edges."""
    rgba = img.convert("RGBA")
    w, h = rgba.size
    px = rgba.load()

    # If corners are already transparent, preserve existing alpha
    if px[0, 0][3] == 0 and px[w - 1, 0][3] == 0 and px[0, h - 1][3] == 0 and px[w - 1, h - 1][3] == 0:
        return rgba

    patch = min(8, w // 8, h // 8)
    samples_r, samples_g, samples_b = [], [], []
    for cx0, cy0 in ((0, 0), (w - patch, 0), (0, h - patch), (w - patch, h - patch)):
        for y in range(cy0, cy0 + patch):
            for x in range(cx0, cx0 + patch):
                r, g, b, _ = px[x, y]
                samples_r.append(r)
                samples_g.append(g)
                samples_b.append(b)
    samples_r.sort()
    samples_g.sort()
    samples_b.sort()
    mid = len(samples_r) // 2
    bg_r, bg_g, bg_b = float(samples_r[mid]), float(samples_g[mid]), float(samples_b[mid])

    def color_dist(x: int, y: int) -> float:
        r, g, b, _ = px[x, y]
        dr, dg, db = r - bg_r, g - bg_g, b - bg_b
        return (dr * dr + dg * dg + db * db) ** 0.5

    def is_bg_like(x: int, y: int) -> bool:
        if color_dist(x, y) <= tol_flood:
            return True
        r, g, b, _ = px[x, y]
        # Catch JPEG/diffusion bright ringing overshoot outside dark outlines
        return (r + g + b) >= (bg_r + bg_g + bg_b - 42.0) and (max(r, g, b) - min(r, g, b)) <= 45

    exterior = bytearray(w * h)
    q: deque[Tuple[int, int]] = deque()

    def try_seed(x: int, y: int) -> None:
        idx = y * w + x
        if not exterior[idx] and is_bg_like(x, y):
            exterior[idx] = 1
            q.append((x, y))

    for x in range(w):
        try_seed(x, 0)
        try_seed(x, h - 1)
    for y in range(h):
        try_seed(0, y)
        try_seed(w - 1, y)

    while q:
        cx, cy = q.popleft()
        for nx, ny in ((cx - 1, cy), (cx + 1, cy), (cx, cy - 1), (cx, cy + 1)):
            if 0 <= nx < w and 0 <= ny < h:
                nidx = ny * w + nx
                if not exterior[nidx] and is_bg_like(nx, ny):
                    exterior[nidx] = 1
                    q.append((nx, ny))

    # Decontaminate 2px boundary band adjacent to exterior flood region
    edge_candidates: List[Tuple[int, int]] = []
    for y in range(h):
        row_off = y * w
        for x in range(w):
            if exterior[row_off + x]:
                continue
            near_ext = False
            for dy in range(-2, 3):
                ny = y + dy
                if 0 <= ny < h:
                    nrow = ny * w
                    for dx in range(-2, 3):
                        nx = x + dx
                        if 0 <= nx < w and exterior[nrow + nx]:
                            near_ext = True
                            break
                if near_ext:
                    break
            if near_ext:
                edge_candidates.append((x, y))

    for y in range(h):
        row_off = y * w
        for x in range(w):
            if exterior[row_off + x]:
                px[x, y] = (0, 0, 0, 0)

    span = max(1.0, tol_edge - tol_flood)
    for x, y in edge_candidates:
        d = color_dist(x, y)
        if d < tol_edge:
            alpha_f = max(0.0, min(1.0, (d - tol_flood) / span))
            a_byte = int(round(alpha_f * 255.0))
            if a_byte <= 3:
                px[x, y] = (0, 0, 0, 0)
            else:
                r, g, b, _ = px[x, y]
                inv = 1.0 - alpha_f
                denom = max(alpha_f, 0.08)
                ur = int(round(max(0.0, min(float(r), (r - inv * bg_r) / denom))))
                ug = int(round(max(0.0, min(float(g), (g - inv * bg_g) / denom))))
                ub = int(round(max(0.0, min(float(b), (b - inv * bg_b) / denom))))
                px[x, y] = (ur, ug, ub, a_byte)

    return rgba


def defringe_dark_outline_rgba(img: "Image.Image") -> "Image.Image":
    """Remove any residual light cream fringe pixels along the 1px outer silhouette border."""
    rgba = img.convert("RGBA")
    w, h = rgba.size
    px = rgba.load()
    updates: List[Tuple[int, int, Tuple[int, int, int, int]]] = []
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a == 0:
                continue
            touches_zero = False
            dark_neighbors: List[Tuple[int, int, int]] = []
            for dy in (-1, 0, 1):
                ny = y + dy
                if 0 <= ny < h:
                    for dx in (-1, 0, 1):
                        if dx == 0 and dy == 0:
                            continue
                        nx = x + dx
                        if 0 <= nx < w:
                            nr, ng, nb, na = px[nx, ny]
                            if na == 0:
                                touches_zero = True
                            elif na >= 180 and (nr + ng + nb) < 360:
                                dark_neighbors.append((nr, ng, nb))
            if touches_zero and (r + g + b) > 360:
                if not dark_neighbors:
                    updates.append((x, y, (0, 0, 0, 0)))
                else:
                    mr = sum(c[0] for c in dark_neighbors) // len(dark_neighbors)
                    mg = sum(c[1] for c in dark_neighbors) // len(dark_neighbors)
                    mb = sum(c[2] for c in dark_neighbors) // len(dark_neighbors)
                    # Estimate true outline coverage against cream (~251,242,225)
                    bg_sum = 718.0
                    fg_sum = float(mr + mg + mb)
                    cur_sum = float(r + g + b)
                    cov = max(0.0, min(1.0, (bg_sum - cur_sum) / max(1.0, bg_sum - fg_sum)))
                    new_a = int(round((a / 255.0) * cov * 255.0))
                    if new_a <= 8:
                        updates.append((x, y, (0, 0, 0, 0)))
                    else:
                        updates.append((x, y, (mr, mg, mb, new_a)))
    for x, y, val in updates:
        px[x, y] = val
    return rgba


def resize_rgba_premultiplied(img: "Image.Image", target_size: Tuple[int, int]) -> "Image.Image":
    """Downsample RGBA image using premultiplied alpha to avoid color fringes."""
    rgba = img.convert("RGBA")
    if rgba.size == target_size:
        return rgba
    r, g, b, a = rgba.split()
    a_lut_cache = [i / 255.0 for i in range(256)]
    r_bytes, g_bytes, b_bytes, a_bytes = r.tobytes(), g.tobytes(), b.tobytes(), a.tobytes()
    pr = bytes(int(round(rv * a_lut_cache[av])) for rv, av in zip(r_bytes, a_bytes))
    pg = bytes(int(round(gv * a_lut_cache[av])) for gv, av in zip(g_bytes, a_bytes))
    pb = bytes(int(round(bv * a_lut_cache[av])) for bv, av in zip(b_bytes, a_bytes))

    premult = Image.merge(
        "RGBA",
        (
            Image.frombytes("L", rgba.size, pr),
            Image.frombytes("L", rgba.size, pg),
            Image.frombytes("L", rgba.size, pb),
            a,
        ),
    ).resize(target_size, Image.Resampling.LANCZOS)

    sr, sg, sb, sa = premult.split()
    sr_b, sg_b, sb_b, sa_b = sr.tobytes(), sg.tobytes(), sb.tobytes(), sa.tobytes()
    out_r = bytearray(len(sa_b))
    out_g = bytearray(len(sa_b))
    out_b = bytearray(len(sa_b))
    out_a = bytearray(len(sa_b))
    for i, av in enumerate(sa_b):
        if av <= 3:
            continue
        scale = 255.0 / av
        out_r[i] = min(255, int(round(sr_b[i] * scale)))
        out_g[i] = min(255, int(round(sg_b[i] * scale)))
        out_b[i] = min(255, int(round(sb_b[i] * scale)))
        out_a[i] = av

    return Image.merge(
        "RGBA",
        (
            Image.frombytes("L", target_size, bytes(out_r)),
            Image.frombytes("L", target_size, bytes(out_g)),
            Image.frombytes("L", target_size, bytes(out_b)),
            Image.frombytes("L", target_size, bytes(out_a)),
        ),
    )


def save_as_png(
    image_bytes: bytes,
    dest: Path,
    target_size: Tuple[int, int],
    transparent_bg: bool = False,
) -> Tuple[int, int]:
    dest.parent.mkdir(parents=True, exist_ok=True)
    if Image is not None:
        with Image.open(io.BytesIO(image_bytes)) as img:
            if transparent_bg:
                cutout = remove_solid_background_rgba(img)
                out = defringe_dark_outline_rgba(resize_rgba_premultiplied(cutout, target_size))
                out.save(dest, format="PNG", optimize=True)
                return out.size
            if img.mode not in ("RGB", "RGBA"):
                img = img.convert("RGB")
            if img.size != target_size:
                img = img.resize(target_size, Image.Resampling.LANCZOS)
            img.save(dest, format="PNG", optimize=True)
            return img.size
    else:
        if not image_bytes.startswith(b"\x89PNG\r\n\x1a\n"):
            raise RuntimeError("Pillow not installed and API did not return raw PNG bytes.")
        dest.write_bytes(image_bytes)
        return target_size


def probe_models(api_key: str, candidates: List[str]) -> Optional[str]:
    print("[probe] Checking available image generation models...")
    test_prompt = "A simple flat-shaded 2D icon of a warm red ceramic teacup on a plain cream background, no text."
    for model in candidates:
        t0 = time.time()
        try:
            img_bytes, mime = call_gemini_image(api_key, model, test_prompt, "1:1", timeout=45)
            dt = time.time() - t0
            print(f"[probe] OK   {model} ({mime}, {len(img_bytes)} bytes, {dt:.1f}s)")
            return model
        except urllib.error.HTTPError as e:
            err_body = e.read().decode("utf-8", errors="replace")
            print(f"[probe] FAIL {model}: HTTP {e.code} - {err_body[:220]}")
        except Exception as e:
            print(f"[probe] FAIL {model}: {type(e).__name__} - {str(e)[:220]}")
    return None


def generate_one(
    api_key: str,
    model: str,
    spec: AssetSpec,
    max_retries: int = 4,
    fallback_models: Optional[List[str]] = None,
) -> Tuple[AssetSpec, bool, str]:
    dest = REPO_ROOT / spec.rel_path
    models_to_try = [model] + [m for m in (fallback_models or []) if m != model]

    last_err = "unknown error"
    for active_model in models_to_try:
        for attempt in range(1, max_retries + 1):
            try:
                t0 = time.time()
                img_bytes, mime = call_gemini_image(
                    api_key,
                    active_model,
                    spec.prompt,
                    spec.aspect_ratio,
                )
                w, h = save_as_png(
                    img_bytes,
                    dest,
                    spec.target_size,
                    transparent_bg=(spec.category in ("items", "counter")),
                )
                # Verify PNG magic bytes
                header = dest.read_bytes()[:8]
                if header != b"\x89PNG\r\n\x1a\n":
                    raise RuntimeError("Saved file does not have a valid PNG header.")
                dt = time.time() - t0
                return spec, True, f"{active_model} -> {w}x{h} ({dest.stat().st_size}B, {dt:.1f}s)"
            except urllib.error.HTTPError as e:
                err_text = e.read().decode("utf-8", errors="replace")[:260]
                last_err = f"{active_model} HTTP {e.code}: {err_text}"
                if e.code in (429, 500, 502, 503, 504):
                    backoff = min(30.0, 2.5 * (2 ** (attempt - 1)))
                    print(f"[retry] {spec.name} ({active_model}) HTTP {e.code}, waiting {backoff:.1f}s (attempt {attempt}/{max_retries})")
                    time.sleep(backoff)
                    continue
                break
            except Exception as e:
                last_err = f"{active_model} {type(e).__name__}: {str(e)[:200]}"
                if attempt < max_retries:
                    backoff = min(20.0, 2.0 * attempt)
                    print(f"[retry] {spec.name} ({active_model}) {type(e).__name__}, waiting {backoff:.1f}s")
                    time.sleep(backoff)
                    continue
                break

    return spec, False, last_err


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate 守望小铺 PNG assets via Gemini API.")
    parser.add_argument("--probe", action="store_true", help="Probe working image model and exit.")
    parser.add_argument("--all", action="store_true", help=f"Generate all {len(build_asset_specs())} assets.")
    parser.add_argument("--category", choices=["backgrounds", "characters", "items", "counter"], help="Generate one category.")
    parser.add_argument("--only", nargs="+", help="Generate specific asset names.")
    parser.add_argument("--skip-existing", action="store_true", help="Skip valid existing PNG files.")
    parser.add_argument("--model", type=str, default="", help="Explicit Gemini image model name.")
    parser.add_argument("--workers", type=int, default=3, help="Concurrent generation workers (default: 3).")
    args = parser.parse_args()

    api_key = load_api_key()
    if not api_key:
        print("ERROR: GEMINI_API_KEY not found in environment or .env", file=sys.stderr)
        return 2

    if args.probe:
        chosen = probe_models(api_key, [args.model] if args.model else DEFAULT_MODELS)
        if not chosen:
            print("ERROR: No working Gemini image model found.", file=sys.stderr)
            return 1
        print(f"[probe] Recommended model: {chosen}")
        return 0

    all_specs = build_asset_specs()
    selected: List[AssetSpec] = []
    if args.only:
        wanted = set(args.only)
        selected = [s for s in all_specs if s.name in wanted]
        missing = wanted - {s.name for s in selected}
        if missing:
            print(f"ERROR: Unknown asset names: {sorted(missing)}", file=sys.stderr)
            return 2
    elif args.category:
        selected = [s for s in all_specs if s.category == args.category]
    elif args.all:
        selected = all_specs
    else:
        parser.print_help()
        return 0

    if args.skip_existing:
        filtered = []
        for s in selected:
            p = REPO_ROOT / s.rel_path
            if p.exists() and p.stat().st_size > 1000 and p.read_bytes()[:8] == b"\x89PNG\r\n\x1a\n":
                print(f"[skip] {s.rel_path} already exists and is a valid PNG")
            else:
                filtered.append(s)
        selected = filtered

    if not selected:
        print("All requested assets already exist.")
        return 0

    model = args.model or probe_models(api_key, DEFAULT_MODELS) or DEFAULT_MODELS[0]
    fallbacks = [m for m in DEFAULT_MODELS if m != model]
    print(f"[start] Generating {len(selected)} asset(s) using {model} (workers={args.workers})...")

    ok_count = 0
    failures: List[Tuple[str, str]] = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, args.workers)) as pool:
        futures = [
            pool.submit(generate_one, api_key, model, spec, 4, fallbacks)
            for spec in selected
        ]
        for fut in concurrent.futures.as_completed(futures):
            spec, ok, info = fut.result()
            if ok:
                ok_count += 1
                print(f"[ok]   {spec.rel_path}: {info}")
            else:
                failures.append((spec.rel_path, info))
                print(f"[fail] {spec.rel_path}: {info}", file=sys.stderr)

    print(f"[summary] Generated {ok_count}/{len(selected)} assets; {len(failures)} failed.")
    if failures:
        for path, err in failures:
            print(f"  FAILED {path}: {err}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
