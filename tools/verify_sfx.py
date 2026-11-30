#!/usr/bin/env python3
"""
Acoustic quality & integrity verifier for assets/audio/sfx/*.wav.

Checks all 24 required SFX WAV assets (pure stdlib, zero third-party deps):
  - 44.1 kHz, 16-bit mono PCM
  - Non-empty healthy duration
  - No digital clipping (peak <= -1.0 dBFS)
  - Negligible DC offset (|DC| < 0.0005)
  - Click-free zero-crossing onset & offset
  - LICENSE.txt provenance file present
"""

from __future__ import annotations

import math
import struct
import sys
import wave
from pathlib import Path
from typing import List

SR = 44100
REPO_ROOT = Path(__file__).resolve().parent.parent
SFX_DIR = REPO_ROOT / "assets" / "audio" / "sfx"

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


def verify_file(name: str) -> List[str]:
    path = SFX_DIR / f"{name}.wav"
    if not path.is_file():
        return [f"missing {path}"]

    errors: List[str] = []
    with wave.open(str(path), "rb") as wf:
        ch = wf.getnchannels()
        sw = wf.getsampwidth()
        sr = wf.getframerate()
        n = wf.getnframes()
        raw = wf.readframes(n)

    if ch != 1:
        errors.append(f"expected mono, got {ch}ch")
    if sw != 2:
        errors.append(f"expected 16-bit PCM, got {sw * 8}-bit")
    if sr != SR:
        errors.append(f"expected {SR}Hz, got {sr}Hz")

    dur = n / sr if sr else 0.0
    if dur < 0.05 or dur > 2.5:
        errors.append(f"duration {dur:.3f}s out of [0.05, 2.50]")

    samples = [s / 32768.0 for s in struct.unpack(f"<{n}h", raw)] if n > 0 else []
    peak = max((abs(x) for x in samples), default=0.0)
    peak_db = 20.0 * math.log10(peak + 1e-12)
    rms = math.sqrt(sum(x * x for x in samples) / len(samples)) if samples else 0.0
    rms_db = 20.0 * math.log10(rms + 1e-12)
    dc = sum(samples) / len(samples) if samples else 0.0
    clipped = sum(1 for x in samples if abs(x) >= 0.995)
    start_amp = max((abs(x) for x in samples[:4]), default=0.0)
    end_amp = max((abs(x) for x in samples[-4:]), default=0.0)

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

    tag = "OK" if not errors else "FAIL"
    print(
        f"[{tag}] {name:18s} | {dur:.3f}s | {path.stat().st_size:6d}B | "
        f"peak={peak_db:5.1f}dBFS | rms={rms_db:5.1f}dBFS | dc={dc:+.5f} | "
        f"start={start_amp:.4f} end={end_amp:.4f}"
    )
    return errors


def main() -> int:
    all_errors: List[str] = []
    if not (SFX_DIR / "LICENSE.txt").is_file():
        all_errors.append("missing assets/audio/sfx/LICENSE.txt")

    for name in REQUIRED_SFX:
        for err in verify_file(name):
            all_errors.append(f"{name}: {err}")

    if all_errors:
        print("\n[FAIL] SFX QA failures:", file=sys.stderr)
        for err in all_errors:
            print(f"  - {err}", file=sys.stderr)
        return 1

    total_kb = sum((SFX_DIR / f"{n}.wav").stat().st_size for n in REQUIRED_SFX) / 1024.0
    print(f"\n[PASS] {len(REQUIRED_SFX)}/{len(REQUIRED_SFX)} SFX assets verified ({total_kb:.1f} KB total).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
