#!/usr/bin/env python3
"""
Acoustic quality, seamless-loop, loudness-balance, and .import integrity verifier
for Shopkeeper audio & media assets (pure Python stdlib, zero third-party deps).

Checks:
  1. All 24 required SFX WAVs in assets/audio/sfx/:
     - 44.1 kHz, 16-bit mono PCM, healthy duration [0.05, 2.50]s
     - Zero digital clipping (peak <= -1.0 dBFS), |DC| < 0.0005
     - Click-free onset/offset (<= 0.003), LICENSE.txt present
  2. All 4 required BGM/Ambience WAVs in assets/audio/bgm/:
     - 22.05 kHz or 44.1 kHz, 16-bit stereo PCM, healthy loop duration
     - Zero digital clipping (peak <= -1.0 dBFS), |DC| < 0.0005
     - Seamless loop boundary (zero sample jump click, zero 2nd-derivative impulse)
     - Quiet onset/offset on ambience tracks (no transient colliding with loop boundary)
     - Calibrated ITU-R BS.1770 K-weighted LUFS loudness & Day/Night balance
  3. Cross-bus mix balance (BGM vs Ambience vs SFX with BgmPlayer.cs / Sfx.cs gains)
  4. Godot .import metadata completeness across assets/ (and edit/loop_mode=2 on all BGM/Ambience WAVs)
"""

from __future__ import annotations

import math
import re
import struct
import sys
import wave
from pathlib import Path
from typing import Dict, List, Tuple

SFX_SR = 44100
BGM_ALLOWED_SR = {22050, 44100}
REPO_ROOT = Path(__file__).resolve().parent.parent
ASSETS_DIR = REPO_ROOT / "assets"
SFX_DIR = ASSETS_DIR / "audio" / "sfx"
BGM_DIR = ASSETS_DIR / "audio" / "bgm"
BGM_CS = REPO_ROOT / "src" / "Godot" / "BgmPlayer.cs"
SFX_CS = REPO_ROOT / "src" / "Godot" / "Sfx.cs"
PROJECT_GODOT = REPO_ROOT / "project.godot"

IMPORTABLE_EXTS = {".png", ".jpg", ".jpeg", ".webp", ".wav", ".ogg", ".mp3", ".otf", ".ttf", ".svg"}

REQUIRED_SFX = [
    "book_flip",
    "coin",
    "commission_arrive",
    "day_end",
    "dialogue_advance",
    "door_enter",
    "door_leave",
    "ending_bankruptcy",
    "ending_good",
    "item_pick",
    "item_place",
    "item_rotate",
    "memorial_gain",
    "paper",
    "settlement_tally",
    "shutter_close",
    "shutter_open",
    "stamp",
    "trade_buy",
    "trade_decline",
    "trade_sell",
    "ui_arm",
    "ui_click",
    "ui_invalid",
]

REQUIRED_BGM = [
    ("bgm_day", "bgm", 30.0, 120.0),
    ("bgm_night", "bgm", 30.0, 120.0),
    ("ambience_day", "ambience", 15.0, 90.0),
    ("ambience_night", "ambience", 15.0, 90.0),
]


def _biquad(samples: List[float], b0: float, b1: float, b2: float, a1: float, a2: float) -> List[float]:
    out = [0.0] * len(samples)
    x1 = x2 = y1 = y2 = 0.0
    for i, x0 in enumerate(samples):
        y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        out[i] = y0
        x2, x1 = x1, x0
        y2, y1 = y1, y0
    return out


def _k_weight(samples: List[float], sr: int) -> List[float]:
    """ITU-R BS.1770-4 K-weighting filter (bilinear transform for exact sample rate)."""
    db = 3.999843853973347
    f0 = 1681.974450955533
    q1 = 0.7071752369554196
    k1 = math.tan(math.pi * f0 / sr)
    vh = 10.0 ** (db / 20.0)
    vb = vh ** 0.4996667741545416
    a0 = 1.0 + k1 / q1 + k1 * k1
    s1 = _biquad(
        samples,
        (vh + vb * k1 / q1 + k1 * k1) / a0,
        2.0 * (k1 * k1 - vh) / a0,
        (vh - vb * k1 / q1 + k1 * k1) / a0,
        2.0 * (k1 * k1 - 1.0) / a0,
        (1.0 - k1 / q1 + k1 * k1) / a0,
    )

    f0_hp = 38.13547087602444
    q2 = 0.5003270373238773
    k2 = math.tan(math.pi * f0_hp / sr)
    a0_2 = 1.0 + k2 / q2 + k2 * k2
    return _biquad(
        s1,
        1.0 / a0_2,
        -2.0 / a0_2,
        1.0 / a0_2,
        2.0 * (k2 * k2 - 1.0) / a0_2,
        (1.0 - k2 / q2 + k2 * k2) / a0_2,
    )


def compute_lufs(channels: List[List[float]], sr: int) -> Tuple[float, float]:
    """Return (ungated_lufs, gated_lufs) per ITU-R BS.1770-4."""
    filtered = [_k_weight(ch, sr) for ch in channels]
    n = len(filtered[0])
    if n == 0:
        return -100.0, -100.0
    total_ms = sum(sum(x * x for x in ch) / n for ch in filtered)
    ungated = -0.691 + 10.0 * math.log10(max(total_ms, 1e-12))

    win = int(round(0.4 * sr))
    step = int(round(0.1 * sr))
    if n < win:
        return ungated, ungated

    block_l: List[float] = []
    block_z: List[float] = []
    for start in range(0, n - win + 1, step):
        z = sum(sum(ch[i] * ch[i] for i in range(start, start + win)) / win for ch in filtered)
        lvl = -0.691 + 10.0 * math.log10(max(z, 1e-12))
        if lvl > -70.0:
            block_l.append(lvl)
            block_z.append(z)
    if not block_z:
        return ungated, -100.0
    rel = -0.691 + 10.0 * math.log10(sum(block_z) / len(block_z)) - 10.0
    gated_z = [z for z, lvl in zip(block_z, block_l) if lvl > rel]
    if not gated_z:
        return ungated, ungated
    gated = -0.691 + 10.0 * math.log10(sum(gated_z) / len(gated_z))
    return ungated, gated


def read_wav_channels(path: Path) -> Tuple[int, int, int, int, List[List[float]]]:
    with wave.open(str(path), "rb") as wf:
        ch = wf.getnchannels()
        sw = wf.getsampwidth()
        sr = wf.getframerate()
        n = wf.getnframes()
        raw = wf.readframes(n)
    if sw != 2:
        return ch, sw, sr, n, []
    vals = struct.unpack(f"<{n * ch}h", raw) if n > 0 else ()
    channels = [[vals[i * ch + c] / 32768.0 for i in range(n)] for c in range(ch)]
    return ch, sw, sr, n, channels


def parse_sfx_gains() -> Dict[str, float]:
    gains: Dict[str, float] = {}
    if not SFX_CS.is_file():
        return gains
    txt = SFX_CS.read_text(encoding="utf-8")
    for m in re.finditer(r'new\("([a-z0-9_]+)",\s*([-+]?\d+(?:\.\d+)?)f', txt):
        gains[m.group(1)] = float(m.group(2))
    return gains


def parse_bgm_day_gains() -> Tuple[float, float]:
    if not BGM_CS.is_file():
        return -9.5, -13.0
    txt = BGM_CS.read_text(encoding="utf-8")
    m = re.search(r'\[BgmMood\.Day\]\s*=\s*new\("bgm_day",\s*"ambience_day",\s*([-+]?\d+(?:\.\d+)?)f,\s*([-+]?\d+(?:\.\d+)?)f', txt)
    if m:
        return float(m.group(1)), float(m.group(2))
    m_bgm = re.search(r'BgmBaseDb\s*=\s*([-+]?\d+(?:\.\d+)?)f', txt)
    m_amb = re.search(r'AmbienceBaseDb\s*=\s*([-+]?\d+(?:\.\d+)?)f', txt)
    return (float(m_bgm.group(1)) if m_bgm else -9.5, float(m_amb.group(1)) if m_amb else -13.5)


def verify_sfx_file(name: str, gain_db: float) -> Tuple[List[str], float]:
    path = SFX_DIR / f"{name}.wav"
    if not path.is_file():
        return [f"missing {path}"], -100.0

    errors: List[str] = []
    ch, sw, sr, n, channels = read_wav_channels(path)

    if ch != 1:
        errors.append(f"expected mono, got {ch}ch")
    if sw != 2:
        errors.append(f"expected 16-bit PCM, got {sw * 8}-bit")
    if sr != SFX_SR:
        errors.append(f"expected {SFX_SR}Hz, got {sr}Hz")

    dur = n / sr if sr else 0.0
    if dur < 0.05 or dur > 2.5:
        errors.append(f"duration {dur:.3f}s out of [0.05, 2.50]")

    samples = channels[0] if channels else []
    peak = max((abs(x) for x in samples), default=0.0)
    peak_db = 20.0 * math.log10(peak + 1e-12)
    rms = math.sqrt(sum(x * x for x in samples) / len(samples)) if samples else 0.0
    rms_db = 20.0 * math.log10(rms + 1e-12)
    dc = sum(samples) / len(samples) if samples else 0.0
    clipped = sum(1 for x in samples if abs(x) >= 0.995)
    start_amp = max((abs(x) for x in samples[:4]), default=0.0)
    end_amp = max((abs(x) for x in samples[-4:]), default=0.0)
    ungated_lufs, _ = compute_lufs(channels, sr) if channels else (-100.0, -100.0)

    if clipped > 0:
        errors.append(f"clipped samples={clipped}")
    if peak_db > -1.0:
        errors.append(f"peak too hot ({peak_db:.2f} dBFS)")
    if abs(dc) > 0.0005:
        errors.append(f"DC offset too large ({dc:.6f})")
    if start_amp > 0.003:
        errors.append(f"onset click risk (start={start_amp:.4f})")
    if end_amp > 0.003:
        errors.append(f"offset click risk (end={end_amp:.4f})")

    eff_lufs = ungated_lufs + gain_db + 20.0 * math.log10(0.8)
    tag = "OK" if not errors else "FAIL"
    print(
        f"[{tag}] {name:18s} | {dur:.3f}s | {path.stat().st_size:6d}B | "
        f"peak={peak_db:5.1f}dBFS | rms={rms_db:5.1f} | lufs={ungated_lufs:5.1f} (mix={eff_lufs:5.1f}) | "
        f"dc={dc:+.5f} | start={start_amp:.4f} end={end_amp:.4f}"
    )
    return errors, eff_lufs


def verify_bgm_file(name: str, kind: str, min_dur: float, max_dur: float) -> Tuple[List[str], float]:
    path = BGM_DIR / f"{name}.wav"
    if not path.is_file():
        return [f"missing {path}"], -100.0

    errors: List[str] = []
    ch, sw, sr, n, channels = read_wav_channels(path)

    if ch != 2:
        errors.append(f"expected stereo (2ch), got {ch}ch")
    if sw != 2:
        errors.append(f"expected 16-bit PCM, got {sw * 8}-bit")
    if sr not in BGM_ALLOWED_SR:
        errors.append(f"unexpected sample rate {sr}Hz (expected one of {sorted(BGM_ALLOWED_SR)})")

    dur = n / sr if sr else 0.0
    if dur < min_dur or dur > max_dur:
        errors.append(f"duration {dur:.2f}s out of [{min_dur:.0f}, {max_dur:.0f}]s")

    if not channels or n < 16:
        return errors + ["empty audio data"], -100.0

    all_s = [x for c in channels for x in c]
    peak = max((abs(x) for x in all_s), default=0.0)
    peak_db = 20.0 * math.log10(peak + 1e-12)
    rms = math.sqrt(sum(x * x for x in all_s) / len(all_s))
    rms_db = 20.0 * math.log10(rms + 1e-12)
    dc_max = max(abs(sum(c) / len(c)) for c in channels)
    clipped = sum(1 for x in all_s if abs(x) >= 0.995)
    _, gated_lufs = compute_lufs(channels, sr)

    start_amp = max(max(abs(x) for x in c[:4]) for c in channels)
    end_amp = max(max(abs(x) for x in c[-4:]) for c in channels)
    seam_jump = max(abs(c[0] - c[-1]) for c in channels)
    seam_d2 = max(
        max(abs(c[0] - 2.0 * c[-1] + c[-2]), abs(c[1] - 2.0 * c[0] + c[-1]))
        for c in channels
    )

    win = min(int(0.1 * sr), n // 4)
    typ_steps = []
    for c in channels:
        diffs = [abs(c[i + 1] - c[i]) for i in range(win)] + [abs(c[n - 1 - i] - c[n - 2 - i]) for i in range(win)]
        typ_steps.append(math.sqrt(sum(d * d for d in diffs) / max(1, len(diffs))))
    seam_ratio = seam_jump / max(max(typ_steps), 1e-9)

    if clipped > 0:
        errors.append(f"clipped samples={clipped}")
    if peak_db > -1.0:
        errors.append(f"peak too hot ({peak_db:.2f} dBFS)")
    if dc_max > 0.0005:
        errors.append(f"DC offset too large ({dc_max:.6f})")
    if seam_jump > 0.005:
        errors.append(f"loop seam jump too large ({seam_jump:.5f} > 0.005)")
    if seam_ratio > 0.8:
        errors.append(f"loop seam ratio too high ({seam_ratio:.2f}x > 0.80x typical step)")
    if seam_d2 > 0.003:
        errors.append(f"loop seam 2nd-deriv click risk (d2={seam_d2:.5f} > 0.003)")

    if kind == "ambience":
        if start_amp > 0.010:
            errors.append(f"ambience onset transient at frame 0 (start={start_amp:.4f} > 0.010)")
        if end_amp > 0.010:
            errors.append(f"ambience offset transient at tail (end={end_amp:.4f} > 0.010)")
        if not (-28.0 <= gated_lufs <= -20.0):
            errors.append(f"ambience LUFS {gated_lufs:.2f} outside [-28.0, -20.0]")
    else:
        if not (-20.0 <= gated_lufs <= -13.0):
            errors.append(f"BGM LUFS {gated_lufs:.2f} outside [-20.0, -13.0]")

    tag = "OK" if not errors else "FAIL"
    print(
        f"[{tag}] {name:18s} | {dur:5.2f}s | {sr}Hz {ch}ch | "
        f"peak={peak_db:5.1f}dBFS | rms={rms_db:5.1f} | lufs={gated_lufs:6.2f} | dc={dc_max:.6f} | "
        f"seam={seam_jump:.5f}({seam_ratio:.2f}x) d2={seam_d2:.5f} s/e={start_amp:.4f}/{end_amp:.4f}"
    )
    return errors, gated_lufs


def verify_imports() -> List[str]:
    errors: List[str] = []
    asset_files = sorted(
        p for p in ASSETS_DIR.rglob("*")
        if p.is_file() and p.suffix.lower() in IMPORTABLE_EXTS
    )
    missing = [p for p in asset_files if not Path(str(p) + ".import").is_file()]
    for p in missing:
        errors.append(f"missing .import: {p.relative_to(REPO_ROOT)}")

    orphan_imports = sorted(
        imp for imp in ASSETS_DIR.rglob("*.import")
        if imp.is_file() and not Path(str(imp)[:-len(".import")]).is_file()
    )
    for imp in orphan_imports:
        errors.append(f"orphan .import (source missing): {imp.relative_to(REPO_ROOT)}")

    for name, _, _, _ in REQUIRED_BGM:
        imp = BGM_DIR / f"{name}.wav.import"
        if not imp.is_file():
            continue
        txt = imp.read_text(encoding="utf-8", errors="replace")
        m = re.search(r"^edit/loop_mode=(\d+)", txt, re.M)
        mode = int(m.group(1)) if m else -1
        if mode != 2:
            errors.append(
                f"{imp.relative_to(REPO_ROOT)}: edit/loop_mode={mode} (expected 2 = Forward for exported .pck looping)"
            )

    # Verify project.godot config/icon exists and is imported
    icon_status = "missing"
    if not PROJECT_GODOT.is_file():
        errors.append("missing project.godot")
    else:
        proj_txt = PROJECT_GODOT.read_text(encoding="utf-8", errors="replace")
        m_icon = re.search(r'^config/icon="res://([^"]+)"', proj_txt, re.M)
        if not m_icon:
            errors.append("project.godot missing config/icon")
        else:
            icon_rel = m_icon.group(1)
            icon_path = REPO_ROOT / icon_rel
            icon_imp = Path(str(icon_path) + ".import")
            if not icon_path.is_file():
                errors.append(f"project.godot config/icon target missing: {icon_rel}")
            elif not icon_imp.is_file():
                errors.append(f"project.godot config/icon missing .import: {icon_rel}.import")
            else:
                icon_status = icon_rel

    tag = "OK" if not errors else "FAIL"
    print(
        f"[{tag}] .import metadata   | {len(asset_files) - len(missing)}/{len(asset_files)} assets imported | "
        f"orphans={len(orphan_imports)} | BGM Forward loop | icon={icon_status}"
    )
    return errors


def main() -> int:
    all_errors: List[str] = []
    sfx_gains = parse_sfx_gains()
    bgm_day_db, amb_day_db = parse_bgm_day_gains()
    bus_80_db = 20.0 * math.log10(0.8)

    print("=== SFX QA (24 required) ===")
    if not (SFX_DIR / "LICENSE.txt").is_file():
        all_errors.append("missing assets/audio/sfx/LICENSE.txt")

    sfx_mix_lufs: Dict[str, float] = {}
    for name in REQUIRED_SFX:
        errs, eff_lufs = verify_sfx_file(name, sfx_gains.get(name, 0.0))
        sfx_mix_lufs[name] = eff_lufs
        for err in errs:
            all_errors.append(f"sfx/{name}: {err}")

    print("\n=== BGM & AMBIENCE QA (4 required) ===")
    bgm_lufs: Dict[str, float] = {}
    for name, kind, min_d, max_d in REQUIRED_BGM:
        errs, lufs = verify_bgm_file(name, kind, min_d, max_d)
        bgm_lufs[name] = lufs
        for err in errs:
            all_errors.append(f"bgm/{name}: {err}")

    # Cross-track & cross-bus balance assertions
    if "bgm_day" in bgm_lufs and "bgm_night" in bgm_lufs:
        bgm_delta = abs(bgm_lufs["bgm_day"] - bgm_lufs["bgm_night"])
        if bgm_delta > 1.5:
            all_errors.append(f"mix: bgm_day vs bgm_night loudness mismatch ({bgm_delta:.2f} dB > 1.5 dB)")
    if "ambience_day" in bgm_lufs and "ambience_night" in bgm_lufs:
        amb_delta = abs(bgm_lufs["ambience_day"] - bgm_lufs["ambience_night"])
        if amb_delta > 1.5:
            all_errors.append(f"mix: ambience_day vs ambience_night loudness mismatch ({amb_delta:.2f} dB > 1.5 dB)")

    eff_bgm_day = bgm_lufs.get("bgm_day", -100.0) + bgm_day_db + bus_80_db
    eff_amb_day = bgm_lufs.get("ambience_day", -100.0) + amb_day_db + bus_80_db
    bgm_over_amb = eff_bgm_day - eff_amb_day
    hottest_sfx_name, hottest_sfx_lufs = max(sfx_mix_lufs.items(), key=lambda kv: kv[1])
    sfx_over_bgm = hottest_sfx_lufs - eff_bgm_day
    print(
        f"\n[MIX] Day @80% bus: BGM={eff_bgm_day:.1f} LUFS | Amb={eff_amb_day:.1f} LUFS "
        f"(BGM-Amb={bgm_over_amb:+.1f} dB) | Hottest SFX={hottest_sfx_name}({hottest_sfx_lufs:.1f} LUFS, "
        f"SFX-BGM={sfx_over_bgm:+.1f} dB)"
    )
    if not (6.0 <= bgm_over_amb <= 16.0):
        all_errors.append(f"mix: BGM-to-Ambience gap {bgm_over_amb:.1f} dB outside [6.0, 16.0] dB")
    if sfx_over_bgm > 10.0:
        all_errors.append(f"mix: hottest SFX ({hottest_sfx_name}) exceeds BGM by {sfx_over_bgm:.1f} dB (> 10.0 dB)")

    print("\n=== IMPORT METADATA QA ===")
    for err in verify_imports():
        all_errors.append(err)

    if all_errors:
        print("\n[FAIL] Audio/Import QA failures:", file=sys.stderr)
        for err in all_errors:
            print(f"  - {err}", file=sys.stderr)
        return 1

    sfx_kb = sum((SFX_DIR / f"{n}.wav").stat().st_size for n in REQUIRED_SFX) / 1024.0
    bgm_mb = sum((BGM_DIR / f"{n}.wav").stat().st_size for n, _, _, _ in REQUIRED_BGM) / (1024.0 * 1024.0)
    print(
        f"\n[PASS] {len(REQUIRED_SFX)}/24 SFX ({sfx_kb:.1f} KB) + "
        f"{len(REQUIRED_BGM)}/4 BGM/Ambience ({bgm_mb:.2f} MB WAV) + .import metadata verified."
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
