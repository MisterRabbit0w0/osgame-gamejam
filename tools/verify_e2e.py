#!/usr/bin/env python3
"""Opaque-box 4-tier E2E verification suite for Shopkeeper (R1-R4 & Acceptance Criteria).

Pure Python 3 standard library only (zero external dependencies).
Default mode executes lock-free static, JSON, contract, contrast, and dialogue checks
(safe to run concurrently with dotnet builds). Pass --with-runtime to also execute
./run.bat check, ./run.bat test, ./run.bat smoke, and --capture-screenshots.
"""

from __future__ import annotations

import argparse
import importlib.util
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import zlib
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Callable

# Prevent __pycache__ litter when loading local modules like dialogue_md.py
sys.dont_write_bytecode = True

DEFAULT_ROOT = Path(__file__).resolve().parent.parent

PROTECTED_DIALOGUE_STEMS = (
    "main_day1_opening",
    "main_day9_midgame",
    "main_day20_inheritance",
    "sq1_oldman_day4",
    "sq1_oldman_day6",
    "sq1_oldman_day8",
    "sq1_oldman_day10",
    "sq1_oldman_regular",
    "sq1_son_memorial",
    "sq2_li_intro",
    "sq2_li_deliver_radio",
    "sq2_li_recovered",
    "sq3_simin_essay",
    "sq3_simin_first",
    "sq3_simin_money",
    "sq3_simin_score",
    "sq3_simin_shop",
    "sq4_yy_day1",
    "sq4_yy_day2",
    "sq4_yy_day3",
    "sq4_yy_day4",
    "sq4_yy_day5",
    "sq4_yy_day6",
    "sq4_yy_day7",
    "sq5_chen_paper_chat",
    "sq5_chen_coastal",
    "sq5_chen_phone",
    "sq5_chen_colortv",
    "sq5_chen_highway",
)

EXPECTED_DIALOGUE_SPEAKERS = {
    "余思敏",
    "供货员",
    "周大哥",
    "周老伯",
    "小女孩",
    "张叔",
    "杨易",
    "旁白",
    "王婶",
    "老李",
    "老陈",
    "阿林",
    "？？？",
}

NON_DIALOGUE_JSON_FILES = (
    "endings.json",
    "narrative_texts.json",
    "items.json",
    "commissions.json",
    "customers.json",
    "mails.json",
    "papers.json",
    "story_rules.json",
)

CORE_FALLBACK_MIRROR_FILES = (
    "src/Core/Models/NarrativeTextDef.cs",
    "src/Core/Models/StoryModels.cs",
    "src/Core/Models/CustomerDef.cs",
    "src/Core/State/CustomerVisit.cs",
)

SIBLING_COPY_FILES = (
    "src/Core/GameSession.cs",
    "src/Core/Systems/EconomySystem.cs",
    "src/Core/Systems/CommissionSystem.cs",
    "src/Core/Systems/PressAndMailSystem.cs",
    "src/Core/Systems/StoryProcessor.cs",
    "src/Core/Systems/NarrativeRunner.cs",
    "src/Godot/GameSaveService.cs",
    "src/Godot/DialogueHistory.cs",
    "src/Godot/ShopTheme.cs",
)

BASELINE_SCREENSHOT_NAMES = (
    "01_title.png",
    "01b_title_settings.png",
    "01c_title_load_slots.png",
    "02_morning.png",
    "02a_morning_newspaper.png",
    "02b_morning_letter.png",
    "02c_morning_commissions.png",
    "03_avg_dialogue.png",
    "03b_avg_linear.png",
    "03c_ingame_settings.png",
    "03d_ingame_save_slots.png",
    "04_counter_trade.png",
    "05_workbench_inventory.png",
    "06_workbench_commissions.png",
    "07_avg_backlog.png",
    "08_workbench_paper_mail.png",
    "09_settlement.png",
    "10_workbench_ledger.png",
    "11_ending_good.png",
    "12_ending_bankruptcy.png",
    "13_grid_buy_empty_counter.png",
    "13b_grid_buy_counter_occupied.png",
    "14_grid_sell_mismatch_counter.png",
    "15_grid_sell_match_counter.png",
    "16_overlay_grid_inventory.png",
    "16b_memorial_vault_zero_cells_trade.png",
    "16c_memorial_vault_zero_cells_overlay.png",
    "17_stress_3choices_wrapped.png",
    "18_avg_3choices_enabled.png",
    "19_stress_mail_scroll_day19.png",
    "20_pure_narration_avg.png",
)

KEY_STRESS_SCREENSHOT_NAMES = (
    "01_title.png",
    "02_morning.png",
    "03_avg_dialogue.png",
    "04_counter_trade.png",
    "11_ending_good.png",
    "12_ending_bankruptcy.png",
    "16b_memorial_vault_zero_cells_trade.png",
    "17_stress_3choices_wrapped.png",
    "19_stress_mail_scroll_day19.png",
)

COMPACT_SCREENSHOT_DIMS: dict[str, tuple[int, int]] = {
    "21_compact_960x540_trade.png": (960, 540),
}

M3_EXPANDED_SCREENSHOT_NAMES = (
    "01d_title_continue_detail.png",
    "02d_hud_telemetry_open.png",
    "04c_trade_expanded_drawers.png",
    "10b_workbench_ledger_expanded.png",
    "11b_ending_good_expanded.png",
    "13c_trade_expanded_drawers.png",
    "19b_stress_mail_expanded.png",
)

CONTRACT_CONTROL_NAMES = (
    "QuickLogButton",
    "QuickAutoButton",
    "QuickFastButton",
    "QuickHideButton",
    "QuickSaveButton",
    "HudTelemetryToggle",
    "RackCommToggle",
    "RackMemorialToggle",
    "TradeDetailToggle",
    "TitleContinueDetailToggle",
    "EndingEpilogueToggle",
    "EndingMemorialToggle",
    "SettingsReturnTitleButton",
    "ContinueButton",
    "LoadSlotsButton",
    "MorningSaveButton",
    "AutoSaveLoadButton",
    "SettingsLoadButton",
)

GAMEROOT_REQUIRED_HOOKS = (
    "QuickLogButton",
    "HudTelemetryToggle",
    "RackCommToggle",
    "RackMemorialToggle",
    "TradeDetailToggle",
    "TitleContinueDetailToggle",
    "EndingEpilogueToggle",
    "EndingMemorialToggle",
    "ShopMemorialSection",
    "OverlayMemorialSection",
    "SettingsButton",
    "SettingsReturnTitleButton",
    "SettingsLoadButton",
    "ContinueButton",
    "LoadSlotsButton",
    "MorningSaveButton",
    "AutoSaveLoadButton",
    "TradePrimaryButton",
)

GAMEROOT_REQUIRED_PREFIXES = (
    "ManualSlotActionButton_",
    "ManualSlotDeleteButton_",
)

# --- R1 / R4 Regex Detectors ---

CJK_RE = re.compile(r"[\u4e00-\u9fff]")

AI_BUZZWORDS_RE = re.compile(
    r"(?:此外|至关重要|深入探讨|赋能|打造|无缝|闭环|格局|重拾|节律|蒙尘|安放乡愁|"
    r"欣喜不已|大受欢迎|最信赖|懂行又公道|井井有条|互通有无|童叟无欺|抢手货|"
    r"时代浪潮|值得一提的是|总而言之|不难看出|深刻反映|凝聚|亮丽|落脚点|"
    r"最体面|体面货|不可或缺|注入活力|生动写照|缩影|"
    r"不仅如此|"
    r"不仅[^，。！？\n]{1,30}[，,]?\s*(?:也|而且|还|更是?)|"
    r"不是[^，。！？\n]{1,20}[，,]?\s*而是|"
    r"标志着[^，。！？\n]{1,20}重要|具有深远意义|"
    r"希望这对您有帮助|随着[^，。！？\n]{1,20}的发展|"
    r"原来[^，。！？\n]{1,25}只要[^，。！？\n]{1,25}就不会)"
)

HALF_WIDTH_X_RE = re.compile(
    r"(?<![a-zA-Z0-9_])[xX](?:\s*\d+|\s*\{)"
    r"|(?<![a-zA-Z0-9_])\d+\s*[xX]\s*\d+(?![a-zA-Z0-9_])"
    r"|(?<![a-zA-Z0-9_])\d+\s*[xX](?![a-zA-Z0-9_])"
    r"|\}\s*[xX](?![a-zA-Z0-9_])"
)

PURE_MULTIPLIER_RE = re.compile(
    r"^\s*(?:[xX]\s*(?:\d+|\{\})|(?:\d+|\{\})\s*[xX]|(?:\d+|\{\})\s*[xX]\s*(?:\d+|\{\}))\s*$"
)

_CALL_IDENT_END_RE = re.compile(r"([A-Za-z_][A-Za-z0-9_.]*)\s*$")
_UNSET = object()

LEGACY_TERMS_RE = re.compile(
    r"老街小铺|青山小铺|老街守望小铺|店墙留念|留念品|(?<![a-zA-Z\u4e00-\u9fff])小店(?![铺])"
)

AGENTS_UI_EXPLANATION_RE = re.compile(
    r"(?:启用[^，。！？\n]{1,12}后(?:可|将|会)|"
    r"点击[^，。！？\n]{1,12}(?:即可|可以|打开)|"
    r"按下[^，。！？\n]{1,12}(?:即可|可以)|"
    r"建议(?:您|你)?(?:先|选择|使用)|"
    r"推荐(?:您|你)?(?:选择|使用)|"
    r"关闭后(?:不会|将)|"
    r"此处(?:用于|可以)查看)"
)

COMMISSION_RESTATEMENT_RE = re.compile(
    r"(?:工期|一天即可|次日交货|两天后|卖价很稳|卖价稳当|小本周转|日即可|天后能|配一包)"
)

NOTIFICATION_KEYWORDS = (
    "售出",
    "收下",
    "收购",
    "婉拒",
    "获得",
    "交付",
    "留念",
    "现金",
    "丢弃",
)

COMMISSION_REASON_KEYWORDS = (
    "资金不足",
    "缺少",
    "原料",
    "尚未解锁",
    "仓库",
)

SAFETY_CONFIRMATION_LABELS = (
    "确认返回",
    "确认退出",
    "确认删除",
    "确认覆盖",
    "确认读取",
)


@dataclass
class CheckResult:
    check_id: str
    tier: int
    feature: str
    description: str
    status: str  # PASS | FAIL | SKIP
    details: str = ""
    evidence: list[str] = field(default_factory=list)


@dataclass
class RegisteredCheck:
    check_id: str
    tier: int
    feature: str
    description: str
    runtime_only: bool
    fn: Callable[[VerifyContext], CheckResult]


class VerifyContext:
    def __init__(
        self,
        root: Path,
        with_runtime: bool = False,
        strict_runtime: bool = False,
        screenshots_dir: Path | None = None,
    ) -> None:
        self.root = root.resolve()
        self.with_runtime = with_runtime
        self.strict_runtime = strict_runtime
        self.screenshots_dir = screenshots_dir.resolve() if screenshots_dir else None
        self._temp_dirs: list[tempfile.TemporaryDirectory[str]] = []
        self._runtime_cache: dict[str, Any] = {}
        self._file_cache: dict[Path, str] = {}

    def cleanup(self) -> None:
        for td in self._temp_dirs:
            try:
                td.cleanup()
            except OSError:
                pass
        self._temp_dirs.clear()

    def read_text(self, rel_or_path: str | Path) -> str:
        p = rel_or_path if isinstance(rel_or_path, Path) else (self.root / rel_or_path)
        if p not in self._file_cache:
            self._file_cache[p] = p.read_text(encoding="utf-8")
        return self._file_cache[p]

    def read_json(self, rel_or_path: str | Path) -> Any:
        return json.loads(self.read_text(rel_or_path))

    def exists(self, rel: str) -> bool:
        return (self.root / rel).exists()

    def is_git_repo(self) -> bool:
        return (self.root / ".git").exists()

    def run_git(self, *args: str) -> subprocess.CompletedProcess[str]:
        return subprocess.run(
            ["git", *args],
            cwd=str(self.root),
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
        )

    def get_screenshots_dir(self) -> Path:
        if self.screenshots_dir is not None:
            return self.screenshots_dir
        if "_screenshots_dir" not in self._runtime_cache:
            td = tempfile.TemporaryDirectory(prefix="shopkeeper_e2e_shots_")
            self._temp_dirs.append(td)
            self._runtime_cache["_screenshots_dir"] = Path(td.name)
        return self._runtime_cache["_screenshots_dir"]

    def run_bat_command(self, key: str, args: list[str], timeout: int = 300) -> dict[str, Any]:
        if key in self._runtime_cache:
            return self._runtime_cache[key]

        if sys.platform == "win32":
            bat = self.root / "run.bat"
            cmd = ["cmd", "/c", str(bat), *args]
        else:
            cmd = [sys.executable, str(self.root / "tools" / "dev.py"), *args]

        proc = subprocess.run(
            cmd,
            cwd=str(self.root),
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            timeout=timeout,
        )
        res = {
            "returncode": proc.returncode,
            "stdout": proc.stdout or "",
            "stderr": proc.stderr or "",
            "cmd": " ".join(cmd),
        }
        self._runtime_cache[key] = res
        return res

    def run_dialogue_check(self) -> dict[str, Any]:
        if "dialogue_check" in self._runtime_cache:
            return self._runtime_cache["dialogue_check"]
        tool = self.root / "tools" / "dialogue_md.py"
        if not tool.is_file():
            res = {"returncode": 1, "stdout": "", "stderr": f"Missing {tool}", "cmd": ""}
            self._runtime_cache["dialogue_check"] = res
            return res
        proc = subprocess.run(
            [sys.executable, "-B", str(tool), "check"],
            cwd=str(self.root),
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            timeout=60,
        )
        res = {
            "returncode": proc.returncode,
            "stdout": proc.stdout or "",
            "stderr": proc.stderr or "",
            "cmd": f"{sys.executable} -B {tool} check",
        }
        self._runtime_cache["dialogue_check"] = res
        return res

    def ensure_runtime_capture(self) -> dict[str, Any]:
        if "capture" in self._runtime_cache:
            return self._runtime_cache["capture"]
        shots_dir = self.get_screenshots_dir()
        shots_dir.mkdir(parents=True, exist_ok=True)
        # Check if pre-populated screenshots exist and no run.bat needed? No, in --with-runtime
        # run the genuine capture command (unless --screenshots-dir already requested? Actually running
        # --capture-screenshots=<dir> directly verifies the live capture pipeline!).
        res = self.run_bat_command(
            "capture",
            ["run", "--no-build", "--", "--audio-driver", "Dummy", f"--capture-screenshots={shots_dir}"],
            timeout=300,
        )
        res["screenshots_dir"] = shots_dir
        self._runtime_cache["capture"] = res
        return res


# --- JSON & C# Parsing Helpers ---

def walk_json_strings(obj: Any, path: str = "$") -> list[tuple[str, str]]:
    """Yield (json_path, string_value) for leaf string values only (never keys)."""
    out: list[tuple[str, str]] = []
    if isinstance(obj, str):
        out.append((path, obj))
    elif isinstance(obj, list):
        for idx, item in enumerate(obj):
            out.extend(walk_json_strings(item, f"{path}[{idx}]"))
    elif isinstance(obj, dict):
        for k, v in obj.items():
            out.extend(walk_json_strings(v, f"{path}.{k}"))
    return out


LOG_ASSERT_CALLS = ("GD.Print", "GD.PrintErr", "GD.PushError", "AssertCheck")


def _consume_cs_non_interp_string(text: str, j: int, is_verbatim: bool, decode: bool) -> tuple[str, int, int]:
    """Scan non-interpolated C# string starting at opening quote index j. Returns (val, next_i, newlines)."""
    n = len(text)
    newlines = 0
    if text.startswith('"""', j):
        q_count = 3
        k = j + 3
        while k < n and text[k] == '"':
            q_count += 1
            k += 1
        close_seq = '"' * q_count
        chars: list[str] = []
        i = k
        while i < n:
            if text.startswith(close_seq, i) and (i + q_count >= n or text[i + q_count] != '"'):
                i += q_count
                break
            if text[i] == "\n":
                newlines += 1
            chars.append(text[i])
            i += 1
        return ("".join(chars) if decode else text[j:i]), i, newlines

    i = j + 1
    chars = []
    while i < n:
        c = text[i]
        if c == "\n":
            newlines += 1
        if is_verbatim:
            if c == '"':
                if i + 1 < n and text[i + 1] == '"':
                    chars.append('"')
                    i += 2
                    continue
                i += 1
                break
            chars.append(c)
            i += 1
        else:
            if c == "\\":
                if i + 1 < n:
                    nxt = text[i + 1]
                    if nxt == '"':
                        chars.append('"')
                    elif nxt == "\\":
                        chars.append("\\")
                    elif nxt == "n":
                        chars.append("\n")
                    elif nxt == "r":
                        chars.append("\r")
                    elif nxt == "t":
                        chars.append("\t")
                    elif nxt == "0":
                        chars.append("\0")
                    elif nxt == "'":
                        chars.append("'")
                    elif nxt == "u" and i + 6 <= n and all(ch in "0123456789abcdefABCDEF" for ch in text[i + 2 : i + 6]):
                        chars.append(chr(int(text[i + 2 : i + 6], 16)))
                        i += 6
                        continue
                    elif nxt == "U" and i + 10 <= n and all(ch in "0123456789abcdefABCDEF" for ch in text[i + 2 : i + 10]):
                        cp = int(text[i + 2 : i + 10], 16)
                        if 0 <= cp <= 0x10FFFF:
                            chars.append(chr(cp))
                        else:
                            chars.append(text[i : i + 10])
                        i += 10
                        continue
                    elif nxt == "x":
                        m_x = re.match(r"[0-9a-fA-F]{1,4}", text[i + 2 : i + 6])
                        if m_x:
                            chars.append(chr(int(m_x.group(0), 16)))
                            i += 2 + len(m_x.group(0))
                            continue
                        chars.append("\\x")
                    else:
                        chars.append("\\" + nxt)
                    i += 2
                    continue
            if c == '"':
                i += 1
                break
            chars.append(c)
            i += 1
    return ("".join(chars) if decode else text[j:i]), i, newlines


def _skip_cs_string_at(text: str, pos: int) -> int | None:
    """If text[pos:] starts a C# string literal (regular, @, $, $@, @$, or raw), return index after it; else None."""
    n = len(text)
    j = pos
    pf = ""
    while j < n and text[j] in ("$", "@") and len(pf) < 4:
        pf += text[j]
        j += 1
    if j >= n or text[j] != '"':
        return None
    if "$" not in pf or text.startswith('"""', j):
        _, next_i, _ = _consume_cs_non_interp_string(text, j, "@" in pf, decode=False)
        return next_i
    is_v = "@" in pf
    i = j + 1
    while i < n:
        c = text[i]
        if is_v:
            if c == '"':
                if i + 1 < n and text[i + 1] == '"':
                    i += 2
                    continue
                return i + 1
        else:
            if c == "\\" and i + 1 < n:
                i += 2
                continue
            if c == '"':
                return i + 1
        if c == "{":
            if i + 1 < n and text[i + 1] == "{":
                i += 2
                continue
            i += 1
            brace_d = 1
            while i < n and brace_d > 0:
                hc = text[i]
                if hc == "'":
                    i += 1
                    if i < n and text[i] == "\\":
                        i += 2
                    while i < n and text[i] != "'" and text[i] != "\n":
                        i += 1
                    if i < n and text[i] == "'":
                        i += 1
                    continue
                if hc in ("$", "@", '"'):
                    nxt_i = _skip_cs_string_at(text, i)
                    if nxt_i is not None:
                        i = nxt_i
                        continue
                if hc == "{":
                    brace_d += 1
                elif hc == "}":
                    brace_d -= 1
                i += 1
            continue
        i += 1
    return i


def strip_cs_comments(text: str) -> str:
    """Strip // and /* */ C# comments while preserving line count and string/char literals."""
    n = len(text)
    i = 0
    out: list[str] = []

    def copy_interp(pos: int, is_verbatim: bool) -> int:
        # Copies from opening quote at pos through closing quote, stripping comments inside {...} holes
        out.append(text[pos])
        p = pos + 1
        while p < n:
            c = text[p]
            if is_verbatim:
                if c == '"':
                    out.append('"')
                    if p + 1 < n and text[p + 1] == '"':
                        out.append('"')
                        p += 2
                        continue
                    return p + 1
            else:
                if c == "\\" and p + 1 < n:
                    out.append(text[p : p + 2])
                    p += 2
                    continue
                if c == '"':
                    out.append('"')
                    return p + 1
            if c == "{":
                if p + 1 < n and text[p + 1] == "{":
                    out.append("{{")
                    p += 2
                    continue
                out.append("{")
                p += 1
                depth = 1
                while p < n and depth > 0:
                    hc = text[p]
                    if hc == "/" and p + 1 < n and text[p + 1] == "/":
                        p += 2
                        while p < n and text[p] != "\n":
                            out.append(" ")
                            p += 1
                        continue
                    if hc == "/" and p + 1 < n and text[p + 1] == "*":
                        out.append("  ")
                        p += 2
                        while p < n:
                            if text[p] == "\n":
                                out.append("\n")
                            elif text[p] == "*" and p + 1 < n and text[p + 1] == "/":
                                out.append("  ")
                                p += 2
                                break
                            else:
                                out.append(" ")
                            p += 1
                        continue
                    if hc == "'":
                        start_c = p
                        p += 1
                        if p < n and text[p] == "\\":
                            p += 2
                        while p < n and text[p] != "'" and text[p] != "\n":
                            p += 1
                        if p < n and text[p] == "'":
                            p += 1
                        out.append(text[start_c:p])
                        continue
                    # Nested string inside interpolation hole
                    ps = p
                    pf = ""
                    while p < n and text[p] in ("$", "@") and len(pf) < 4:
                        pf += text[p]
                        p += 1
                    if p < n and text[p] == '"':
                        out.append(pf)
                        if "$" in pf and not text.startswith('"""', p):
                            p = copy_interp(p, "@" in pf)
                        else:
                            raw_seg, p, _ = _consume_cs_non_interp_string(text, p, "@" in pf, decode=False)
                            out.append(raw_seg)
                        continue
                    p = ps
                    if hc == "{":
                        depth += 1
                    elif hc == "}":
                        depth -= 1
                    out.append(hc)
                    p += 1
                continue
            out.append(c)
            p += 1
        return p

    while i < n:
        ch = text[i]
        if ch == "/" and i + 1 < n and text[i + 1] == "/":
            out.append("  ")
            i += 2
            while i < n and text[i] != "\n":
                out.append(" ")
                i += 1
            continue
        if ch == "/" and i + 1 < n and text[i + 1] == "*":
            out.append("  ")
            i += 2
            while i < n:
                if text[i] == "\n":
                    out.append("\n")
                elif text[i] == "*" and i + 1 < n and text[i + 1] == "/":
                    out.append("  ")
                    i += 2
                    break
                else:
                    out.append(" ")
                i += 1
            continue
        if ch == "'":
            start_c = i
            i += 1
            if i < n and text[i] == "\\":
                i += 2
            while i < n and text[i] != "'" and text[i] != "\n":
                i += 1
            if i < n and text[i] == "'":
                i += 1
            out.append(text[start_c:i])
            continue
        prefix_start = i
        prefix = ""
        j = i
        while j < n and text[j] in ("$", "@") and len(prefix) < 4:
            prefix += text[j]
            j += 1
        if j < n and text[j] == '"':
            out.append(prefix)
            if "$" in prefix and not text.startswith('"""', j):
                i = copy_interp(j, "@" in prefix)
            else:
                raw_seg, i, _ = _consume_cs_non_interp_string(text, j, "@" in prefix, decode=False)
                out.append(raw_seg)
            continue
        out.append(text[prefix_start])
        i = prefix_start + 1
    return "".join(out)


def extract_balanced_delims(text: str, open_idx: int, open_ch: str = "(", close_ch: str = ")") -> tuple[str, int] | None:
    """Extract content inside balanced open_ch..close_ch starting at open_idx, respecting strings/comments."""
    n = len(text)
    if open_idx < 0 or open_idx >= n or text[open_idx] != open_ch:
        return None
    depth = 1
    i = open_idx + 1
    while i < n and depth > 0:
        ch = text[i]
        if ch == "/" and i + 1 < n and text[i + 1] == "/":
            i += 2
            while i < n and text[i] != "\n":
                i += 1
            continue
        if ch == "/" and i + 1 < n and text[i + 1] == "*":
            i += 2
            while i < n:
                if text[i] == "*" and i + 1 < n and text[i + 1] == "/":
                    i += 2
                    break
                i += 1
            continue
        if ch == "'":
            i += 1
            if i < n and text[i] == "\\":
                i += 2
            while i < n and text[i] != "'" and text[i] != "\n":
                i += 1
            if i < n and text[i] == "'":
                i += 1
            continue
        j = i
        pf = ""
        while j < n and text[j] in ("$", "@") and len(pf) < 4:
            pf += text[j]
            j += 1
        if j < n and text[j] == '"':
            _, i, _ = _consume_cs_non_interp_string(text, j, "@" in pf, decode=False)
            if "$" in pf:
                # Re-scan using full balanced interpolation if needed: simplest is scan_interp via strip helper
                # Wait: _consume_cs_non_interp_string skips inner quotes naively for $""; handle $"..." properly:
                pass
            else:
                continue
            # Use strip_cs_comments's interp awareness: walk from j cleanly
            i = j + 1
            is_v = "@" in pf
            brace_d = 0
            while i < n:
                ic = text[i]
                if brace_d == 0:
                    if is_v:
                        if ic == '"':
                            if i + 1 < n and text[i + 1] == '"':
                                i += 2
                                continue
                            i += 1
                            break
                    else:
                        if ic == "\\" and i + 1 < n:
                            i += 2
                            continue
                        if ic == '"':
                            i += 1
                            break
                    if ic == "{":
                        if i + 1 < n and text[i + 1] == "{":
                            i += 2
                            continue
                        brace_d = 1
                    i += 1
                else:
                    if ic == "{":
                        brace_d += 1
                    elif ic == "}":
                        brace_d -= 1
                    elif ic == '"':
                        _, i, _ = _consume_cs_non_interp_string(text, i, False, decode=False)
                        continue
                    i += 1
            continue
        if ch == open_ch:
            depth += 1
        elif ch == close_ch:
            depth -= 1
            if depth == 0:
                return text[open_idx + 1 : i], i
        i += 1
    return None


def extract_cs_method_body(text: str, sig_pattern: str) -> str | None:
    """Locate method matching sig_pattern and return its balanced { ... } body (or => ... ; expression)."""
    m = re.search(sig_pattern, text, re.S)
    if not m:
        return None
    pos = m.end()
    n = len(text)
    while pos < n:
        ch = text[pos]
        if ch == "{":
            res = extract_balanced_delims(text, pos, "{", "}")
            return res[0] if res else None
        if text.startswith("=>", pos):
            # Expression-bodied member: scan until top-level ';'
            start = pos + 2
            p = start
            pd = bd = brd = 0
            while p < n:
                c = text[p]
                if c == '"':
                    _, p, _ = _consume_cs_non_interp_string(text, p, False, decode=False)
                    continue
                if c == "(":
                    pd += 1
                elif c == ")":
                    pd = max(0, pd - 1)
                elif c == "[":
                    bd += 1
                elif c == "]":
                    bd = max(0, bd - 1)
                elif c == "{":
                    brd += 1
                elif c == "}":
                    brd = max(0, brd - 1)
                elif c == ";" and pd == 0 and bd == 0 and brd == 0:
                    return text[start:p]
                p += 1
            return text[start:]
        pos += 1
    return None


def split_cs_args(arg_str: str) -> list[str]:
    """Split a C# argument list on top-level commas only (respecting nested (), [], {}, and strings)."""
    args: list[str] = []
    n = len(arg_str)
    i = 0
    start = 0
    pd = bd = brd = 0
    while i < n:
        c = arg_str[i]
        if c == "'":
            i += 1
            if i < n and arg_str[i] == "\\":
                i += 2
            while i < n and arg_str[i] != "'" and arg_str[i] != "\n":
                i += 1
            if i < n and arg_str[i] == "'":
                i += 1
            continue
        j = i
        pf = ""
        while j < n and arg_str[j] in ("$", "@") and len(pf) < 4:
            pf += arg_str[j]
            j += 1
        if j < n and arg_str[j] == '"':
            _, i, _ = _consume_cs_non_interp_string(arg_str, j, "@" in pf, decode=False)
            continue
        if c == "(":
            pd += 1
        elif c == ")":
            pd = max(0, pd - 1)
        elif c == "[":
            bd += 1
        elif c == "]":
            bd = max(0, bd - 1)
        elif c == "{":
            brd += 1
        elif c == "}":
            brd = max(0, brd - 1)
        elif c == "," and pd == 0 and bd == 0 and brd == 0:
            args.append(arg_str[start:i].strip())
            start = i + 1
        i += 1
    tail = arg_str[start:].strip()
    if tail or args:
        args.append(tail)
    return args


def _strip_outer_parens(expr: str) -> str:
    s = expr.strip()
    while s.startswith("(") and s.endswith(")"):
        res = extract_balanced_delims(s, 0, "(", ")")
        if res is not None and res[1] == len(s) - 1:
            s = res[0].strip()
        else:
            break
    return s


def expand_cs_color_branches(expr: str) -> list[str]:
    """Expand top-level C# ternary expressions (cond ? a : b) into leaf color expressions."""
    s = _strip_outer_parens(expr)
    n = len(s)
    i = 0
    pd = bd = brd = 0
    q_idx = -1
    while i < n:
        c = s[i]
        if c == '"':
            _, i, _ = _consume_cs_non_interp_string(s, i, False, decode=False)
            continue
        if c == "(":
            pd += 1
        elif c == ")":
            pd = max(0, pd - 1)
        elif c == "[":
            bd += 1
        elif c == "]":
            bd = max(0, bd - 1)
        elif c == "{":
            brd += 1
        elif c == "}":
            brd = max(0, brd - 1)
        elif c == "?" and pd == 0 and bd == 0 and brd == 0:
            nxt = s[i + 1] if i + 1 < n else ""
            if nxt not in ("?", ".", "["):
                q_idx = i
                break
            if nxt == "?":
                i += 2
                continue
        i += 1
    if q_idx < 0:
        return [s]

    # Find matching ':' for the '?' at q_idx
    i = q_idx + 1
    pd = bd = brd = 0
    ternary_depth = 1
    c_idx = -1
    while i < n:
        c = s[i]
        if c == '"':
            _, i, _ = _consume_cs_non_interp_string(s, i, False, decode=False)
            continue
        if c == "(":
            pd += 1
        elif c == ")":
            pd = max(0, pd - 1)
        elif c == "[":
            bd += 1
        elif c == "]":
            bd = max(0, bd - 1)
        elif c == "{":
            brd += 1
        elif c == "}":
            brd = max(0, brd - 1)
        elif pd == 0 and bd == 0 and brd == 0:
            if c == "?" and (i + 1 >= n or s[i + 1] not in ("?", ".", "[")):
                ternary_depth += 1
            elif c == ":":
                ternary_depth -= 1
                if ternary_depth == 0:
                    c_idx = i
                    break
        i += 1
    if c_idx < 0:
        return [s]
    return expand_cs_color_branches(s[q_idx + 1 : c_idx]) + expand_cs_color_branches(s[c_idx + 1 :])


def extract_cs_switch_arm_expr(text: str, arrow_end_idx: int) -> str:
    """Extract RHS expression of a C# switch arm starting right after '=>'."""
    n = len(text)
    p = arrow_end_idx
    while p < n and text[p].isspace():
        p += 1
    start = p
    pd = bd = brd = 0
    while p < n:
        c = text[p]
        if c == '"':
            _, p, _ = _consume_cs_non_interp_string(text, p, False, decode=False)
            continue
        if c == "'":
            p += 1
            if p < n and text[p] == "\\":
                p += 2
            while p < n and text[p] != "'" and text[p] != "\n":
                p += 1
            if p < n and text[p] == "'":
                p += 1
            continue
        if c == "(":
            pd += 1
        elif c == ")":
            pd = max(0, pd - 1)
        elif c == "[":
            bd += 1
        elif c == "]":
            bd = max(0, bd - 1)
        elif c == "{":
            brd += 1
        elif c == "}":
            if brd == 0 and pd == 0 and bd == 0:
                break
            brd = max(0, brd - 1)
        elif c in (",", ";") and pd == 0 and bd == 0 and brd == 0:
            break
        p += 1
    return text[start:p].strip()


def extract_cs_string_literals_detailed(text: str) -> list[tuple[int, str, str, str | None]]:
    """Extract C# string literals while skipping comments/chars and tracking $"..." interpolation & enclosing calls.

    Returns list of (line_no, decoded_value, full_line_text, enclosing_log_or_assert_call).
    """
    lines = text.splitlines()
    n = len(text)
    i = 0
    line_no = 1
    results: list[tuple[int, str, str, str | None]] = []
    paren_stack: list[str | None] = []

    def get_line(ln: int) -> str:
        return lines[ln - 1] if 1 <= ln <= len(lines) else ""

    def active_log_call() -> str | None:
        for name in reversed(paren_stack):
            if name in LOG_ASSERT_CALLS:
                return name
        return None

    def scan_interp(quote_pos: int, is_verbatim: bool, start_line: int, enc_call: str | None) -> int:
        nonlocal line_no
        p = quote_pos + 1
        outer_chars: list[str] = []
        while p < n:
            c = text[p]
            if c == "\n":
                line_no += 1
            if is_verbatim:
                if c == '"':
                    if p + 1 < n and text[p + 1] == '"':
                        outer_chars.append('"')
                        p += 2
                        continue
                    p += 1
                    break
            else:
                if c == "\\":
                    if p + 1 < n:
                        nxt = text[p + 1]
                        if nxt == '"':
                            outer_chars.append('"')
                        elif nxt == "\\":
                            outer_chars.append("\\")
                        elif nxt == "n":
                            outer_chars.append("\n")
                        elif nxt == "r":
                            outer_chars.append("\r")
                        elif nxt == "t":
                            outer_chars.append("\t")
                        elif nxt == "0":
                            outer_chars.append("\0")
                        elif nxt == "'":
                            outer_chars.append("'")
                        elif nxt == "u" and p + 6 <= n and all(ch in "0123456789abcdefABCDEF" for ch in text[p + 2 : p + 6]):
                            outer_chars.append(chr(int(text[p + 2 : p + 6], 16)))
                            p += 6
                            continue
                        elif nxt == "U" and p + 10 <= n and all(ch in "0123456789abcdefABCDEF" for ch in text[p + 2 : p + 10]):
                            cp = int(text[p + 2 : p + 10], 16)
                            outer_chars.append(chr(cp) if 0 <= cp <= 0x10FFFF else text[p : p + 10])
                            p += 10
                            continue
                        elif nxt == "x":
                            m_x = re.match(r"[0-9a-fA-F]{1,4}", text[p + 2 : p + 6])
                            if m_x:
                                outer_chars.append(chr(int(m_x.group(0), 16)))
                                p += 2 + len(m_x.group(0))
                                continue
                            outer_chars.append("\\x")
                        else:
                            outer_chars.append("\\" + nxt)
                        p += 2
                        continue
                if c == '"':
                    p += 1
                    break
            if c == "{":
                if p + 1 < n and text[p + 1] == "{":
                    outer_chars.append("{")
                    p += 2
                    continue
                outer_chars.append("{}")
                p += 1
                brace_depth = 1
                hole_parens: list[str | None] = []
                while p < n and brace_depth > 0:
                    hc = text[p]
                    if hc == "\n":
                        line_no += 1
                        p += 1
                        continue
                    if hc == "/" and p + 1 < n and text[p + 1] == "/":
                        p += 2
                        while p < n and text[p] != "\n":
                            p += 1
                        continue
                    if hc == "/" and p + 1 < n and text[p + 1] == "*":
                        p += 2
                        while p < n:
                            if text[p] == "\n":
                                line_no += 1
                            elif text[p] == "*" and p + 1 < n and text[p + 1] == "/":
                                p += 2
                                break
                            p += 1
                        continue
                    if hc == "'":
                        p += 1
                        if p < n and text[p] == "\\":
                            p += 2
                        while p < n and text[p] != "'" and text[p] != "\n":
                            p += 1
                        if p < n and text[p] == "'":
                            p += 1
                        continue
                    if hc == "(":
                        m_id = _CALL_IDENT_END_RE.search(text[max(0, p - 160) : p])
                        hole_parens.append(m_id.group(1) if m_id else None)
                        p += 1
                        continue
                    if hc == ")":
                        if hole_parens:
                            hole_parens.pop()
                        p += 1
                        continue
                    hs = p
                    hpf = ""
                    while p < n and text[p] in ("$", "@") and len(hpf) < 4:
                        hpf += text[p]
                        p += 1
                    if p < n and text[p] == '"':
                        inner_line = line_no
                        inner_call = enc_call
                        if inner_call is None:
                            for hn in reversed(hole_parens):
                                if hn in LOG_ASSERT_CALLS:
                                    inner_call = hn
                                    break
                        if "$" in hpf and not text.startswith('"""', p):
                            p = scan_interp(p, "@" in hpf, inner_line, inner_call)
                        else:
                            val_in, p, nl_in = _consume_cs_non_interp_string(text, p, "@" in hpf, decode=True)
                            line_no += nl_in
                            results.append((inner_line, val_in, get_line(inner_line), inner_call))
                        continue
                    p = hs
                    if hc == "{":
                        brace_depth += 1
                    elif hc == "}":
                        brace_depth -= 1
                    p += 1
                continue
            if c == "}":
                if p + 1 < n and text[p + 1] == "}":
                    outer_chars.append("}")
                    p += 2
                    continue
            outer_chars.append(c)
            p += 1
        results.append((start_line, "".join(outer_chars), get_line(start_line), enc_call))
        return p

    while i < n:
        ch = text[i]
        if ch == "\n":
            line_no += 1
            i += 1
            continue

        # Line comment //
        if ch == "/" and i + 1 < n and text[i + 1] == "/":
            i += 2
            while i < n and text[i] != "\n":
                i += 1
            continue

        # Block comment /* ... */
        if ch == "/" and i + 1 < n and text[i + 1] == "*":
            i += 2
            while i < n:
                if text[i] == "\n":
                    line_no += 1
                elif text[i] == "*" and i + 1 < n and text[i + 1] == "/":
                    i += 2
                    break
                i += 1
            continue

        # Char literal '...'
        if ch == "'":
            i += 1
            if i < n and text[i] == "\\":
                i += 2
            while i < n and text[i] != "'" and text[i] != "\n":
                i += 1
            if i < n and text[i] == "'":
                i += 1
            continue

        if ch == "(":
            m_call = _CALL_IDENT_END_RE.search(text[max(0, i - 160) : i])
            paren_stack.append(m_call.group(1) if m_call else None)
            i += 1
            continue

        if ch == ")":
            if paren_stack:
                paren_stack.pop()
            i += 1
            continue

        # Detect string prefixes: $, @, $@, @$, or raw """
        prefix_start = i
        prefix = ""
        j = i
        while j < n and text[j] in ("$", "@") and len(prefix) < 4:
            prefix += text[j]
            j += 1

        if j < n and text[j] == '"':
            start_line = line_no
            enc_call = active_log_call()
            if "$" in prefix and not text.startswith('"""', j):
                i = scan_interp(j, "@" in prefix, start_line, enc_call)
            else:
                val, i, nl = _consume_cs_non_interp_string(text, j, "@" in prefix, decode=True)
                line_no += nl
                results.append((start_line, val, get_line(start_line), enc_call))
            continue

        i = prefix_start + 1

    return results


def extract_cs_string_literals(text: str) -> list[tuple[int, str, str]]:
    """Extract C# string literals while skipping // and /* */ comments and char literals.

    Returns list of (line_no, decoded_value, full_line_text).
    """
    return [(ln, val, line_txt) for ln, val, line_txt, _ in extract_cs_string_literals_detailed(text)]


def _is_literal_inside_log_call(val: str, line_text: str) -> bool:
    for call_name in LOG_ASSERT_CALLS:
        start = 0
        while True:
            idx = line_text.find(call_name, start)
            if idx < 0:
                break
            p = idx + len(call_name)
            while p < len(line_text) and line_text[p].isspace():
                p += 1
            if p < len(line_text) and line_text[p] == "(":
                res = extract_balanced_delims(line_text, p, "(", ")")
                if res is not None:
                    inner, close_idx = res
                    probe = val.split("{}", 1)[0] if "{}" in val else val
                    if probe and probe in inner:
                        return True
                    start = close_idx + 1
                    continue
            start = idx + len(call_name)
    return False


def is_player_visible_cs_string(val: str, line_text: str, enclosing_call: Any = _UNSET) -> bool:
    if not val:
        return False
    stripped = val.strip()
    if stripped.startswith(("[SmokeTest]", "[Capture]", "[ERROR]", "res://")):
        return False
    if enclosing_call is not _UNSET:
        if enclosing_call in LOG_ASSERT_CALLS:
            return False
    else:
        if _is_literal_inside_log_call(val, line_text):
            return False
    if any(stripped.endswith(ext) for ext in (".png", ".jpg", ".otf", ".ttf", ".json", ".ogg", ".wav")):
        return False
    return bool(CJK_RE.search(val) or "—" in val or "！" in val or PURE_MULTIPLIER_RE.fullmatch(val))


# --- Detectors ---

def detect_ai_buzzwords(val: str) -> list[str]:
    return [m.group(0) for m in AI_BUZZWORDS_RE.finditer(val)]


def detect_em_dash(val: str, allow_standalone: bool = True) -> list[str]:
    if "——" in val:
        return ["——"]
    if "—" in val:
        if allow_standalone and val.strip() == "—":
            return []
        return ["—"]
    return []


def detect_redundant_excl(val: str) -> list[str]:
    hits: list[str] = []
    if "！" in val:
        hits.append("！")
    if "!" in val:
        hits.append("!")
    return hits


def detect_mixed_quotes(val: str) -> list[str]:
    if not CJK_RE.search(val):
        return []
    hits: list[str] = []
    if '"' in val:
        hits.append('ASCII "')
    if "“" in val or "”" in val:
        hits.append("curly “/”")
    return hits


def detect_half_width_x(val: str) -> list[str]:
    cleaned = val
    if "bad_" in cleaned or "0x" in cleaned.lower():
        cleaned = re.sub(r"0[xX][0-9a-fA-F]+", "", cleaned)
        cleaned = re.sub(r"bad_\d+[xX]\d+", "", cleaned)
    if not (
        CJK_RE.search(cleaned)
        or "¥" in cleaned
        or "「" in cleaned
        or "{" in cleaned
        or PURE_MULTIPLIER_RE.fullmatch(cleaned)
    ):
        return []
    if cleaned.startswith("res://"):
        return []
    return [m.group(0) for m in HALF_WIDTH_X_RE.finditer(cleaned)]


def detect_legacy_terms(val: str) -> list[str]:
    return [m.group(0) for m in LEGACY_TERMS_RE.finditer(val)]


def detect_agents_ui_explanation(val: str) -> list[str]:
    return [m.group(0) for m in AGENTS_UI_EXPLANATION_RE.finditer(val)]


# --- WCAG 2.1 Color & Contrast Helpers ---

def _srgb_to_linear(c: float) -> float:
    return c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4


def relative_luminance(rgb: tuple[float, float, float]) -> float:
    r, g, b = (_srgb_to_linear(max(0.0, min(1.0, ch))) for ch in rgb)
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def contrast_ratio(c1: tuple[float, float, float], c2: tuple[float, float, float]) -> float:
    l1 = relative_luminance(c1)
    l2 = relative_luminance(c2)
    hi, lo = max(l1, l2), min(l1, l2)
    return (hi + 0.05) / (lo + 0.05)


def alpha_composite(fg: tuple[float, float, float, float], bg: tuple[float, float, float]) -> tuple[float, float, float]:
    a = max(0.0, min(1.0, fg[3]))
    return (
        fg[0] * a + bg[0] * (1.0 - a),
        fg[1] * a + bg[1] * (1.0 - a),
        fg[2] * a + bg[2] * (1.0 - a),
    )


def parse_hex_color_rgba(hex_str: str) -> tuple[float, float, float, float]:
    h = hex_str.lstrip("#")
    if len(h) == 6:
        return (int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0, 1.0)
    if len(h) == 8:
        return (
            int(h[0:2], 16) / 255.0,
            int(h[2:4], 16) / 255.0,
            int(h[4:6], 16) / 255.0,
            int(h[6:8], 16) / 255.0,
        )
    raise ValueError(f"Unsupported hex color: {hex_str}")


def parse_hex_color(hex_str: str) -> tuple[float, float, float]:
    r, g, b, _ = parse_hex_color_rgba(hex_str)
    return (r, g, b)


def parse_theme_colors(theme_cs: str) -> dict[str, tuple[float, float, float, float]]:
    stripped = strip_cs_comments(theme_cs)
    colors: dict[str, tuple[float, float, float, float]] = {
        "Colors.White": (1.0, 1.0, 1.0, 1.0),
        "Colors.Black": (0.0, 0.0, 0.0, 1.0),
        "Colors.Transparent": (0.0, 0.0, 0.0, 0.0),
    }
    for m in re.finditer(
        r'public\s+static\s+readonly\s+Color\s+(\w+)\s*=\s*new(?:\s+Color)?\(\s*"#?([0-9A-Fa-f]{6,8})"\s*\)',
        stripped,
    ):
        rgba = parse_hex_color_rgba(m.group(2))
        colors[f"ShopTheme.{m.group(1)}"] = rgba
        colors[m.group(1)] = rgba
    for m in re.finditer(
        r"public\s+static\s+readonly\s+Color\s+(\w+)\s*=\s*(?:new(?:\s+Color)?|Color\.Color8)\s*\(",
        stripped,
    ):
        name = m.group(1)
        if name in colors:
            continue
        paren_idx = m.end() - 1
        res = extract_balanced_delims(stripped, paren_idx, "(", ")")
        if res is not None:
            full_expr = stripped[stripped.find("=", m.start()) + 1 : res[1] + 1].strip()
            rgba = resolve_cs_color_rgba(full_expr, colors)
            if rgba is not None:
                colors[f"ShopTheme.{name}"] = rgba
                colors[name] = rgba

    # Parse MakeAvgNameplateStyle BgColor
    np_m = re.search(
        r"MakeAvgNameplateStyle\b.*?BgColor\s*=\s*((?:new(?:\s+Color)?|Color\.Color8)\s*\()",
        stripped,
        re.S,
    )
    if np_m:
        res = extract_balanced_delims(stripped, np_m.end() - 1, "(", ")")
        rgba = resolve_cs_color_rgba(stripped[np_m.start(1) : res[1] + 1], colors) if res else None
        colors["AvgNameplateBg"] = rgba if rgba is not None else (0.145, 0.098, 0.072, 0.98)
    else:
        colors["AvgNameplateBg"] = (0.145, 0.098, 0.072, 0.98)
    return colors


def _parse_cs_float_component(
    tok: str,
    theme_colors: dict[str, tuple[float, float, float, float]],
    local_vars: dict[str, tuple[float, float, float, float]] | None,
) -> float | None:
    s = tok.strip()
    m_num = re.fullmatch(r"([0-9]+(?:\.[0-9]+)?|\.[0-9]+)[fFdDmM]?", s)
    if m_num:
        return float(m_num.group(1))
    m_ch = re.fullmatch(r"(.+)\.([RGBA])", s)
    if m_ch:
        base = resolve_cs_color_rgba(m_ch.group(1), theme_colors, local_vars)
        if base is not None:
            idx = {"R": 0, "G": 1, "B": 2, "A": 3}[m_ch.group(2)]
            return base[idx]
    return None


def resolve_cs_color_rgba(
    expr: str,
    theme_colors: dict[str, tuple[float, float, float, float]],
    local_vars: dict[str, tuple[float, float, float, float]] | None = None,
) -> tuple[float, float, float, float] | None:
    expr = _strip_outer_parens(expr.strip())
    if local_vars and expr in local_vars:
        return local_vars[expr]
    if expr in theme_colors:
        return theme_colors[expr]

    m_hex = re.fullmatch(r'(?:new(?:\s+Color)?|Color\.FromHtml)\(\s*"#?([0-9A-Fa-f]{6,8})"\s*\)', expr)
    if m_hex:
        return parse_hex_color_rgba(m_hex.group(1))

    m_ctor = re.fullmatch(r"(new(?:\s+Color)?|Color\.Color8)\s*\((.*)\)", expr, re.S)
    if m_ctor:
        kind = m_ctor.group(1)
        args = split_cs_args(m_ctor.group(2))
        if len(args) in (3, 4):
            vals = [_parse_cs_float_component(a, theme_colors, local_vars) for a in args]
            if any(v is None for v in vals):
                return None
            nums = [float(v) for v in vals if v is not None]
            if kind == "Color.Color8":
                if any(v < 0 or v > 255 for v in nums):
                    return None
                r, g, b = nums[0] / 255.0, nums[1] / 255.0, nums[2] / 255.0
                a = nums[3] / 255.0 if len(nums) == 4 else 1.0
                return (r, g, b, a)
            else:
                r, g, b = nums[0], nums[1], nums[2]
                a = nums[3] if len(nums) == 4 else 1.0
                return (r, g, b, a)
    return None


def resolve_cs_color_expr(
    expr: str,
    theme_colors: dict[str, tuple[float, float, float, float]],
    local_vars: dict[str, tuple[float, float, float, float]] | None = None,
) -> tuple[float, float, float] | None:
    rgba = resolve_cs_color_rgba(expr, theme_colors, local_vars)
    return (rgba[0], rgba[1], rgba[2]) if rgba is not None else None


def collect_local_colors(
    block: str,
    theme_colors: dict[str, tuple[float, float, float, float]],
) -> tuple[dict[str, tuple[float, float, float, float]], dict[str, str]]:
    """Collect local Color variables and raw initializer expressions from a comment-stripped C# block."""
    locs: dict[str, tuple[float, float, float, float]] = {}
    raw_exprs: dict[str, str] = {}
    for m in re.finditer(r"\b(?:var|Color)\s+(\w+)\s*=\s*", block):
        vname = m.group(1)
        p = m.end()
        n = len(block)
        pd = bd = brd = 0
        while p < n:
            c = block[p]
            if c == '"':
                _, p, _ = _consume_cs_non_interp_string(block, p, False, decode=False)
                continue
            if c == "(":
                pd += 1
            elif c == ")":
                pd = max(0, pd - 1)
            elif c == "[":
                bd += 1
            elif c == "]":
                bd = max(0, bd - 1)
            elif c == "{":
                brd += 1
            elif c == "}":
                brd = max(0, brd - 1)
            elif c == ";" and pd == 0 and bd == 0 and brd == 0:
                break
            p += 1
        rhs = block[m.end() : p].strip()
        if rhs:
            raw_exprs[vname] = rhs
            rgba = resolve_cs_color_rgba(rhs, theme_colors, locs)
            if rgba is not None:
                locs[vname] = rgba
    return locs, raw_exprs


def resolve_cs_color_branches_rgba(
    expr: str,
    theme_colors: dict[str, tuple[float, float, float, float]],
    local_vars: dict[str, tuple[float, float, float, float]] | None = None,
    local_exprs: dict[str, str] | None = None,
) -> list[tuple[str, tuple[float, float, float, float] | None]]:
    """Expand ternary branches (and local ternary variables) and resolve each branch to RGBA or None."""
    out: list[tuple[str, tuple[float, float, float, float] | None]] = []
    for branch in expand_cs_color_branches(expr):
        if local_vars and branch in local_vars:
            out.append((branch, local_vars[branch]))
        elif local_exprs and branch in local_exprs and "?" in local_exprs[branch]:
            for sub in expand_cs_color_branches(local_exprs[branch]):
                out.append((f"{branch}->{sub}", resolve_cs_color_rgba(sub, theme_colors, local_vars)))
        else:
            out.append((branch, resolve_cs_color_rgba(branch, theme_colors, local_vars)))
    return out


# --- PNG Helper ---

def inspect_png(path: Path) -> tuple[bool, str, int, int, int]:
    try:
        data = path.read_bytes()
    except OSError as exc:
        return False, f"read error: {exc}", 0, 0, 0
    size = len(data)
    if size < 33 or data[:8] != b"\x89PNG\r\n\x1a\n":
        return False, "invalid PNG signature", size, 0, 0

    offset = 8
    width = 0
    height = 0
    seen_ihdr = False
    seen_iend = False
    idat_parts: list[bytes] = []

    while offset < size:
        if offset + 12 > size:
            return False, "truncated PNG chunk header", size, width, height
        chunk_len = struct.unpack(">I", data[offset : offset + 4])[0]
        chunk_type = data[offset + 4 : offset + 8]
        payload_start = offset + 8
        payload_end = payload_start + chunk_len
        crc_end = payload_end + 4
        if crc_end > size:
            return False, f"truncated {chunk_type.decode('ascii', errors='replace')} chunk", size, width, height
        expected_crc = struct.unpack(">I", data[payload_end:crc_end])[0]
        actual_crc = zlib.crc32(data[offset + 4 : payload_end]) & 0xFFFFFFFF
        if actual_crc != expected_crc:
            return False, f"CRC mismatch in {chunk_type.decode('ascii', errors='replace')}", size, width, height

        if offset == 8:
            if chunk_type != b"IHDR" or chunk_len != 13:
                return False, "invalid IHDR chunk", size, 0, 0
            width, height = struct.unpack(">II", data[payload_start : payload_start + 8])
            if width == 0 or height == 0:
                return False, "zero dimensions in IHDR", size, width, height
            seen_ihdr = True
        elif chunk_type == b"IDAT":
            idat_parts.append(data[payload_start:payload_end])
        elif chunk_type == b"IEND":
            if chunk_len != 0:
                return False, "non-empty IEND chunk", size, width, height
            seen_iend = True
            offset = crc_end
            if offset != size:
                return False, "trailing bytes after IEND", size, width, height
            break

        offset = crc_end

    if not seen_ihdr:
        return False, "missing IHDR chunk", size, 0, 0
    if not idat_parts:
        return False, "missing IDAT chunk", size, width, height
    try:
        decompressed = zlib.decompress(b"".join(idat_parts))
        if not decompressed:
            return False, "empty IDAT zlib stream", size, width, height
    except zlib.error as exc:
        return False, f"corrupt IDAT zlib stream: {exc}", size, width, height
    if not seen_iend:
        return False, "missing terminating IEND chunk", size, width, height
    return True, "ok", size, width, height


# --- Check Registry ---

CHECKS: list[RegisteredCheck] = []


def register_check(tier: int, feature: str, check_id: str, description: str, runtime_only: bool = False):
    def deco(fn: Callable[[VerifyContext], CheckResult]) -> Callable[[VerifyContext], CheckResult]:
        CHECKS.append(
            RegisteredCheck(
                check_id=check_id,
                tier=tier,
                feature=feature,
                description=description,
                runtime_only=runtime_only,
                fn=fn,
            )
        )
        return fn
    return deco


def make_result(
    ctx: VerifyContext,
    check_id: str,
    tier: int,
    feature: str,
    description: str,
    passed: bool,
    details: str = "",
    evidence: list[str] | None = None,
) -> CheckResult:
    return CheckResult(
        check_id=check_id,
        tier=tier,
        feature=feature,
        description=description,
        status="PASS" if passed else "FAIL",
        details=details,
        evidence=(evidence or [])[:25],
    )


def skip_or_fail_runtime(
    ctx: VerifyContext,
    check_id: str,
    tier: int,
    feature: str,
    description: str,
) -> CheckResult | None:
    if ctx.with_runtime:
        return None
    if ctx.strict_runtime:
        return CheckResult(
            check_id=check_id,
            tier=tier,
            feature=feature,
            description=description,
            status="FAIL",
            details="--strict-runtime requires --with-runtime",
        )
    return CheckResult(
        check_id=check_id,
        tier=tier,
        feature=feature,
        description=description,
        status="SKIP",
        details="requires --with-runtime",
    )


# =============================================================================
# TIER 1 — FEATURE COVERAGE (6 features x 5 = 30 checks)
# =============================================================================

# --- T1 F1: Protected Dialogue Integrity ---

@register_check(1, "F1", "t1_f1_dialogue_json_count", f"Exactly {len(PROTECTED_DIALOGUE_STEMS)} *.json dialogue files exist in data/dialogues/")
def check_t1_f1_json_count(ctx: VerifyContext) -> CheckResult:
    d = ctx.root / "data" / "dialogues"
    files = sorted(d.glob("*.json")) if d.is_dir() else []
    expected = len(PROTECTED_DIALOGUE_STEMS)
    ok = len(files) == expected
    return make_result(
        ctx, "t1_f1_dialogue_json_count", 1, "F1", f"Exactly {expected} *.json dialogue files exist in data/dialogues/",
        ok, f"found {len(files)} JSON files (expected {expected})", [f.name for f in files] if not ok else [],
    )


@register_check(1, "F1", "t1_f1_dialogue_md_count", f"Exactly {len(PROTECTED_DIALOGUE_STEMS)} *.md dialogue files exist in data/dialogues_md/")
def check_t1_f1_md_count(ctx: VerifyContext) -> CheckResult:
    d = ctx.root / "data" / "dialogues_md"
    files = sorted(d.glob("*.md")) if d.is_dir() else []
    expected = len(PROTECTED_DIALOGUE_STEMS)
    ok = len(files) == expected
    return make_result(
        ctx, "t1_f1_dialogue_md_count", 1, "F1", f"Exactly {expected} *.md dialogue files exist in data/dialogues_md/",
        ok, f"found {len(files)} Markdown files (expected {expected})", [f.name for f in files] if not ok else [],
    )


@register_check(1, "F1", "t1_f1_dialogue_json_git_clean", "git status confirms zero modifications/additions in data/dialogues/")
def check_t1_f1_json_git_clean(ctx: VerifyContext) -> CheckResult:
    if not ctx.is_git_repo():
        return make_result(ctx, "t1_f1_dialogue_json_git_clean", 1, "F1", "git status confirms zero modifications/additions in data/dialogues/", False, "not a git repository")
    p = ctx.run_git("status", "--porcelain", "--", "data/dialogues")
    lines = [ln for ln in p.stdout.splitlines() if ln.strip()]
    ok = p.returncode == 0 and len(lines) == 0
    return make_result(ctx, "t1_f1_dialogue_json_git_clean", 1, "F1", "git status confirms zero modifications/additions in data/dialogues/", ok, "clean" if ok else f"{len(lines)} dirty path(s)", lines)


@register_check(1, "F1", "t1_f1_dialogue_md_git_clean", "git status confirms zero modifications/additions in data/dialogues_md/")
def check_t1_f1_md_git_clean(ctx: VerifyContext) -> CheckResult:
    if not ctx.is_git_repo():
        return make_result(ctx, "t1_f1_dialogue_md_git_clean", 1, "F1", "git status confirms zero modifications/additions in data/dialogues_md/", False, "not a git repository")
    p = ctx.run_git("status", "--porcelain", "--", "data/dialogues_md")
    lines = [ln for ln in p.stdout.splitlines() if ln.strip()]
    ok = p.returncode == 0 and len(lines) == 0
    return make_result(ctx, "t1_f1_dialogue_md_git_clean", 1, "F1", "git status confirms zero modifications/additions in data/dialogues_md/", ok, "clean" if ok else f"{len(lines)} dirty path(s)", lines)


@register_check(1, "F1", "t1_f1_dialogue_pairing_and_utf8", f"1:1 JSON/MD pairing and valid UTF-8 JSON parse for all {len(PROTECTED_DIALOGUE_STEMS)} dialogues")
def check_t1_f1_pairing_utf8(ctx: VerifyContext) -> CheckResult:
    jdir = ctx.root / "data" / "dialogues"
    mdir = ctx.root / "data" / "dialogues_md"
    jstems = {p.stem for p in jdir.glob("*.json")} if jdir.is_dir() else set()
    mstems = {p.stem for p in mdir.glob("*.md")} if mdir.is_dir() else set()
    ev: list[str] = []
    if jstems != mstems:
        ev.append(f"mismatch: json_only={sorted(jstems - mstems)}, md_only={sorted(mstems - jstems)}")
    for p in sorted(jdir.glob("*.json")) if jdir.is_dir() else []:
        try:
            obj = json.loads(p.read_text(encoding="utf-8"))
            if not obj.get("id") or not obj.get("nodes"):
                ev.append(f"{p.name}: missing id or nodes")
        except Exception as exc:
            ev.append(f"{p.name}: {exc}")
    expected = len(PROTECTED_DIALOGUE_STEMS)
    ok = len(ev) == 0 and len(jstems) == expected
    return make_result(ctx, "t1_f1_dialogue_pairing_and_utf8", 1, "F1", f"1:1 JSON/MD pairing and valid UTF-8 JSON parse for all {expected} dialogues", ok, f"{len(jstems)} paired" if ok else f"{len(ev)} issue(s)", ev)


# --- Helpers for scanning player-visible copy across JSON + Core + Godot ---

def iter_non_dialogue_copy(ctx: VerifyContext, include_godot: bool = True) -> list[tuple[str, str]]:
    """Return [(location_label, string_value)] for all 8 non-dialogue JSONs and C# copy files."""
    cache_key = f"_non_dialogue_copy_{include_godot}"
    if cache_key in ctx._runtime_cache:
        return ctx._runtime_cache[cache_key]
    items: list[tuple[str, str]] = []
    for fname in NON_DIALOGUE_JSON_FILES:
        rel = f"data/{fname}"
        if not ctx.exists(rel):
            continue
        data = ctx.read_json(rel)
        for jpath, sval in walk_json_strings(data):
            if CJK_RE.search(sval) or "—" in sval or "！" in sval or '"' in sval or PURE_MULTIPLIER_RE.fullmatch(sval):
                items.append((f"{rel}:{jpath}", sval))

    cs_files: list[Path] = []
    core_dir = ctx.root / "src" / "Core"
    if core_dir.is_dir():
        for p in sorted(core_dir.rglob("*.cs")):
            if not any(part in ("bin", "obj") for part in p.parts):
                cs_files.append(p)
    if include_godot:
        godot_dir = ctx.root / "src" / "Godot"
        if godot_dir.is_dir():
            for p in sorted(godot_dir.rglob("*.cs")):
                if not any(part in ("bin", "obj") for part in p.parts):
                    cs_files.append(p)

    for p in cs_files:
        rel = p.relative_to(ctx.root).as_posix()
        txt = ctx.read_text(p)
        for line_no, sval, line_text, enc_call in extract_cs_string_literals_detailed(txt):
            if is_player_visible_cs_string(sval, line_text, enc_call):
                items.append((f"{rel}:{line_no}", sval))
    ctx._runtime_cache[cache_key] = items
    return items


# --- T1 F2: Non-Dialogue Copy & Terminology Cleanup (R1) ---

@register_check(1, "F2", "t1_f2_no_ai_buzzwords", "Zero AI buzzwords/cliches/uplifts across 8 non-dialogue JSONs and src/ player copy")
def check_t1_f2_no_ai_buzzwords(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    for loc, val in iter_non_dialogue_copy(ctx):
        hits = detect_ai_buzzwords(val)
        if hits:
            ev.append(f"{loc} -> {hits}: {val[:60]}")
    return make_result(ctx, "t1_f2_no_ai_buzzwords", 1, "F2", "Zero AI buzzwords/cliches/uplifts across 8 non-dialogue JSONs and src/ player copy", len(ev) == 0, f"{len(ev)} hit(s)", ev)


@register_check(1, "F2", "t1_f2_no_em_dash", "Zero prose em-dashes (—/——) in non-dialogue JSONs and src/ player copy")
def check_t1_f2_no_em_dash(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    for loc, val in iter_non_dialogue_copy(ctx):
        hits = detect_em_dash(val, allow_standalone=True)
        if hits:
            ev.append(f"{loc} -> {hits}: {val[:60]}")
    return make_result(ctx, "t1_f2_no_em_dash", 1, "F2", "Zero prose em-dashes (—/——) in non-dialogue JSONs and src/ player copy", len(ev) == 0, f"{len(ev)} hit(s)", ev)


@register_check(1, "F2", "t1_f2_no_redundant_excl", "Zero redundant !/！ in non-dialogue JSONs and Core/Godot player strings")
def check_t1_f2_no_redundant_excl(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    for loc, val in iter_non_dialogue_copy(ctx):
        hits = detect_redundant_excl(val)
        if hits:
            ev.append(f"{loc} -> {hits}: {val[:60]}")
    return make_result(ctx, "t1_f2_no_redundant_excl", 1, "F2", "Zero redundant !/！ in non-dialogue JSONs and Core/Godot player strings", len(ev) == 0, f"{len(ev)} hit(s)", ev)


@register_check(1, "F2", "t1_f2_quotes_and_multiplier_glyph", "Zero mixed ASCII/curly quotes in CJK prose and zero half-width x multipliers")
def check_t1_f2_quotes_and_x(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    for loc, val in iter_non_dialogue_copy(ctx):
        qhits = detect_mixed_quotes(val)
        xhits = detect_half_width_x(val)
        if qhits or xhits:
            ev.append(f"{loc} -> {qhits + xhits}: {val[:60]}")
    return make_result(ctx, "t1_f2_quotes_and_multiplier_glyph", 1, "F2", "Zero mixed ASCII/curly quotes in CJK prose and zero half-width x multipliers", len(ev) == 0, f"{len(ev)} hit(s)", ev)


@register_check(1, "F2", "t1_f2_terminology_and_masthead", "Unified terminology across non-dialogue copy and papers.json retains '青山镇报 · ' prefix")
def check_t1_f2_terminology_masthead(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    for loc, val in iter_non_dialogue_copy(ctx):
        hits = detect_legacy_terms(val)
        if hits:
            ev.append(f"{loc} -> legacy term {hits}: {val[:60]}")
    if ctx.exists("data/papers.json"):
        papers = ctx.read_json("data/papers.json")
        for p in papers:
            sub = p.get("subHeadline", "")
            if not sub.startswith("青山镇报 · ") or not sub.replace("青山镇报 · ", "", 1).strip():
                ev.append(f"data/papers.json day={p.get('day')}: subHeadline missing non-empty text after '青山镇报 · ' prefix ({sub!r})")
    else:
        ev.append("missing data/papers.json")
    return make_result(ctx, "t1_f2_terminology_and_masthead", 1, "F2", "Unified terminology across non-dialogue copy and papers.json retains '青山镇报 · ' prefix", len(ev) == 0, f"{len(ev)} issue(s)", ev)


# --- T1 F3: Primary-Screen Data Folding & Visual Consistency (R2) ---

def _compute_cs_conditional_map(txt: str) -> list[bool]:
    """Single-pass O(N) annotation: True at index i if inside an if/else branch or single-statement if/else."""
    n = len(txt)
    cond = [False] * n
    block_stack: list[bool] = []
    paren_depth = 0
    stmt_is_cond = False
    i = 0
    while i < n:
        c = txt[i]
        if c == "'":
            i += 1
            if i < n and txt[i] == "\\":
                i += 2
            while i < n and txt[i] != "'" and txt[i] != "\n":
                i += 1
            if i < n and txt[i] == "'":
                i += 1
            continue
        if c in ("$", "@", '"'):
            nxt_i = _skip_cs_string_at(txt, i)
            if nxt_i is not None:
                i = nxt_i
                continue
        if paren_depth == 0:
            if (
                txt.startswith("if", i)
                and (i == 0 or not (txt[i - 1].isalnum() or txt[i - 1] == "_"))
                and i + 2 < n
                and not (txt[i + 2].isalnum() or txt[i + 2] == "_")
            ):
                p = i + 2
                while p < n and txt[p].isspace():
                    p += 1
                if p < n and txt[p] == "(":
                    stmt_is_cond = True
            elif (
                txt.startswith("else", i)
                and (i == 0 or not (txt[i - 1].isalnum() or txt[i - 1] == "_"))
                and (i + 4 >= n or not (txt[i + 4].isalnum() or txt[i + 4] == "_"))
            ):
                stmt_is_cond = True
        cond[i] = stmt_is_cond or any(block_stack)
        if c == "(":
            paren_depth += 1
        elif c == ")":
            paren_depth = max(0, paren_depth - 1)
        elif c == "{":
            block_stack.append(stmt_is_cond)
            stmt_is_cond = False
        elif c == "}":
            if block_stack:
                block_stack.pop()
            stmt_is_cond = False
        elif c == ";" and paren_depth == 0:
            stmt_is_cond = False
        i += 1
    return cond


def _check_shop_section_folding(
    txt: str,
    label: str,
    bool_stem_re: str,
    box_stem_re: str,
    cond_map: list[bool] | None = None,
) -> str | None:
    """Verify per-section collapsed/visibility gating and reject unconditional Visible = true."""
    if cond_map is None:
        cond_map = _compute_cs_conditional_map(txt)

    # Accept collapsed-by-default bool: `bool _xExpanded;` or `bool _xExpanded = false;` or `bool _xCollapsed = true;`
    has_bool = bool(
        re.search(rf"\bbool\s+{bool_stem_re}(?:Expanded|Open)\b(?:\s*=\s*false)?\s*;", txt)
        or re.search(rf"\bbool\s+{bool_stem_re}Collapsed\s*=\s*true\s*;", txt)
    )
    # Accept visibility gating on the section container: `.Visible = false;` or `.Visible = _...;` or `{ ..., Visible = false }`
    has_vis_gate = bool(
        re.search(rf"\b{box_stem_re}\w*\s*\.\s*Visible\s*=\s*(?:false\b|!|_\w+)", txt)
        or re.search(rf"\b{box_stem_re}\w*\s*=\s*new\b[^{{;]*\{{[^}}]*\bVisible\s*=\s*false\b", txt, re.S)
    )
    # Reject ANY unconditional `.Visible = true` or `{ Visible = true }` outside if/else conditional branches,
    # even if `{ Visible = false }` was set during Build()!
    for m in re.finditer(rf"\b{box_stem_re}\w*\s*\.\s*Visible\s*=\s*true\b", txt):
        if not cond_map[m.start()]:
            return f"{label}: section container has unconditional Visible = true outside conditional/boolean gating"
    for m in re.finditer(rf"\b{box_stem_re}\w*\s*=\s*new\b[^{{;]*\{{[^}}]*\bVisible\s*=\s*true\b", txt, re.S):
        if not cond_map[m.start()]:
            return f"{label}: section container initialized with Visible = true"
    if not (has_bool or has_vis_gate):
        return f"{label}: missing collapsed-by-default bool or visibility gating"
    return None


@register_check(1, "F3", "t1_f3_shopview_folding_toggles", "ShopView defines HudTelemetryToggle, RackCommToggle, RackMemorialToggle, TradeDetailToggle and folds primary lists")
def check_t1_f3_shopview_folding(ctx: VerifyContext) -> CheckResult:
    rel = "src/Godot/Views/ShopView.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t1_f3_shopview_folding_toggles", 1, "F3", "ShopView defines folding toggles and folds primary lists", False, f"missing {rel}")
    txt = strip_cs_comments(ctx.read_text(rel))
    cond_map = _compute_cs_conditional_map(txt)
    ev: list[str] = []
    for name in ("HudTelemetryToggle", "RackCommToggle", "RackMemorialToggle", "TradeDetailToggle"):
        if f'"{name}"' not in txt:
            ev.append(f"{rel}: missing Name=\"{name}\"")

    section_specs = (
        ("HudTelemetry", r"_(?:hud|telemetry)\w*", r"_(?:hud|telemetry)\w*(?:Popover|Drawer|Panel|Box|Body)"),
        ("RackComm", r"_(?:rackComm|comm)\w*", r"_(?:rackComm\w*(?:Flow|Drawer|Panel|Body)|comm(?:Flow|Drawer|Body))"),
        ("RackMemorial", r"_(?:rackMemorial|memorial)\w*", r"_(?:rackMemorial\w*(?:Flow|Drawer|Panel|Body)|memorial(?:Flow|Drawer|Body))"),
        ("TradeDetail", r"_(?:tradeDetail|tradeBreakdown)\w*", r"_(?:tradeDetail|tradeBreakdown)\w*(?:Drawer|Panel|Box|Body|Section|Container)"),
    )
    for label, bool_re, box_re in section_specs:
        err = _check_shop_section_folding(txt, label, bool_re, box_re, cond_map=cond_map)
        if err:
            ev.append(f"{rel}: {err}")
    # G-01: When PlayTradeFx is present, transient stamp/fly nodes must stay at ZIndex < 40 and ResetSceneState must clear them
    if "PlayTradeFx" in txt:
        if re.search(r"\bZIndex\s*=\s*(?:4\d|[5-9]\d|\d{3,})", txt):
            ev.append(f"{rel}: PlayTradeFx assigns ZIndex >= 40 above modal overlays")
        rst_body = extract_cs_method_body(txt, r"\bvoid\s+ResetSceneState\s*\([^)]*\)") or ""
        if "ClearTradeFx" not in rst_body and "_stampFx" not in rst_body:
            ev.append(f"{rel}: ResetSceneState() does not clear transient trade stamp/fly FX")
    return make_result(ctx, "t1_f3_shopview_folding_toggles", 1, "F3", "ShopView defines HudTelemetryToggle, RackCommToggle, RackMemorialToggle, TradeDetailToggle and folds primary lists", len(ev) == 0, f"{len(ev)} gap(s)", ev)


@register_check(1, "F3", "t1_f3_hud_popover_close_paths", "ShopView HUD telemetry popover provides Esc, re-click, and outside-click close paths")
def check_t1_f3_hud_popover_close(ctx: VerifyContext) -> CheckResult:
    rel = "src/Godot/Views/ShopView.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t1_f3_hud_popover_close_paths", 1, "F3", "ShopView HUD telemetry popover provides close paths", False, f"missing {rel}")
    txt = strip_cs_comments(ctx.read_text(rel))
    ev: list[str] = []
    if '"HudTelemetryToggle"' not in txt:
        ev.append(f"{rel}: missing HudTelemetryToggle")
    if not re.search(r"Key\.Escape", txt):
        ev.append(f"{rel}: missing Key.Escape close handling")
    if not re.search(r"(?:HasPoint|GetGlobalRect\(\)\.HasPoint|InputEventMouseButton)", txt):
        ev.append(f"{rel}: missing click-outside hit test for HUD popover")
    return make_result(ctx, "t1_f3_hud_popover_close_paths", 1, "F3", "ShopView HUD telemetry popover provides Esc, re-click, and outside-click close paths", len(ev) == 0, f"{len(ev)} gap(s)", ev)


@register_check(1, "F3", "t1_f3_titleview_uncluttered_continue", "TitleView keeps ContinueButton uncluttered without dumping multi-field save metadata flatly inside button")
def check_t1_f3_titleview_uncluttered(ctx: VerifyContext) -> CheckResult:
    rel = "src/Godot/Views/TitleView.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t1_f3_titleview_uncluttered_continue", 1, "F3", "TitleView keeps ContinueButton uncluttered", False, f"missing {rel}")
    txt = strip_cs_comments(ctx.read_text(rel))
    ev: list[str] = []

    # Detect any child label attached to _continueBtn that receives saveSummary directly
    m_sig = re.search(r"void\s+SetSaveState\s*\(([^)]*)\)", txt, re.S)
    summary_param = "saveSummary"
    if m_sig:
        params = split_cs_args(m_sig.group(1))
        if len(params) >= 2:
            toks = params[1].strip().split()
            if toks:
                summary_param = toks[-1]

    children_of: dict[str, set[str]] = {}
    for parent, child in re.findall(r"(\w+)\s*\.\s*AddChild\s*\(\s*(\w+)\s*\)", txt):
        children_of.setdefault(parent, set()).add(child)
    target_set = {"_continueBtn"}
    queue = ["_continueBtn"]
    while queue:
        cur = queue.pop()
        for ch in children_of.get(cur, ()):
            if ch not in target_set:
                target_set.add(ch)
                queue.append(ch)
    targets = sorted(target_set)
    for target in targets:
        # Match direct assignment `target.Text = ... saveSummary ...;` (ternary/direct/interpolated),
        # while allowing compact day-badge extraction helpers or independent `第N日` badges.
        for m_assign in re.finditer(rf"\b{re.escape(target)}\s*\.\s*Text\s*=\s*([^;]+);", txt, re.S):
            rhs = m_assign.group(1)
            # Flag if summary_param is directly assigned (e.g., `? saveSummary :` or `= saveSummary` or `$"{saveSummary}"`)
            # without being passed into a compact extractor call like `FormatDayBadge(saveSummary)`
            if re.search(rf"(?<![A-Za-z0-9_]){re.escape(summary_param)}(?![A-Za-z0-9_])", rhs):
                # Strip helper calls `Foo(saveSummary)` to check if saveSummary is also used directly
                rhs_no_calls = re.sub(rf"\b\w+\s*\([^)]*\b{re.escape(summary_param)}\b[^)]*\)", "", rhs)
                if re.search(rf"(?<![A-Za-z0-9_]){re.escape(summary_param)}(?![A-Za-z0-9_])", rhs_no_calls):
                    ev.append(f"{rel}: {target}.Text dumps multi-field {summary_param} directly inside _continueBtn")
    return make_result(ctx, "t1_f3_titleview_uncluttered_continue", 1, "F3", "TitleView keeps ContinueButton uncluttered without dumping multi-field save metadata flatly inside button", len(ev) == 0, f"{len(ev)} issue(s)", ev)


@register_check(1, "F3", "t1_f3_endingview_detail_toggle", "EndingView defines EndingEpilogueToggle and EndingMemorialToggle gating collapsed drawers and 0-memorial hiding")
def check_t1_f3_endingview_toggle(ctx: VerifyContext) -> CheckResult:
    rel = "src/Godot/Views/EndingView.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t1_f3_endingview_detail_toggle", 1, "F3", "EndingView defines EndingEpilogueToggle and EndingMemorialToggle", False, f"missing {rel}")
    txt = strip_cs_comments(ctx.read_text(rel))
    ev: list[str] = []
    for name in ("EndingEpilogueToggle", "EndingMemorialToggle"):
        if f'"{name}"' not in txt:
            ev.append(f'{rel}: missing Name="{name}"')
    has_collapsed = (
        "SetDrawersExpanded(false, false)" in txt
        or "SetDrawersExpanded(epilogueExpanded: false, memorialExpanded: false)" in txt
        or ("Visible = false" in txt and ("EndingEpilogueDrawer" in txt or "EndingMemorialSection" in txt))
    )
    if not has_collapsed:
        ev.append(f"{rel}: missing collapsed-by-default drawer gating")
    has_zero_mem = (
        "memorials.Count == 0" in txt
        or "MemorialItems.Count == 0" in txt
        or "memorials.Count > 0" in txt
        or ("memorials.Count" in txt and "_memorialCount > 0" in txt)
    )
    if not has_zero_mem:
        ev.append(f"{rel}: missing conditional 0-memorial toggle hiding")
    return make_result(
        ctx,
        "t1_f3_endingview_detail_toggle",
        1,
        "F3",
        "EndingView defines EndingEpilogueToggle and EndingMemorialToggle gating collapsed drawers and 0-memorial hiding",
        len(ev) == 0,
        "found" if not ev else f"{len(ev)} gap(s)",
        ev,
    )


def _has_mail_accordion_state(ov_stripped: str) -> bool:
    return bool(
        re.search(
            r"(?:HashSet<string>|Dictionary<string,\s*bool>|bool)\s+_?\w*(?:mail|letter|expand|open|fold|collapse)\w*",
            ov_stripped,
            re.I,
        )
    )


@register_check(1, "F3", "t1_f3_overlays_mail_accordion", "OverlaysView PaperAndMail folds read letters behind interactive accordion headers")
def check_t1_f3_overlays_mail_accordion(ctx: VerifyContext) -> CheckResult:
    rel = "src/Godot/Views/OverlaysView.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t1_f3_overlays_mail_accordion", 1, "F3", "OverlaysView PaperAndMail folds read letters", False, f"missing {rel}")
    txt = strip_cs_comments(ctx.read_text(rel))
    has_fold_state = _has_mail_accordion_state(txt)
    has_accordion_glyph = ("▸" in txt and "▾" in txt) or bool(re.search(r"(?:Mail|Letter)\w*(?:Toggle|Header|Accordion)", txt))
    ok = has_fold_state and has_accordion_glyph
    ev = [] if ok else [f"{rel}: PaperAndMail lacks read-letter accordion state/toggle"]
    return make_result(ctx, "t1_f3_overlays_mail_accordion", 1, "F3", "OverlaysView PaperAndMail folds read letters behind interactive accordion headers", ok, "accordion present" if ok else "unfolded mail stack", ev)


# --- T1 F4: Iconization, Contrast & No-Explanation UI (R3) ---

@register_check(1, "F4", "t1_f4_shopicons_system_present", "src/Godot/Views/ShopIcons.cs exists with ShopIconKind, DrawIcon, and icon button/chip helpers")
def check_t1_f4_shopicons(ctx: VerifyContext) -> CheckResult:
    rel = "src/Godot/Views/ShopIcons.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t1_f4_shopicons_system_present", 1, "F4", "ShopIcons.cs exists with vector icon API", False, f"missing {rel}", [f"{rel} does not exist"])
    txt = strip_cs_comments(ctx.read_text(rel))
    ev: list[str] = []
    if "enum ShopIconKind" not in txt and "enum HudIconKind" not in txt:
        ev.append(f"{rel}: missing ShopIconKind enum")
    if "DrawIcon(" not in txt:
        ev.append(f"{rel}: missing DrawIcon method")
    if not re.search(r"(?:IconButton|MakeIconButton|CreateIconButton)", txt):
        ev.append(f"{rel}: missing icon button helper")
    return make_result(ctx, "t1_f4_shopicons_system_present", 1, "F4", "src/Godot/Views/ShopIcons.cs exists with ShopIconKind, DrawIcon, and icon button/chip helpers", len(ev) == 0, f"{len(ev)} gap(s)", ev)


@register_check(1, "F4", "t1_f4_avg_quick_strip_iconized", "AVG quick strip uses icon buttons with TooltipText for QuickLog/Auto/Fast/Hide/Save")
def check_t1_f4_avg_quick_strip(ctx: VerifyContext) -> CheckResult:
    rel = "src/Godot/Views/ShopView.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t1_f4_avg_quick_strip_iconized", 1, "F4", "AVG quick strip uses icon buttons + TooltipText", False, f"missing {rel}")
    txt = strip_cs_comments(ctx.read_text(rel))
    ev: list[str] = []
    for name in ("QuickLogButton", "QuickAutoButton", "QuickFastButton", "QuickHideButton", "QuickSaveButton"):
        if f'"{name}"' not in txt:
            ev.append(f"{rel}: missing {name}")
    if re.search(r'MakeQuickBtn\(\s*"(?:记录|自动|快进|隐藏|存档)"\s*\)', txt):
        ev.append(f"{rel}: text-only MakeQuickBtn calls still present")
    if "TooltipText" not in txt:
        ev.append(f"{rel}: missing TooltipText on AVG quick strip")
    return make_result(ctx, "t1_f4_avg_quick_strip_iconized", 1, "F4", "AVG quick strip uses icon buttons with TooltipText for QuickLog/Auto/Fast/Hide/Save", len(ev) == 0, f"{len(ev)} gap(s)", ev)


def _strip_accessibility_and_tooltip(stripped_cs: str) -> str:
    """Replace AccessibilityName = <expr> and TooltipText = <expr> assignments with spaces (preserving newlines)."""
    chars = list(stripped_cs)
    n = len(stripped_cs)
    for m in re.finditer(r"\b(?:AccessibilityName|TooltipText)\s*=\s*", stripped_cs):
        p = m.end()
        pd = bd = brd = 0
        while p < n:
            c = stripped_cs[p]
            if c in ("$", "@", '"'):
                nxt_p = _skip_cs_string_at(stripped_cs, p)
                if nxt_p is not None:
                    p = nxt_p
                    continue
            if c == "'":
                p += 1
                if p < n and stripped_cs[p] == "\\":
                    p += 2
                while p < n and stripped_cs[p] != "'" and stripped_cs[p] != "\n":
                    p += 1
                if p < n and stripped_cs[p] == "'":
                    p += 1
                continue
            if c == "(":
                pd += 1
            elif c == ")":
                pd = max(0, pd - 1)
            elif c == "[":
                bd += 1
            elif c == "]":
                bd = max(0, bd - 1)
            elif c == "{":
                brd += 1
            elif c == "}":
                if brd == 0 and pd == 0 and bd == 0:
                    break
                brd = max(0, brd - 1)
            elif c in (",", ";") and pd == 0 and bd == 0 and brd == 0:
                break
            p += 1
        for k in range(m.start(), p):
            if chars[k] != "\n":
                chars[k] = " "
    return "".join(chars)


def _find_visual_caption_hits(txt_stripped: str, caption: str, method_sig_re: str) -> list[int]:
    """Find line numbers where caption is drawn visually (DrawString, target method body, or Text = ...),
    excluding AccessibilityName and TooltipText."""
    no_a11y = _strip_accessibility_and_tooltip(txt_stripped)
    hit_lines: set[int] = set()

    # 1. Any DrawString(...) call containing caption
    for m_ds in re.finditer(r"\bDrawString\s*\(", no_a11y):
        res = extract_balanced_delims(no_a11y, m_ds.end() - 1, "(", ")")
        if res is not None and caption in res[0]:
            for ln_no, val, _ in extract_cs_string_literals(res[0]):
                if caption in val:
                    base_line = no_a11y[: m_ds.start()].count("\n")
                    hit_lines.add(base_line + ln_no)

    # 2. Inside target visual draw method (e.g., DrawEnvelope or _Draw)
    m_meth = re.search(method_sig_re, no_a11y, re.S)
    if m_meth:
        body = extract_cs_method_body(no_a11y, method_sig_re)
        if body is not None:
            brace_pos = no_a11y.find("{", m_meth.end())
            base_line = no_a11y[:brace_pos].count("\n") if brace_pos >= 0 else 0
            for ln_no, val, _ in extract_cs_string_literals(body):
                if caption in val:
                    hit_lines.add(base_line + ln_no)

    # 3. Direct .Text = ... assignment
    for m_txt in re.finditer(r"(?<![A-Za-z0-9_])Text\s*=\s*[^;,\}]+", no_a11y):
        for ln_no, val, _ in extract_cs_string_literals(m_txt.group(0)):
            if caption in val:
                base_line = no_a11y[: m_txt.start()].count("\n")
                hit_lines.add(base_line + ln_no)

    return sorted(hit_lines)


@register_check(1, "F4", "t1_f4_explanatory_captions_removed", "Explanatory captions removed from MorningCounter, TrashBin, CounterSlot, modal Close, and SaveLoad prefixes")
def check_t1_f4_captions_removed(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []

    # 1. MorningCounterView.cs: visual '来信' caption (excluding AccessibilityName / TooltipText)
    mc_rel = "src/Godot/Views/MorningCounterView.cs"
    if not ctx.exists(mc_rel):
        ev.append(f"missing {mc_rel}")
    else:
        mc_txt = strip_cs_comments(ctx.read_text(mc_rel))
        for ln in _find_visual_caption_hits(mc_txt, "来信", r"\bvoid\s+DrawEnvelope\s*\([^)]*\)"):
            ev.append(f"{mc_rel}:{ln}: envelope draws '来信' caption")

    # 2. TrashBinControl.cs: visual '废品筐' caption (excluding AccessibilityName / TooltipText)
    tb_rel = "src/Godot/Views/TrashBinControl.cs"
    if not ctx.exists(tb_rel):
        ev.append(f"missing {tb_rel}")
    else:
        tb_txt = strip_cs_comments(ctx.read_text(tb_rel))
        for ln in _find_visual_caption_hits(tb_txt, "废品筐", r"\boverride\s+void\s+_Draw\s*\(\s*\)"):
            ev.append(f"{tb_rel}:{ln}: TrashBin draws static '废品筐' caption")

    # 3. CounterSlotControl.cs: '空' caption (statusTag, .Text = "空", or multi-line DrawString)
    cs_rel = "src/Godot/Views/CounterSlotControl.cs"
    if not ctx.exists(cs_rel):
        ev.append(f"missing {cs_rel}")
    else:
        cs_txt = strip_cs_comments(ctx.read_text(cs_rel))
        no_a11y_cs = _strip_accessibility_and_tooltip(cs_txt)
        cs_lines: set[int] = set()
        for i, line in enumerate(no_a11y_cs.splitlines(), 1):
            if re.search(r'statusTag\s*=\s*"空"', line):
                cs_lines.add(i)
        for m_txt in re.finditer(r"(?<![A-Za-z0-9_])Text\s*=\s*[^;,\}]+", no_a11y_cs):
            for ln_no, val, _ in extract_cs_string_literals(m_txt.group(0)):
                if val.strip() == "空":
                    cs_lines.add(no_a11y_cs[: m_txt.start()].count("\n") + ln_no)
        for m_ds in re.finditer(r"\bDrawString\s*\(", no_a11y_cs):
            res = extract_balanced_delims(no_a11y_cs, m_ds.end() - 1, "(", ")")
            if res is not None:
                for ln_no, val, _ in extract_cs_string_literals(res[0]):
                    if val.strip() == "空":
                        cs_lines.add(no_a11y_cs[: m_ds.start()].count("\n") + ln_no)
        for ln in sorted(cs_lines):
            ev.append(f"{cs_rel}:{ln}: CounterSlot draws '空' caption")

    # 4. Modal Close buttons (excluding TooltipText/AccessibilityName; catches "关闭", $"关闭", "× 关闭") & SaveLoad prefixes
    for rel, msg in (
        ("src/Godot/Views/OverlaysView.cs", "OverlaysView uses text '关闭' button"),
        ("src/Godot/Views/SettingsView.cs", "SettingsView uses text '关闭' button"),
        ("src/Godot/Views/SaveLoadView.cs", "SaveLoadView uses text '关闭' button"),
    ):
        if not ctx.exists(rel):
            ev.append(f"missing {rel}")
            continue
        no_a11y = _strip_accessibility_and_tooltip(strip_cs_comments(ctx.read_text(rel)))
        for m_txt in re.finditer(r"(?<![A-Za-z0-9_])Text\s*=\s*[^;,\}]+", no_a11y):
            for ln_no, val, _ in extract_cs_string_literals(m_txt.group(0)):
                if "关闭" in val:
                    ln = no_a11y[: m_txt.start()].count("\n") + ln_no
                    ev.append(f"{rel}:{ln}: {msg}")

    sl_rel = "src/Godot/Views/SaveLoadView.cs"
    if ctx.exists(sl_rel):
        sl_txt = strip_cs_comments(ctx.read_text(sl_rel))
        for i, line in enumerate(sl_txt.splitlines(), 1):
            if re.search(r'\$"(?:货架|留念)\s*\{', line):
                ev.append(f"{sl_rel}:{i}: SaveLoadView uses '货架 '/'留念 ' text prefixes")
    return make_result(ctx, "t1_f4_explanatory_captions_removed", 1, "F4", "Explanatory captions removed from MorningCounter, TrashBin, CounterSlot, modal Close, and SaveLoad prefixes", len(ev) == 0, f"{len(ev)} caption(s) remaining", ev)


def _check_fg_contrast(
    ev: list[str],
    loc_label: str,
    expr: str,
    bg_rgb: tuple[float, float, float],
    bg_label: str,
    tcolors: dict[str, tuple[float, float, float, float]],
    locs: dict[str, tuple[float, float, float, float]] | None = None,
    local_exprs: dict[str, str] | None = None,
) -> None:
    for branch, rgba in resolve_cs_color_branches_rgba(expr, tcolors, locs, local_exprs):
        if rgba is None:
            ev.append(f"{loc_label}: unresolved color '{branch}'")
            continue
        if rgba[3] < 0.85:
            ev.append(f"{loc_label}: foreground alpha {rgba[3]:.2f} < 0.85 ({branch})")
            continue
        fg_rgb = alpha_composite(rgba, bg_rgb) if rgba[3] < 1.0 else (rgba[0], rgba[1], rgba[2])
        cr = contrast_ratio(fg_rgb, bg_rgb)
        if cr < 4.5:
            ev.append(f"{loc_label} contrast {cr:.2f}:1 < 4.5:1 ({branch} on {bg_label})")


def _check_inline_tab_style_contrast(
    ev: list[str],
    loc_prefix: str,
    block: str,
    is_if_block: bool,
    tcolors: dict[str, tuple[float, float, float, float]],
    locs: dict[str, tuple[float, float, float, float]],
    lexprs: dict[str, str],
    require_normal_bg: bool = True,
    default_bg: tuple[float, float, float, float] | None = None,
) -> bool:
    """Verify inline tab stylebox normal/hover/pressed backgrounds against font_*_color overrides.
    Returns True if at least one contrast assertion was performed (or a concrete resolution/alpha failure was emitted)."""
    stage_bg = tcolors.get("ShopTheme.StageBg", (0.965, 0.937, 0.886, 1.0))[:3]

    def resolve_box_bg(slot: str) -> tuple[bool, tuple[float, float, float, float] | None]:
        m_mk = re.search(rf'AddThemeStyleboxOverride\s*\(\s*"{slot}"\s*,\s*ShopTheme\.MakeBox\s*\(', block)
        if not m_mk:
            return False, None
        mk_res = extract_balanced_delims(block, m_mk.end() - 1, "(", ")")
        if mk_res is None:
            ev.append(f"{loc_prefix} unclosed {slot} MakeBox call")
            return True, None
        mk_args = split_cs_args(mk_res[0])
        if not mk_args:
            ev.append(f"{loc_prefix} empty {slot} MakeBox args")
            return True, None
        bg_expr = expand_cs_color_branches(mk_args[0])[0] if (not is_if_block and "?" in mk_args[0]) else mk_args[0]
        parsed = resolve_cs_color_rgba(bg_expr, tcolors, locs)
        if parsed is None:
            ev.append(f"{loc_prefix} unresolved {slot} bg '{bg_expr}'")
        return True, parsed

    found_normal, bg_rgba = resolve_box_bg("normal")
    if not found_normal:
        if "activeBg" in locs:
            bg_rgba = locs["activeBg"]
        elif default_bg is not None:
            bg_rgba = default_bg
        elif require_normal_bg:
            ev.append(f"{loc_prefix} active background color not found")
            return True

    found_hover, hover_rgba = resolve_box_bg("hover")
    if not found_hover:
        if "activeHoverBg" in locs:
            hover_rgba = locs["activeHoverBg"]
        elif "hoverBg" in locs:
            hover_rgba = locs["hoverBg"]
        else:
            hover_rgba = bg_rgba

    found_pressed, pressed_rgba = resolve_box_bg("pressed")
    if not found_pressed:
        pressed_rgba = bg_rgba

    def to_eff_rgb(rgba: tuple[float, float, float, float] | None, label: str) -> tuple[float, float, float] | None:
        if rgba is None:
            return None
        if rgba[3] < 0.85:
            ev.append(f"{loc_prefix} {label} alpha {rgba[3]:.2f} < 0.85")
            return None
        return alpha_composite(rgba, stage_bg) if rgba[3] < 1.0 else rgba[:3]

    bg_rgb = to_eff_rgb(bg_rgba, "activeBg")
    hover_rgb = to_eff_rgb(hover_rgba, "hoverBg")
    pressed_rgb = to_eff_rgb(pressed_rgba, "pressedBg")

    checked = False
    for m_ov in re.finditer(r"AddThemeColorOverride\s*\(", block):
        res = extract_balanced_delims(block, m_ov.end() - 1, "(", ")")
        if res is None:
            continue
        args = split_cs_args(res[0])
        if len(args) >= 2:
            prop = args[0].strip().strip('"')
            if prop in ("font_color", "font_pressed_color", "font_hover_color"):
                checked = True
                if prop == "font_hover_color":
                    t_bg, t_lbl = hover_rgb, "hoverBg"
                elif prop == "font_pressed_color":
                    t_bg, t_lbl = pressed_rgb, "pressedBg"
                else:
                    t_bg, t_lbl = bg_rgb, "activeBg"
                if t_bg is None:
                    continue
                fg_expr = expand_cs_color_branches(args[1])[0] if (not is_if_block and "?" in args[1]) else args[1]
                _check_fg_contrast(
                    ev,
                    f"{loc_prefix} {prop}",
                    fg_expr,
                    t_bg,
                    t_lbl,
                    tcolors,
                    locs,
                    lexprs,
                )
    return checked


def _check_apply_mode_tab_style(
    ctx: VerifyContext,
    ev: list[str],
    caller_rel: str,
    caller_label: str,
    caller_method: str,
    caller_locs: dict[str, tuple[float, float, float, float]],
    tcolors: dict[str, tuple[float, float, float, float]],
) -> bool:
    """If caller_method delegates to ApplyModeTabStyle(...), verify all active calls against ShopIcons.ApplyModeTabStyle."""
    calls = list(re.finditer(r"\bApplyModeTabStyle\s*\(", caller_method))
    if not calls:
        return False

    si_rel = "src/Godot/Views/ShopIcons.cs"
    if not ctx.exists(si_rel):
        ev.append(f"{caller_rel}: {caller_label} delegates to ApplyModeTabStyle but {si_rel} is missing")
        return True
    si_txt = strip_cs_comments(ctx.read_text(si_rel))
    amt_body = extract_cs_method_body(si_txt, r"void\s+ApplyModeTabStyle\b[^)]*\)")
    if amt_body is None:
        ev.append(f"{si_rel}: ApplyModeTabStyle method not found")
        return True
    m_act = re.search(r"\bif\s*\(\s*active\s*\)\s*\{", amt_body)
    act_res = extract_balanced_delims(amt_body, m_act.end() - 1, "{", "}") if m_act else None
    if act_res is None:
        ev.append(f"{si_rel}: ApplyModeTabStyle active block not found")
        return True
    block = act_res[0]
    si_locs, si_lexprs = collect_local_colors(block, tcolors)
    stage_bg = tcolors.get("ShopTheme.StageBg", (0.965, 0.937, 0.886, 1.0))[:3]

    checked_active_call = False
    for call_idx, m_call in enumerate(calls, 1):
        res = extract_balanced_delims(caller_method, m_call.end() - 1, "(", ")")
        if res is None:
            ev.append(f"{caller_rel}: unclosed ApplyModeTabStyle call #{call_idx} in {caller_label}")
            checked_active_call = True
            continue
        args = split_cs_args(res[0])
        if args:
            a0 = args[0].strip()
            if a0 == "false" or re.fullmatch(r"active\s*:\s*false", a0):
                continue

        checked_active_call = True
        active_bg_expr: str | None = None
        active_hover_expr: str | None = None
        for idx, a in enumerate(args):
            m_named = re.match(r"(\w+)\s*:\s*(.+)", a, re.S)
            if m_named:
                k, v = m_named.group(1), m_named.group(2).strip()
                if k == "activeBg":
                    active_bg_expr = v
                elif k == "activeHoverBg":
                    active_hover_expr = v
            else:
                if idx == 1:
                    active_bg_expr = a.strip()
                elif idx == 2:
                    active_hover_expr = a.strip()

        bg_rgba: tuple[float, float, float, float] | None = None
        if active_bg_expr and active_bg_expr != "null":
            bg_rgba = resolve_cs_color_rgba(active_bg_expr, tcolors, caller_locs)
            if bg_rgba is None:
                ev.append(f"{caller_rel}: {caller_label} call #{call_idx} unresolved activeBg '{active_bg_expr}'")
                continue
        elif "bg" in si_locs:
            bg_rgba = si_locs["bg"]
        else:
            m_def = re.search(r"\bvar\s+bg\s*=\s*activeBg\s*\?\?\s*([^;]+);", block)
            if m_def:
                bg_rgba = resolve_cs_color_rgba(m_def.group(1), tcolors, si_locs)
        if bg_rgba is None:
            ev.append(f"{caller_rel}: {caller_label} call #{call_idx} active background color not resolved")
            continue

        if bg_rgba[3] < 0.85:
            ev.append(f"{caller_rel}: {caller_label} call #{call_idx} activeBg alpha {bg_rgba[3]:.2f} < 0.85")
            continue

        hover_rgba = bg_rgba
        if active_hover_expr and active_hover_expr != "null":
            hr = resolve_cs_color_rgba(active_hover_expr, tcolors, caller_locs)
            if hr is None:
                ev.append(f"{caller_rel}: {caller_label} call #{call_idx} unresolved activeHoverBg '{active_hover_expr}'")
                continue
            hover_rgba = hr
        elif "hover" in si_locs:
            hover_rgba = si_locs["hover"]
        else:
            m_hov = re.search(r"\bvar\s+hover\s*=\s*activeHoverBg\s*\?\?\s*([^;]+);", block)
            if m_hov:
                hov_tok = m_hov.group(1).strip()
                if hov_tok != "bg":
                    hr = resolve_cs_color_rgba(hov_tok, tcolors, si_locs)
                    if hr is not None:
                        hover_rgba = hr

        if hover_rgba[3] < 0.85:
            ev.append(f"{caller_rel}: {caller_label} call #{call_idx} activeHoverBg alpha {hover_rgba[3]:.2f} < 0.85")
            continue

        bg_rgb = alpha_composite(bg_rgba, stage_bg) if bg_rgba[3] < 1.0 else bg_rgba[:3]
        hover_rgb = alpha_composite(hover_rgba, stage_bg) if hover_rgba[3] < 1.0 else hover_rgba[:3]
        checked_ov = 0
        for m_ov in re.finditer(r"AddThemeColorOverride\s*\(", block):
            ov_res = extract_balanced_delims(block, m_ov.end() - 1, "(", ")")
            if ov_res is None:
                continue
            ov_args = split_cs_args(ov_res[0])
            if len(ov_args) >= 2:
                prop = ov_args[0].strip().strip('"')
                if prop in ("font_color", "font_pressed_color", "font_hover_color"):
                    checked_ov += 1
                    target_bg = hover_rgb if prop == "font_hover_color" else bg_rgb
                    _check_fg_contrast(
                        ev,
                        f"{caller_rel}->{si_rel}: {caller_label} {prop}",
                        ov_args[1],
                        target_bg,
                        "activeHoverBg" if prop == "font_hover_color" else "activeBg",
                        tcolors,
                        si_locs,
                        si_lexprs,
                    )
        if checked_ov == 0:
            ev.append(f"{si_rel}: ApplyModeTabStyle active block has no font_color contrast overrides")

    if not checked_active_call:
        ev.append(f"{caller_rel}: {caller_label} only invokes ApplyModeTabStyle(false), never active styling")
    return True


@register_check(1, "F4", "t1_f4_primary_contrast_fixes", "WCAG >= 4.5:1 fixed for ShopView _speakerNameLabel and SaveLoadView active mode tab")
def check_t1_f4_primary_contrast(ctx: VerifyContext) -> CheckResult:
    theme_rel = "src/Godot/ShopTheme.cs"
    shop_rel = "src/Godot/Views/ShopView.cs"
    save_rel = "src/Godot/Views/SaveLoadView.cs"
    if not (ctx.exists(theme_rel) and ctx.exists(shop_rel) and ctx.exists(save_rel)):
        return make_result(ctx, "t1_f4_primary_contrast_fixes", 1, "F4", "Primary contrast fixes verified", False, "missing ShopTheme/ShopView/SaveLoadView")

    tcolors = parse_theme_colors(ctx.read_text(theme_rel))
    ev: list[str] = []

    # 1. ShopView.cs _speakerNameLabel vs AvgNameplateBg (supports multi-line calls & local color vars)
    shop_txt = strip_cs_comments(ctx.read_text(shop_rel))
    avg_bg_rgba = tcolors["AvgNameplateBg"]
    avg_bg = (avg_bg_rgba[0], avg_bg_rgba[1], avg_bg_rgba[2])
    avg_method = extract_cs_method_body(shop_txt, r"void\s+SetAvgBoxContent\b[^)]*\)") or shop_txt
    shop_locs, shop_lexprs = collect_local_colors(avg_method, tcolors)
    found_speaker_override = False
    for m_ov in re.finditer(r"_speakerNameLabel\s*\.\s*AddThemeColorOverride\s*\(", shop_txt):
        res = extract_balanced_delims(shop_txt, m_ov.end() - 1, "(", ")")
        if res is None:
            ev.append(f"{shop_rel}: unclosed _speakerNameLabel.AddThemeColorOverride")
            continue
        args = split_cs_args(res[0])
        if len(args) >= 2 and args[0].strip() == '"font_color"':
            found_speaker_override = True
            line_no = shop_txt[: m_ov.start()].count("\n") + 1
            _check_fg_contrast(
                ev,
                f"{shop_rel}:{line_no} _speakerNameLabel",
                args[1],
                avg_bg,
                "AvgNameplateBg",
                tcolors,
                shop_locs,
                shop_lexprs,
            )
    if not found_speaker_override:
        ev.append(f"{shop_rel}: _speakerNameLabel font_color override not found")

    # 2. SaveLoadView.cs StyleModeTab active colors vs activeBg (inline block or ShopIcons.ApplyModeTabStyle delegation)
    save_txt = strip_cs_comments(ctx.read_text(save_rel))
    tab_method = extract_cs_method_body(save_txt, r"void\s+StyleModeTab\b[^)]*\)")
    if tab_method is not None:
        locs, lexprs = collect_local_colors(tab_method, tcolors)
        m_act = re.search(r"\bif\s*\(\s*active\s*\)\s*\{", tab_method)
        block_res = extract_balanced_delims(tab_method, m_act.end() - 1, "{", "}") if m_act else None
        if block_res is not None:
            block = block_res[0]
            b_locs, b_lexprs = collect_local_colors(block, tcolors)
            locs.update(b_locs)
            lexprs.update(b_lexprs)
            if not _check_inline_tab_style_contrast(
                ev,
                f"{save_rel}: StyleModeTab",
                block,
                is_if_block=True,
                tcolors=tcolors,
                locs=locs,
                lexprs=lexprs,
                require_normal_bg=True,
            ):
                ev.append(f"{save_rel}: StyleModeTab active block has no font_color contrast assertions")
        elif not _check_apply_mode_tab_style(ctx, ev, save_rel, "StyleModeTab", tab_method, locs, tcolors):
            ev.append(f"{save_rel}: StyleModeTab active block not found")
    else:
        ev.append(f"{save_rel}: StyleModeTab method not found")

    return make_result(ctx, "t1_f4_primary_contrast_fixes", 1, "F4", "WCAG >= 4.5:1 fixed for ShopView _speakerNameLabel and SaveLoadView active mode tab", len(ev) == 0, f"{len(ev)} contrast failure(s)", ev)


@register_check(1, "F4", "t1_f4_no_agents_ui_explanations", "Zero AGENTS.md UI-explanation sentences across src/Godot/**/*.cs")
def check_t1_f4_no_agents_ui(ctx: VerifyContext) -> CheckResult:
    gdir = ctx.root / "src" / "Godot"
    if not gdir.is_dir():
        return make_result(ctx, "t1_f4_no_agents_ui_explanations", 1, "F4", "Zero AGENTS.md UI-explanation sentences", False, "missing src/Godot")
    ev: list[str] = []
    for p in sorted(gdir.rglob("*.cs")):
        if any(part in ("bin", "obj") for part in p.parts):
            continue
        rel = p.relative_to(ctx.root).as_posix()
        for line_no, val, line_text, enc_call in extract_cs_string_literals_detailed(ctx.read_text(p)):
            if is_player_visible_cs_string(val, line_text, enc_call):
                hits = detect_agents_ui_explanation(val)
                if hits:
                    ev.append(f"{rel}:{line_no}: {hits} in {val[:60]}")
    return make_result(ctx, "t1_f4_no_agents_ui_explanations", 1, "F4", "Zero AGENTS.md UI-explanation sentences across src/Godot/**/*.cs", len(ev) == 0, f"{len(ev)} hit(s)", ev)


# --- T1 F5: Sibling Sweep & Scope Hygiene (R4) ---

@register_check(1, "F5", "t1_f5_no_project_dep_edits", "Zero modifications to *.csproj or *.sln files")
def check_t1_f5_no_proj_edits(ctx: VerifyContext) -> CheckResult:
    if not ctx.is_git_repo():
        return make_result(ctx, "t1_f5_no_project_dep_edits", 1, "F5", "Zero modifications to *.csproj or *.sln files", False, "not a git repository")
    targets = [
        "Shopkeeper.csproj",
        "Shopkeeper.sln",
        "src/Core/Shopkeeper.Core.csproj",
        "tests/Shopkeeper.Core.Tests/Shopkeeper.Core.Tests.csproj",
    ]
    existing = [t for t in targets if ctx.exists(t)]
    dirty: list[str] = []
    if existing:
        p_diff = ctx.run_git("diff", "--name-only", "HEAD", "--", *existing)
        if p_diff.returncode != 0:
            return make_result(ctx, "t1_f5_no_project_dep_edits", 1, "F5", "Zero modifications to *.csproj or *.sln files", False, "git diff failed", [p_diff.stderr.strip()])
        dirty.extend(ln.strip() for ln in p_diff.stdout.splitlines() if ln.strip())
    p_stat = ctx.run_git("status", "--porcelain", "--", "*.csproj", "*.sln")
    if p_stat.returncode != 0:
        return make_result(ctx, "t1_f5_no_project_dep_edits", 1, "F5", "Zero modifications to *.csproj or *.sln files", False, "git status failed", [p_stat.stderr.strip()])
    for ln in p_stat.stdout.splitlines():
        s = ln.strip()
        if s and s not in dirty:
            dirty.append(s)
    ok = len(dirty) == 0
    return make_result(ctx, "t1_f5_no_project_dep_edits", 1, "F5", "Zero modifications to *.csproj or *.sln files", ok, "clean" if ok else f"{len(dirty)} modified/untracked", dirty)


@register_check(1, "F5", "t1_f5_no_stray_agent_rules_or_config_tamper", "Zero stray AGENTS.md/GEMINI.md files and config.json/schedule.json/Main.tscn clean")
def check_t1_f5_scope_hygiene(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    skip_dirs = {".git", "bin", "obj", "runtime", ".godot", ".vs"}
    for dirpath, dirnames, filenames in os.walk(ctx.root):
        dirnames[:] = [d for d in dirnames if d not in skip_dirs]
        for fname in filenames:
            if fname in ("AGENTS.md", "GEMINI.md"):
                p = Path(dirpath) / fname
                rel = p.relative_to(ctx.root).as_posix()
                if rel != "AGENTS.md":
                    ev.append(f"stray agent rules file: {rel}")
    if ctx.is_git_repo():
        protected = [f for f in ("data/config.json", "data/schedule.json", "scenes/Main.tscn") if ctx.exists(f)]
        if protected:
            p = ctx.run_git("status", "--porcelain", "--", *protected)
            for ln in p.stdout.splitlines():
                if ln.strip():
                    ev.append(f"unexpected modification: {ln.strip()}")
    return make_result(ctx, "t1_f5_no_stray_agent_rules_or_config_tamper", 1, "F5", "Zero stray AGENTS.md/GEMINI.md files and config.json/schedule.json/Main.tscn clean", len(ev) == 0, f"{len(ev)} issue(s)", ev)


@register_check(1, "F5", "t1_f5_core_fallback_mirrors_clean", "Core fallback mirrors pass all R1 copy detectors")
def check_t1_f5_core_mirrors_clean(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    for rel in CORE_FALLBACK_MIRROR_FILES:
        if not ctx.exists(rel):
            ev.append(f"missing {rel}")
            continue
        for line_no, val, line_text, enc_call in extract_cs_string_literals_detailed(ctx.read_text(rel)):
            if not is_player_visible_cs_string(val, line_text, enc_call):
                continue
            hits = (
                detect_ai_buzzwords(val)
                + detect_em_dash(val, allow_standalone=True)
                + detect_redundant_excl(val)
                + detect_mixed_quotes(val)
                + detect_half_width_x(val)
                + detect_legacy_terms(val)
            )
            if hits:
                ev.append(f"{rel}:{line_no} -> {hits}: {val[:50]}")
    return make_result(ctx, "t1_f5_core_fallback_mirrors_clean", 1, "F5", "Core fallback mirrors pass all R1 copy detectors", len(ev) == 0, f"{len(ev)} hit(s)", ev)


@register_check(1, "F5", "t1_f5_sibling_systems_and_godot_copy_clean", "Sibling Core systems and Godot views pass R1 copy, double-space, and placeholder hygiene")
def check_t1_f5_sibling_clean(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    files = list(SIBLING_COPY_FILES)
    views_dir = ctx.root / "src" / "Godot" / "Views"
    if views_dir.is_dir():
        files.extend(p.relative_to(ctx.root).as_posix() for p in sorted(views_dir.glob("*.cs")))
    for rel in files:
        if not ctx.exists(rel):
            continue
        for line_no, val, line_text, enc_call in extract_cs_string_literals_detailed(ctx.read_text(rel)):
            if not is_player_visible_cs_string(val, line_text, enc_call):
                continue
            hits = (
                detect_ai_buzzwords(val)
                + detect_em_dash(val, allow_standalone=False)  # flag empty-inspector "—" too in Godot sibling audit
                + detect_redundant_excl(val)
                + detect_mixed_quotes(val)
                + detect_half_width_x(val)
                + detect_legacy_terms(val)
            )
            if "  ·  " in val:
                hits.append("double-space separator '  ·  '")
            if hits:
                ev.append(f"{rel}:{line_no} -> {hits}: {val[:50]}")
    return make_result(ctx, "t1_f5_sibling_systems_and_godot_copy_clean", 1, "F5", "Sibling Core systems and Godot views pass R1 copy, double-space, and placeholder hygiene", len(ev) == 0, f"{len(ev)} hit(s)", ev)


@register_check(1, "F5", "t1_f5_commissions_no_ui_restatement", "data/commissions.json descriptions contain no UI/tabular restatements")
def check_t1_f5_commissions_clean(ctx: VerifyContext) -> CheckResult:
    rel = "data/commissions.json"
    if not ctx.exists(rel):
        return make_result(ctx, "t1_f5_commissions_no_ui_restatement", 1, "F5", "data/commissions.json descriptions clean", False, f"missing {rel}")
    comms = ctx.read_json(rel)
    ev: list[str] = []
    for c in comms:
        desc = c.get("description", "")
        hits = [m.group(0) for m in COMMISSION_RESTATEMENT_RE.finditer(desc)]
        if hits:
            ev.append(f"{rel} ({c.get('id')}): {hits} in '{desc}'")
    return make_result(ctx, "t1_f5_commissions_no_ui_restatement", 1, "F5", "data/commissions.json descriptions contain no UI/tabular restatements", len(ev) == 0, f"{len(ev)} hit(s)", ev)


# --- T1 F6: Engineering & Runtime Verification Pipeline ---

@register_check(1, "F6", "t1_f6_cli_entrypoints_present", "run.bat, tools/dev.py, and tools/dialogue_md.py expose check/test/smoke/run with muted automation")
def check_t1_f6_entrypoints(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    for rel in ("run.bat", "tools/dev.py", "tools/dialogue_md.py"):
        if not ctx.exists(rel):
            ev.append(f"missing {rel}")
    if ctx.exists("tools/dev.py"):
        dev = ctx.read_text("tools/dev.py")
        for cmd in ('"check"', '"test"', '"smoke"', '"run"', '"--capture-screenshots="'):
            if cmd not in dev:
                ev.append(f"tools/dev.py missing {cmd}")
        smoke_m = re.search(r'if\s+cmd_name\s*==\s*"smoke":.*?(?=\n\s*if\s+cmd_name\s*==|\Z)', dev, re.S)
        if not smoke_m or '"--audio-driver"' not in smoke_m.group(0) or '"Dummy"' not in smoke_m.group(0):
            ev.append("tools/dev.py smoke must pass --audio-driver Dummy")
        # G-07: Verify dev.py run arg normalization covers space-separated --capture-screenshots, --headless, and --audio-driver Dummy --smoke-test
        dev_path = ctx.root / "tools" / "dev.py"
        spec = importlib.util.spec_from_file_location(f"dev_e2e_{id(ctx)}", str(dev_path))
        if spec is None or spec.loader is None:
            ev.append("tools/dev.py: failed to load module for run arg check")
        else:
            dev_mod = importlib.util.module_from_spec(spec)
            spec.loader.exec_module(dev_mod)  # type: ignore[union-attr]
            norm_fn = getattr(dev_mod, "normalize_godot_run_args", None)
            if not callable(norm_fn):
                ev.append("tools/dev.py missing normalize_godot_run_args")
            else:
                e1, u1, _ = norm_fn(["--", "--capture-screenshots", "C:/tmp/a"])
                if "--audio-driver" not in e1 or "Dummy" not in e1 or "--capture-screenshots" not in u1 or "C:/tmp/a" not in u1:
                    ev.append(f"tools/dev.py space-separated --capture-screenshots failed: engine={e1}, user={u1}")
                e2, u2, _ = norm_fn(["--headless"])
                if "--headless" not in e2 or "--audio-driver" not in e2 or "Dummy" not in e2:
                    ev.append(f"tools/dev.py --headless auto-mute failed: engine={e2}, user={u2}")
                e3, u3, _ = norm_fn(["--audio-driver", "Dummy", "--smoke-test"])
                if e3.count("--audio-driver") != 1 or "--audio-driver" in u3 or "--smoke-test" not in u3:
                    ev.append(f"tools/dev.py --audio-driver Dummy --smoke-test normalization failed: engine={e3}, user={u3}")
                e4, u4, _ = norm_fn(["--headless", "--", "--audio-driver", "Dummy", "--smoke-test"])
                if "--audio-driver" not in e4 or "Dummy" not in e4 or "--audio-driver" in u4 or "--smoke-test" not in u4:
                    ev.append(f"tools/dev.py --headless -- --audio-driver Dummy --smoke-test normalization failed: engine={e4}, user={u4}")
    if ctx.exists("tools/verify_e2e.py"):
        ve = ctx.read_text("tools/verify_e2e.py")
        cap_m = re.search(r'def\s+ensure_runtime_capture\b.*?(?=\n\s*def\s+|\n# ---|\Z)', ve, re.S)
        if not cap_m or '"--audio-driver"' not in cap_m.group(0) or '"Dummy"' not in cap_m.group(0):
            ev.append("tools/verify_e2e.py ensure_runtime_capture must pass --audio-driver Dummy")
    return make_result(ctx, "t1_f6_cli_entrypoints_present", 1, "F6", "run.bat, tools/dev.py, and tools/dialogue_md.py expose check/test/smoke/run with muted automation", len(ev) == 0, "ok" if not ev else f"{len(ev)} gap(s)", ev)


@register_check(1, "F6", "t1_f6_dialogue_md_check", "tools/dialogue_md.py check exits 0")
def check_t1_f6_dialogue_check(ctx: VerifyContext) -> CheckResult:
    res = ctx.run_dialogue_check()
    ok = res["returncode"] == 0 and "OK:" in res["stdout"]
    ev = [] if ok else [res["stderr"].strip() or res["stdout"].strip() or f"exit={res['returncode']}"]
    return make_result(ctx, "t1_f6_dialogue_md_check", 1, "F6", "tools/dialogue_md.py check exits 0", ok, res["stdout"].strip() if ok else f"exit={res['returncode']}", ev)


@register_check(1, "F6", "t1_f6_dotnet_tests", "Runtime: ./run.bat test passes xUnit suite", runtime_only=True)
def check_t1_f6_dotnet_tests(ctx: VerifyContext) -> CheckResult:
    gated = skip_or_fail_runtime(ctx, "t1_f6_dotnet_tests", 1, "F6", "Runtime: ./run.bat test passes xUnit suite")
    if gated is not None:
        return gated
    res = ctx.run_bat_command("test", ["test"], timeout=300)
    ok = res["returncode"] == 0
    return make_result(ctx, "t1_f6_dotnet_tests", 1, "F6", "Runtime: ./run.bat test passes xUnit suite", ok, f"exit={res['returncode']}", [] if ok else [res["stdout"][-400:], res["stderr"][-400:]])


@register_check(1, "F6", "t1_f6_godot_smoke", "Runtime: ./run.bat smoke exits 0 with [SmokeTest] PASS!", runtime_only=True)
def check_t1_f6_godot_smoke(ctx: VerifyContext) -> CheckResult:
    gated = skip_or_fail_runtime(ctx, "t1_f6_godot_smoke", 1, "F6", "Runtime: ./run.bat smoke exits 0 with [SmokeTest] PASS!")
    if gated is not None:
        return gated
    res = ctx.run_bat_command("smoke", ["smoke"], timeout=300)
    ok = res["returncode"] == 0 and "[SmokeTest] PASS!" in res["stdout"]
    return make_result(ctx, "t1_f6_godot_smoke", 1, "F6", "Runtime: ./run.bat smoke exits 0 with [SmokeTest] PASS!", ok, f"exit={res['returncode']}", [] if ok else [res["stdout"][-400:], res["stderr"][-400:]])


@register_check(1, "F6", "t1_f6_capture_screenshots", "Runtime: --capture-screenshots produces >= 32 PNGs", runtime_only=True)
def check_t1_f6_capture(ctx: VerifyContext) -> CheckResult:
    gated = skip_or_fail_runtime(ctx, "t1_f6_capture_screenshots", 1, "F6", "Runtime: --capture-screenshots produces >= 32 PNGs")
    if gated is not None:
        return gated
    res = ctx.ensure_runtime_capture()
    sdir: Path = res["screenshots_dir"]
    pngs = sorted(sdir.glob("*.png"))
    ok = res["returncode"] == 0 and len(pngs) >= 32
    return make_result(ctx, "t1_f6_capture_screenshots", 1, "F6", "Runtime: --capture-screenshots produces >= 32 PNGs", ok, f"exit={res['returncode']}, count={len(pngs)}", [] if ok else [f"found {len(pngs)} PNG(s) in {sdir}"])


# =============================================================================
# TIER 2 — BOUNDARY & CORNER CASES (6 features x 5 = 30 checks)
# =============================================================================

# --- T2 F1 Boundaries ---

@register_check(2, "F1", "t2_f1_dialogue_speakers_unchanged", "Unique speakers across data/dialogues/*.json match protected baseline set")
def check_t2_f1_speakers(ctx: VerifyContext) -> CheckResult:
    d = ctx.root / "data" / "dialogues"
    speakers: set[str] = set()
    parse_errors: list[str] = []
    for p in sorted(d.glob("*.json")) if d.is_dir() else []:
        try:
            g = json.loads(p.read_text(encoding="utf-8"))
        except Exception as exc:
            parse_errors.append(f"{p.name}: {exc}")
            continue
        for node in (g.get("nodes") or {}).values():
            spk = (node.get("speaker") or "").strip()
            if spk:
                speakers.add(spk)
    diff = sorted(speakers ^ EXPECTED_DIALOGUE_SPEAKERS)
    ev = parse_errors + diff
    ok = len(parse_errors) == 0 and speakers == EXPECTED_DIALOGUE_SPEAKERS
    return make_result(ctx, "t2_f1_dialogue_speakers_unchanged", 2, "F1", "Unique speakers across data/dialogues/*.json match protected baseline set", ok, f"{len(speakers)} speakers", ev)


@register_check(2, "F1", "t2_f1_dialogue_no_bom", f"Zero UTF-8 BOM across all {len(PROTECTED_DIALOGUE_STEMS) * 2} dialogue JSON/MD files")
def check_t2_f1_no_bom(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    for sub, pat in (("data/dialogues", "*.json"), ("data/dialogues_md", "*.md")):
        d = ctx.root / sub
        for p in sorted(d.glob(pat)) if d.is_dir() else []:
            raw = p.read_bytes()
            if raw.startswith(b"\xef\xbb\xbf"):
                ev.append(p.relative_to(ctx.root).as_posix())
    return make_result(ctx, "t2_f1_dialogue_no_bom", 2, "F1", f"Zero UTF-8 BOM across all {len(PROTECTED_DIALOGUE_STEMS) * 2} dialogue JSON/MD files", len(ev) == 0, f"{len(ev)} BOM file(s)", ev)


@register_check(2, "F1", "t2_f1_dialogue_cross_refs_intact", "Every dialogueId in schedule.json resolves to data/dialogues/<id>.json")
def check_t2_f1_cross_refs(ctx: VerifyContext) -> CheckResult:
    if not ctx.exists("data/schedule.json"):
        return make_result(ctx, "t2_f1_dialogue_cross_refs_intact", 2, "F1", "schedule.json dialogueId cross-refs intact", False, "missing data/schedule.json")
    sched = ctx.read_json("data/schedule.json")
    jdir = ctx.root / "data" / "dialogues"
    available = {p.stem for p in jdir.glob("*.json")} if jdir.is_dir() else set()
    ev: list[str] = []
    for evt in sched:
        did = evt.get("dialogueId")
        if did and did not in available:
            ev.append(f"{evt.get('id')}: missing {did}.json")
        for rt in evt.get("routes") or []:
            rdid = rt.get("dialogueId")
            if rdid and rdid not in available:
                ev.append(f"{evt.get('id')} route: missing {rdid}.json")
    return make_result(ctx, "t2_f1_dialogue_cross_refs_intact", 2, "F1", "Every dialogueId in schedule.json resolves to data/dialogues/<id>.json", len(ev) == 0, f"{len(sched)} events checked", ev)


@register_check(2, "F1", "t2_f1_dialogue_md_roundtrip_idempotent", "In-memory dialogue_md.parse_markdown matches json.loads via normalize_graph_for_compare")
def check_t2_f1_roundtrip(ctx: VerifyContext) -> CheckResult:
    tool = ctx.root / "tools" / "dialogue_md.py"
    if not tool.is_file():
        return make_result(ctx, "t2_f1_dialogue_md_roundtrip_idempotent", 2, "F1", "In-memory MD<->JSON lossless roundtrip", False, "missing tools/dialogue_md.py")
    spec = importlib.util.spec_from_file_location("dialogue_md_e2e_mem", str(tool))
    if spec is None or spec.loader is None:
        return make_result(ctx, "t2_f1_dialogue_md_roundtrip_idempotent", 2, "F1", "In-memory MD<->JSON lossless roundtrip", False, "cannot load dialogue_md.py")
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)  # type: ignore[union-attr]

    jdir = ctx.root / "data" / "dialogues"
    mdir = ctx.root / "data" / "dialogues_md"
    ev: list[str] = []
    for stem in PROTECTED_DIALOGUE_STEMS:
        jp = jdir / f"{stem}.json"
        mp = mdir / f"{stem}.md"
        if not jp.is_file() or not mp.is_file():
            ev.append(f"missing pair for {stem}")
            continue
        try:
            jgraph = json.loads(jp.read_text(encoding="utf-8"))
            mgraph = mod.parse_markdown(mp.read_text(encoding="utf-8"), source=str(mp), fallback_id=stem)
            if mod.normalize_graph_for_compare(mgraph) != mod.normalize_graph_for_compare(jgraph):
                ev.append(f"roundtrip mismatch: {stem}")
        except Exception as exc:
            ev.append(f"roundtrip error ({stem}): {exc}")
    return make_result(ctx, "t2_f1_dialogue_md_roundtrip_idempotent", 2, "F1", "In-memory dialogue_md.parse_markdown matches json.loads via normalize_graph_for_compare", len(ev) == 0, f"{len(PROTECTED_DIALOGUE_STEMS)} pairs checked", ev)


@register_check(2, "F1", "t2_f1_no_new_dialogue_files", "No unexpected or extra files in data/dialogues/ or data/dialogues_md/")
def check_t2_f1_no_extra_files(ctx: VerifyContext) -> CheckResult:
    expected = set(PROTECTED_DIALOGUE_STEMS)
    ev: list[str] = []
    for sub, ext in (("data/dialogues", ".json"), ("data/dialogues_md", ".md")):
        d = ctx.root / sub
        if not d.is_dir():
            ev.append(f"missing {sub}")
            continue
        for p in sorted(d.iterdir()):
            if p.suffix != ext or p.stem not in expected:
                ev.append(f"unexpected file: {sub}/{p.name}")
    return make_result(ctx, "t2_f1_no_new_dialogue_files", 2, "F1", "No unexpected or extra files in data/dialogues/ or data/dialogues_md/", len(ev) == 0, "clean" if not ev else f"{len(ev)} unexpected", ev)


# --- T2 F2 Boundaries ---

@register_check(2, "F2", "t2_f2_placeholders_preserved", "Required format placeholders preserved in endings.json, narrative_texts.json, customers.json")
def check_t2_f2_placeholders(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    if ctx.exists("data/endings.json"):
        endings = ctx.read_json("data/endings.json")
        lead = (endings.get("bankruptcy") or {}).get("leadParagraph", "")
        for tok in ("{day}", "{cash}"):
            if tok not in lead:
                ev.append(f"endings.json bankruptcy.leadParagraph missing {tok}")
        eps = {e.get("id"): e for e in (endings.get("goodEnding") or {}).get("epilogues") or []}
        sq4 = eps.get("sq4") or {}
        sq4_texts = [sq4.get("text", "")] + [b.get("text", "") for b in (sq4.get("branches") or [])]
        if not any("{sq4_toy_sales}" in t for t in sq4_texts):
            ev.append("endings.json sq4 missing {sq4_toy_sales}")
        if "{sq5_chats}" not in (eps.get("sq5") or {}).get("text", ""):
            ev.append("endings.json sq5.text missing {sq5_chats}")
    if ctx.exists("data/narrative_texts.json"):
        nt = ctx.read_json("data/narrative_texts.json")
        if "{item}" not in nt.get("defaultBuyGreetingTemplate", "") or "{price}" not in nt.get("defaultBuyGreetingTemplate", ""):
            ev.append("narrative_texts.json defaultBuyGreetingTemplate missing {item}/{price}")
        if "{day}" not in nt.get("fallbackPaperHeadlineTemplate", ""):
            ev.append("narrative_texts.json fallbackPaperHeadlineTemplate missing {day}")
    if ctx.exists("data/customers.json"):
        custs = ctx.read_json("data/customers.json")
        all_buy = "\n".join(t for c in custs for t in (c.get("buyGreetingTemplates") or []))
        if "{item}" not in all_buy or "{price}" not in all_buy:
            ev.append("customers.json buyGreetingTemplates missing {item}/{price}")
    return make_result(ctx, "t2_f2_placeholders_preserved", 2, "F2", "Required format placeholders preserved in endings.json, narrative_texts.json, customers.json", len(ev) == 0, f"{len(ev)} missing", ev)


@register_check(2, "F2", "t2_f2_endings_zero_fallback_clean", "endings.json sq4/sq5 fallbackText non-empty and free of '0 件'/'0 回'")
def check_t2_f2_zero_fallback(ctx: VerifyContext) -> CheckResult:
    if not ctx.exists("data/endings.json"):
        return make_result(ctx, "t2_f2_endings_zero_fallback_clean", 2, "F2", "endings.json fallbackText clean", False, "missing data/endings.json")
    eps = {e.get("id"): e for e in (ctx.read_json("data/endings.json").get("goodEnding") or {}).get("epilogues") or []}
    ev: list[str] = []
    for eid in ("sq4", "sq5"):
        fb = (eps.get(eid) or {}).get("fallbackText", "")
        if not fb.strip():
            ev.append(f"endings.json {eid}: empty fallbackText")
        if "0 件" in fb or "0 回" in fb:
            ev.append(f"endings.json {eid}: fallbackText leaks 0 count: {fb}")
    return make_result(ctx, "t2_f2_endings_zero_fallback_clean", 2, "F2", "endings.json sq4/sq5 fallbackText non-empty and free of '0 件'/'0 回'", len(ev) == 0, "ok" if not ev else f"{len(ev)} issue(s)", ev)


@register_check(2, "F2", "t2_f2_papers_all_20_days_and_fallback_prefix", "papers.json covers days 1..20 with '青山镇报 · ' prefix and NarrativeTextDef keeps fallback prefix")
def check_t2_f2_papers_20(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    if ctx.exists("data/papers.json"):
        papers = ctx.read_json("data/papers.json")
        days = {int(p.get("day", -1)): p for p in papers}
        missing = [d for d in range(1, 21) if d not in days]
        if missing:
            ev.append(f"papers.json missing days: {missing}")
        for d, p in sorted(days.items()):
            sub = p.get("subHeadline", "")
            if not sub.startswith("青山镇报 · ") or not sub.replace("青山镇报 · ", "", 1).strip():
                ev.append(f"papers.json day {d}: invalid subHeadline {sub!r}")
    else:
        ev.append("missing data/papers.json")
    if ctx.exists("data/narrative_texts.json"):
        nt_json = ctx.read_json("data/narrative_texts.json")
        fb_sub = nt_json.get("fallbackPaperSubHeadline", "")
        if not fb_sub.startswith("青山镇报 · ") or not fb_sub.replace("青山镇报 · ", "", 1).strip():
            ev.append(f"narrative_texts.json fallbackPaperSubHeadline invalid: {fb_sub!r}")
    if ctx.exists("src/Core/Models/NarrativeTextDef.cs"):
        nt_cs = strip_cs_comments(ctx.read_text("src/Core/Models/NarrativeTextDef.cs"))
        m_fb = re.search(r'\b[Ff]allbackPaperSubHeadline\b[^=]*=\s*"([^"]*)"', nt_cs)
        if not m_fb:
            ev.append("NarrativeTextDef.cs missing FallbackPaperSubHeadline initializer")
        else:
            fb_cs = m_fb.group(1)
            if not fb_cs.startswith("青山镇报 · ") or not fb_cs.replace("青山镇报 · ", "", 1).strip():
                ev.append(f"NarrativeTextDef.cs FallbackPaperSubHeadline invalid: {fb_cs!r}")
    return make_result(ctx, "t2_f2_papers_all_20_days_and_fallback_prefix", 2, "F2", "papers.json covers days 1..20 with '青山镇报 · ' prefix and NarrativeTextDef keeps fallback prefix", len(ev) == 0, f"{len(ev)} issue(s)", ev)


@register_check(2, "F2", "t2_f2_test_asserted_substrings_preserved", "endings.json and narrative_texts.json preserve semantic substrings asserted by Core tests")
def check_t2_f2_test_substrings(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    if ctx.exists("data/endings.json"):
        end_txt = ctx.read_text("data/endings.json")
        for s in ("黄铜怀表与青花小杯", "独自发愁", "很少再踏进店门", "先寄道歉信又登门赔了不是", "没凑齐合眼的", "夹着《青山镇报》"):
            if s not in end_txt:
                ev.append(f"data/endings.json missing test-asserted substring '{s}'")
    if ctx.exists("data/narrative_texts.json"):
        nt_txt = ctx.read_text("data/narrative_texts.json")
        for s in ("薄利", "舍不得关掉"):
            if s not in nt_txt:
                ev.append(f"data/narrative_texts.json missing test-asserted substring '{s}'")
    return make_result(ctx, "t2_f2_test_asserted_substrings_preserved", 2, "F2", "endings.json and narrative_texts.json preserve semantic substrings asserted by Core tests", len(ev) == 0, f"{len(ev)} missing", ev)


@register_check(2, "F2", "t2_f2_mails_14_complete_and_nonempty", "All 14 mails.json entries are complete, non-empty, and free of AI slop")
def check_t2_f2_mails_14(ctx: VerifyContext) -> CheckResult:
    rel = "data/mails.json"
    if not ctx.exists(rel):
        return make_result(ctx, "t2_f2_mails_14_complete_and_nonempty", 2, "F2", "All 14 mails.json entries complete", False, f"missing {rel}")
    mails = ctx.read_json(rel)
    ev: list[str] = []
    if len(mails) != 14:
        ev.append(f"expected 14 mails, got {len(mails)}")
    for m in mails:
        mid = m.get("id", "<unknown>")
        for k in ("sender", "title", "body"):
            val = (m.get(k) or "").strip()
            if not val:
                ev.append(f"{mid}: empty {k}")
            hits = detect_ai_buzzwords(val) + detect_em_dash(val) + detect_redundant_excl(val) + detect_legacy_terms(val)
            if hits:
                ev.append(f"{mid}.{k}: {hits}")
    return make_result(ctx, "t2_f2_mails_14_complete_and_nonempty", 2, "F2", "All 14 mails.json entries are complete, non-empty, and free of AI slop", len(ev) == 0, f"{len(mails)} mails, {len(ev)} issue(s)", ev)


# --- T2 F3 Boundaries ---

@register_check(2, "F3", "t2_f3_gameroot_expand_and_name_hooks", "GameRoot expands RackMemorialToggle before ShopMemorialFlow assert and uses FindChild('QuickLogButton') instead of (972, 498)")
def check_t2_f3_gameroot_hooks(ctx: VerifyContext) -> CheckResult:
    rel = "src/Godot/GameRoot.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t2_f3_gameroot_expand_and_name_hooks", 2, "F3", "GameRoot folding smoke hooks updated", False, f"missing {rel}")
    txt = strip_cs_comments(ctx.read_text(rel))
    ev: list[str] = []
    if "972, 498" in txt:
        ev.append(f"{rel}: hardcoded coordinate (972, 498) still present")
    if '"QuickLogButton"' not in txt:
        ev.append(f"{rel}: missing FindChild(\"QuickLogButton\")")
    if '"RackMemorialToggle"' not in txt:
        ev.append(f"{rel}: missing RackMemorialToggle expand before ShopMemorialFlow assertion")
    return make_result(ctx, "t2_f3_gameroot_expand_and_name_hooks", 2, "F3", "GameRoot expands RackMemorialToggle before ShopMemorialFlow assert and uses FindChild('QuickLogButton') instead of (972, 498)", len(ev) == 0, f"{len(ev)} coupling(s)", ev)


@register_check(2, "F3", "t2_f3_overlays_unread_mail_expanded_and_empty_states", "OverlaysView keeps unread/unclaimed mail expanded, SaveLoadView keeps corrupt/empty states, EndingView handles 0 memorials")
def check_t2_f3_boundary_states(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    ov = "src/Godot/Views/OverlaysView.cs"
    sl = "src/Godot/Views/SaveLoadView.cs"
    ed = "src/Godot/Views/EndingView.cs"
    if ctx.exists(ov):
        ov_txt = strip_cs_comments(ctx.read_text(ov))
        if "ReadMailIds.Contains" not in ov_txt or "ClaimedMailAttachments" not in ov_txt:
            ev.append(f"{ov}: missing unread/unclaimed mail state checks")
        if not _has_mail_accordion_state(ov_txt):
            ev.append(f"{ov}: missing accordion expand state keeping unread/unclaimed mail expanded")
    if ctx.exists(sl):
        sl_txt = strip_cs_comments(ctx.read_text(sl))
        for tok in ("存档损坏", "空档位"):
            if tok not in sl_txt:
                ev.append(f"{sl}: missing '{tok}' state")
    if ctx.exists(ed):
        ed_txt = strip_cs_comments(ctx.read_text(ed))
        has_zero_mem = (
            "memorials.Count == 0" in ed_txt
            or "MemorialItems.Count == 0" in ed_txt
            or "memorials.Count > 0" in ed_txt
            or ("memorials.Count" in ed_txt and "_memorialCount > 0" in ed_txt)
        )
        if not has_zero_mem:
            ev.append(f"{ed}: missing explicit 0-memorial empty handling")
    return make_result(ctx, "t2_f3_overlays_unread_mail_expanded_and_empty_states", 2, "F3", "OverlaysView keeps unread/unclaimed mail expanded, SaveLoadView keeps corrupt/empty states, EndingView handles 0 memorials", len(ev) == 0, f"{len(ev)} issue(s)", ev)


@register_check(2, "F3", "t2_f3_dialogue_3choice_no_parens", "Dialogue choices and choice tag builders contain zero '(' or '（' parentheses")
def check_t2_f3_choice_parens(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    jdir = ctx.root / "data" / "dialogues"
    for p in sorted(jdir.glob("*.json")) if jdir.is_dir() else []:
        try:
            g = json.loads(p.read_text(encoding="utf-8"))
        except Exception as exc:
            ev.append(f"{p.name}: parse error: {exc}")
            continue
        for nid, n in (g.get("nodes") or {}).items():
            for ch in n.get("choices") or []:
                t = ch.get("text", "")
                if "(" in t or "（" in t:
                    ev.append(f"{p.name}:{nid}: choice has parens: {t}")
    if ctx.exists("src/Godot/GameRoot.cs"):
        gr = ctx.read_text("src/Godot/GameRoot.cs")
        if "!t.Contains('(') && !t.Contains('（')" not in gr:
            ev.append("GameRoot.cs: missing 3-choice no-parens smoke assertion")
    return make_result(ctx, "t2_f3_dialogue_3choice_no_parens", 2, "F3", "Dialogue choices and choice tag builders contain zero '(' or '（' parentheses", len(ev) == 0, f"{len(ev)} issue(s)", ev)


@register_check(2, "F3", "t2_f3_compact_window_and_scale_tokens", "Compact 960x540 window preset and 6-step ShopTheme type scale tokens intact")
def check_t2_f3_window_scale(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    if ctx.exists("src/Core/Models/GameSettings.cs"):
        gs = ctx.read_text("src/Core/Models/GameSettings.cs")
        if "960" not in gs or "540" not in gs:
            ev.append("GameSettings.cs: missing 960x540 compact preset")
    else:
        ev.append("missing src/Core/Models/GameSettings.cs")
    if ctx.exists("src/Godot/ShopTheme.cs"):
        st = ctx.read_text("src/Godot/ShopTheme.cs")
        for tok in ("TextXs = 12", "TextSm = 14", "TextMd = 16", "TextLg = 20", "DisplayXl = 24", "DisplayXxl = 28"):
            if tok not in st:
                ev.append(f"ShopTheme.cs: missing '{tok}'")
    return make_result(ctx, "t2_f3_compact_window_and_scale_tokens", 2, "F3", "Compact 960x540 window preset and 6-step ShopTheme type scale tokens intact", len(ev) == 0, f"{len(ev)} issue(s)", ev)


@register_check(2, "F3", "t2_f3_zero_cash_and_empty_warehouse_paths", "ShopTheme money formatting and empty warehouse/inspector paths remain clean")
def check_t2_f3_zero_paths(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    if ctx.exists("src/Godot/ShopTheme.cs"):
        st = ctx.read_text("src/Godot/ShopTheme.cs")
        for fn in ("FormatMoney", "FormatSignedMoney", "FormatOutflow"):
            if fn not in st:
                ev.append(f"ShopTheme.cs: missing {fn}")
    for rel in ("src/Godot/Views/ShopView.cs", "src/Godot/Views/OverlaysView.cs"):
        if ctx.exists(rel):
            for line_no, val, _ in extract_cs_string_literals(ctx.read_text(rel)):
                if val.strip() == "—":
                    ev.append(f"{rel}:{line_no}: empty inspector uses em-dash '—'")
    return make_result(ctx, "t2_f3_zero_cash_and_empty_warehouse_paths", 2, "F3", "ShopTheme money formatting and empty warehouse/inspector paths remain clean", len(ev) == 0, f"{len(ev)} issue(s)", ev)


# --- T2 F4 Boundaries ---

@register_check(2, "F4", "t2_f4_views_full_contrast_sweep", "Full WCAG 2.1 contrast sweep across OverlaysView (Notice, AddTabButton) and ShopDragController")
def check_t2_f4_full_contrast(ctx: VerifyContext) -> CheckResult:
    theme_rel = "src/Godot/ShopTheme.cs"
    if not ctx.exists(theme_rel):
        return make_result(ctx, "t2_f4_views_full_contrast_sweep", 2, "F4", "Full views WCAG contrast sweep", False, f"missing {theme_rel}")
    tcolors = parse_theme_colors(ctx.read_text(theme_rel))
    ev: list[str] = []

    ov_rel = "src/Godot/Views/OverlaysView.cs"
    if ctx.exists(ov_rel):
        ov = strip_cs_comments(ctx.read_text(ov_rel))
        stage_bg = tcolors["ShopTheme.StageBg"][:3]

        # 1. RenderBacklog LogEntryKind.Notice vs StageBg (balanced expression extraction + local color vars)
        backlog_body = extract_cs_method_body(ov, r"void\s+RenderBacklog\b[^)]*\)") or ov
        ov_locs, ov_lexprs = collect_local_colors(backlog_body, tcolors)
        for m_notice in re.finditer(r"LogEntryKind\.Notice\b[^=;]*=>\s*", backlog_body):
            rhs = extract_cs_switch_arm_expr(backlog_body, m_notice.end())
            _check_fg_contrast(
                ev,
                f"{ov_rel}: RenderBacklog Notice",
                rhs,
                stage_bg,
                "StageBg",
                tcolors,
                ov_locs,
                ov_lexprs,
            )

        # 2. AddTabButton active font_color vs active tab bg (if (active), ternary, or ApplyModeTabStyle delegation)
        addtab_body = extract_cs_method_body(ov, r"void\s+AddTabButton\b[^)]*\)")
        if addtab_body is None:
            ev.append(f"{ov_rel}: AddTabButton method not found")
        else:
            at_locs, at_lexprs = collect_local_colors(addtab_body, tcolors)
            m_act = re.search(r"\bif\s*\(\s*active\s*\)\s*\{", addtab_body)
            block_res = extract_balanced_delims(addtab_body, m_act.end() - 1, "{", "}") if m_act else None
            if block_res is not None:
                block = block_res[0]
                b_locs, b_lexprs = collect_local_colors(block, tcolors)
                at_locs.update(b_locs)
                at_lexprs.update(b_lexprs)
                if not _check_inline_tab_style_contrast(
                    ev,
                    f"{ov_rel}: AddTabButton",
                    block,
                    is_if_block=True,
                    tcolors=tcolors,
                    locs=at_locs,
                    lexprs=at_lexprs,
                    require_normal_bg=False,
                    default_bg=tcolors["ShopTheme.Ink"],
                ):
                    ev.append(f"{ov_rel}: AddTabButton active block has no verifiable contrast assertions")
            elif _check_apply_mode_tab_style(ctx, ev, ov_rel, "AddTabButton", addtab_body, at_locs, tcolors):
                pass
            else:
                if not _check_inline_tab_style_contrast(
                    ev,
                    f"{ov_rel}: AddTabButton",
                    addtab_body,
                    is_if_block=False,
                    tcolors=tcolors,
                    locs=at_locs,
                    lexprs=at_lexprs,
                    require_normal_bg=False,
                    default_bg=tcolors["ShopTheme.Ink"],
                ):
                    ev.append(f"{ov_rel}: AddTabButton has no verifiable style/color contrast assertions")

    drag_rel = "src/Godot/Views/ShopDragController.cs"
    if ctx.exists(drag_rel):
        dg = strip_cs_comments(ctx.read_text(drag_rel))
        draw_body = extract_cs_method_body(dg, r"void\s+_Draw\b[^)]*\)") or dg
        dg_locs, dg_lexprs = collect_local_colors(draw_body, tcolors)
        badge_bg_rgba: tuple[float, float, float, float] | None = None
        badge_draw_end = -1
        for m_dr in re.finditer(r"\bDrawRect\s*\(", draw_body):
            res = extract_balanced_delims(draw_body, m_dr.end() - 1, "(", ")")
            if res is None:
                continue
            args = split_cs_args(res[0])
            if len(args) >= 2 and "badgeRect" in args[0]:
                badge_draw_end = res[1] + 1
                badge_bg_rgba = resolve_cs_color_rgba(args[1], tcolors, dg_locs)
                if badge_bg_rgba is None:
                    ev.append(f"{drag_rel}: unresolved badgeRect bg '{args[1]}'")
                break
        if badge_draw_end >= 0 and badge_bg_rgba is not None:
            m_ds = re.search(r"\bDrawString\s*\(", draw_body[badge_draw_end:])
            if m_ds:
                ds_res = extract_balanced_delims(draw_body, badge_draw_end + m_ds.end() - 1, "(", ")")
                if ds_res is not None:
                    ds_args = split_cs_args(ds_res[0])
                    if ds_args:
                        tile_bg = tcolors.get("ShopTheme.IconTileBg", (0.969, 0.933, 0.859, 1.0))[:3]
                        eff_bg = alpha_composite(badge_bg_rgba, tile_bg) if badge_bg_rgba[3] < 1.0 else badge_bg_rgba[:3]
                        _check_fg_contrast(
                            ev,
                            f"{drag_rel}: footprint badge",
                            ds_args[-1],
                            eff_bg,
                            "badge bg",
                            tcolors,
                            dg_locs,
                            dg_lexprs,
                        )
                else:
                    ev.append(f"{drag_rel}: unclosed DrawString after badgeRect")

    return make_result(ctx, "t2_f4_views_full_contrast_sweep", 2, "F4", "Full WCAG 2.1 contrast sweep across OverlaysView (Notice, AddTabButton) and ShopDragController", len(ev) == 0, f"{len(ev)} contrast failure(s)", ev)


@register_check(2, "F4", "t2_f4_shopicons_enum_exhaustive", "ShopIcons.cs DrawIcon switch handles every ShopIconKind enum member")
def check_t2_f4_enum_exhaustive(ctx: VerifyContext) -> CheckResult:
    rel = "src/Godot/Views/ShopIcons.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t2_f4_shopicons_enum_exhaustive", 2, "F4", "ShopIcons enum exhaustive", False, f"missing {rel}")
    txt = strip_cs_comments(ctx.read_text(rel))
    m_enum = re.search(r"enum\s+(ShopIconKind|HudIconKind)\s*\{([^}]+)\}", txt, re.S)
    if not m_enum:
        return make_result(ctx, "t2_f4_shopicons_enum_exhaustive", 2, "F4", "ShopIcons enum exhaustive", False, "enum not found")
    enum_name = m_enum.group(1)
    members = [
        tok.split("=")[0].strip()
        for tok in m_enum.group(2).split(",")
        if tok.strip()
    ]
    draw_body = extract_cs_method_body(txt, r"\bvoid\s+DrawIcon\s*\([^)]*\)") or txt.split("DrawIcon", 1)[-1]
    ev = [f"unhandled {enum_name}.{mem}" for mem in members if f"{enum_name}.{mem}" not in draw_body]
    return make_result(ctx, "t2_f4_shopicons_enum_exhaustive", 2, "F4", "ShopIcons.cs DrawIcon switch handles every ShopIconKind enum member", len(ev) == 0 and len(members) > 0, f"{len(members)} members", ev)


@register_check(2, "F4", "t2_f4_safety_confirmations_unambiguous", "Two-click safety confirmations (确认返回/退出/删除/覆盖/读取) remain unambiguous")
def check_t2_f4_safety_confirmations(ctx: VerifyContext) -> CheckResult:
    blob = ""
    for rel in ("src/Godot/Views/SettingsView.cs", "src/Godot/Views/SaveLoadView.cs"):
        if ctx.exists(rel):
            blob += strip_cs_comments(ctx.read_text(rel)) + "\n"
    ev = [f"missing confirmation '{lbl}'" for lbl in SAFETY_CONFIRMATION_LABELS if f'"{lbl}"' not in blob]
    return make_result(ctx, "t2_f4_safety_confirmations_unambiguous", 2, "F4", "Two-click safety confirmations (确认返回/退出/删除/覆盖/读取) remain unambiguous", len(ev) == 0, f"{len(SAFETY_CONFIRMATION_LABELS) - len(ev)}/{len(SAFETY_CONFIRMATION_LABELS)} present", ev)


@register_check(2, "F4", "t2_f4_zero_count_badges_hidden", "Zero-count notification badges are hidden (_count > 0 / count > 0 guard)")
def check_t2_f4_zero_badges(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    for rel in ("src/Godot/Views/HudIconButton.cs", "src/Godot/Views/ShopIcons.cs"):
        if ctx.exists(rel):
            txt = strip_cs_comments(ctx.read_text(rel))
            if not re.search(r"(?:_count|count)\s*>\s*0", txt):
                ev.append(f"{rel}: missing count > 0 badge guard")
    if not ctx.exists("src/Godot/Views/ShopIcons.cs"):
        ev.append("missing src/Godot/Views/ShopIcons.cs")
    return make_result(ctx, "t2_f4_zero_count_badges_hidden", 2, "F4", "Zero-count notification badges are hidden (_count > 0 / count > 0 guard)", len(ev) == 0, f"{len(ev)} issue(s)", ev)


@register_check(2, "F4", "t2_f4_icon_button_hit_targets_and_item_fallback", "ShopIcons interactive buttons enforce >= 36x32 hit targets and missing-icon fallback '物' is preserved across all 4 item renderers")
def check_t2_f4_hit_targets(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    si_rel = "src/Godot/Views/ShopIcons.cs"
    if not ctx.exists(si_rel):
        ev.append(f"missing {si_rel}")
    else:
        txt = strip_cs_comments(ctx.read_text(si_rel))
        sizes = re.findall(r"new(?:\s+Vector2)?\(\s*(\d+(?:\.\d+)?)f?\s*,\s*(\d+(?:\.\d+)?)f?\s*\)", txt)
        if not any(float(w) >= 36 and float(h) >= 32 for w, h in sizes):
            ev.append(f"{si_rel}: no Vector2(>=36, >=32) button hit target size found")
    for fallback_rel in (
        "src/Godot/ShopTheme.cs",
        "src/Godot/Views/WarehouseGridControl.cs",
        "src/Godot/Views/CounterSlotControl.cs",
        "src/Godot/Views/ShopDragController.cs",
    ):
        if not ctx.exists(fallback_rel):
            ev.append(f"missing {fallback_rel}")
        elif '"物"' not in strip_cs_comments(ctx.read_text(fallback_rel)):
            ev.append(f"{fallback_rel}: missing '物' fallback glyph")
    return make_result(ctx, "t2_f4_icon_button_hit_targets_and_item_fallback", 2, "F4", "ShopIcons interactive buttons enforce >= 36x32 hit targets and missing-icon fallback '物' is preserved across all 4 item renderers", len(ev) == 0, f"{len(ev)} issue(s)", ev)


# --- T2 F5 Boundaries ---

@register_check(2, "F5", "t2_f5_notification_keywords_preserved", "Core producers and GameRoot/ShopView preserve all 9 transaction notification keywords")
def check_t2_f5_notif_keywords(ctx: VerifyContext) -> CheckResult:
    core_blob = ""
    for rel in ("src/Core/GameSession.cs", "src/Core/Systems/EconomySystem.cs", "src/Core/Systems/CommissionSystem.cs", "src/Core/Systems/StoryProcessor.cs", "src/Core/Systems/PressAndMailSystem.cs"):
        if ctx.exists(rel):
            core_blob += ctx.read_text(rel) + "\n"
    gr_txt = ctx.read_text("src/Godot/GameRoot.cs") if ctx.exists("src/Godot/GameRoot.cs") else ""
    sv_txt = ctx.read_text("src/Godot/Views/ShopView.cs") if ctx.exists("src/Godot/Views/ShopView.cs") else ""
    ev: list[str] = []
    for kw in NOTIFICATION_KEYWORDS:
        if f'"{kw}"' not in gr_txt:
            ev.append(f"GameRoot.cs OnSessionNotification missing '{kw}'")
        if kw not in core_blob:
            ev.append(f"src/Core/ producers missing '{kw}'")
    if '"婉拒"' not in sv_txt:
        ev.append("ShopView.cs missing '婉拒' notification check")
    return make_result(ctx, "t2_f5_notification_keywords_preserved", 2, "F5", "Core producers and GameRoot/ShopView preserve all 9 transaction notification keywords", len(ev) == 0, f"{len(ev)} missing", ev)


@register_check(2, "F5", "t2_f5_commission_reason_keywords_preserved", "CommissionSystem.cs preserves semantic keywords consumed by ShopTheme.CompactCommissionReason")
def check_t2_f5_commission_keywords(ctx: VerifyContext) -> CheckResult:
    rel = "src/Core/Systems/CommissionSystem.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t2_f5_commission_reason_keywords_preserved", 2, "F5", "CommissionSystem preserves semantic keywords", False, f"missing {rel}")
    txt = ctx.read_text(rel)
    ev = [f"{rel}: missing keyword '{kw}'" for kw in COMMISSION_REASON_KEYWORDS if kw not in txt]
    return make_result(ctx, "t2_f5_commission_reason_keywords_preserved", 2, "F5", "CommissionSystem.cs preserves semantic keywords consumed by ShopTheme.CompactCommissionReason", len(ev) == 0, f"{len(COMMISSION_REASON_KEYWORDS) - len(ev)}/{len(COMMISSION_REASON_KEYWORDS)}", ev)


@register_check(2, "F5", "t2_f5_findchild_name_integrity", "Every FindChild('<Name>') in GameRoot.cs matches a Control Name in src/Godot/Views/*.cs")
def check_t2_f5_findchild_integrity(ctx: VerifyContext) -> CheckResult:
    gr_rel = "src/Godot/GameRoot.cs"
    vdir = ctx.root / "src" / "Godot" / "Views"
    if not ctx.exists(gr_rel) or not vdir.is_dir():
        return make_result(ctx, "t2_f5_findchild_name_integrity", 2, "F5", "FindChild <-> Control.Name integrity", False, "missing GameRoot or Views")
    gr_txt = strip_cs_comments(ctx.read_text(gr_rel))
    targets = sorted(set(re.findall(r'FindChild\(\s*"([^"]+)"', gr_txt)))
    views_blob = "\n".join(strip_cs_comments(p.read_text(encoding="utf-8")) for p in sorted(vdir.glob("*.cs")))

    # Collect dynamic prefixes ONLY from Name = $"..." declarations or dedicated control-naming factory args
    dyn_decls: dict[str, str] = {}
    for m in re.finditer(r'Name\s*=\s*\$"([A-Za-z][A-Za-z0-9_]*_)\{([^}]+)\}"', views_blob):
        dyn_decls[m.group(1)] = m.group(2)
    for m in re.finditer(r'(?:CreateActionButton|MakeDeleteButton|MakeSaveButton|MakeLoadButton)\([^;]*?\$"([A-Za-z][A-Za-z0-9_]*_)\{([^}]+)\}"', views_blob):
        dyn_decls.setdefault(m.group(1), m.group(2))

    mail_ids = {m.get("id", "") for m in ctx.read_json("data/mails.json")} if ctx.exists("data/mails.json") else set()
    item_ids = {it.get("id", "") for it in ctx.read_json("data/items.json")} if ctx.exists("data/items.json") else set()
    slot_ids = {str(i) for i in range(1, 7)}
    day_ids = {str(d) for d in range(1, 21)}

    ev: list[str] = []
    for t in targets:
        if f'"{t}"' in views_blob:
            continue
        matched = False
        for pref, expr in dyn_decls.items():
            if not t.startswith(pref):
                continue
            suf = t[len(pref):]
            if not suf:
                continue
            if "SlotIndex" in expr or pref.startswith("ManualSlot"):
                matched = suf in slot_ids
            elif "mail.Id" in expr or pref.startswith(("MailAccordion", "MailAction", "LetterEntry")):
                matched = suf in mail_ids
            elif ".Day" in expr or pref.startswith("LedgerDay"):
                matched = suf in day_ids
            elif "ItemId" in expr or pref.startswith(("ShopMemorialTile", "OverlayMemorialItem")):
                matched = suf in item_ids
            else:
                matched = False
            if matched:
                break
        if not matched:
            ev.append(f"GameRoot.cs FindChild(\"{t}\") has no matching Control.Name or valid data suffix in src/Godot/Views/")
    return make_result(ctx, "t2_f5_findchild_name_integrity", 2, "F5", "Every FindChild('<Name>') in GameRoot.cs matches a Control Name in src/Godot/Views/*.cs", len(ev) == 0, f"{len(targets)} FindChild targets", ev)


@register_check(2, "F5", "t2_f5_project_godot_name_and_no_repo_teamwork", "project.godot keeps config/name='守望小铺' and repo working tree has no .agents/teamwork/ or temp clutter")
def check_t2_f5_project_name_clean(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    if not ctx.exists("project.godot"):
        ev.append("missing project.godot")
    elif 'config/name="守望小铺"' not in ctx.read_text("project.godot"):
        ev.append("project.godot: config/name is not '守望小铺'")
    if (ctx.root / ".agents" / "teamwork").exists():
        ev.append("forbidden .agents/teamwork/ directory inside working tree")
    for stray in ("temp.md", "output.txt", "tmp"):
        if (ctx.root / stray).exists():
            ev.append(f"stray clutter inside repo root: {stray}")
    return make_result(ctx, "t2_f5_project_godot_name_and_no_repo_teamwork", 2, "F5", "project.godot keeps config/name='守望小铺' and repo working tree has no .agents/teamwork/ or temp clutter", len(ev) == 0, f"{len(ev)} issue(s)", ev)


@register_check(2, "F5", "t2_f5_story_rules_6_arcs_complete", "story_rules.json defines all 6 arcs (main, sq1..sq5) with concise, non-slop titles/descriptions")
def check_t2_f5_story_rules_arcs(ctx: VerifyContext) -> CheckResult:
    rel = "data/story_rules.json"
    if not ctx.exists(rel):
        return make_result(ctx, "t2_f5_story_rules_6_arcs_complete", 2, "F5", "story_rules.json 6 arcs complete", False, f"missing {rel}")
    sr = ctx.read_json(rel)
    arcs = sr.get("arcs") or []
    ids = {a.get("id") for a in arcs}
    ev: list[str] = []
    missing = sorted({"main", "sq1", "sq2", "sq3", "sq4", "sq5"} - ids)
    if missing:
        ev.append(f"missing arcs: {missing}")
    for a in arcs:
        aid = a.get("id")
        for k in ("title", "description"):
            val = (a.get(k) or "").strip()
            if not val:
                ev.append(f"arc {aid}: empty {k}")
            hits = detect_ai_buzzwords(val) + detect_em_dash(val) + detect_legacy_terms(val)
            if hits:
                ev.append(f"arc {aid}.{k}: {hits}")
    return make_result(ctx, "t2_f5_story_rules_6_arcs_complete", 2, "F5", "story_rules.json defines all 6 arcs (main, sq1..sq5) with concise, non-slop titles/descriptions", len(ev) == 0, f"{len(arcs)} arcs", ev)


# --- T2 F6 Boundaries ---

@register_check(2, "F6", "t2_f6_runtime_isolated_save_dir", "GameRoot.cs isolates smoke/capture saves using temp dir and DisableLegacyMigration = true")
def check_t2_f6_isolated_saves(ctx: VerifyContext) -> CheckResult:
    rel = "src/Godot/GameRoot.cs"
    if not ctx.exists(rel):
        return make_result(ctx, "t2_f6_runtime_isolated_save_dir", 2, "F6", "GameRoot temp-save isolation", False, f"missing {rel}")
    txt = ctx.read_text(rel)
    required = ("_tempRunSaveDir", "DisableLegacyMigration = true", "SuppressPersistence = ", "SuppressWindowChanges = ")
    ev = [f"{rel}: missing '{tok}'" for tok in required if tok not in txt]
    return make_result(ctx, "t2_f6_runtime_isolated_save_dir", 2, "F6", "GameRoot.cs isolates smoke/capture saves using temp dir and DisableLegacyMigration = true", len(ev) == 0, "ok" if not ev else f"{len(ev)} missing", ev)


@register_check(2, "F6", "t2_f6_capture_png_validity", "Runtime: every captured PNG has valid PNG chunks/zlib/IEND, 1280x720 dimensions, and size > 10KB", runtime_only=True)
def check_t2_f6_png_valid(ctx: VerifyContext) -> CheckResult:
    gated = skip_or_fail_runtime(ctx, "t2_f6_capture_png_validity", 2, "F6", "Runtime: every captured PNG has valid PNG chunks/zlib/IEND, 1280x720 dimensions, and size > 10KB")
    if gated is not None:
        return gated
    res = ctx.ensure_runtime_capture()
    sdir: Path = res["screenshots_dir"]
    pngs = sorted(sdir.glob("*.png"))
    ev: list[str] = []
    if not pngs:
        ev.append(f"no PNG files in {sdir}")
    for p in pngs:
        ok_hdr, msg, size, w, h = inspect_png(p)
        expected_dims = COMPACT_SCREENSHOT_DIMS.get(p.name, (1280, 720))
        if not ok_hdr:
            ev.append(f"{p.name}: {msg}")
        elif (w, h) != expected_dims:
            ev.append(f"{p.name}: dimensions {w}x{h} != {expected_dims[0]}x{expected_dims[1]}")
        elif size <= 10_000:
            ev.append(f"{p.name}: size {size} <= 10000 bytes")
    return make_result(ctx, "t2_f6_capture_png_validity", 2, "F6", "Runtime: every captured PNG has valid PNG chunks/zlib/IEND, 1280x720 dimensions, and size > 10KB", len(ev) == 0, f"{len(pngs)} PNG(s) checked", ev)


@register_check(2, "F6", "t2_f6_capture_stress_shots_present", "Runtime: key baseline and stress PNGs exist in screenshots output", runtime_only=True)
def check_t2_f6_stress_shots(ctx: VerifyContext) -> CheckResult:
    gated = skip_or_fail_runtime(ctx, "t2_f6_capture_stress_shots_present", 2, "F6", "Runtime: key baseline and stress PNGs exist")
    if gated is not None:
        return gated
    res = ctx.ensure_runtime_capture()
    sdir: Path = res["screenshots_dir"]
    ev = [f"missing {name}" for name in KEY_STRESS_SCREENSHOT_NAMES if not (sdir / name).is_file()]
    return make_result(ctx, "t2_f6_capture_stress_shots_present", 2, "F6", "Runtime: key baseline and stress PNGs exist in screenshots output", len(ev) == 0, f"{len(KEY_STRESS_SCREENSHOT_NAMES) - len(ev)}/{len(KEY_STRESS_SCREENSHOT_NAMES)} present", ev)


@register_check(2, "F6", "t2_f6_smoke_no_csharp_exceptions", "Runtime: Godot smoke output prints [SmokeTest] PASS! and contains zero ERROR:, SCRIPT ERROR:, or Unhandled exception", runtime_only=True)
def check_t2_f6_smoke_clean(ctx: VerifyContext) -> CheckResult:
    gated = skip_or_fail_runtime(ctx, "t2_f6_smoke_no_csharp_exceptions", 2, "F6", "Runtime: smoke output free of errors/exceptions")
    if gated is not None:
        return gated
    res = ctx.run_bat_command("smoke", ["smoke"], timeout=300)
    combined = res["stdout"] + "\n" + res["stderr"]
    ev = [ln for ln in combined.splitlines() if any(tok in ln for tok in ("ERROR:", "SCRIPT ERROR:", "Unhandled exception", "[SmokeTest] Assertion failed"))]
    if "[SmokeTest] PASS!" not in res["stdout"]:
        ev.append("missing '[SmokeTest] PASS!' in smoke stdout")
    ok = res["returncode"] == 0 and len(ev) == 0
    return make_result(ctx, "t2_f6_smoke_no_csharp_exceptions", 2, "F6", "Runtime: Godot smoke output prints [SmokeTest] PASS! and contains zero ERROR:, SCRIPT ERROR:, or Unhandled exception", ok, f"exit={res['returncode']}, errors={len(ev)}", ev)


@register_check(2, "F6", "t2_f6_dialogue_check_zero_warnings", "tools/dialogue_md.py check prints OK: with zero stderr output")
def check_t2_f6_dialogue_zero_warn(ctx: VerifyContext) -> CheckResult:
    res = ctx.run_dialogue_check()
    ok = res["returncode"] == 0 and "OK:" in res["stdout"] and not res["stderr"].strip()
    ev = [] if ok else [f"stdout={res['stdout'].strip()}", f"stderr={res['stderr'].strip()}"]
    return make_result(ctx, "t2_f6_dialogue_check_zero_warnings", 2, "F6", "tools/dialogue_md.py check prints OK: with zero stderr output", ok, "clean" if ok else "warnings/errors emitted", ev)


# =============================================================================
# TIER 3 — CROSS-FEATURE COMBINATIONS (6 pairwise checks)
# =============================================================================

@register_check(3, "F1+F2+F5", "t3_core_fallback_matches_json", "NarrativeTextDef.cs and StoryModels.cs default strings match endings.json, narrative_texts.json, story_rules.json")
def check_t3_core_fallback_sync(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    nt_rel = "src/Core/Models/NarrativeTextDef.cs"
    sm_rel = "src/Core/Models/StoryModels.cs"
    if ctx.exists(nt_rel) and ctx.exists("data/endings.json") and ctx.exists("data/narrative_texts.json"):
        nt_cs = ctx.read_text(nt_rel)
        cs_lits = {val for _, val, _ in extract_cs_string_literals(nt_cs)}
        endings = ctx.read_json("data/endings.json")
        nt_json = ctx.read_json("data/narrative_texts.json")
        for jpath, val in walk_json_strings(endings):
            if CJK_RE.search(val) and val not in cs_lits:
                ev.append(f"NarrativeTextDef.cs out of sync with endings.json {jpath}: '{val[:40]}'")
        for jpath, val in walk_json_strings(nt_json):
            if CJK_RE.search(val) and val not in cs_lits:
                ev.append(f"NarrativeTextDef.cs out of sync with narrative_texts.json {jpath}: '{val[:40]}'")
    else:
        ev.append("missing NarrativeTextDef.cs or endings/narrative_texts JSON")

    if ctx.exists(sm_rel) and ctx.exists("data/story_rules.json"):
        sm_cs = ctx.read_text(sm_rel)
        sr_json = ctx.read_json("data/story_rules.json")
        for arc in sr_json.get("arcs") or []:
            title = arc.get("title", "")
            desc = arc.get("description", "")
            if title and f'"{title}"' not in sm_cs:
                ev.append(f"StoryModels.cs missing arc title '{title}'")
            if desc and f'"{desc}"' not in sm_cs:
                ev.append(f"StoryModels.cs missing arc description '{desc[:40]}'")
    return make_result(ctx, "t3_core_fallback_matches_json", 3, "F1+F2+F5", "NarrativeTextDef.cs and StoryModels.cs default strings match endings.json, narrative_texts.json, story_rules.json", len(ev) == 0, f"{len(ev)} drift(s)", ev)


@register_check(3, "F2+F5", "t3_commission_errors_map_compact", "Every CommissionSystem.cs error message maps cleanly through ShopTheme.CompactCommissionReason")
def check_t3_commission_compact(ctx: VerifyContext) -> CheckResult:
    cs_rel = "src/Core/Systems/CommissionSystem.cs"
    th_rel = "src/Godot/ShopTheme.cs"
    if not (ctx.exists(cs_rel) and ctx.exists(th_rel)):
        return make_result(ctx, "t3_commission_errors_map_compact", 3, "F2+F5", "CommissionSystem errors map to CompactCommissionReason", False, "missing file")
    cs_txt = ctx.read_text(cs_rel)
    th_txt = ctx.read_text(th_rel)
    # Extract tokens checked inside CompactCommissionReason using brace-depth matching
    m_ccr = re.search(r"string\s+CompactCommissionReason\b[^{]*\{", th_txt)
    ccr_body = ""
    if m_ccr:
        depth = 1
        pos = m_ccr.end()
        while pos < len(th_txt) and depth > 0:
            if th_txt[pos] == "{":
                depth += 1
            elif th_txt[pos] == "}":
                depth -= 1
            pos += 1
        ccr_body = th_txt[m_ccr.start():pos]
    branch_tokens = re.findall(r'raw\.Contains\(\s*"([^"]+)"', ccr_body)
    ev: list[str] = []
    if not branch_tokens:
        ev.append("ShopTheme.cs: CompactCommissionReason tokens not found")
    for line_no, val, line_text in extract_cs_string_literals(cs_txt):
        # Verify all player-facing CanStartCommission / WarehouseFull reason strings map to a CompactCommissionReason branch
        is_compact_target = any(
            code in line_text
            for code in ("CommissionLocked", "InsufficientCash", "InsufficientMaterial", "WarehouseFull", "Fail(")
        )
        if is_compact_target and CJK_RE.search(val):
            if not any(tok in val for tok in branch_tokens):
                ev.append(f"{cs_rel}:{line_no}: error '{val}' does not match any CompactCommissionReason branch {branch_tokens}")
    return make_result(ctx, "t3_commission_errors_map_compact", 3, "F2+F5", "Every CommissionSystem.cs error message maps cleanly through ShopTheme.CompactCommissionReason", len(ev) == 0, f"{len(ev)} unmapped error(s)", ev)


@register_check(3, "F2+F5", "t3_papers_masthead_strip_nonempty", "All 20 papers.json subHeadlines + fallback yield non-empty meta after stripping '青山镇报 · '")
def check_t3_papers_masthead(ctx: VerifyContext) -> CheckResult:
    ev: list[str] = []
    if ctx.exists("src/Godot/ShopTheme.cs") and 'Replace("青山镇报 · ", ""' not in ctx.read_text("src/Godot/ShopTheme.cs"):
        ev.append("ShopTheme.cs: MakeNewspaperMasthead missing '青山镇报 · ' strip logic")
    if ctx.exists("data/papers.json"):
        for p in ctx.read_json("data/papers.json"):
            sub = p.get("subHeadline", "")
            stripped = sub.replace("青山镇报 · ", "", 1).strip() if sub.startswith("青山镇报 · ") else ""
            if not stripped:
                ev.append(f"papers.json day={p.get('day')}: empty masthead meta for {sub!r}")
    if ctx.exists("data/narrative_texts.json"):
        fb_sub = ctx.read_json("data/narrative_texts.json").get("fallbackPaperSubHeadline", "")
        stripped_fb = fb_sub.replace("青山镇报 · ", "", 1).strip() if fb_sub.startswith("青山镇报 · ") else ""
        if not stripped_fb:
            ev.append(f"narrative_texts.json fallbackPaperSubHeadline: empty masthead meta for {fb_sub!r}")
    return make_result(ctx, "t3_papers_masthead_strip_nonempty", 3, "F2+F5", "All 20 papers.json subHeadlines + fallback yield non-empty meta after stripping '青山镇报 · '", len(ev) == 0, f"{len(ev)} issue(s)", ev)


@register_check(3, "F3+F4+F6", "t3_ui_contract_names_and_gameroot_hooks", "All PROJECT.md Interface Contract Control Names exist in Views AND GameRoot.cs exercises Feature #9 smoke/capture hooks")
def check_t3_ui_contract_hooks(ctx: VerifyContext) -> CheckResult:
    vdir = ctx.root / "src" / "Godot" / "Views"
    gr_rel = "src/Godot/GameRoot.cs"
    if not vdir.is_dir() or not ctx.exists(gr_rel):
        return make_result(ctx, "t3_ui_contract_names_and_gameroot_hooks", 3, "F3+F4+F6", "Interface Contract Control Names in Views and GameRoot", False, "missing Views or GameRoot.cs")
    views_blob = "\n".join(strip_cs_comments(p.read_text(encoding="utf-8")) for p in sorted(vdir.glob("*.cs")))
    gr_txt = strip_cs_comments(ctx.read_text(gr_rel))
    ev: list[str] = []
    for name in CONTRACT_CONTROL_NAMES:
        if f'"{name}"' not in views_blob:
            ev.append(f"Views: missing contract Control.Name '{name}'")
    for hook in GAMEROOT_REQUIRED_HOOKS:
        if f'"{hook}"' not in gr_txt:
            ev.append(f"GameRoot.cs: does not hook Feature #9 control '{hook}'")
    for pref in GAMEROOT_REQUIRED_PREFIXES:
        if not re.search(rf'"[^"]*?{re.escape(pref)}', gr_txt):
            ev.append(f"GameRoot.cs: does not hook Feature #9 dynamic control '{pref}*'")
    return make_result(ctx, "t3_ui_contract_names_and_gameroot_hooks", 3, "F3+F4+F6", "All PROJECT.md Interface Contract Control Names exist in Views AND GameRoot.cs exercises Feature #9 smoke/capture hooks", len(ev) == 0, f"{len(CONTRACT_CONTROL_NAMES)} contract names", ev)


@register_check(3, "F3+F4", "t3_contrast_all_surface_pairs", "Pairwise WCAG 2.1 contrast check across ShopTheme and all View foreground/background pairs")
def check_t3_contrast_all_pairs(ctx: VerifyContext) -> CheckResult:
    theme_rel = "src/Godot/ShopTheme.cs"
    if not ctx.exists(theme_rel):
        return make_result(ctx, "t3_contrast_all_surface_pairs", 3, "F3+F4", "Pairwise WCAG contrast across theme and views", False, f"missing {theme_rel}")
    theme_raw = ctx.read_text(theme_rel)
    theme_stripped = strip_cs_comments(theme_raw)
    tcolors = parse_theme_colors(theme_raw)
    ev: list[str] = []
    theme_pairs = [
        ("ShopTheme.Ink", "ShopTheme.PaperBg", 4.5),
        ("ShopTheme.InkSecondary", "ShopTheme.PaperSubtle", 4.5),
        ("ShopTheme.StageInk", "ShopTheme.StageBg", 4.5),
        ("ShopTheme.StageInkMuted", "ShopTheme.StageBarBg", 4.5),
        ("ShopTheme.StageInkMuted", "ShopTheme.StageSurface", 4.5),
        ("ShopTheme.StageInkMuted", "ShopTheme.StageHover", 4.5),
        ("ShopTheme.InkMuted", "ShopTheme.PaperSubtle", 4.5),
        ("ShopTheme.InkMuted", "ShopTheme.StageHover", 4.5),
        ("ShopTheme.StageInkBrass", "ShopTheme.StageSurface", 4.5),
        ("ShopTheme.StageInkBrass", "ShopTheme.StageBg", 4.5),
        ("ShopTheme.DangerInk", "ShopTheme.StageSurface", 4.5),
        ("ShopTheme.DangerInk", "ShopTheme.CounterRecessBg", 4.5),
        ("Colors.White", "ShopTheme.StampRed", 4.5),
        ("Colors.White", "ShopTheme.StampRedPressed", 4.5),
    ]
    for fg_k, bg_k, min_cr in theme_pairs:
        if fg_k in tcolors and bg_k in tcolors:
            cr = contrast_ratio(tcolors[fg_k][:3], tcolors[bg_k][:3])
            if cr < min_cr:
                ev.append(f"ShopTheme pair {fg_k} on {bg_k}: {cr:.2f}:1 < {min_cr}:1")

    # G-03: StyleStageButton pressed/hover-pressed contrast
    ssb_body = extract_cs_method_body(theme_stripped, r"\bvoid\s+StyleStageButton\s*\([^)]*\)")
    if ssb_body is not None:
        ssb_locs, ssb_lexprs = collect_local_colors(ssb_body, tcolors)
        m_pbox = re.search(r'AddThemeStyleboxOverride\s*\(\s*"pressed"\s*,\s*MakeBox\s*\(', ssb_body)
        pbox_res = extract_balanced_delims(ssb_body, m_pbox.end() - 1, "(", ")") if m_pbox else None
        p_bg_rgba = None
        if pbox_res is not None:
            p_args = split_cs_args(pbox_res[0])
            if p_args:
                p_bg_rgba = resolve_cs_color_rgba(p_args[0], tcolors, ssb_locs)
        if p_bg_rgba is not None:
            p_bg = p_bg_rgba[:3]
            for prop in ("font_pressed_color", "font_hover_pressed_color"):
                m_pc = re.search(rf'AddThemeColorOverride\s*\(\s*"{prop}"\s*,', ssb_body)
                if m_pc:
                    ov_res = extract_balanced_delims(ssb_body, ssb_body.find("(", m_pc.start()), "(", ")")
                    if ov_res is not None:
                        ov_args = split_cs_args(ov_res[0])
                        if len(ov_args) >= 2:
                            _check_fg_contrast(ev, f"{theme_rel}: StyleStageButton {prop}", ov_args[1], p_bg, "pressedBg", tcolors, ssb_locs, ssb_lexprs)

    # G-03: HudIconButton._Draw() HoverPressed handling and light ink on #7E2A1C pressed bg
    hib_rel = "src/Godot/Views/HudIconButton.cs"
    if ctx.exists(hib_rel):
        hib_txt = strip_cs_comments(ctx.read_text(hib_rel))
        hib_draw = extract_cs_method_body(hib_txt, r"\boverride\s+void\s+_Draw\s*\(\s*\)") or hib_txt
        if "HoverPressed" not in hib_draw:
            ev.append(f"{hib_rel}: _Draw() does not handle DrawMode.HoverPressed")
        hib_locs, hib_lexprs = collect_local_colors(hib_draw, tcolors)
        m_ink = re.search(r"\bvar\s+ink\s*=\s*([^;]+);", hib_draw)
        pressed_bg = tcolors.get("ShopTheme.StampRedPressed", parse_hex_color_rgba("7E2A1C"))[:3]
        if m_ink:
            branches = expand_cs_color_branches(m_ink.group(1))
            if not branches:
                ev.append(f"{hib_rel}: unresolved ink branches")
            else:
                # Pressed branch (first branch of (_active || isPressed) ? Colors.White : ShopTheme.Ink) must meet >= 4.5:1 on #7E2A1C
                _check_fg_contrast(ev, f"{hib_rel}: pressed icon ink", branches[0], pressed_bg, "#7E2A1C", tcolors, hib_locs, hib_lexprs)
                if len(branches) < 2 or ("isPressed" not in m_ink.group(1) and "Pressed" not in m_ink.group(1)):
                    ev.append(f"{hib_rel}: ink selection does not switch to light ink when pressed")

    # G-03: ShopIcons.IconActionButton._Draw() maps HoverPressed to font_pressed_color (not font_hover_color)
    si_rel = "src/Godot/Views/ShopIcons.cs"
    if ctx.exists(si_rel):
        si_txt = strip_cs_comments(ctx.read_text(si_rel))
        idx_iab = si_txt.find("class IconActionButton")
        if idx_iab >= 0:
            iab_block = si_txt[idx_iab:]
            iab_draw = extract_cs_method_body(iab_block, r"\boverride\s+void\s+_Draw\s*\(\s*\)") or iab_block
            if re.search(r"Hover\s+or\s+BaseButton\.DrawMode\.HoverPressed|HoverPressed\s+or\s+BaseButton\.DrawMode\.Hover", iab_draw):
                ev.append(f"{si_rel}: IconActionButton._Draw() groups HoverPressed with font_hover_color instead of font_pressed_color")
            elif not re.search(r"Pressed\s+or\s+BaseButton\.DrawMode\.HoverPressed|HoverPressed\s+or\s+BaseButton\.DrawMode\.Pressed", iab_draw):
                ev.append(f"{si_rel}: IconActionButton._Draw() does not map HoverPressed to font_pressed_color")

    # G-04: TrashBinControl._Draw() _dropHover bg vs DangerInk >= 4.5:1
    tb_rel = "src/Godot/Views/TrashBinControl.cs"
    if ctx.exists(tb_rel):
        tb_txt = strip_cs_comments(ctx.read_text(tb_rel))
        tb_draw = extract_cs_method_body(tb_txt, r"\boverride\s+void\s+_Draw\s*\(\s*\)") or tb_txt
        m_tb_bg = re.search(r"\bColor\s+bg\s*=\s*_dropHover\s*\?\s*([^:]+):", tb_draw)
        if m_tb_bg:
            hover_rgba = resolve_cs_color_rgba(m_tb_bg.group(1).strip(), tcolors)
            if hover_rgba is None:
                ev.append(f"{tb_rel}: unresolved _dropHover bg '{m_tb_bg.group(1).strip()}'")
            elif "DangerInk" in tcolors:
                cr = contrast_ratio(tcolors["DangerInk"][:3], hover_rgba[:3])
                if cr < 4.5:
                    ev.append(f"{tb_rel}: DangerInk on _dropHover bg contrast {cr:.2f}:1 < 4.5:1")

    # G-04: CounterSlotControl._Draw() CounterRecessBg.Lerp(...) state fills vs status inks >= 4.5:1
    cs_rel = "src/Godot/Views/CounterSlotControl.cs"
    if ctx.exists(cs_rel):
        cs_txt = strip_cs_comments(ctx.read_text(cs_rel))
        cs_draw = extract_cs_method_body(cs_txt, r"\boverride\s+void\s+_Draw\s*\(\s*\)") or cs_txt
        recess = tcolors.get("ShopTheme.CounterRecessBg")
        if recess is not None:
            for m_lerp in re.finditer(r"CounterRecessBg\.Lerp\(\s*([^,]+)\s*,\s*([0-9.]+)f?\s*\)", cs_draw):
                tgt_expr = m_lerp.group(1).strip()
                weight = float(m_lerp.group(2))
                tgt_rgba = resolve_cs_color_rgba(tgt_expr, tcolors)
                if tgt_rgba is None:
                    ev.append(f"{cs_rel}: unresolved Lerp color '{tgt_expr}'")
                    continue
                lerp_rgb = tuple(recess[i] + (tgt_rgba[i] - recess[i]) * weight for i in range(3))
                if "DangerInk" in tgt_expr and "DangerInk" in tcolors:
                    cr = contrast_ratio(tcolors["DangerInk"][:3], lerp_rgb)
                    if cr < 4.5:
                        ev.append(f"{cs_rel}: DangerInk on CounterRecessBg.Lerp({tgt_expr}, {weight}) contrast {cr:.2f}:1 < 4.5:1")
                elif "DropValidBorder" in tgt_expr and "PineInk" in tcolors:
                    cr = contrast_ratio(tcolors["PineInk"][:3], lerp_rgb)
                    if cr < 4.5:
                        ev.append(f"{cs_rel}: PineInk on CounterRecessBg.Lerp({tgt_expr}, {weight}) contrast {cr:.2f}:1 < 4.5:1")
                elif "StageInkBrass" in tgt_expr and "Ink" in tcolors:
                    cr = contrast_ratio(tcolors["Ink"][:3], lerp_rgb)
                    if cr < 4.5:
                        ev.append(f"{cs_rel}: Ink on CounterRecessBg.Lerp({tgt_expr}, {weight}) contrast {cr:.2f}:1 < 4.5:1")

    # G-09: MorningCounterView.DrawEnvelope() sealColor branches vs ShopIconKind.Mailbox ink >= 4.5:1
    mc_rel = "src/Godot/Views/MorningCounterView.cs"
    if ctx.exists(mc_rel):
        mc_txt = strip_cs_comments(ctx.read_text(mc_rel))
        env_body = extract_cs_method_body(mc_txt, r"\bvoid\s+DrawEnvelope\s*\([^)]*\)")
        if env_body is None:
            ev.append(f"{mc_rel}: DrawEnvelope method not found")
        else:
            mc_locs, mc_lexprs = collect_local_colors(env_body, tcolors)
            seal_expr: str | None = None
            m_seal = re.search(r"\b(?:var|Color)\s+sealColor\s*=\s*([^;]+);", env_body)
            if m_seal:
                seal_expr = m_seal.group(1).strip()
            else:
                for m_dr in re.finditer(r"\bDrawRect\s*\(", env_body):
                    dr_res = extract_balanced_delims(env_body, m_dr.end() - 1, "(", ")")
                    if dr_res is None:
                        continue
                    dr_args = split_cs_args(dr_res[0])
                    if len(dr_args) >= 2 and "tip" in dr_args[0]:
                        seal_expr = dr_args[1].strip()
                        break

            ink_expr: str | None = None
            for m_di in re.finditer(r"\bShopIcons\.DrawIcon\s*\(", env_body):
                di_res = extract_balanced_delims(env_body, m_di.end() - 1, "(", ")")
                if di_res is None:
                    continue
                di_args = split_cs_args(di_res[0])
                if len(di_args) >= 4 and "ShopIconKind.Mailbox" in di_args[1]:
                    ink_expr = di_args[3].strip()
                    break

            if seal_expr is None:
                ev.append(f"{mc_rel}: DrawEnvelope sealColor not found")
            elif ink_expr is None:
                ev.append(f"{mc_rel}: DrawEnvelope ShopIcons.DrawIcon(..., ShopIconKind.Mailbox, ...) not found")
            else:
                flap_bg = parse_hex_color_rgba("E5CA9B")[:3]
                seal_branches = resolve_cs_color_branches_rgba(seal_expr, tcolors, mc_locs, mc_lexprs)
                ink_branches = resolve_cs_color_branches_rgba(ink_expr, tcolors, mc_locs, mc_lexprs)
                for s_branch, s_rgba in seal_branches:
                    if s_rgba is None:
                        ev.append(f"{mc_rel}: DrawEnvelope unresolved sealColor '{s_branch}'")
                        continue
                    if s_rgba[3] < 0.85:
                        ev.append(f"{mc_rel}: DrawEnvelope sealColor alpha {s_rgba[3]:.2f} < 0.85 ({s_branch})")
                        continue
                    s_rgb = alpha_composite(s_rgba, flap_bg) if s_rgba[3] < 1.0 else s_rgba[:3]
                    for i_branch, i_rgba in ink_branches:
                        if i_rgba is None:
                            ev.append(f"{mc_rel}: DrawEnvelope unresolved Mailbox ink '{i_branch}'")
                            continue
                        if i_rgba[3] < 0.85:
                            ev.append(f"{mc_rel}: DrawEnvelope Mailbox ink alpha {i_rgba[3]:.2f} < 0.85 ({i_branch})")
                            continue
                        fg_rgb = alpha_composite(i_rgba, s_rgb) if i_rgba[3] < 1.0 else i_rgba[:3]
                        cr = contrast_ratio(fg_rgb, s_rgb)
                        if cr < 4.5:
                            ev.append(f"{mc_rel}: DrawEnvelope Mailbox {i_branch} on seal {s_branch} contrast {cr:.2f}:1 < 4.5:1")

    # Reuse primary and sibling view contrast findings
    r1 = check_t1_f4_primary_contrast(ctx)
    r2 = check_t2_f4_full_contrast(ctx)
    ev.extend(r1.evidence)
    ev.extend(r2.evidence)
    return make_result(ctx, "t3_contrast_all_surface_pairs", 3, "F3+F4", "Pairwise WCAG 2.1 contrast check across ShopTheme and all View foreground/background pairs", len(ev) == 0, f"{len(ev)} low-contrast pair(s)", ev)


@register_check(3, "F3+F4+F6", "t3_runtime_screenshot_bundle_states", "Runtime: screenshot bundle exits 0 and includes all baseline, 7 M3 expanded, and 960x540 compact PNGs", runtime_only=True)
def check_t3_runtime_bundle_states(ctx: VerifyContext) -> CheckResult:
    gated = skip_or_fail_runtime(ctx, "t3_runtime_screenshot_bundle_states", 3, "F3+F4+F6", "Runtime: screenshot bundle covers all baseline, M3 expanded, and compact PNGs")
    if gated is not None:
        return gated
    res = ctx.ensure_runtime_capture()
    sdir: Path = res["screenshots_dir"]
    ev: list[str] = []
    if res["returncode"] != 0:
        ev.append(f"capture exit={res['returncode']}: {res.get('stderr', '').strip()[:200]}")
    for name in (*BASELINE_SCREENSHOT_NAMES, *M3_EXPANDED_SCREENSHOT_NAMES):
        p = sdir / name
        if not p.is_file():
            ev.append(f"missing required PNG: {name}")
            continue
        ok_hdr, msg, size, w, h = inspect_png(p)
        if not ok_hdr or (w, h) != (1280, 720) or size <= 10_000:
            ev.append(f"{name}: invalid ({msg}, {w}x{h}, {size}B)")
    for name, dims in COMPACT_SCREENSHOT_DIMS.items():
        p = sdir / name
        if not p.is_file():
            ev.append(f"missing compact PNG: {name}")
            continue
        ok_hdr, msg, size, w, h = inspect_png(p)
        if not ok_hdr or (w, h) != dims or size <= 10_000:
            ev.append(f"{name}: invalid ({msg}, {w}x{h}, {size}B; expected {dims[0]}x{dims[1]})")
    total_pngs = len(list(sdir.glob("*.png")))
    if total_pngs < 32:
        ev.append(f"total PNG count {total_pngs} < 32")
    return make_result(ctx, "t3_runtime_screenshot_bundle_states", 3, "F3+F4+F6", "Runtime: screenshot bundle exits 0 and includes all baseline, 7 M3 expanded, and 960x540 compact PNGs", len(ev) == 0, f"{total_pngs} PNGs, {len(ev)} issue(s)", ev)


# =============================================================================
# TIER 4 — REAL-WORLD APPLICATION / RELEASE ACCEPTANCE (5 scenarios)
# =============================================================================

@register_check(4, "F1+F5", "t4_release_diff_and_dialogue_guard", f"Release scope audit: {len(PROTECTED_DIALOGUE_STEMS) * 2} dialogue files untouched, zero .csproj/.sln edits, zero stray files")
def check_t4_release_diff(ctx: VerifyContext) -> CheckResult:
    sub_checks = (
        check_t1_f1_json_count(ctx),
        check_t1_f1_md_count(ctx),
        check_t1_f1_json_git_clean(ctx),
        check_t1_f1_md_git_clean(ctx),
        check_t1_f1_pairing_utf8(ctx),
        check_t2_f1_no_bom(ctx),
        check_t2_f1_no_extra_files(ctx),
        check_t1_f5_no_proj_edits(ctx),
        check_t1_f5_scope_hygiene(ctx),
        check_t2_f5_project_name_clean(ctx),
    )
    failed = [c for c in sub_checks if c.status != "PASS"]
    ev = [f"{c.check_id}: {c.details}" for c in failed]
    return make_result(ctx, "t4_release_diff_and_dialogue_guard", 4, "F1+F5", f"Release scope audit: {len(PROTECTED_DIALOGUE_STEMS) * 2} dialogue files untouched, zero .csproj/.sln edits, zero stray files", len(failed) == 0, f"{len(sub_checks) - len(failed)}/{len(sub_checks)} passed", ev)


@register_check(4, "F2+F5", "t4_non_dialogue_copy_sweep", "Full R1 + AGENTS.md literary & UI copy audit across all JSONs, Core mirrors, and Godot views")
def check_t4_copy_sweep(ctx: VerifyContext) -> CheckResult:
    sub_checks = (
        check_t1_f2_no_ai_buzzwords(ctx),
        check_t1_f2_no_em_dash(ctx),
        check_t1_f2_no_redundant_excl(ctx),
        check_t1_f2_quotes_and_x(ctx),
        check_t1_f2_terminology_masthead(ctx),
        check_t1_f5_core_mirrors_clean(ctx),
        check_t1_f5_sibling_clean(ctx),
        check_t1_f5_commissions_clean(ctx),
        check_t2_f2_placeholders(ctx),
        check_t2_f2_zero_fallback(ctx),
        check_t2_f2_mails_14(ctx),
        check_t2_f5_story_rules_arcs(ctx),
        check_t3_core_fallback_sync(ctx),
    )
    failed = [c for c in sub_checks if c.status != "PASS"]
    ev = [f"{c.check_id}: {c.details}" for c in failed]
    return make_result(ctx, "t4_non_dialogue_copy_sweep", 4, "F2+F5", "Full R1 + AGENTS.md literary & UI copy audit across all JSONs, Core mirrors, and Godot views", len(failed) == 0, f"{len(sub_checks) - len(failed)}/{len(sub_checks)} passed", ev)


@register_check(4, "F3+F4", "t4_primary_ui_clarity_and_iconization", "End-to-end R2 folding + R3 iconization + contrast compliance across all views")
def check_t4_ui_compliance(ctx: VerifyContext) -> CheckResult:
    sub_checks = (
        check_t1_f3_shopview_folding(ctx),
        check_t1_f3_hud_popover_close(ctx),
        check_t1_f3_titleview_uncluttered(ctx),
        check_t1_f3_endingview_toggle(ctx),
        check_t1_f3_overlays_mail_accordion(ctx),
        check_t1_f4_shopicons(ctx),
        check_t1_f4_avg_quick_strip(ctx),
        check_t1_f4_captions_removed(ctx),
        check_t1_f4_primary_contrast(ctx),
        check_t1_f4_no_agents_ui(ctx),
        check_t2_f3_gameroot_hooks(ctx),
        check_t2_f4_full_contrast(ctx),
        check_t2_f4_enum_exhaustive(ctx),
        check_t2_f5_findchild_integrity(ctx),
        check_t3_ui_contract_hooks(ctx),
    )
    failed = [c for c in sub_checks if c.status != "PASS"]
    ev = [f"{c.check_id}: {c.details}" for c in failed]
    return make_result(ctx, "t4_primary_ui_clarity_and_iconization", 4, "F3+F4", "End-to-end R2 folding + R3 iconization + contrast compliance across all views", len(failed) == 0, f"{len(sub_checks) - len(failed)}/{len(sub_checks)} passed", ev)


@register_check(4, "F6", "t4_engineering_runtime_gate", "Runtime: sequential ./run.bat check -> ./run.bat test -> ./run.bat smoke exit 0 with clean output", runtime_only=True)
def check_t4_engineering_gate(ctx: VerifyContext) -> CheckResult:
    gated = skip_or_fail_runtime(ctx, "t4_engineering_runtime_gate", 4, "F6", "Runtime: sequential ./run.bat check -> ./run.bat test -> ./run.bat smoke exit 0")
    if gated is not None:
        return gated
    r_chk = ctx.run_bat_command("check", ["check"], timeout=120)
    r_tst = check_t1_f6_dotnet_tests(ctx)
    r_smk = check_t2_f6_smoke_clean(ctx)
    ev: list[str] = []
    if r_chk["returncode"] != 0:
        ev.append(f"check exit={r_chk['returncode']}")
    if "OK:" not in r_chk["stdout"]:
        ev.append("check stdout missing 'OK:'")
    if r_chk["stderr"].strip():
        ev.append(f"check stderr not empty: {r_chk['stderr'].strip()[:200]}")
    if r_tst.status != "PASS":
        ev.append(f"test {r_tst.status}: {r_tst.details}")
    if r_smk.status != "PASS":
        ev.append(f"smoke {r_smk.status}: {r_smk.details}")
    return make_result(ctx, "t4_engineering_runtime_gate", 4, "F6", "Runtime: sequential ./run.bat check -> ./run.bat test -> ./run.bat smoke exit 0 with clean output", len(ev) == 0, "all passed" if not ev else "; ".join(ev), ev)


@register_check(4, "F3+F4+F6", "t4_visual_bundle_acceptance", "Runtime: --capture-screenshots produces all baseline, M3 expanded, stress, and 960x540 PNGs", runtime_only=True)
def check_t4_visual_bundle(ctx: VerifyContext) -> CheckResult:
    gated = skip_or_fail_runtime(ctx, "t4_visual_bundle_acceptance", 4, "F3+F4+F6", "Runtime: --capture-screenshots produces >= 32 valid 1280x720 PNGs")
    if gated is not None:
        return gated
    res = ctx.ensure_runtime_capture()
    sdir: Path = res["screenshots_dir"]
    pngs = sorted(sdir.glob("*.png"))
    ev: list[str] = []
    if res["returncode"] != 0:
        ev.append(f"capture exit={res['returncode']}")
    if len(pngs) < 32:
        ev.append(f"found {len(pngs)} PNGs (< 32)")
    required_names = list(dict.fromkeys((*BASELINE_SCREENSHOT_NAMES, *M3_EXPANDED_SCREENSHOT_NAMES, *KEY_STRESS_SCREENSHOT_NAMES, *COMPACT_SCREENSHOT_DIMS.keys())))
    for name in required_names:
        if not (sdir / name).is_file():
            ev.append(f"missing required PNG: {name}")
    for p in pngs:
        ok_hdr, msg, size, w, h = inspect_png(p)
        expected_dims = COMPACT_SCREENSHOT_DIMS.get(p.name, (1280, 720))
        if not ok_hdr or (w, h) != expected_dims or size <= 10_000:
            ev.append(f"{p.name}: {msg} ({w}x{h}, {size}B; expected {expected_dims[0]}x{expected_dims[1]})")
    return make_result(ctx, "t4_visual_bundle_acceptance", 4, "F3+F4+F6", "Runtime: --capture-screenshots produces all baseline, M3 expanded, stress, and 960x540 PNGs", len(ev) == 0, f"{len(pngs)} valid PNGs" if not ev else f"{len(ev)} issue(s)", ev)


# =============================================================================
# SELF-TEST SYNTHETIC FIXTURES (--self-test)
# =============================================================================

def _make_valid_png_bytes(width: int = 1280, height: int = 720, min_bytes: int = 12_000) -> bytes:
    """Create a valid uncompressed/deflated PNG with IHDR dimensions and size > min_bytes."""
    def chunk(tag: bytes, payload: bytes) -> bytes:
        crc = zlib.crc32(tag + payload) & 0xFFFFFFFF
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", crc)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)
    # 1 scanline (RGB + filter byte) repeated or padded via zlib stored blocks
    row = b"\x00" + b"\xf6\xef\xe2" * 4  # tiny valid IDAT + tEXt padding chunk for size
    # Wait: an actual valid IDAT matching width*height is tiny when all-zeros compressed!
    scanline = b"\x00" + (b"\xf6\xef\xe2" * width)
    raw = scanline * 16  # partial or full; make full 720 rows? 1280*3*720 = 2.7MB compresses to ~4KB
    full_raw = scanline * height
    idat = zlib.compress(full_raw, level=1)
    pad_len = max(0, min_bytes - len(idat) - 100)
    chunks = [
        b"\x89PNG\r\n\x1a\n",
        chunk(b"IHDR", ihdr),
        chunk(b"IDAT", idat),
    ]
    if pad_len > 0:
        chunks.append(chunk(b"tEXt", b"Comment\x00" + (b"x" * pad_len)))
    chunks.append(chunk(b"IEND", b""))
    return b"".join(chunks)


def _create_clean_synthetic_repo(repo_dir: Path, real_root: Path) -> Path:
    """Build an isolated passing synthetic repo fixture with git history & valid PNG bundle."""
    # Copy real protected dialogues & dialogue_md.py (read-only copy into temp dir)
    for sub in ("data/dialogues", "data/dialogues_md"):
        shutil.copytree(real_root / sub, repo_dir / sub)

    (repo_dir / "tools").mkdir(parents=True, exist_ok=True)
    shutil.copy2(real_root / "tools" / "dialogue_md.py", repo_dir / "tools" / "dialogue_md.py")
    shutil.copy2(real_root / "tools" / "dev.py", repo_dir / "tools" / "dev.py")
    shutil.copy2(Path(__file__), repo_dir / "tools" / "verify_e2e.py")
    shutil.copy2(real_root / "run.bat", repo_dir / "run.bat")
    shutil.copy2(real_root / "data" / "config.json", repo_dir / "data" / "config.json")
    shutil.copy2(real_root / "data" / "schedule.json", repo_dir / "data" / "schedule.json")
    shutil.copy2(real_root / "data" / "items.json", repo_dir / "data" / "items.json")
    (repo_dir / "scenes").mkdir(parents=True, exist_ok=True)
    shutil.copy2(real_root / "scenes" / "Main.tscn", repo_dir / "scenes" / "Main.tscn")
    (repo_dir / "project.godot").write_text('[application]\nconfig/name="守望小铺"\n', encoding="utf-8")

    for csproj in (
        "Shopkeeper.csproj",
        "Shopkeeper.sln",
        "src/Core/Shopkeeper.Core.csproj",
        "tests/Shopkeeper.Core.Tests/Shopkeeper.Core.Tests.csproj",
    ):
        dst = repo_dir / csproj
        dst.parent.mkdir(parents=True, exist_ok=True)
        dst.write_text("<Project />\n", encoding="utf-8")

    # Clean non-dialogue JSONs
    endings = {
        "bankruptcy": {
            "title": "周转中断 · 暂停营业",
            "leadParagraph": "第 {day} 日打烊扣除水电开销后，账面结余跌至 {cash}，现钱不够进货。",
            "notes": ["卷闸门暂时落下，等父亲回来后再作盘算。"],
        },
        "goodEnding": {
            "title": "二十日期满 · 灯火照常",
            "leadParagraph": "二十天期满，父亲回到青山镇，柜台干净，账本分明。",
            "epilogues": [
                {"id": "sq1", "conditionFlag": "sq1_completed", "text": "周老伯留下的黄铜怀表与青花小杯摆在柜台后。", "fallbackText": "周老伯仍记挂着守望小铺。"},
                {"id": "sq2", "conditionFlag": "sq2_got_radio", "text": "老李每晚八点听评书。", "fallbackText": "老李下班后仍在巷口独自发愁。"},
                {
                    "id": "sq3",
                    "branches": [
                        {"conditionFlag": "sq3_essay_received", "text": "小敏把写到小铺的作文本送给了阿林。"},
                        {"conditionFlag": "sq3_candy_sale", "text": "小敏考了九十分，来铺子买到了棒棒糖。"},
                        {"conditionFlag": "sq3_candy_gift", "text": "小敏带走了阿林送的一根棒棒糖。"},
                        {"conditionFlag": "sq3_simin_ended", "text": "小敏听说铺子里没棒棒糖，再去别处看看。"},
                    ],
                    "fallbackText": "小铺的货架上摆过不少零食，从前也会留几根棒棒糖。",
                },
                {
                    "id": "sq4",
                    "branches": [
                        {"lock": {"requiredFlags": ["sq4_completed", "sq4_toy_sales"]}, "text": "杨易收走了 {sq4_toy_sales} 件木头玩具，还送来亲手雕的小木偶。"},
                        {"lock": {"requiredFlags": ["sq4_completed"]}, "text": "杨易带着亲手雕刻的小木头玩具来到铺子。"},
                        {"lock": {"requiredFlags": ["sq4_toy_sales"]}, "text": "杨易带走了 {sq4_toy_sales} 件木头玩具。"},
                    ],
                    "fallbackText": "小镇画师杨易常经过铺子打听木头玩具。",
                },
                {"id": "sq5", "conditionFlag": "sq5_chats", "text": "老陈聊了 {sq5_chats} 回镇报。", "fallbackText": "老陈仍夹着《青山镇报》在街口踱步。"},
            ],
        },
    }
    (repo_dir / "data" / "endings.json").write_text(json.dumps(endings, ensure_ascii=False, indent=2), encoding="utf-8")

    nt = {
        "defaultBuyGreetingTemplate": "店里有「{item}」吗？我按 ¥{price} 收一件。",
        "defaultSellGreetingTemplate": "家里闲着的物件，拿来给你瞧瞧。",
        "fallbackPaperHeadlineTemplate": "青山镇报 · 第 {day} 日",
        "fallbackPaperSubHeadline": "青山镇报 · 集市如常，秋意渐浓",
        "fallbackPaperBody": "镇上各条巷子照常开市。",
        "sonEveningReflections": [
            {"minPerspective": 0, "text": "老爸定下的价钱薄利，可街坊们常来坐坐。"},
            {"minPerspective": 2, "text": "现在我总算明白，老爸为什么舍不得关掉这间铺子。"},
        ],
        "collectorMilestones": [
            {"requiredSales": 3, "flag": "sq4_milestone_3", "notification": "杨易在守望小铺收齐了好几件木头玩具。"},
        ],
    }
    (repo_dir / "data" / "narrative_texts.json").write_text(json.dumps(nt, ensure_ascii=False, indent=2), encoding="utf-8")

    # Clean items.json override (keep same IDs/names so dialogue_md.py check passes!)
    items_data = json.loads((real_root / "data" / "items.json").read_text(encoding="utf-8"))
    for it in items_data:
        it["description"] = "日常用到的实用旧物。"
    (repo_dir / "data" / "items.json").write_text(json.dumps(items_data, ensure_ascii=False, indent=2), encoding="utf-8")

    comms_data = json.loads((real_root / "data" / "commissions.json").read_text(encoding="utf-8"))
    for c in comms_data:
        c["description"] = "街坊手艺人代为加工。"
    (repo_dir / "data" / "commissions.json").write_text(json.dumps(comms_data, ensure_ascii=False, indent=2), encoding="utf-8")

    custs_data = json.loads((real_root / "data" / "customers.json").read_text(encoding="utf-8"))
    for cu in custs_data:
        cu["defaultGreeting"] = "今日铺子里可还清闲。"
        cu["buyGreetingTemplates"] = ["我想按 ¥{price} 买一件「{item}」。"]
        cu["sellGreetingTemplates"] = ["这件物件您瞧瞧值不值 ¥{price}。"]
    (repo_dir / "data" / "customers.json").write_text(json.dumps(custs_data, ensure_ascii=False, indent=2), encoding="utf-8")

    mails_data = json.loads((real_root / "data" / "mails.json").read_text(encoding="utf-8"))
    for m in mails_data:
        m["title"] = f"第 {m.get('day', 1)} 日家信"
        m["body"] = "铺子里一切如常，照应好街坊生意即可。"
    (repo_dir / "data" / "mails.json").write_text(json.dumps(mails_data, ensure_ascii=False, indent=2), encoding="utf-8")

    papers_data = json.loads((real_root / "data" / "papers.json").read_text(encoding="utf-8"))
    for p in papers_data:
        p["headline"] = f"镇上第 {p['day']} 日见闻"
        p["subHeadline"] = f"青山镇报 · 1995年秋 · 第{p['day']}期"
        p["body"] = "今日集市平稳。"
    (repo_dir / "data" / "papers.json").write_text(json.dumps(papers_data, ensure_ascii=False, indent=2), encoding="utf-8")

    sr_data = json.loads((real_root / "data" / "story_rules.json").read_text(encoding="utf-8"))
    for a in sr_data["arcs"]:
        a["description"] = "青山镇老街故事线。"
    (repo_dir / "data" / "story_rules.json").write_text(json.dumps(sr_data, ensure_ascii=False, indent=2), encoding="utf-8")

    # Clean Core files
    (repo_dir / "src" / "Core" / "Models").mkdir(parents=True, exist_ok=True)
    (repo_dir / "src" / "Core" / "State").mkdir(parents=True, exist_ok=True)
    (repo_dir / "src" / "Core" / "Systems").mkdir(parents=True, exist_ok=True)
    # Build NarrativeTextDef.cs with all strings from endings & narrative_texts + explicit FallbackPaperSubHeadline
    nt_lits = [v for _, v in walk_json_strings(endings) if CJK_RE.search(v)] + [v for _, v in walk_json_strings(nt) if CJK_RE.search(v)]
    nt_body = (
        "namespace Shopkeeper.Core.Models;\npublic class NarrativeTextDef {\n"
        f'    public string FallbackPaperSubHeadline {{ get; set; }} = "{nt["fallbackPaperSubHeadline"]}";\n'
        + "\n".join(f'    public string S{i} = "{s}";' for i, s in enumerate(nt_lits))
        + "\n}\n"
    )
    (repo_dir / "src" / "Core" / "Models" / "NarrativeTextDef.cs").write_text(nt_body, encoding="utf-8")

    arc_lits = "\n".join(
        f'    public string A{i} = "{a["title"]}";\n    public string D{i} = "{a["description"]}";'
        for i, a in enumerate(sr_data["arcs"])
    )
    (repo_dir / "src" / "Core" / "Models" / "StoryModels.cs").write_text(f"namespace Shopkeeper.Core.Models;\npublic class StoryModels {{\n{arc_lits}\n}}\n", encoding="utf-8")
    (repo_dir / "src" / "Core" / "Models" / "CustomerDef.cs").write_text("namespace Shopkeeper.Core.Models;\npublic class CustomerDef {}\n", encoding="utf-8")
    (repo_dir / "src" / "Core" / "State" / "CustomerVisit.cs").write_text("namespace Shopkeeper.Core.State;\npublic class CustomerVisit {}\n", encoding="utf-8")
    (repo_dir / "src" / "Core" / "Models" / "GameSettings.cs").write_text("namespace Shopkeeper.Core.Models;\npublic class GameSettings { public int W = 960; public int H = 540; }\n", encoding="utf-8")

    (repo_dir / "src" / "Core" / "GameSession.cs").write_text(
        'namespace Shopkeeper.Core;\npublic class GameSession { string[] k = {"售出","收下","收购","婉拒","获得","交付","留念","现金","丢弃"}; }\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Core" / "Systems" / "CommissionSystem.cs").write_text(
        'namespace Shopkeeper.Core.Systems;\npublic class CommissionSystem {\n'
        '    void Fail(string m) {}\n'
        '    void Test() { Fail("资金不足。"); Fail("缺少原料×1。"); Fail("委托进行中。"); Fail("尚未解锁。"); Fail("仓库已满。"); }\n'
        '}\n',
        encoding="utf-8",
    )
    for sysf in ("EconomySystem.cs", "PressAndMailSystem.cs", "StoryProcessor.cs", "NarrativeRunner.cs"):
        (repo_dir / "src" / "Core" / "Systems" / sysf).write_text(f"// clean {sysf}\n", encoding="utf-8")

    # Clean Godot files
    (repo_dir / "src" / "Godot" / "Views").mkdir(parents=True, exist_ok=True)
    shutil.copy2(real_root / "src" / "Godot" / "ShopTheme.cs", repo_dir / "src" / "Godot" / "ShopTheme.cs")
    (repo_dir / "src" / "Godot" / "GameSaveService.cs").write_text('public class GameSaveService { string s = "晨间备货"; }\n', encoding="utf-8")
    (repo_dir / "src" / "Godot" / "DialogueHistory.cs").write_text('public class DialogueHistory { string s = "旁白"; }\n', encoding="utf-8")

    (repo_dir / "src" / "Godot" / "Views" / "ShopIcons.cs").write_text(
        'using Godot;\nnamespace Shopkeeper.GodotUI.Views;\n'
        'public enum ShopIconKind { Log, Auto, Fast, Hide, Save, Close }\n'
        'public static class ShopIcons {\n'
        '    public static void DrawIcon(CanvasItem c, ShopIconKind kind) {\n'
        '        int _count = 1; if (_count > 0) {}\n'
        '        switch (kind) {\n'
        '            case ShopIconKind.Log: break;\n'
        '            case ShopIconKind.Auto: break;\n'
        '            case ShopIconKind.Fast: break;\n'
        '            case ShopIconKind.Hide: break;\n'
        '            case ShopIconKind.Save: break;\n'
        '            case ShopIconKind.Close: break;\n'
        '        }\n'
        '    }\n'
        '    public static Button MakeIconButton() => new Button { CustomMinimumSize = new(36, 32) };\n'
        '    public partial class IconActionButton : Button {\n'
        '        public override void _Draw() {\n'
        '            var mode = GetDrawMode();\n'
        '            var ink = mode is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed ? GetThemeColor("font_pressed_color") : mode == BaseButton.DrawMode.Hover ? GetThemeColor("font_hover_color") : GetThemeColor("font_color");\n'
        '        }\n'
        '    }\n'
        '}\n',
        encoding="utf-8",
    )
    shutil.copy2(real_root / "src" / "Godot" / "Views" / "HudIconButton.cs", repo_dir / "src" / "Godot" / "Views" / "HudIconButton.cs")

    (repo_dir / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
        'public class ShopView {\n'
        '    bool _hudTelemetryExpanded;\n'
        '    bool _rackCommExpanded;\n'
        '    bool _rackMemorialExpanded;\n'
        '    bool _tradeDetailExpanded;\n'
        '    void Build() {\n'
        '        var t1 = new Button { Name = "HudTelemetryToggle" };\n'
        '        var t2 = new Button { Name = "RackCommToggle" };\n'
        '        var t3 = new Button { Name = "RackMemorialToggle" };\n'
        '        var t4 = new Button { Name = "TradeDetailToggle" };\n'
        '        _hudPopover = new PanelContainer { Visible = false };\n'
        '        _rackCommFlow.Visible = _rackCommExpanded;\n'
        '        _rackMemorialFlow.Visible = _rackMemorialExpanded;\n'
        '        _tradeDetailBox.Visible = _tradeDetailExpanded;\n'
        '        var q1 = new Button { Name = "QuickLogButton", TooltipText = "记录" };\n'
        '        var q2 = new Button { Name = "QuickAutoButton", TooltipText = "自动" };\n'
        '        var q3 = new Button { Name = "QuickFastButton", TooltipText = "快进" };\n'
        '        var q4 = new Button { Name = "QuickHideButton", TooltipText = "隐藏" };\n'
        '        var q5 = new Button { Name = "QuickSaveButton", TooltipText = "存档" };\n'
        '        var m = new Button { Name = "MorningSaveButton" };\n'
        '        var tp = new Button { Name = "TradePrimaryButton" };\n'
        '        var s = "婉拒";\n'
        '        if (Key.Escape == 0 && GetGlobalRect().HasPoint(Vector2.Zero)) {}\n'
        '    }\n'
        '    void SetAvgBoxContent() {\n'
        '        _speakerNameLabel.AddThemeColorOverride(\n'
        '            "font_color",\n'
        '            isProtagonist ? new Color("#D9B06A") : new Color("F4EEE3"));\n'
        '    }\n'
        '}\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Godot" / "Views" / "TitleView.cs").write_text(
        'public class TitleView {\n'
        '    Label _continueMetaLabel = new();\n'
        '    Button _continueBtn = new() { Name = "ContinueButton" };\n'
        '    void Build() {\n'
        '        _continueBtn.AddChild(_continueMetaLabel);\n'
        '        var b = new Button { Name = "LoadSlotsButton" };\n'
        '        var c = new Button { Name = "SettingsButton" };\n'
        '        var d = new Button { Name = "TitleContinueDetailToggle" };\n'
        '    }\n'
        '    public void SetSaveState(bool canContinue, string? saveSummary, bool canOpenLoadSlots, int usableSaveCount) {\n'
        '        _continueMetaLabel.Text = canContinue ? FormatDayBadge(saveSummary) : string.Empty;\n'
        '    }\n'
        '    static string FormatDayBadge(string? s) => s ?? "";\n'
        '}\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Godot" / "Views" / "EndingView.cs").write_text(
        'public class EndingView {\n'
        '    int _memorialCount;\n'
        '    void Build() {\n'
        '        var te = new Button { Name = "EndingEpilogueToggle" };\n'
        '        var tm = new Button { Name = "EndingMemorialToggle" };\n'
        '        var d1 = new PanelContainer { Name = "EndingEpilogueDrawer", Visible = false };\n'
        '        var d2 = new PanelContainer { Name = "EndingMemorialSection", Visible = false };\n'
        '        SetDrawersExpanded(false, false);\n'
        '        _memorialCount = memorials.Count;\n'
        '        tm.Visible = _memorialCount > 0;\n'
        '        var lbl = "留念库";\n'
        '    }\n'
        '    void SetDrawersExpanded(bool e, bool m) {}\n'
        '}\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Godot" / "Views" / "OverlaysView.cs").write_text(
        'public class OverlaysView {\n'
        '    HashSet<string> _openedMailSet = new();\n'
        '    string g = "▸▾";\n'
        '    string s1 = "ShopMemorialSection"; string s2 = "ShopMemorialFlow";\n'
        '    string s3 = "OverlayMemorialSection"; string s4 = "OverlayMemorialFlow";\n'
        '    var _closeBtn = new Button { Text = "×", TooltipText = "关闭", AccessibilityName = "关闭" };\n'
        '    void RenderMail() {\n'
        '        if (!ReadMailIds.Contains(id) || ClaimedMailAttachments.Contains(id)) {}\n'
        '        var hdr = new Button { Name = $"MailAccordionHeader_{mail.Id}" };\n'
        '        var body = new MarginContainer { Name = $"MailAccordionBody_{mail.Id}" };\n'
        '        var act = new Button { Name = $"MailActionButton_{mail.Id}" };\n'
        '    }\n'
        '    void AddTabButton(bool active) {\n'
        '        if (active) {\n'
        '            btn.AddThemeStyleboxOverride("normal", ShopTheme.MakeBox(ShopTheme.Ink, ShopTheme.Ink, 2, 14, 5, 1));\n'
        '            btn.AddThemeColorOverride("font_color", ShopTheme.StageBg);\n'
        '            btn.AddThemeColorOverride("font_hover_color", ShopTheme.StageBg);\n'
        '        }\n'
        '    }\n'
        '    void RenderBacklog() {\n'
        '        var c = kind switch { LogEntryKind.Notice => ShopTheme.StageInkMuted, _ => ShopTheme.StageInk };\n'
        '    }\n'
        '}\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Godot" / "Views" / "SaveLoadView.cs").write_text(
        'public class SaveLoadView {\n'
        '    string[] states = {"存档损坏", "空档位", "确认覆盖", "确认读取", "确认删除"};\n'
        '    void Build() {\n'
        '        var b0 = new Button { Name = "AutoSaveLoadButton" };\n'
        '        var b1 = new Button { Name = $"ManualSlotActionButton_{slot.SlotIndex}" };\n'
        '        var b2 = new Button { Name = $"ManualSlotDeleteButton_{slot.SlotIndex}" };\n'
        '    }\n'
        '    var _closeBtn = new Button { Text = "×", TooltipText = "关闭" };\n'
        '    static void StyleModeTab(Button btn, bool active) {\n'
        '        if (active) {\n'
        '            btn.AddThemeStyleboxOverride("normal", ShopTheme.MakeBox(new Color("#35241A"), ShopTheme.StageInkBrass, 2, 14, 4, 1));\n'
        '            btn.AddThemeColorOverride("font_color", new Color("#F6EFE2"));\n'
        '            btn.AddThemeColorOverride("font_hover_color", Colors.White);\n'
        '            btn.AddThemeColorOverride("font_pressed_color", new Color("F6EFE2"));\n'
        '        }\n'
        '    }\n'
        '}\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Godot" / "Views" / "SettingsView.cs").write_text(
        'public class SettingsView {\n'
        '    string[] names = {"SettingsReturnTitleButton", "SettingsLoadButton", "确认返回", "确认退出"};\n'
        '    var _closeBtn = new Button { Text = "×", TooltipText = "关闭" };\n'
        '}\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Godot" / "Views" / "ShopDragController.cs").write_text(
        'public class ShopDragController {\n'
        '    void _Draw() { var g = "物"; DrawRect(badgeRect, new Color(0.11f, 0.08f, 0.06f, 0.86f)); DrawString(f, p, s, 0, 28f, 10, new Color("F4EEE3")); }\n'
        '}\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Godot" / "Views" / "WarehouseGridControl.cs").write_text(
        'public class WarehouseGridControl { void _Draw() { var g = "物"; } }\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Godot" / "Views" / "MorningCounterView.cs").write_text(
        'public class MorningCounterView {\n'
        '    void _Ready() { var _letters = new Button { Name = "Letters", AccessibilityName = "来信", TooltipText = "来信" }; }\n'
        '    void DrawEnvelope(Rect2 page) {\n'
        '        var sealColor = _pendingCount > 0 ? ShopTheme.StampRed : ShopTheme.InkMuted;\n'
        '        DrawRect(new Rect2(tip - new Vector2(10, 7), new Vector2(20, 14)), sealColor);\n'
        '        ShopIcons.DrawIcon(this, ShopIconKind.Mailbox, new Rect2(tip - new Vector2(6, 6), new Vector2(12, 12)), new Color("F6EFE2"), 1.3f);\n'
        '    }\n'
        '}\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Godot" / "Views" / "TrashBinControl.cs").write_text(
        'public class TrashBinControl {\n'
        '    void _Ready() { TooltipText = "丢弃物品"; }\n'
        '    public override void _Draw() {\n'
        '        Color bg = _dropHover ? new Color(0.91f, 0.83f, 0.78f, 1f) : ShopTheme.PaperSubtle;\n'
        '    }\n'
        '}\n',
        encoding="utf-8",
    )
    (repo_dir / "src" / "Godot" / "Views" / "CounterSlotControl.cs").write_text(
        'public class CounterSlotControl {\n'
        '    public override void _Draw() {\n'
        '        var bg1 = ShopTheme.CounterRecessBg.Lerp(ShopTheme.DangerInk, 0.06f);\n'
        '        var bg2 = ShopTheme.CounterRecessBg.Lerp(ShopTheme.DropValidBorder, 0.14f);\n'
        '        var bg3 = ShopTheme.CounterRecessBg.Lerp(ShopTheme.StageInkBrass, 0.14f);\n'
        '        var bg4 = ShopTheme.CounterRecessBg.Lerp(ShopTheme.DangerInk, 0.08f);\n'
        '        var g = "物";\n'
        '    }\n'
        '}\n',
        encoding="utf-8",
    )

    # Clean GameRoot.cs (includes Feature #9 hooks, isolation, no (972, 498), valid comments/SmokeTest!)
    gr_lines = [
        "using Godot;",
        "public class GameRoot {",
        '    string _tempRunSaveDir = "";',
        "    bool DisableLegacyMigration = true;",
        "    bool SuppressPersistence = true;",
        "    bool SuppressWindowChanges = true;",
        "    void Hook() {",
        '        // Comment with ! and 1x1 must be ignored by lexer',
        '        // Previously: FindChild("OldRemovedButton")',
        '        GD.Print("[SmokeTest] PASS!");',
        '        if (!t.Contains(\'(\') && !t.Contains(\'（\')) {}',
        '        var k = new[] {"售出","收下","收购","婉拒","获得","交付","留念","现金","丢弃"};',
    ]
    for hook in GAMEROOT_REQUIRED_HOOKS:
        gr_lines.append(f'        FindChild("{hook}");')
    gr_lines.extend([
        '        FindChild("ManualSlotActionButton_1");',
        '        FindChild("ManualSlotDeleteButton_2");',
        '        FindChild("MailAccordionHeader_mail_father_day1");',
        '        FindChild("MailAccordionBody_mail_father_day1");',
        '        FindChild("MailActionButton_mail_father_day5");',
        '        FindChild("ShopMemorialFlow");',
        '        FindChild("OverlayMemorialFlow");',
        "    }",
        "}",
    ])
    (repo_dir / "src" / "Godot" / "GameRoot.cs").write_text("\n".join(gr_lines) + "\n", encoding="utf-8")

    # Valid 1280x720 screenshots bundle + 7 M3 expanded PNGs + compact 960x540 trade screenshot
    shots_dir = repo_dir / "_shots"
    shots_dir.mkdir(parents=True, exist_ok=True)
    valid_png = _make_valid_png_bytes(1280, 720, 12_000)
    for name in list(BASELINE_SCREENSHOT_NAMES) + list(M3_EXPANDED_SCREENSHOT_NAMES) + ["04b_single_item_trade.png"]:
        (shots_dir / name).write_bytes(valid_png)
    (shots_dir / "21_compact_960x540_trade.png").write_bytes(_make_valid_png_bytes(960, 540, 12_000))

    # Git init + commit so git checks work genuinely
    subprocess.run(["git", "init"], cwd=str(repo_dir), capture_output=True, check=True)
    subprocess.run(["git", "config", "user.email", "e2e@example.com"], cwd=str(repo_dir), capture_output=True, check=True)
    subprocess.run(["git", "config", "user.name", "E2E"], cwd=str(repo_dir), capture_output=True, check=True)
    subprocess.run(["git", "add", "."], cwd=str(repo_dir), capture_output=True, check=True)
    subprocess.run(["git", "commit", "-m", "clean baseline"], cwd=str(repo_dir), capture_output=True, check=True)
    return shots_dir


def run_self_test() -> int:
    print("Running tools/verify_e2e.py --self-test ...")
    failures: list[str] = []
    mut_count = 0

    with tempfile.TemporaryDirectory(prefix="verify_e2e_selftest_") as td:
        base = Path(td)
        clean_repo = base / "clean"
        clean_repo.mkdir()
        shots_dir = _create_clean_synthetic_repo(clean_repo, DEFAULT_ROOT)

        # 1. Verify ALL non-runtime checks PASS on the clean synthetic repo
        ctx_clean = VerifyContext(clean_repo, with_runtime=False, screenshots_dir=shots_dir)
        # Pre-seed capture cache so PNG validators can also be exercised without invoking Godot
        ctx_clean._runtime_cache["capture"] = {"returncode": 0, "stdout": "[Capture] Saved screenshots", "stderr": "", "screenshots_dir": shots_dir}
        for chk in CHECKS:
            if chk.runtime_only:
                continue
            res = chk.fn(ctx_clean)
            if res.status != "PASS":
                failures.append(f"Clean fixture expected PASS on {chk.check_id}, got {res.status}: {res.details} {res.evidence}")

        # Exercise PNG validity & bundle checks directly on valid PNG fixture
        ctx_clean.with_runtime = True
        for fn in (check_t2_f6_png_valid, check_t2_f6_stress_shots, check_t3_runtime_bundle_states, check_t4_visual_bundle):
            res = fn(ctx_clean)
            if res.status != "PASS":
                failures.append(f"Clean PNG fixture expected PASS on {res.check_id}, got {res.status}: {res.details} {res.evidence}")
        ctx_clean.cleanup()

        # 2. Targeted negative mutation tests (every detector must catch its target fault)
        def assert_mutation_fails(label: str, mutate_fn: Callable[[Path, Path], None], check_fn: Callable[[VerifyContext], CheckResult], runtime_mode: bool = False) -> None:
            nonlocal mut_count
            mut_count += 1
            mrepo = base / f"mut_{label}"
            shutil.copytree(clean_repo, mrepo)
            mshots = mrepo / "_shots"
            mutate_fn(mrepo, mshots)
            mctx = VerifyContext(mrepo, with_runtime=runtime_mode, screenshots_dir=mshots)
            if runtime_mode:
                mctx._runtime_cache["capture"] = {"returncode": 0, "stdout": "", "stderr": "", "screenshots_dir": mshots}
            res = check_fn(mctx)
            mctx.cleanup()
            if res.status != "FAIL":
                failures.append(f"Mutation '{label}' expected FAIL on {res.check_id}, got {res.status}")

        # Mut 1: Protected dialogue modified
        assert_mutation_fails(
            "dirty_dialogue",
            lambda r, _: (r / "data" / "dialogues" / "main_day1_opening.json").write_text("{}", encoding="utf-8"),
            check_t1_f1_json_git_clean,
        )
        # Mut 2: AI buzzword
        def _mut_buzz(r: Path, _: Path) -> None:
            p = r / "data" / "endings.json"
            d = json.loads(p.read_text(encoding="utf-8"))
            d["bankruptcy"]["notes"].append("此外，打造无缝格局至关重要。")
            p.write_text(json.dumps(d, ensure_ascii=False), encoding="utf-8")
        assert_mutation_fails("ai_buzzword", _mut_buzz, check_t1_f2_no_ai_buzzwords)

        # Mut 3: Prose em-dash (and verify standalone "—" is exempted in prose check)
        def _mut_emdash(r: Path, _: Path) -> None:
            p = r / "data" / "mails.json"
            d = json.loads(p.read_text(encoding="utf-8"))
            d[0]["body"] = "老街灯火——一直亮着。"
            p.write_text(json.dumps(d, ensure_ascii=False), encoding="utf-8")
        assert_mutation_fails("prose_em_dash", _mut_emdash, check_t1_f2_no_em_dash)

        # Mut 4: Redundant exclamation mark
        def _mut_excl(r: Path, _: Path) -> None:
            p = r / "data" / "customers.json"
            d = json.loads(p.read_text(encoding="utf-8"))
            d[0]["defaultGreeting"] = "今天生意真好！"
            p.write_text(json.dumps(d, ensure_ascii=False), encoding="utf-8")
        assert_mutation_fails("redundant_excl", _mut_excl, check_t1_f2_no_redundant_excl)

        # Mut 5: Mixed quotes & half-width x multiplier
        assert_mutation_fails(
            "quotes_and_half_x",
            lambda r, _: (r / "src" / "Core" / "Systems" / "CommissionSystem.cs").write_text(
                'public class CommissionSystem { string s = "缺少\\"原料\\"x1。"; }\n', encoding="utf-8"
            ),
            check_t1_f2_quotes_and_x,
        )
        # Mut 6: Legacy term
        assert_mutation_fails(
            "legacy_term",
            lambda r, _: (r / "src" / "Godot" / "Views" / "EndingView.cs").write_text(
                'public class EndingView { string s = "店墙留念"; }\n', encoding="utf-8"
            ),
            check_t1_f2_terminology_masthead,
        )
        # Mut 7: Missing ShopIcons.cs
        assert_mutation_fails(
            "missing_shopicons",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopIcons.cs").unlink(),
            check_t1_f4_shopicons,
        )
        # Mut 8: Dark-on-dark contrast
        assert_mutation_fails(
            "dark_on_dark",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
                'public class ShopView {\n  void SetAvgBoxContent() {\n    _speakerNameLabel.AddThemeColorOverride("font_color", ShopTheme.StageInk);\n  }\n}\n',
                encoding="utf-8",
            ),
            check_t1_f4_primary_contrast,
        )
        # Mut 9: Unfolded primary UI
        assert_mutation_fails(
            "unfolded_ui",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text("public class ShopView {}\n", encoding="utf-8"),
            check_t1_f3_shopview_folding,
        )
        # Mut 10: Missing FindChild target
        assert_mutation_fails(
            "missing_findchild",
            lambda r, _: (r / "src" / "Godot" / "GameRoot.cs").write_text(
                'public class GameRoot { void F() { FindChild("NonExistentButton"); } }\n', encoding="utf-8"
            ),
            check_t2_f5_findchild_integrity,
        )
        # Mut 11: Corrupt PNG / wrong dimension PNG
        assert_mutation_fails(
            "corrupt_png",
            lambda _, s: (s / "01_title.png").write_bytes(b"NOT_A_PNG"),
            check_t2_f6_png_valid,
            runtime_mode=True,
        )
        assert_mutation_fails(
            "wrong_dim_png",
            lambda _, s: (s / "01_title.png").write_bytes(_make_valid_png_bytes(640, 480, 12_000)),
            check_t4_visual_bundle,
            runtime_mode=True,
        )
        # Mut 12: Commission UI restatement
        def _mut_comm(r: Path, _: Path) -> None:
            p = r / "data" / "commissions.json"
            d = json.loads(p.read_text(encoding="utf-8"))
            d[0]["description"] = "一天即可交货，卖价很稳。"
            p.write_text(json.dumps(d, ensure_ascii=False), encoding="utf-8")
        assert_mutation_fails("comm_restatement", _mut_comm, check_t1_f5_commissions_clean)

        # Mut 13: AGENTS.md UI explanation
        assert_mutation_fails(
            "agents_ui_explain",
            lambda r, _: (r / "src" / "Godot" / "Views" / "SettingsView.cs").write_text(
                'public class SettingsView { string tip = "点击按钮即可开启功能"; }\n', encoding="utf-8"
            ),
            check_t1_f4_no_agents_ui,
        )

        # Mut 14-33: Adversarial edge-case detectors from Reviewer & Challenger remediation
        assert_mutation_fails(
            "caption_draw_envelope",
            lambda r, _: (r / "src" / "Godot" / "Views" / "MorningCounterView.cs").write_text(
                'public class MorningCounterView {\n  void DrawEnvelope(Rect2 page) { string name = "来信"; DrawString(f, p, name); }\n}\n',
                encoding="utf-8",
            ),
            check_t1_f4_captions_removed,
        )
        assert_mutation_fails(
            "caption_trash_drawstring",
            lambda r, _: (r / "src" / "Godot" / "Views" / "TrashBinControl.cs").write_text(
                'public class TrashBinControl {\n  public override void _Draw() {\n    DrawString(\n      ShopTheme.FontRegular,\n      Vector2.Zero,\n      _dropHover ? "丢弃" : "废品筐");\n  }\n}\n',
                encoding="utf-8",
            ),
            check_t1_f4_captions_removed,
        )
        assert_mutation_fails(
            "caption_modal_text_close",
            lambda r, _: (r / "src" / "Godot" / "Views" / "SettingsView.cs").write_text(
                'public class SettingsView { var b = new Button { Text = "关闭" }; }\n',
                encoding="utf-8",
            ),
            check_t1_f4_captions_removed,
        )
        assert_mutation_fails(
            "interp_nested_legacy",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
                'public class ShopView { string s = $"名称：{Get("老街小铺")} 正常"; }\n',
                encoding="utf-8",
            ),
            check_t1_f2_terminology_masthead,
        )
        assert_mutation_fails(
            "same_line_gdprint_sibling",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
                'public class ShopView { void F() { GD.Print("dbg"); string ui = "此外，打造无缝格局！"; } }\n',
                encoding="utf-8",
            ),
            check_t1_f2_no_ai_buzzwords,
        )
        assert_mutation_fails(
            "unicode_escape_slop",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
                'public class ShopView { string s = "\\u6253\\u9020\\u65e0\\u7f1d"; }\n',
                encoding="utf-8",
            ),
            check_t1_f2_no_ai_buzzwords,
        )
        def _mut_bujin_gengshi(r: Path, _: Path) -> None:
            p = r / "data" / "endings.json"
            d = json.loads(p.read_text(encoding="utf-8"))
            d["bankruptcy"]["notes"].append("这不仅是手艺，更是心意。")
            p.write_text(json.dumps(d, ensure_ascii=False), encoding="utf-8")
        assert_mutation_fails("ai_bujin_gengshi", _mut_bujin_gengshi, check_t1_f2_no_ai_buzzwords)

        def _mut_bushi_comma_ershi(r: Path, _: Path) -> None:
            p = r / "data" / "endings.json"
            d = json.loads(p.read_text(encoding="utf-8"))
            d["bankruptcy"]["notes"].append("不是为了赚钱，而是为了街坊。")
            p.write_text(json.dumps(d, ensure_ascii=False), encoding="utf-8")
        assert_mutation_fails("ai_bushi_comma_ershi", _mut_bushi_comma_ershi, check_t1_f2_no_ai_buzzwords)

        assert_mutation_fails(
            "trailing_half_x",
            lambda r, _: (r / "src" / "Core" / "Systems" / "CommissionSystem.cs").write_text(
                'public class CommissionSystem { string s = "需要 2x 旧物"; }\n',
                encoding="utf-8",
            ),
            check_t1_f2_quotes_and_x,
        )
        assert_mutation_fails(
            "saveload_dark_on_dark_hex",
            lambda r, _: (r / "src" / "Godot" / "Views" / "SaveLoadView.cs").write_text(
                'public class SaveLoadView {\n  static void StyleModeTab(Button btn, bool active) {\n    if (active) {\n      var activeBg = new Color("35241A");\n      btn.AddThemeColorOverride("font_color", new Color("201510"));\n    }\n  }\n}\n',
                encoding="utf-8",
            ),
            check_t1_f4_primary_contrast,
        )
        assert_mutation_fails(
            "drag_dark_on_dark_rgba",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopDragController.cs").write_text(
                'public class ShopDragController {\n  void _Draw() { DrawRect(badgeRect, new Color(0.11f, 0.08f, 0.06f, 0.86f)); DrawString(f, p, s, 0, 28f, 10, new Color(0.1f, 0.1f, 0.1f, 1f)); }\n}\n',
                encoding="utf-8",
            ),
            check_t2_f4_full_contrast,
        )
        assert_mutation_fails(
            "overlays_notice_color8",
            lambda r, _: (r / "src" / "Godot" / "Views" / "OverlaysView.cs").write_text(
                'public class OverlaysView {\n  void RenderBacklog() { var c = kind switch { LogEntryKind.Notice => Color.Color8(220, 210, 195), _ => ShopTheme.StageInk }; }\n}\n',
                encoding="utf-8",
            ),
            check_t2_f4_full_contrast,
        )
        assert_mutation_fails(
            "shopview_multiline_low_alpha",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
                'public class ShopView {\n  void SetAvgBoxContent() {\n    _speakerNameLabel.AddThemeColorOverride(\n      "font_color",\n      new Color(1.0f, 1.0f, 1.0f, 0.05f));\n  }\n}\n',
                encoding="utf-8",
            ),
            check_t1_f4_primary_contrast,
        )
        assert_mutation_fails(
            "fake_shopview_toggles",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
                'public class ShopView {\n'
                '  bool _hudTelemetryExpanded = false;\n'
                '  void Build() {\n'
                '    var a = "HudTelemetryToggle"; var b = "RackCommToggle"; var c = "RackMemorialToggle"; var d = "TradeDetailToggle";\n'
                '    _rackCommFlow.Visible = true; _rackMemorialFlow.Visible = true; _tradeDetailBox.Visible = true; _hudPopover.Visible = true;\n'
                '  }\n}\n',
                encoding="utf-8",
            ),
            check_t1_f3_shopview_folding,
        )
        assert_mutation_fails(
            "titleview_renamed_summary_dump",
            lambda r, _: (r / "src" / "Godot" / "Views" / "TitleView.cs").write_text(
                'public class TitleView {\n  Label _continueSummaryLabel = new();\n  Button _continueBtn = new();\n  void Build() { _continueBtn.AddChild(_continueSummaryLabel); }\n  public void SetSaveState(bool c, string? saveSummary, bool l, int u) { _continueSummaryLabel.Text = c ? saveSummary : ""; }\n}\n',
                encoding="utf-8",
            ),
            check_t1_f3_titleview_uncluttered,
        )
        assert_mutation_fails(
            "truncated_png_no_iend",
            lambda _, s: (s / "01_title.png").write_bytes(_make_valid_png_bytes(1280, 720, 12_000)[:11_000]),
            check_t2_f6_png_valid,
            runtime_mode=True,
        )
        assert_mutation_fails(
            "wrong_800x600_png",
            lambda _, s: (s / "01_title.png").write_bytes(_make_valid_png_bytes(800, 600, 12_000)),
            check_t2_f6_png_valid,
            runtime_mode=True,
        )
        assert_mutation_fails(
            "untracked_csproj",
            lambda r, _: (r / "src" / "Extra.csproj").write_text("<Project />\n", encoding="utf-8"),
            check_t1_f5_no_proj_edits,
        )
        assert_mutation_fails(
            "fallback_paper_prefix_missing",
            lambda r, _: (r / "src" / "Core" / "Models" / "NarrativeTextDef.cs").write_text(
                'namespace Shopkeeper.Core.Models;\npublic class NarrativeTextDef { public string FallbackPaperSubHeadline { get; set; } = "集市如常"; }\n',
                encoding="utf-8",
            ),
            check_t2_f2_papers_20,
        )
        def _mut_papers_empty_sub(r: Path, _: Path) -> None:
            p = r / "data" / "papers.json"
            d = json.loads(p.read_text(encoding="utf-8"))
            d[0]["subHeadline"] = "青山镇报 · "
            p.write_text(json.dumps(d, ensure_ascii=False), encoding="utf-8")
        assert_mutation_fails("papers_empty_subheadline", _mut_papers_empty_sub, check_t1_f2_terminology_masthead)

        def _mut_delegated_tab_contrast(r: Path, _: Path) -> None:
            (r / "src" / "Godot" / "Views" / "ShopIcons.cs").write_text(
                'public static class ShopIcons {\n'
                '  public static void ApplyModeTabStyle(bool active, Color? activeBg = null) {\n'
                '    if (active) {\n'
                '      var bg = activeBg ?? new Color("35241A");\n'
                '      AddThemeColorOverride("font_color", ShopTheme.PaperBg);\n'
                '    }\n'
                '  }\n'
                '}\n',
                encoding="utf-8",
            )
            (r / "src" / "Godot" / "Views" / "SaveLoadView.cs").write_text(
                'public class SaveLoadView {\n'
                '  static void StyleModeTab(Button btn, bool active) {\n'
                '    btn.ApplyModeTabStyle(active, activeBg: ShopTheme.PaperBg);\n'
                '  }\n'
                '}\n',
                encoding="utf-8",
            )
        assert_mutation_fails("saveload_delegated_bad_bg", _mut_delegated_tab_contrast, check_t1_f4_primary_contrast)

        # Mut 36-48: Challenger Iteration 2 regressions
        assert_mutation_fails(
            "malformed_md_roundtrip",
            lambda r, _: (r / "data" / "dialogues_md" / "main_day1_opening.md").write_text(
                "---\nid: main_day1_opening\nbad_key: oops\n---\n",
                encoding="utf-8",
            ),
            check_t2_f1_roundtrip,
        )

        def _mut_second_apply_bad_bg(r: Path, _: Path) -> None:
            (r / "src" / "Godot" / "Views" / "SaveLoadView.cs").write_text(
                'public class SaveLoadView {\n'
                '  static void StyleModeTab(Button btn, bool active) {\n'
                '    if (!active) { btn.ApplyModeTabStyle(false); return; }\n'
                '    btn.ApplyModeTabStyle(true, activeBg: ShopTheme.PaperBg);\n'
                '  }\n'
                '}\n',
                encoding="utf-8",
            )
        assert_mutation_fails("saveload_second_apply_bad_bg", _mut_second_apply_bad_bg, check_t1_f4_primary_contrast)

        assert_mutation_fails(
            "saveload_low_alpha_activeBg",
            lambda r, _: (r / "src" / "Godot" / "Views" / "SaveLoadView.cs").write_text(
                'public class SaveLoadView {\n'
                '  static void StyleModeTab(Button btn, bool active) {\n'
                '    btn.ApplyModeTabStyle(active, activeBg: new Color(0.20f, 0.14f, 0.10f, 0.05f));\n'
                '  }\n'
                '}\n',
                encoding="utf-8",
            ),
            check_t1_f4_primary_contrast,
        )

        assert_mutation_fails(
            "saveload_inline_hover_white_on_paper",
            lambda r, _: (r / "src" / "Godot" / "Views" / "SaveLoadView.cs").write_text(
                'public class SaveLoadView {\n'
                '  static void StyleModeTab(Button btn, bool active) {\n'
                '    if (active) {\n'
                '      btn.AddThemeStyleboxOverride("normal", ShopTheme.MakeBox(new Color("35241A"), ShopTheme.StageInkBrass, 2, 14, 4, 1));\n'
                '      btn.AddThemeStyleboxOverride("hover", ShopTheme.MakeBox(ShopTheme.PaperBg, ShopTheme.StageInkBrass, 2, 14, 4, 1));\n'
                '      btn.AddThemeColorOverride("font_color", new Color("#F6EFE2"));\n'
                '      btn.AddThemeColorOverride("font_hover_color", Colors.White);\n'
                '    }\n'
                '  }\n'
                '}\n',
                encoding="utf-8",
            ),
            check_t1_f4_primary_contrast,
        )

        assert_mutation_fails(
            "overlays_opaque_helper",
            lambda r, _: (r / "src" / "Godot" / "Views" / "OverlaysView.cs").write_text(
                'public class OverlaysView {\n'
                '  void RenderBacklog() { var c = kind switch { LogEntryKind.Notice => ShopTheme.StageInkMuted, _ => ShopTheme.StageInk }; }\n'
                '  void AddTabButton(bool active) { StyleCustomTab(btn, active); }\n'
                '}\n',
                encoding="utf-8",
            ),
            check_t2_f4_full_contrast,
        )

        assert_mutation_fails(
            "drawenvelope_call_before_def",
            lambda r, _: (r / "src" / "Godot" / "Views" / "MorningCounterView.cs").write_text(
                'public class MorningCounterView {\n'
                '  void _Draw() { if (IsNews) DrawNewspaper(page); else DrawEnvelope(page); }\n'
                '  void DrawNewspaper(Rect2 p) {}\n'
                '  private void DrawEnvelope(Rect2 p) { var lbl = "来信"; DrawString(f, p.Position, lbl); }\n'
                '}\n',
                encoding="utf-8",
            ),
            check_t1_f4_captions_removed,
        )

        assert_mutation_fails(
            "tooltip_verbatim_drawstring",
            lambda r, _: (r / "src" / "Godot" / "Views" / "MorningCounterView.cs").write_text(
                'public class MorningCounterView {\n'
                '  void _Ready() { TooltipText = @"来信\\"; }\n'
                '  void DrawEnvelope(Rect2 p) { DrawString(f, p.Position, "来信"); }\n'
                '}\n',
                encoding="utf-8",
            ),
            check_t1_f4_captions_removed,
        )

        assert_mutation_fails(
            "modal_close_interp_or_prefix",
            lambda r, _: (r / "src" / "Godot" / "Views" / "SettingsView.cs").write_text(
                'public class SettingsView { var b1 = new Button { Text = $"关闭" }; var b2 = new Button { Text = "× 关闭" }; }\n',
                encoding="utf-8",
            ),
            check_t1_f4_captions_removed,
        )

        assert_mutation_fails(
            "counterslot_label_text_empty",
            lambda r, _: (r / "src" / "Godot" / "Views" / "CounterSlotControl.cs").write_text(
                'public class CounterSlotControl { void Refresh() { _lbl.Text = "空"; } }\n',
                encoding="utf-8",
            ),
            check_t1_f4_captions_removed,
        )

        assert_mutation_fails(
            "shopview_init_false_then_uncond_true",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
                'public class ShopView {\n'
                '  bool _hudTelemetryExpanded; bool _rackCommExpanded; bool _rackMemorialExpanded; bool _tradeDetailExpanded;\n'
                '  void Build() {\n'
                '    var a = "HudTelemetryToggle"; var b = "RackCommToggle"; var c = "RackMemorialToggle"; var d = "TradeDetailToggle";\n'
                '    _hudPopover = new PanelContainer { Visible = false };\n'
                '    _rackCommFlow = new FlowContainer { Visible = false };\n'
                '    _rackMemorialFlow = new FlowContainer { Visible = false };\n'
                '    _tradeDetailBox = new VBoxContainer { Visible = false };\n'
                '  }\n'
                '  void Refresh() {\n'
                '    _rackCommFlow.Visible = true; _rackMemorialFlow.Visible = true; _tradeDetailBox.Visible = true; _hudPopover.Visible = true;\n'
                '  }\n'
                '}\n',
                encoding="utf-8",
            ),
            check_t1_f3_shopview_folding,
        )

        assert_mutation_fails(
            "titleview_container_wrapped_summary",
            lambda r, _: (r / "src" / "Godot" / "Views" / "TitleView.cs").write_text(
                'public class TitleView {\n'
                '  HBoxContainer _metaBox = new();\n'
                '  Label _metaLbl = new();\n'
                '  Button _continueBtn = new();\n'
                '  void Build() { _metaBox.AddChild(_metaLbl); _continueBtn.AddChild(_metaBox); }\n'
                '  public void SetSaveState(bool c, string? saveSummary, bool l, int u) { _metaLbl.Text = c ? saveSummary : ""; }\n'
                '}\n',
                encoding="utf-8",
            ),
            check_t1_f3_titleview_uncluttered,
        )

        assert_mutation_fails(
            "same_line_gdprint_shared_substr",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
                'public class ShopView { void F() { GD.Print("打造模式"); string ui = "打造"; } }\n',
                encoding="utf-8",
            ),
            check_t1_f2_no_ai_buzzwords,
        )

        assert_mutation_fails(
            "pure_ascii_2x_x2",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
                'public class ShopView { string a = "2x"; string b = "x2"; }\n',
                encoding="utf-8",
            ),
            check_t1_f2_quotes_and_x,
        )

        # Positive sanity check: conditional Visible = true inside if/else in ShopView still PASSES
        mut_count += 1
        pos_repo = base / "pos_cond_folding"
        shutil.copytree(clean_repo, pos_repo)
        (pos_repo / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
            'public class ShopView {\n'
            '  bool _hudTelemetryExpanded; bool _rackCommExpanded; bool _rackMemorialExpanded; bool _tradeDetailExpanded;\n'
            '  void Build() {\n'
            '    var a = "HudTelemetryToggle"; var b = "RackCommToggle"; var c = "RackMemorialToggle"; var d = "TradeDetailToggle";\n'
            '    _hudPopover = new PanelContainer { Visible = false };\n'
            '    _rackCommFlow.Visible = false; _rackMemorialFlow.Visible = false; _tradeDetailBox.Visible = false;\n'
            '  }\n'
            '  void Refresh(bool hasItems) {\n'
            '    if (hasItems) _rackCommFlow.Visible = _rackCommExpanded;\n'
            '    if (_hudTelemetryExpanded) { _hudPopover.Visible = true; } else { _hudPopover.Visible = false; }\n'
            '  }\n'
            '}\n',
            encoding="utf-8",
        )
        pctx = VerifyContext(pos_repo, with_runtime=False)
        pres = check_t1_f3_shopview_folding(pctx)
        pctx.cleanup()
        if pres.status != "PASS":
            failures.append(f"Positive conditional folding expected PASS, got {pres.status}: {pres.details} {pres.evidence}")

        # Mut 50-52: M4 Phase 1 audio mute & EndingView dual-toggle detectors
        def _mut_smoke_unmuted(r: Path, _: Path) -> None:
            p = r / "tools" / "dev.py"
            p.write_text(p.read_text(encoding="utf-8").replace('"--audio-driver", "Dummy", ', ""), encoding="utf-8")
        assert_mutation_fails("smoke_missing_audio_dummy", _mut_smoke_unmuted, check_t1_f6_entrypoints)

        def _mut_capture_unmuted(r: Path, _: Path) -> None:
            p = r / "tools" / "verify_e2e.py"
            p.write_text(
                p.read_text(encoding="utf-8").replace('["run", "--no-build", "--", "--audio-driver", "Dummy",', '["run", "--no-build", "--",'),
                encoding="utf-8",
            )
        assert_mutation_fails("capture_missing_audio_dummy", _mut_capture_unmuted, check_t1_f6_entrypoints)

        assert_mutation_fails(
            "ending_missing_memorial_toggle",
            lambda r, _: (r / "src" / "Godot" / "Views" / "EndingView.cs").write_text(
                'public class EndingView {\n'
                '    void Build() {\n'
                '        var te = new Button { Name = "EndingEpilogueToggle" };\n'
                '        var d1 = new PanelContainer { Name = "EndingEpilogueDrawer", Visible = false };\n'
                '        SetDrawersExpanded(false, false);\n'
                '    }\n'
                '}\n',
                encoding="utf-8",
            ),
            check_t1_f3_endingview_toggle,
        )

        # Mut 53-54: M4 Phase 1 Tier 2 dynamic mail FindChild & compact 960x540 PNG detectors
        def _mut_orphan_dynamic_mail_findchild(r: Path, _: Path) -> None:
            p = r / "src" / "Godot" / "GameRoot.cs"
            p.write_text(
                p.read_text(encoding="utf-8").replace(
                    'FindChild("MailAccordionHeader_mail_father_day1");',
                    'FindChild("MailAccordionTypo_mail_father_day1");',
                ),
                encoding="utf-8",
            )
        assert_mutation_fails(
            "orphan_dynamic_mail_findchild",
            _mut_orphan_dynamic_mail_findchild,
            check_t2_f5_findchild_integrity,
        )

        assert_mutation_fails(
            "compact_wrong_dim_png",
            lambda _, s: (s / "21_compact_960x540_trade.png").write_bytes(_make_valid_png_bytes(1280, 720, 12_000)),
            check_t2_f6_png_valid,
            runtime_mode=True,
        )

        # Mut 55-70: Tier 5 Hardening G-01..G-07 fault detectors
        assert_mutation_fails(
            "playtradefx_zindex_40",
            lambda r, _: (r / "src" / "Godot" / "Views" / "ShopView.cs").write_text(
                'public class ShopView {\n'
                '  bool _hudTelemetryExpanded; bool _rackCommExpanded; bool _rackMemorialExpanded; bool _tradeDetailExpanded;\n'
                '  void Build() {\n'
                '    var a = "HudTelemetryToggle"; var b = "RackCommToggle"; var c = "RackMemorialToggle"; var d = "TradeDetailToggle";\n'
                '    _hudPopover = new PanelContainer { Visible = false };\n'
                '    _rackCommFlow.Visible = false; _rackMemorialFlow.Visible = false; _tradeDetailBox.Visible = false;\n'
                '  }\n'
                '  void ResetSceneState() {}\n'
                '  void PlayTradeFx() { var holder = new Control { ZIndex = 40 }; }\n'
                '}\n',
                encoding="utf-8",
            ),
            check_t1_f3_shopview_folding,
        )

        def _mut_hud_icon_no_hover_pressed(r: Path, _: Path) -> None:
            p = r / "src" / "Godot" / "Views" / "HudIconButton.cs"
            txt = p.read_text(encoding="utf-8").replace("HoverPressed", "Focus")
            p.write_text(txt, encoding="utf-8")
        assert_mutation_fails("hud_icon_missing_hover_pressed", _mut_hud_icon_no_hover_pressed, check_t3_contrast_all_pairs)

        def _mut_icon_action_hover_pressed(r: Path, _: Path) -> None:
            p = r / "src" / "Godot" / "Views" / "ShopIcons.cs"
            p.write_text(
                p.read_text(encoding="utf-8").replace(
                    "mode is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed ? GetThemeColor(\"font_pressed_color\") : mode == BaseButton.DrawMode.Hover",
                    "mode == BaseButton.DrawMode.Pressed ? GetThemeColor(\"font_pressed_color\") : mode is BaseButton.DrawMode.Hover or BaseButton.DrawMode.HoverPressed",
                ),
                encoding="utf-8",
            )
        assert_mutation_fails("icon_action_hover_pressed_wrong_color", _mut_icon_action_hover_pressed, check_t3_contrast_all_pairs)

        def _mut_style_stage_pressed_dark(r: Path, _: Path) -> None:
            p = r / "src" / "Godot" / "ShopTheme.cs"
            p.write_text(
                p.read_text(encoding="utf-8").replace(
                    'btn.AddThemeColorOverride("font_pressed_color", Colors.White);',
                    'btn.AddThemeColorOverride("font_pressed_color", StageInk);',
                ),
                encoding="utf-8",
            )
        assert_mutation_fails("style_stage_pressed_dark_ink", _mut_style_stage_pressed_dark, check_t3_contrast_all_pairs)

        assert_mutation_fails(
            "trashbin_low_contrast_hover",
            lambda r, _: (r / "src" / "Godot" / "Views" / "TrashBinControl.cs").write_text(
                'public class TrashBinControl { public override void _Draw() { Color bg = _dropHover ? new Color(0.86f, 0.72f, 0.67f, 1f) : ShopTheme.PaperSubtle; } }\n',
                encoding="utf-8",
            ),
            check_t3_contrast_all_pairs,
        )

        assert_mutation_fails(
            "counterslot_low_contrast_lerp",
            lambda r, _: (r / "src" / "Godot" / "Views" / "CounterSlotControl.cs").write_text(
                'public class CounterSlotControl { public override void _Draw() { var bg = ShopTheme.CounterRecessBg.Lerp(ShopTheme.DangerInk, 0.18f); var g = "物"; } }\n',
                encoding="utf-8",
            ),
            check_t3_contrast_all_pairs,
        )

        def _mut_brass_low_contrast(r: Path, _: Path) -> None:
            p = r / "src" / "Godot" / "ShopTheme.cs"
            p.write_text(p.read_text(encoding="utf-8").replace('new("754D1E")', 'new("8A5F2B")'), encoding="utf-8")
        assert_mutation_fails("stage_ink_brass_low_contrast", _mut_brass_low_contrast, check_t3_contrast_all_pairs)

        assert_mutation_fails(
            "counterslot_missing_fallback_glyph",
            lambda r, _: (r / "src" / "Godot" / "Views" / "CounterSlotControl.cs").write_text(
                "public class CounterSlotControl { public override void _Draw() {} }\n",
                encoding="utf-8",
            ),
            check_t2_f4_hit_targets,
        )

        assert_mutation_fails(
            "story_desc_mismatch",
            lambda r, _: (r / "src" / "Core" / "Models" / "StoryModels.cs").write_text(
                (r / "src" / "Core" / "Models" / "StoryModels.cs").read_text(encoding="utf-8").replace("青山镇老街故事线。", "错乱描述。"),
                encoding="utf-8",
            ),
            check_t3_core_fallback_sync,
        )

        assert_mutation_fails(
            "remove_m3_toggles_from_gameroot",
            lambda r, _: (r / "src" / "Godot" / "GameRoot.cs").write_text(
                (r / "src" / "Godot" / "GameRoot.cs").read_text(encoding="utf-8").replace('"HudTelemetryToggle"', '"RemovedToggle"'),
                encoding="utf-8",
            ),
            check_t3_ui_contract_hooks,
        )

        assert_mutation_fails(
            "bogus_dyn_findchild_suffix",
            lambda r, _: (r / "src" / "Godot" / "GameRoot.cs").write_text(
                (r / "src" / "Godot" / "GameRoot.cs").read_text(encoding="utf-8").replace(
                    'FindChild("MailAccordionHeader_mail_father_day1");',
                    'FindChild("MailAccordionHeader_nonexistent_id_999");',
                ),
                encoding="utf-8",
            ),
            check_t2_f5_findchild_integrity,
        )

        assert_mutation_fails(
            "missing_m3_pngs_with_rc0",
            lambda _, s: (s / "13c_trade_expanded_drawers.png").unlink(),
            check_t3_runtime_bundle_states,
            runtime_mode=True,
        )

        mut_count += 1
        mrepo_rc = base / "mut_nonzero_rc_capture"
        shutil.copytree(clean_repo, mrepo_rc)
        mctx_rc = VerifyContext(mrepo_rc, with_runtime=True, screenshots_dir=mrepo_rc / "_shots")
        mctx_rc._runtime_cache["capture"] = {"returncode": 1, "stdout": "", "stderr": "crash", "screenshots_dir": mrepo_rc / "_shots"}
        res_rc = check_t3_runtime_bundle_states(mctx_rc)
        mctx_rc.cleanup()
        if res_rc.status != "FAIL":
            failures.append(f"Mutation 'nonzero_rc_screenshots_ok' expected FAIL, got {res_rc.status}")

        def _mut_t4_dummy_pngs(_, s: Path) -> None:
            for p in list(s.glob("*.png")):
                p.unlink()
            valid = _make_valid_png_bytes(1280, 720, 12_000)
            for idx in range(32):
                (s / f"dummy_{idx:02d}.png").write_bytes(valid)
        assert_mutation_fails("t4_visual_32_dummy_pngs", _mut_t4_dummy_pngs, check_t4_visual_bundle, runtime_mode=True)

        mut_count += 1
        mrepo_gate = base / "mut_t4_eng_gate"
        shutil.copytree(clean_repo, mrepo_gate)
        mctx_gate = VerifyContext(mrepo_gate, with_runtime=True, screenshots_dir=mrepo_gate / "_shots")
        mctx_gate._runtime_cache["cmd:check"] = {"returncode": 0, "stdout": "unexpected", "stderr": "warning: bad json"}
        mctx_gate._runtime_cache["cmd:test"] = {"returncode": 0, "stdout": "Passed!", "stderr": ""}
        mctx_gate._runtime_cache["cmd:smoke"] = {"returncode": 0, "stdout": "", "stderr": ""}
        res_gate = check_t4_engineering_gate(mctx_gate)
        mctx_gate.cleanup()
        if res_gate.status != "FAIL":
            failures.append(f"Mutation 't4_eng_gate_missing_ok_or_stderr' expected FAIL, got {res_gate.status}")

        mut_count += 1
        mrepo_smk = base / "mut_smoke_missing_pass"
        shutil.copytree(clean_repo, mrepo_smk)
        mctx_smk = VerifyContext(mrepo_smk, with_runtime=True, screenshots_dir=mrepo_smk / "_shots")
        mctx_smk._runtime_cache["cmd:smoke"] = {"returncode": 0, "stdout": "quiet exit", "stderr": ""}
        res_smk = check_t2_f6_smoke_clean(mctx_smk)
        mctx_smk.cleanup()
        if res_smk.status != "FAIL":
            failures.append(f"Mutation 'smoke_missing_pass_marker' expected FAIL, got {res_smk.status}")

        def _mut_dev_py_unmuted(r: Path, _: Path) -> None:
            p = r / "tools" / "dev.py"
            p.write_text(p.read_text(encoding="utf-8").replace('"--capture-screenshots"', '"--capture-screenshots-disabled"'), encoding="utf-8")
        assert_mutation_fails("dev_py_space_capture_unmuted", _mut_dev_py_unmuted, check_t1_f6_entrypoints)

        # Mut 72: G-09 MorningCounterView read-state wax seal contrast (< 4.5:1)
        def _mut_morning_read_seal_low_contrast(r: Path, _: Path) -> None:
            p = r / "src" / "Godot" / "Views" / "MorningCounterView.cs"
            p.write_text(
                'public class MorningCounterView {\n'
                '    void _Ready() { var _letters = new Button { Name = "Letters", AccessibilityName = "来信", TooltipText = "来信" }; }\n'
                '    void DrawEnvelope(Rect2 page) {\n'
                '        var sealColor = _pendingCount > 0 ? ShopTheme.StampRed : new Color("A38665");\n'
                '        DrawRect(new Rect2(tip - new Vector2(10, 7), new Vector2(20, 14)), sealColor);\n'
                '        ShopIcons.DrawIcon(this, ShopIconKind.Mailbox, new Rect2(tip - new Vector2(6, 6), new Vector2(12, 12)), new Color("F6EFE2"), 1.3f);\n'
                '    }\n'
                '}\n',
                encoding="utf-8",
            )
        assert_mutation_fails("morning_read_seal_low_contrast", _mut_morning_read_seal_low_contrast, check_t3_contrast_all_pairs)

    if failures:
        for f in failures:
            print(f"[SELF-TEST FAIL] {f}", file=sys.stderr)
        return 1
    print(f"[SELF-TEST PASS] Verified clean fixture + {mut_count} targeted fault detectors ({len(CHECKS)} registered checks).")
    return 0


# =============================================================================
# CLI ENTRYPOINT
# =============================================================================

def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Opaque-box 4-tier E2E verification suite for Shopkeeper (R1-R4).",
    )
    parser.add_argument(
        "--tier",
        choices=("1", "2", "3", "4", "all"),
        default="all",
        help="Verification tier to execute (default: all).",
    )
    parser.add_argument(
        "--with-runtime",
        action="store_true",
        help="Also run ./run.bat check, ./run.bat test, ./run.bat smoke, and --capture-screenshots.",
    )
    parser.add_argument(
        "--strict-runtime",
        action="store_true",
        help="Treat skipped runtime-only checks as FAIL when --with-runtime is omitted.",
    )
    parser.add_argument(
        "--screenshots-dir",
        type=Path,
        default=None,
        help="Directory for captured runtime PNG screenshots.",
    )
    parser.add_argument(
        "--root",
        type=Path,
        default=DEFAULT_ROOT,
        help="Repository root directory (defaults to parent of tools/).",
    )
    parser.add_argument(
        "--json",
        action="store_true",
        help="Emit machine-readable JSON report.",
    )
    parser.add_argument(
        "--list",
        action="store_true",
        help="List all registered checks by tier and feature.",
    )
    parser.add_argument(
        "--self-test",
        action="store_true",
        help="Run isolated synthetic PASS/FAIL fixture tests in a temp directory.",
    )
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)

    if args.self_test:
        return run_self_test()

    if args.list:
        by_tier: dict[int, int] = {}
        for chk in CHECKS:
            by_tier[chk.tier] = by_tier.get(chk.tier, 0) + 1
            rt_tag = " [runtime]" if chk.runtime_only else ""
            print(f"T{chk.tier} | {chk.feature:8s} | {chk.check_id}{rt_tag} — {chk.description}")
        summary = ", ".join(f"T{t}={cnt}" for t, cnt in sorted(by_tier.items()))
        print(f"\nTotal: {len(CHECKS)} checks ({summary})")
        return 0

    selected_tiers = {1, 2, 3, 4} if args.tier == "all" else {int(args.tier)}
    ctx = VerifyContext(
        root=args.root,
        with_runtime=args.with_runtime,
        strict_runtime=args.strict_runtime,
        screenshots_dir=args.screenshots_dir,
    )
    results: list[CheckResult] = []
    try:
        for chk in CHECKS:
            if chk.tier in selected_tiers:
                results.append(chk.fn(ctx))
    finally:
        ctx.cleanup()

    passed = sum(1 for r in results if r.status == "PASS")
    failed = sum(1 for r in results if r.status == "FAIL")
    skipped = sum(1 for r in results if r.status == "SKIP")

    if args.json:
        payload = {
            "total": len(results),
            "passed": passed,
            "failed": failed,
            "skipped": skipped,
            "with_runtime": args.with_runtime,
            "results": [
                {
                    "id": r.check_id,
                    "tier": r.tier,
                    "feature": r.feature,
                    "status": r.status,
                    "description": r.description,
                    "details": r.details,
                    "evidence": r.evidence,
                }
                for r in results
            ],
        }
        print(json.dumps(payload, ensure_ascii=False, indent=2))
    else:
        for r in results:
            tag = f"[{r.status}]"
            print(f"{tag:6s} T{r.tier} {r.feature:8s} {r.check_id}: {r.details}")
            for ev in r.evidence[:5]:
                print(f"       - {ev}")
            if len(r.evidence) > 5:
                print(f"       ... (+{len(r.evidence) - 5} more)")
        print(
            f"\nSummary: total={len(results)}, PASS={passed}, FAIL={failed}, SKIP={skipped} "
            f"(mode={'with-runtime' if args.with_runtime else 'static'})"
        )

    return 0 if failed == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
