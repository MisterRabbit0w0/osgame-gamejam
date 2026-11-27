#!/usr/bin/env python3
"""Markdown <-> JSON converter and static validator for Shopkeeper dialogues and story tables.

Usage:
  # Export existing JSON dialogues to editable Markdown scripts
  python3 tools/dialogue_md.py export

  # Import Markdown scripts (all in data/dialogues_md/ or specific .md files) into data/dialogues/*.json
  python3 tools/dialogue_md.py import
  python3 tools/dialogue_md.py import data/dialogues_md/sq3_zhou_steal.md

  # Validate Markdown syntax, JSON sync, and cross-table IDs (items/commissions/schedule/mails/story_rules)
  python3 tools/dialogue_md.py check
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path
from typing import Any

REPO_ROOT = Path(__file__).resolve().parent.parent

VALID_ACTION_TYPES = {
    "setflag": "SetFlag",
    "clearflag": "ClearFlag",
    "addflagcounter": "AddFlagCounter",
    "giveplayeritem": "GivePlayerItem",
    "takeplayeritem": "TakePlayerItem",
    "givememorial": "GiveMemorial",
    "adjustcash": "AdjustCash",
    "unlockcommission": "UnlockCommission",
    "startcommission": "StartCommission",
    "advancequest": "AdvanceQuest",
    "setsonperspective": "SetSonPerspective",
    "recordneighborhelp": "RecordNeighborHelp",
    "unlockstory": "UnlockStory",
    "setstoryvar": "SetStoryVar",
    "clearstoryvar": "ClearStoryVar",
    "completeevent": "CompleteEvent",
}

TARGETLESS_ACTIONS = {"AdjustCash", "SetSonPerspective", "RecordNeighborHelp"}
UNIT_DEFAULT_ACTIONS = {
    "ClearFlag",
    "GiveMemorial",
    "UnlockCommission",
    "StartCommission",
    "UnlockStory",
    "ClearStoryVar",
    "CompleteEvent",
}

VALID_CATEGORIES = {
    "daily": "Daily",
    "food": "Food",
    "appliance": "Appliance",
    "collectible": "Collectible",
    "material": "Material",
    "memorial": "Memorial",
    "misc": "Misc",
}

VALID_EXPRESSIONS = (
    "neutral",
    "warm",
    "smile",
    "tired",
    "somber",
    "grateful",
    "hopeful",
    "nervous",
    "ashamed",
    "excited",
    "curious",
    "serious",
    "surprised",
)
VALID_EXPRESSION_SET = set(VALID_EXPRESSIONS)

KEY_FORMAT_RE = re.compile(r"^[a-z][a-z0-9_]*$")
NODE_META_RE = re.compile(r"^-\s*([a-zA-Z_]+)\s*:(.*)$")
CHOICE_HEADER_RE = re.compile(r"^-\s*\[(.*)\](?:\s*->\s*(\S+))?\s*$")
CHOICE_META_RE = re.compile(r"^\s+-\s*([a-zA-Z_]+)\s*:(.*)$")
BRANCH_SPEC_RE = re.compile(r"^(.+?)\s*->\s*(\S+)\s*$")


def is_valid_key_format(value: str) -> bool:
    return bool(value and KEY_FORMAT_RE.match(value))


def is_known_portrait_key(portrait_key: str, known_portrait_keys: set[str]) -> bool:
    if not is_valid_key_format(portrait_key):
        return False
    if portrait_key in known_portrait_keys:
        return True
    for base_key in known_portrait_keys:
        if portrait_key.startswith(base_key + "_") and len(portrait_key) > len(base_key) + 1:
            return True
    return False


def is_html_comment(trimmed: str) -> bool:
    return trimmed.startswith("<!--") and trimmed.endswith("-->")


def split_csv(raw: str) -> list[str]:
    return [part.strip() for part in raw.split(",") if part.strip()]


def parse_branch(raw: str, source: str, line_no: int) -> dict[str, Any]:
    m = BRANCH_SPEC_RE.match(raw.strip())
    if not m:
        raise ValueError(f"{source}:{line_no}: Invalid branch syntax '{raw}'. Expected '<condition> -> <nodeId>'.")
    return {
        "condition": m.group(1).strip(),
        "nextNodeId": m.group(2).strip(),
    }


def format_branch(branch: dict[str, Any]) -> str:
    parts: list[str] = []
    if branch.get("condition"):
        parts.append(str(branch["condition"]).strip())
    for flag in branch.get("requiredFlags") or []:
        parts.append(str(flag))
    for flag in branch.get("forbiddenFlags") or []:
        parts.append(f"!{flag}")
    for k, v in (branch.get("requiredVars") or {}).items():
        parts.append(f"var:{k}=={v}")
    cond = " & ".join(parts) if parts else "true"
    return f"{cond} -> {branch['nextNodeId']}"


def parse_actions(raw: str, source: str, line_no: int) -> list[dict[str, Any]]:
    actions: list[dict[str, Any]] = []
    for part in split_csv(raw):
        tokens = part.split()
        if not tokens:
            continue
        canonical = VALID_ACTION_TYPES.get(tokens[0].lower())
        if canonical is None:
            raise ValueError(f"{source}:{line_no}: Unknown action type '{tokens[0]}'.")

        if canonical in TARGETLESS_ACTIONS:
            if len(tokens) == 1:
                amt = 1
            elif len(tokens) == 2:
                try:
                    amt = int(tokens[1])
                except ValueError as exc:
                    raise ValueError(
                        f"{source}:{line_no}: Invalid integer amount '{tokens[1]}' in '{part}'."
                    ) from exc
            else:
                raise ValueError(f"{source}:{line_no}: Unexpected tokens in action '{part}'.")
            actions.append({"type": canonical, "target": "", "amount": amt})
        elif canonical == "SetStoryVar":
            if len(tokens) == 2 and "=" in tokens[1]:
                k, v = tokens[1].split("=", 1)
                k, v = k.strip(), v.strip()
                if not k or not v:
                    raise ValueError(
                        f"{source}:{line_no}: Action '{part}' expects 'SetStoryVar <Key> <Value>' or 'SetStoryVar <Key>=<Value>'."
                    )
                actions.append({"type": canonical, "target": k, "amount": 1, "value": v})
            elif len(tokens) == 3:
                actions.append({"type": canonical, "target": tokens[1], "amount": 1, "value": tokens[2]})
            else:
                raise ValueError(f"{source}:{line_no}: Action '{part}' expects 'SetStoryVar <Key> <Value>'.")
        else:
            if len(tokens) not in (2, 3):
                raise ValueError(
                    f"{source}:{line_no}: Action '{part}' expects '<Type> <Target> [Amount]'."
                )
            amt = 1
            if len(tokens) == 3:
                try:
                    amt = int(tokens[2])
                except ValueError as exc:
                    raise ValueError(
                        f"{source}:{line_no}: Invalid integer amount '{tokens[2]}' in '{part}'."
                    ) from exc
            actions.append({"type": canonical, "target": tokens[1], "amount": amt})
    return actions


def format_action(act: dict[str, Any]) -> str:
    atype = act["type"]
    target = act.get("target", "")
    amt = act.get("amount", 1)
    if atype == "AdjustCash":
        return f"AdjustCash +{amt}" if amt > 0 else f"AdjustCash {amt}"
    if atype in ("SetSonPerspective", "RecordNeighborHelp"):
        return f"{atype} {amt}"
    if atype == "SetStoryVar":
        val = act.get("value")
        return f"SetStoryVar {target} {val if val is not None else amt}"
    if atype in UNIT_DEFAULT_ACTIONS and amt == 1:
        return f"{atype} {target}"
    return f"{atype} {target} {amt}"


def trim_outer_blank_lines(lines: list[str]) -> str:
    start = 0
    end = len(lines) - 1
    while start <= end and not lines[start].strip():
        start += 1
    while end >= start and not lines[end].strip():
        end -= 1
    if start > end:
        return ""
    return "\n".join(lines[start : end + 1]).rstrip()


def parse_markdown(markdown: str, source: str = "<markdown>", fallback_id: str = "") -> dict[str, Any]:
    raw_lines = markdown.lstrip("\ufeff").replace("\r\n", "\n").split("\n")
    graph_id = fallback_id
    entry_node_id = "start"
    entry_branches: list[dict[str, Any]] = []

    idx = 0
    while idx < len(raw_lines) and (not raw_lines[idx].strip() or is_html_comment(raw_lines[idx].strip())):
        idx += 1

    if idx < len(raw_lines) and raw_lines[idx].strip() == "---":
        idx += 1
        while idx < len(raw_lines) and raw_lines[idx].strip() != "---":
            fm_line = raw_lines[idx].strip()
            if fm_line and not fm_line.startswith("#") and not is_html_comment(fm_line):
                if ":" not in fm_line:
                    raise ValueError(f"{source}:{idx + 1}: Invalid frontmatter line '{fm_line}'.")
                key, val = fm_line.split(":", 1)
                k = key.strip().lower()
                v = val.strip()
                if k == "id":
                    graph_id = v
                elif k in ("entry", "entrynodeid"):
                    if v:
                        entry_node_id = v
                elif k in ("route", "entrybranch"):
                    entry_branches.append(parse_branch(v, source, idx + 1))
                else:
                    raise ValueError(f"{source}:{idx + 1}: Unknown frontmatter key '{key.strip()}'.")
            idx += 1
        if idx >= len(raw_lines):
            raise ValueError(f"{source}: Unterminated frontmatter (missing closing '---').")
        idx += 1

    if not graph_id:
        raise ValueError(f"{source}: Missing dialogue 'id' in frontmatter.")

    nodes: dict[str, dict[str, Any]] = {}
    current_node: dict[str, Any] | None = None
    body_lines: list[str] = []
    in_node_meta = False
    seen_node_meta = False
    in_choices = False
    current_choice: dict[str, Any] | None = None

    def flush_node() -> None:
        nonlocal current_node, current_choice, in_choices, in_node_meta, seen_node_meta
        if current_node is None:
            return
        current_node["text"] = trim_outer_blank_lines(body_lines)
        body_lines.clear()
        nid = current_node["id"]
        if nid in nodes:
            raise ValueError(f"{source}: Duplicate node id '{nid}' in dialogue '{graph_id}'.")

        ordered_node: dict[str, Any] = {
            "id": nid,
            "speaker": current_node["speaker"],
            "portraitKey": current_node["portraitKey"],
            "expression": current_node["expression"],
            "text": current_node["text"],
        }
        if current_node["onEnterActions"]:
            ordered_node["onEnterActions"] = current_node["onEnterActions"]
        if current_node["choices"]:
            ordered_node["choices"] = current_node["choices"]
        if current_node["branches"]:
            ordered_node["branches"] = current_node["branches"]
        if current_node["nextNodeId"]:
            ordered_node["nextNodeId"] = current_node["nextNodeId"]

        nodes[nid] = ordered_node
        current_node = None
        current_choice = None
        in_choices = False
        in_node_meta = False
        seen_node_meta = False

    while idx < len(raw_lines):
        line_no = idx + 1
        line = raw_lines[idx]
        trimmed = line.strip()
        idx += 1

        if is_html_comment(trimmed):
            continue

        if line.startswith("## ") and not line.startswith("### "):
            flush_node()
            node_id = line[3:].strip()
            if not node_id:
                raise ValueError(f"{source}:{line_no}: Node heading '##' is missing node id.")
            current_node = {
                "id": node_id,
                "speaker": "",
                "portraitKey": "",
                "expression": "neutral",
                "text": "",
                "onEnterActions": [],
                "choices": [],
                "branches": [],
                "nextNodeId": None,
            }
            in_node_meta = True
            seen_node_meta = False
            continue

        if current_node is None:
            if not trimmed:
                continue
            raise ValueError(
                f"{source}:{line_no}: Unexpected content before first '## <node_id>' heading: '{trimmed}'."
            )

        if trimmed.lower() == "### choices":
            in_node_meta = False
            in_choices = True
            current_choice = None
            continue

        if in_choices:
            if not trimmed:
                continue
            meta_m = CHOICE_META_RE.match(line)
            if meta_m:
                if current_choice is None:
                    raise ValueError(
                        f"{source}:{line_no}: Choice metadata appeared before a '- [text] -> next' item."
                    )
                ckey = meta_m.group(1).lower()
                cval = meta_m.group(2).strip()
                if ckey == "requireflags":
                    current_choice.setdefault("requiredFlags", []).extend(split_csv(cval))
                elif ckey == "forbidflags":
                    current_choice.setdefault("forbiddenFlags", []).extend(split_csv(cval))
                elif ckey == "requirevars":
                    rv = current_choice.setdefault("requiredVars", {})
                    for entry in split_csv(cval):
                        if "=" not in entry:
                            raise ValueError(f"{source}:{line_no}: Invalid requireVars entry '{entry}'. Expected 'key=value'.")
                        vk, vv = entry.split("=", 1)
                        rv[vk.strip()] = vv.strip()
                elif ckey == "requireevents":
                    current_choice.setdefault("requiredEvents", []).extend(split_csv(cval))
                elif ckey == "forbidevents":
                    current_choice.setdefault("forbiddenEvents", []).extend(split_csv(cval))
                elif ckey == "requireunlocked":
                    current_choice.setdefault("requiredUnlocked", []).extend(split_csv(cval))
                elif ckey in ("requireitem", "requireitemid"):
                    if cval:
                        current_choice["requireItemId"] = cval
                elif ckey in ("requirecategory", "requireitemcategory"):
                    cat = VALID_CATEGORIES.get(cval.lower())
                    if cat is None:
                        raise ValueError(f"{source}:{line_no}: Unknown ItemCategory '{cval}'.")
                    current_choice["requireItemCategory"] = cat
                elif ckey == "requiremincash":
                    try:
                        current_choice["requireMinCash"] = int(cval)
                    except ValueError as exc:
                        raise ValueError(
                            f"{source}:{line_no}: Invalid requireMinCash integer '{cval}'."
                        ) from exc
                elif ckey in ("do", "actions"):
                    current_choice.setdefault("actions", []).extend(parse_actions(cval, source, line_no))
                else:
                    raise ValueError(f"{source}:{line_no}: Unknown choice metadata key '{meta_m.group(1)}'.")
                continue

            ch_m = CHOICE_HEADER_RE.match(line)
            if ch_m:
                choice_obj: dict[str, Any] = {"text": ch_m.group(1)}
                if ch_m.group(2):
                    choice_obj["nextNodeId"] = ch_m.group(2).strip()
                current_choice = choice_obj
                current_node["choices"].append(current_choice)
                continue

            raise ValueError(f"{source}:{line_no}: Invalid line inside '### Choices': '{line}'.")

        if in_node_meta:
            if not trimmed:
                if seen_node_meta:
                    in_node_meta = False
                continue
            nm = NODE_META_RE.match(line)
            if nm:
                nkey = nm.group(1).lower()
                nval = nm.group(2).strip()
                if nkey == "speaker":
                    current_node["speaker"] = nval
                    seen_node_meta = True
                    continue
                if nkey in ("portrait", "portraitkey"):
                    if nval and not is_valid_key_format(nval):
                        raise ValueError(
                            f"{source}:{line_no}: Invalid portrait key '{nval}'. "
                            "Expected lowercase ASCII snake_case (e.g. 'oldman' or 'neighbor_li_recovered')."
                        )
                    current_node["portraitKey"] = nval
                    seen_node_meta = True
                    continue
                if nkey == "expression":
                    expr = (nval or "neutral").lower()
                    if not is_valid_key_format(expr):
                        raise ValueError(
                            f"{source}:{line_no}: Invalid expression '{nval}'. "
                            "Expected lowercase ASCII identifier (e.g. 'neutral', 'warm', 'smile')."
                        )
                    current_node["expression"] = expr
                    seen_node_meta = True
                    continue
                if nkey in ("enter", "onenter"):
                    current_node["onEnterActions"].extend(parse_actions(nval, source, line_no))
                    seen_node_meta = True
                    continue
                if nkey == "branch":
                    current_node["branches"].append(parse_branch(nval, source, line_no))
                    seen_node_meta = True
                    continue
                if nkey in ("next", "nextnodeid"):
                    current_node["nextNodeId"] = nval or None
                    seen_node_meta = True
                    continue
                raise ValueError(
                    f"{source}:{line_no}: Unknown node metadata key '{nm.group(1)}'. "
                    "Expected one of: speaker, portrait, expression, enter, branch, next."
                )
            in_node_meta = False

        body_lines.append(line)

    flush_node()

    if not nodes:
        raise ValueError(f"{source}: Dialogue '{graph_id}' contains no '## <node_id>' nodes.")

    # Normalize choice field order for clean JSON diffs
    for node in nodes.values():
        if "choices" in node:
            ordered_choices = []
            for ch in node["choices"]:
                oc: dict[str, Any] = {"text": ch["text"]}
                for opt_key in (
                    "requiredFlags",
                    "forbiddenFlags",
                    "requiredVars",
                    "requiredEvents",
                    "forbiddenEvents",
                    "requiredUnlocked",
                    "requireItemId",
                    "requireItemCategory",
                    "requireMinCash",
                    "nextNodeId",
                    "actions",
                ):
                    if opt_key in ch and ch[opt_key] not in (None, [], {}, ""):
                        oc[opt_key] = ch[opt_key]
                ordered_choices.append(oc)
            node["choices"] = ordered_choices

    result: dict[str, Any] = {
        "id": graph_id,
        "entryNodeId": entry_node_id,
    }
    if entry_branches:
        result["entryBranches"] = entry_branches
    result["nodes"] = nodes
    return result


def format_markdown(graph: dict[str, Any]) -> str:
    lines: list[str] = [
        "---",
        f"id: {graph['id']}",
        f"entry: {graph.get('entryNodeId', 'start')}",
    ]
    for route in graph.get("entryBranches") or []:
        lines.append(f"route: {format_branch(route)}")
    lines.append("---")

    for node in graph.get("nodes", {}).values():
        lines.append("")
        lines.append(f"## {node['id']}")
        if node.get("speaker", ""):
            lines.append(f"- speaker: {node['speaker']}")
        if node.get("portraitKey", ""):
            lines.append(f"- portrait: {node['portraitKey']}")
        if node.get("expression", ""):
            lines.append(f"- expression: {node['expression']}")
        enter_acts = node.get("onEnterActions") or []
        if enter_acts:
            lines.append(f"- enter: {', '.join(format_action(a) for a in enter_acts)}")
        for branch in node.get("branches") or []:
            lines.append(f"- branch: {format_branch(branch)}")
        if node.get("nextNodeId"):
            lines.append(f"- next: {node['nextNodeId']}")

        text = node.get("text", "")
        if text:
            lines.append("")
            lines.append(text)

        choices = node.get("choices") or []
        if choices:
            lines.append("")
            lines.append("### Choices")
            for ch in choices:
                next_id = ch.get("nextNodeId")
                if next_id:
                    lines.append(f"- [{ch['text']}] -> {next_id}")
                else:
                    lines.append(f"- [{ch['text']}]")

                if ch.get("requiredFlags"):
                    lines.append(f"  - requireFlags: {', '.join(ch['requiredFlags'])}")
                if ch.get("forbiddenFlags"):
                    lines.append(f"  - forbidFlags: {', '.join(ch['forbiddenFlags'])}")
                if ch.get("requiredVars"):
                    lines.append(
                        f"  - requireVars: {', '.join(f'{k}={v}' for k, v in ch['requiredVars'].items())}"
                    )
                if ch.get("requiredEvents"):
                    lines.append(f"  - requireEvents: {', '.join(ch['requiredEvents'])}")
                if ch.get("forbiddenEvents"):
                    lines.append(f"  - forbidEvents: {', '.join(ch['forbiddenEvents'])}")
                if ch.get("requiredUnlocked"):
                    lines.append(f"  - requireUnlocked: {', '.join(ch['requiredUnlocked'])}")
                if ch.get("requireItemId"):
                    lines.append(f"  - requireItem: {ch['requireItemId']}")
                if ch.get("requireItemCategory"):
                    lines.append(f"  - requireCategory: {ch['requireItemCategory']}")
                if ch.get("requireMinCash") is not None:
                    lines.append(f"  - requireMinCash: {ch['requireMinCash']}")
                acts = ch.get("actions") or []
                if acts:
                    lines.append(f"  - do: {', '.join(format_action(a) for a in acts)}")

    return "\n".join(lines) + "\n"


def normalize_action(a: dict[str, Any]) -> dict[str, Any]:
    out: dict[str, Any] = {
        "type": a["type"],
        "target": a.get("target", ""),
        "amount": a.get("amount", 1),
    }
    if a.get("value") is not None:
        out["value"] = a["value"]
    return out


def normalize_branch(b: dict[str, Any]) -> dict[str, Any]:
    return {
        "nextNodeId": b.get("nextNodeId", ""),
        "condition": b.get("condition") or None,
        "requiredFlags": list(b.get("requiredFlags") or []),
        "forbiddenFlags": list(b.get("forbiddenFlags") or []),
        "requiredVars": dict(b.get("requiredVars") or {}),
    }


def normalize_graph_for_compare(graph: dict[str, Any]) -> dict[str, Any]:
    """Produces a canonical dictionary with defaults filled in so JSON <-> MD comparison is exact."""
    norm_nodes: dict[str, Any] = {}
    for nid, n in graph.get("nodes", {}).items():
        norm_choices = []
        for c in n.get("choices") or []:
            norm_choices.append(
                {
                    "text": c.get("text", ""),
                    "nextNodeId": c.get("nextNodeId") or None,
                    "requiredFlags": list(c.get("requiredFlags") or []),
                    "forbiddenFlags": list(c.get("forbiddenFlags") or []),
                    "requiredVars": dict(c.get("requiredVars") or {}),
                    "requiredEvents": list(c.get("requiredEvents") or []),
                    "forbiddenEvents": list(c.get("forbiddenEvents") or []),
                    "requiredUnlocked": list(c.get("requiredUnlocked") or []),
                    "requireItemId": c.get("requireItemId") or None,
                    "requireItemCategory": c.get("requireItemCategory") or None,
                    "requireMinCash": c.get("requireMinCash"),
                    "actions": [normalize_action(a) for a in (c.get("actions") or [])],
                }
            )
        norm_nodes[nid] = {
            "id": n.get("id", nid),
            "speaker": n.get("speaker", ""),
            "portraitKey": n.get("portraitKey", ""),
            "expression": n.get("expression", "neutral"),
            "text": n.get("text", ""),
            "onEnterActions": [normalize_action(a) for a in (n.get("onEnterActions") or [])],
            "choices": norm_choices,
            "branches": [normalize_branch(b) for b in (n.get("branches") or [])],
            "nextNodeId": n.get("nextNodeId") or None,
        }
    return {
        "id": graph["id"],
        "entryNodeId": graph.get("entryNodeId", "start"),
        "entryBranches": [normalize_branch(b) for b in (graph.get("entryBranches") or [])],
        "nodes": norm_nodes,
    }


METRIC_NAMES = {"day", "cash", "perspective", "help"}
COMPARISON_OPS = (">=", "<=", "==", "!=", ">", "<")


def try_split_int_comparison(expr: str) -> tuple[str, str, int] | None:
    for op in COMPARISON_OPS:
        idx = expr.find(op)
        if idx > 0:
            lhs = expr[:idx].strip()
            rhs_raw = expr[idx + len(op) :].strip()
            if lhs:
                try:
                    return lhs, op, int(rhs_raw)
                except ValueError:
                    return None
    return None


def resolve_canonical_id(key: str, legacy_id_map: dict[str, str] | None) -> str:
    if not legacy_id_map:
        return key
    return legacy_id_map.get(key, key)


def validate_flag_produced(
    flag_expr: str,
    ctx: str,
    produced_flags: set[str] | None,
    errors: list[str],
) -> None:
    if produced_flags is None or not flag_expr or not flag_expr.strip():
        return
    raw = flag_expr.strip()
    if raw.startswith("!"):
        raw = raw[1:].strip()
    parsed = try_split_int_comparison(raw)
    base_name = parsed[0] if parsed is not None else raw
    if base_name and base_name not in produced_flags:
        errors.append(
            f"{ctx}: references flag '{base_name}' which is never produced by any dialogue, commission, mail, or milestone."
        )


def validate_unlock_produced(
    unlock_key: str,
    ctx: str,
    produced_unlocks: set[str] | None,
    legacy_id_map: dict[str, str] | None,
    errors: list[str],
) -> None:
    if produced_unlocks is None:
        return
    key = (unlock_key or "").strip()
    if not key:
        errors.append(f"{ctx}: requires unlock but has no unlockKey.")
        return
    canonical = resolve_canonical_id(key, legacy_id_map)
    if key not in produced_unlocks and canonical not in produced_unlocks:
        errors.append(
            f"{ctx}: requires unlock '{key}', which is never unlocked by any dialogue, event, mail, or commission."
        )


def collect_graph_flags_and_unlocks(graph: dict[str, Any]) -> tuple[set[str], set[str]]:
    flags: set[str] = set()
    unlocks: set[str] = set()

    def scan_actions(actions: list[dict[str, Any]]) -> None:
        for act in actions:
            atype = act.get("type", "")
            target = (act.get("target") or "").strip()
            if not target:
                continue
            if atype in ("SetFlag", "AddFlagCounter"):
                flags.add(target)
            elif atype in ("UnlockStory", "UnlockCommission"):
                unlocks.add(target)

    for node in (graph.get("nodes") or {}).values():
        scan_actions(node.get("onEnterActions") or [])
        for ch in node.get("choices") or []:
            scan_actions(ch.get("actions") or [])

    return flags, unlocks


def collect_produced_flags(
    json_graphs: dict[str, dict[str, Any]],
    commissions: list[dict[str, Any]],
    mails_by_id: dict[str, dict[str, Any]],
    schedule: list[dict[str, Any]],
    narrative_texts: dict[str, Any],
    story_rules: dict[str, Any],
) -> set[str]:
    flags: set[str] = {"collector_sales_count"}

    def scan_actions(actions: list[dict[str, Any]]) -> None:
        for act in actions:
            if act.get("type") in ("SetFlag", "AddFlagCounter"):
                target = (act.get("target") or "").strip()
                if target:
                    flags.add(target)

    for graph in json_graphs.values():
        g_flags, _ = collect_graph_flags_and_unlocks(graph)
        flags.update(g_flags)

    for comm in commissions:
        for f in comm.get("setFlagsOnComplete") or []:
            if isinstance(f, str) and f.strip():
                flags.add(f.strip())
        scan_actions(comm.get("onCompleteActions") or [])

    for mail in mails_by_id.values():
        scan_actions(mail.get("onReadActions") or [])

    for evt in schedule:
        on_complete = evt.get("onComplete") or {}
        scan_actions(on_complete.get("actions") or [])

    for ms in narrative_texts.get("collectorMilestones") or []:
        f = (ms.get("flag") or "").strip()
        if f:
            flags.add(f)
        for extra in ms.get("extraFlags") or []:
            if isinstance(extra, str) and extra.strip():
                flags.add(extra.strip())

    for rec in story_rules.get("recurringVisits") or []:
        sc = (rec.get("salesCounterFlag") or "").strip()
        if sc:
            flags.add(sc)

    return flags


def collect_produced_unlocks(
    json_graphs: dict[str, dict[str, Any]],
    commissions: list[dict[str, Any]],
    mails_by_id: dict[str, dict[str, Any]],
    schedule: list[dict[str, Any]],
    legacy_id_map: dict[str, str],
) -> set[str]:
    unlocks: set[str] = set()

    def add_unlock(target: str) -> None:
        t = (target or "").strip()
        if not t:
            return
        unlocks.add(t)
        unlocks.add(resolve_canonical_id(t, legacy_id_map))

    def scan_actions(actions: list[dict[str, Any]]) -> None:
        for act in actions:
            if act.get("type") in ("UnlockStory", "UnlockCommission"):
                add_unlock(act.get("target") or "")

    for graph in json_graphs.values():
        _, g_unlocks = collect_graph_flags_and_unlocks(graph)
        for u in g_unlocks:
            add_unlock(u)

    for evt in schedule:
        on_complete = evt.get("onComplete") or {}
        for uid in on_complete.get("unlockIds") or []:
            if isinstance(uid, str):
                add_unlock(uid)
        scan_actions(on_complete.get("actions") or [])

    for mail in mails_by_id.values():
        for uid in mail.get("onReadUnlocks") or []:
            if isinstance(uid, str):
                add_unlock(uid)
        scan_actions(mail.get("onReadActions") or [])

    for comm in commissions:
        if comm.get("unlockedByDefault", True) and comm.get("id"):
            add_unlock(str(comm["id"]))
        for uid in comm.get("onCompleteUnlocks") or []:
            if isinstance(uid, str):
                add_unlock(uid)
        scan_actions(comm.get("onCompleteActions") or [])

    return unlocks


def validate_condition_expression(
    expr: str,
    ctx: str,
    items_by_id: dict[str, dict[str, Any]],
    known_event_ids: set[str] | None = None,
    known_mail_ids: set[str] | None = None,
    known_paper_topics: set[str] | None = None,
    produced_flags: set[str] | None = None,
    produced_unlocks: set[str] | None = None,
    legacy_id_map: dict[str, str] | None = None,
) -> list[str]:
    if not expr or not expr.strip():
        return []
    errors: list[str] = []
    pos = 0
    n = len(expr)

    def skip_ws() -> None:
        nonlocal pos
        while pos < n and expr[pos].isspace():
            pos += 1

    def match(tok: str) -> bool:
        nonlocal pos
        if expr.startswith(tok, pos):
            pos += len(tok)
            return True
        return False

    def validate_atom(atom: str) -> None:
        lower = atom.lower()
        if lower in ("true", "false"):
            return
        if lower.startswith("var:"):
            body = atom[4:].strip()
            if not body:
                errors.append(f"{ctx}: condition '{expr}' has empty var: expression.")
                return
            for op in ("!=", "==", "="):
                idx = body.find(op)
                if idx >= 0:
                    if idx == 0 or not body[idx + len(op) :].strip():
                        errors.append(f"{ctx}: condition '{expr}' has malformed var comparison '{atom}'.")
                    return
            return
        if lower.startswith("event:"):
            eid = atom[6:].strip()
            if not eid or (known_event_ids is not None and eid not in known_event_ids):
                errors.append(f"{ctx}: condition '{expr}' references unknown event '{eid}'.")
            return
        if lower.startswith("unlocked:"):
            key = atom[9:].strip()
            if not key:
                errors.append(f"{ctx}: condition '{expr}' has empty unlocked: target.")
            elif produced_unlocks is not None:
                canonical = resolve_canonical_id(key, legacy_id_map)
                if key not in produced_unlocks and canonical not in produced_unlocks:
                    errors.append(f"{ctx}: condition '{expr}' checks unlocked:'{key}' which is never unlocked.")
            return
        if lower.startswith("mail_read:"):
            mid = atom[10:].strip()
            if not mid or (known_mail_ids is not None and mid not in known_mail_ids):
                errors.append(f"{ctx}: condition '{expr}' references unknown mail '{mid}'.")
            return
        if lower.startswith("mail_delivered:"):
            mid = atom[15:].strip()
            if not mid or (known_mail_ids is not None and mid not in known_mail_ids):
                errors.append(f"{ctx}: condition '{expr}' references unknown mail '{mid}'.")
            return
        if lower.startswith("topic:"):
            tag = atom[6:].strip()
            if not tag:
                errors.append(f"{ctx}: condition '{expr}' has empty topic: tag.")
            elif known_paper_topics and tag not in known_paper_topics:
                errors.append(f"{ctx}: condition '{expr}' references unknown topic '{tag}'.")
            return
        if lower.startswith("memorial:"):
            mid = atom[9:].strip()
            if mid not in items_by_id:
                errors.append(f"{ctx}: condition '{expr}' references unknown memorial item '{mid}'.")
            elif not items_by_id[mid].get("isMemorial", False):
                errors.append(f"{ctx}: condition '{expr}' targets non-memorial item '{mid}'.")
            return
        if lower.startswith("quest:"):
            body = atom[6:].strip()
            if not body:
                errors.append(f"{ctx}: condition '{expr}' has empty quest: target.")
            elif any(c in body for c in ("=", "<", ">", "!")) and try_split_int_comparison(body) is None:
                errors.append(f"{ctx}: condition '{expr}' has invalid integer comparison '{atom}'.")
            return
        if lower.startswith("item:"):
            body = atom[5:].strip()
            if not body:
                errors.append(f"{ctx}: condition '{expr}' has empty item: target.")
                return
            item_id = body
            if any(c in body for c in ("=", "<", ">", "!")):
                parsed = try_split_int_comparison(body)
                if parsed is None:
                    errors.append(f"{ctx}: condition '{expr}' has invalid integer comparison '{atom}'.")
                    return
                item_id = parsed[0]
            if item_id not in items_by_id:
                errors.append(f"{ctx}: condition '{expr}' references unknown item '{item_id}'.")
            return
        if ":" in atom:
            errors.append(f"{ctx}: condition '{expr}' uses unknown prefix in '{atom}'.")
            return
        parsed = try_split_int_comparison(atom)
        if parsed is not None:
            lhs = parsed[0]
            if lhs.lower() not in METRIC_NAMES and produced_flags is not None and lhs not in produced_flags:
                errors.append(f"{ctx}: condition '{expr}' references flag '{lhs}' which is never produced.")
            return
        if any(c in atom for c in ("=", "<", ">", "!")):
            errors.append(f"{ctx}: condition '{expr}' has invalid comparison '{atom}'.")
            return
        if lower in METRIC_NAMES:
            errors.append(f"{ctx}: condition '{expr}' metric '{atom}' requires a comparison operator.")
            return
        if produced_flags is not None and atom not in produced_flags:
            errors.append(f"{ctx}: condition '{expr}' references flag '{atom}' which is never produced.")

    def parse_or() -> None:
        parse_and()
        while True:
            skip_ws()
            if match("||") or match("|"):
                parse_and()
            else:
                break

    def parse_and() -> None:
        parse_unary()
        while True:
            skip_ws()
            if match("&&") or match("&"):
                parse_unary()
            else:
                break

    def parse_unary() -> None:
        nonlocal pos
        skip_ws()
        if pos < n and expr[pos] == "!":
            pos += 1
            parse_unary()
            return
        if pos < n and expr[pos] == "(":
            pos += 1
            skip_ws()
            if pos < n and expr[pos] == ")":
                errors.append(f"{ctx}: empty parentheses '()' in condition '{expr}'.")
                pos += 1
                return
            parse_or()
            skip_ws()
            if pos < n and expr[pos] == ")":
                pos += 1
            else:
                errors.append(f"{ctx}: unclosed '(' in condition '{expr}'.")
            return
        start = pos
        while pos < n and expr[pos] not in "&|()":
            pos += 1
        atom = expr[start:pos].strip()
        if not atom:
            errors.append(f"{ctx}: missing operand in condition '{expr}'.")
            return
        validate_atom(atom)

    parse_or()
    skip_ws()
    if pos < n:
        errors.append(f"{ctx}: invalid condition syntax '{expr}' (unexpected trailing '{expr[pos:].strip()}').")
    return errors


def is_choice_resource_gated(ch: dict[str, Any]) -> bool:
    if (
        ch.get("requireItemId")
        or ch.get("requireItemCategory")
        or (ch.get("requireMinCash") or 0) > 0
    ):
        return True
    for act in ch.get("actions") or []:
        if act["type"] in ("TakePlayerItem", "StartCommission"):
            return True
        if act["type"] == "AdjustCash" and int(act.get("amount", 0)) < 0:
            return True
    return False


def is_choice_visibility_gated(ch: dict[str, Any]) -> bool:
    return bool(
        ch.get("requiredFlags")
        or ch.get("forbiddenFlags")
        or ch.get("requiredVars")
        or ch.get("requiredEvents")
        or ch.get("forbiddenEvents")
        or ch.get("requiredUnlocked")
    )


def has_complementary_free_choices(choices: list[dict[str, Any]]) -> bool:
    req_single: set[str] = set()
    forb_single: set[str] = set()
    for ch in choices:
        if is_choice_resource_gated(ch):
            continue
        if (
            ch.get("requiredVars")
            or ch.get("requiredEvents")
            or ch.get("forbiddenEvents")
            or ch.get("requiredUnlocked")
        ):
            continue
        rf = ch.get("requiredFlags") or []
        ff = ch.get("forbiddenFlags") or []
        if len(rf) == 1 and len(ff) == 0:
            req_single.add(str(rf[0]).strip())
        elif len(ff) == 1 and len(rf) == 0:
            forb_single.add(str(ff[0]).strip())
    return bool(req_single & forb_single)


def validate_actions(
    actions: list[dict[str, Any]],
    ctx: str,
    items_by_id: dict[str, dict[str, Any]],
    commissions_by_id: set[str],
    known_event_ids: set[str] | None,
    errors: list[str],
) -> None:
    for act in actions:
        atype = act.get("type", "")
        target = act.get("target", "")
        if atype in ("GivePlayerItem", "TakePlayerItem"):
            if target not in items_by_id:
                errors.append(f"{ctx}: {atype} references unknown item '{target}'.")
        elif atype == "GiveMemorial":
            if target not in items_by_id:
                errors.append(f"{ctx}: GiveMemorial references unknown item '{target}'.")
            elif not items_by_id[target].get("isMemorial", False):
                errors.append(f"{ctx}: GiveMemorial item '{target}' is not marked isMemorial.")
        elif atype in ("UnlockCommission", "StartCommission"):
            if target not in commissions_by_id:
                errors.append(f"{ctx}: {atype} references unknown commission '{target}'.")
        elif atype == "CompleteEvent":
            if not target or (known_event_ids is not None and target not in known_event_ids):
                errors.append(f"{ctx}: CompleteEvent references unknown event '{target}'.")
        elif atype in (
            "SetFlag",
            "ClearFlag",
            "AddFlagCounter",
            "AdvanceQuest",
            "UnlockStory",
            "SetStoryVar",
            "ClearStoryVar",
        ) and not target:
            errors.append(f"{ctx}: {atype} requires a non-empty target.")


def validate_time_trigger(
    time_cfg: dict[str, Any] | None,
    ctx: str,
    total_days: int,
    known_event_ids: set[str],
    known_mail_ids: set[str],
    produced_flags: set[str] | None,
    produced_unlocks: set[str] | None,
    legacy_id_map: dict[str, str] | None,
    errors: list[str],
    fallback_obj: dict[str, Any] | None = None,
    effective_unlock_key: str | None = None,
    lock_already_checks_unlock: bool = False,
) -> tuple[int, int]:
    t = time_cfg or {}
    fb = fallback_obj or {}

    def resolve_bound(field: str, default_val: int) -> int:
        if t.get("day") is not None:
            return int(t["day"])
        if t.get(field) is not None:
            return int(t[field])
        if fb.get(field) is not None:
            return int(fb[field])
        return default_val

    min_day = resolve_bound("minDay", 1)
    max_day = resolve_bound("maxDay", total_days)
    even_only = bool(fb.get("evenDaysOnly") or t.get("evenDaysOnly"))
    odd_only = bool(fb.get("oddDaysOnly") or t.get("oddDaysOnly"))

    if min_day < 1 or max_day < min_day:
        errors.append(f"{ctx}: invalid day range {min_day}..{max_day}.")
    if even_only and odd_only:
        errors.append(f"{ctx}: cannot set both evenDaysOnly and oddDaysOnly.")
    elif min_day >= 1 and max_day >= min_day and (even_only or odd_only):
        if not any((d % 2 == 0 if even_only else d % 2 != 0) for d in range(min_day, max_day + 1)):
            errors.append(f"{ctx}: day range {min_day}..{max_day} has no day matching parity.")

    cooldown = t.get("cooldownDays") if "cooldownDays" in t else fb.get("cooldownDays")
    if cooldown is not None and int(cooldown) < 0:
        errors.append(f"{ctx}: negative cooldownDays {cooldown}.")

    cust_slot = t.get("customerSlot") if "customerSlot" in t else fb.get("customerSlot")
    if cust_slot == 0:
        errors.append(f"{ctx}: customerSlot cannot be 0.")
    min_slot = t.get("minCustomerSlot") if "minCustomerSlot" in t else fb.get("minCustomerSlot")
    max_slot = t.get("maxCustomerSlot") if "maxCustomerSlot" in t else fb.get("maxCustomerSlot")
    if min_slot == 0 or max_slot == 0:
        errors.append(f"{ctx}: minCustomerSlot/maxCustomerSlot cannot be 0.")
    if min_slot is not None and max_slot is not None and int(min_slot) > 0 and int(max_slot) > 0 and int(min_slot) > int(max_slot):
        errors.append(f"{ctx}: minCustomerSlot ({min_slot}) > maxCustomerSlot ({max_slot}).")

    min_after_unlock = t.get("minDaysAfterUnlock")
    if min_after_unlock is not None:
        if int(min_after_unlock) < 0:
            errors.append(f"{ctx}: negative minDaysAfterUnlock {min_after_unlock}.")
        elif int(min_after_unlock) > 0 and not lock_already_checks_unlock:
            validate_unlock_produced(
                effective_unlock_key or "",
                f"{ctx} minDaysAfterUnlock",
                produced_unlocks,
                legacy_id_map,
                errors,
            )

    for field in ("minDaysAfterEvent", "daysAfterEvent"):
        for evt_id, delay in (t.get(field) or {}).items():
            if not isinstance(evt_id, str) or evt_id not in known_event_ids:
                errors.append(f"{ctx}: {field} references unknown event '{evt_id}'.")
            if int(delay) < 0:
                errors.append(f"{ctx}: {field} for '{evt_id}' has negative delay {delay}.")

    for flag, delay in (t.get("minDaysAfterFlag") or {}).items():
        if not isinstance(flag, str) or not flag.strip():
            errors.append(f"{ctx}: minDaysAfterFlag contains empty flag name.")
        elif any(ch in flag for ch in ("!", "=", "<", ">")):
            errors.append(f"{ctx}: minDaysAfterFlag key '{flag}' must be a plain flag name without comparison/negation operators.")
        else:
            validate_flag_produced(flag, f"{ctx} minDaysAfterFlag", produced_flags, errors)
        if int(delay) < 0:
            errors.append(f"{ctx}: minDaysAfterFlag for '{flag}' has negative delay {delay}.")

    for mail_id, delay in (t.get("minDaysAfterMailDelivered") or {}).items():
        if not isinstance(mail_id, str) or mail_id not in known_mail_ids:
            errors.append(f"{ctx}: minDaysAfterMailDelivered references unknown mail '{mail_id}'.")
        if int(delay) < 0:
            errors.append(f"{ctx}: minDaysAfterMailDelivered for '{mail_id}' has negative delay {delay}.")

    return min_day, max_day


def validate_temporal_consistency(
    ctx: str,
    min_day: int,
    max_day: int,
    time_cfg: dict[str, Any] | None,
    lock_cfg: dict[str, Any] | None,
    events_by_id: dict[str, dict[str, Any]],
    mails_by_id: dict[str, dict[str, Any]],
    legacy_id_map: dict[str, str],
    errors: list[str],
    total_days: int = 20,
) -> None:
    t = time_cfg or {}
    l = lock_cfg or {}

    after_events = t.get("minDaysAfterEvent") or {}
    exact_events = t.get("daysAfterEvent") or {}
    req_events = set(l.get("requiredCompletedEvents") or []) | after_events.keys() | exact_events.keys()
    for req_evt in sorted(req_events):
        canonical_evt = resolve_canonical_id(req_evt, legacy_id_map)
        if canonical_evt in events_by_id:
            pe = events_by_id[canonical_evt]
            pt = pe.get("time") or {}
            p_min = int(
                pt["day"]
                if pt.get("day") is not None
                else (pt["minDay"] if pt.get("minDay") is not None else pe.get("minDay", 1))
            )
            if pt.get("day") is not None:
                p_max = int(pt["day"])
            elif pt.get("maxDay") is not None:
                p_max = int(pt["maxDay"])
            elif pe.get("maxDay") is not None:
                p_max = int(pe["maxDay"])
            else:
                p_max = total_days
            exact_delay = exact_events.get(req_evt, exact_events.get(canonical_evt))
            delay = max(
                0,
                int(after_events.get(req_evt, after_events.get(canonical_evt, 0))),
                int(exact_delay) if exact_delay is not None else 0,
            )
            misses_window = exact_delay is not None and (
                p_max + int(exact_delay) < min_day or int(exact_delay) < delay
            )
            if p_min + delay > max_day or misses_window:
                errors.append(
                    f"{ctx} (Days {min_day}..{max_day}): requires event '{req_evt}' (minDay {p_min}) + delay {delay}, which is temporally impossible."
                )

    after_mails = t.get("minDaysAfterMailDelivered") or {}
    req_mails = (
        set(l.get("requiredDeliveredMails") or [])
        | set(l.get("requiredReadMails") or [])
        | set(after_mails.keys())
    )
    for req_mail in sorted(req_mails):
        canonical_mail = resolve_canonical_id(req_mail, legacy_id_map)
        if canonical_mail in mails_by_id:
            pm = mails_by_id[canonical_mail]
            mt = pm.get("time") or {}
            m_min = int(
                mt["day"]
                if mt.get("day") is not None
                else (mt["minDay"] if mt.get("minDay") is not None else pm.get("day", 1))
            )
            delay = max(0, int(after_mails.get(req_mail, after_mails.get(canonical_mail, 0))))
            if m_min + delay > max_day:
                errors.append(
                    f"{ctx} (Days {min_day}..{max_day}): requires mail '{req_mail}' (minDay {m_min}) + delay {delay}, which is temporally impossible."
                )


def detect_dependency_cycles(
    graph: dict[str, list[str]],
    kind_label: str,
    errors: list[str],
) -> None:
    state: dict[str, int] = {}
    reported: set[str] = set()

    def dfs(node: str) -> None:
        state[node] = 1
        for nxt in graph.get(node) or []:
            st = state.get(nxt, 0)
            if st == 1:
                if nxt not in reported:
                    reported.add(nxt)
                    errors.append(f"{kind_label} '{nxt}': is part of a circular prerequisite dependency cycle.")
            elif st == 0:
                dfs(nxt)
        state[node] = 2

    for nid in graph:
        if state.get(nid, 0) == 0:
            dfs(nid)


def validate_lock_references(
    lock_cfg: dict[str, Any] | None,
    default_unlock_key: str | None,
    ctx: str,
    items_by_id: dict[str, dict[str, Any]],
    comms_by_id: set[str],
    known_event_ids: set[str],
    known_mail_ids: set[str],
    known_paper_topics: set[str],
    produced_flags: set[str] | None,
    produced_unlocks: set[str] | None,
    legacy_id_map: dict[str, str] | None,
    errors: list[str],
    implicit_requires_unlock: bool = False,
) -> None:
    lock_obj = lock_cfg or {}
    unlock_key_override = (lock_obj.get("unlockKey") or "").strip()
    needs_unlock = bool(implicit_requires_unlock or lock_obj.get("requiresUnlock") or unlock_key_override)
    if needs_unlock:
        key = unlock_key_override or (default_unlock_key or "")
        validate_unlock_produced(key, ctx, produced_unlocks, legacy_id_map, errors)

    for flag in (
        list(lock_obj.get("requiredFlags") or [])
        + list(lock_obj.get("anyRequiredFlags") or [])
        + list(lock_obj.get("forbiddenFlags") or [])
    ):
        validate_flag_produced(str(flag), ctx, produced_flags, errors)

    for eid in (
        list(lock_obj.get("requiredCompletedEvents") or [])
        + list(lock_obj.get("anyRequiredCompletedEvents") or [])
        + list(lock_obj.get("forbiddenCompletedEvents") or [])
    ):
        if eid not in known_event_ids:
            errors.append(f"{ctx}: lock references unknown event '{eid}'.")

    for mid in list(lock_obj.get("requiredReadMails") or []) + list(lock_obj.get("requiredDeliveredMails") or []):
        if mid not in known_mail_ids:
            errors.append(f"{ctx}: lock references unknown mail '{mid}'.")

    for stack in list(lock_obj.get("requireInventoryItems") or []) + list(lock_obj.get("forbidInventoryItems") or []):
        iid = (stack.get("itemId") or "").strip()
        if iid not in items_by_id:
            errors.append(f"{ctx}: lock references unknown item '{iid}'.")
        if int(stack.get("quantity", 0)) <= 0:
            errors.append(f"{ctx}: lock has non-positive item quantity for '{iid}'.")

    for mem_id in lock_obj.get("requiredMemorialIds") or []:
        if mem_id not in items_by_id:
            errors.append(f"{ctx}: lock references unknown memorial item '{mem_id}'.")
        elif not items_by_id[mem_id].get("isMemorial", False):
            errors.append(f"{ctx}: lock requiredMemorialIds targets non-memorial item '{mem_id}'.")

    for comm_id in lock_obj.get("forbiddenActiveCommissions") or []:
        if comm_id not in comms_by_id:
            errors.append(f"{ctx}: lock references unknown commission '{comm_id}'.")

    if lock_obj.get("condition"):
        errors.extend(
            validate_condition_expression(
                lock_obj["condition"],
                f"{ctx} lock",
                items_by_id,
                known_event_ids,
                known_mail_ids,
                known_paper_topics,
                produced_flags,
                produced_unlocks,
                legacy_id_map,
            )
        )


def validate_dialogue_graph(
    graph: dict[str, Any],
    items_by_id: dict[str, dict[str, Any]],
    commissions_by_id: set[str],
    source: str,
    known_portrait_keys: set[str] | None = None,
    known_event_ids: set[str] | None = None,
    extra_entry_nodes: set[str] | None = None,
    known_mail_ids: set[str] | None = None,
    known_paper_topics: set[str] | None = None,
    produced_flags: set[str] | None = None,
    produced_unlocks: set[str] | None = None,
    legacy_id_map: dict[str, str] | None = None,
) -> list[str]:
    errors: list[str] = []
    gid = graph.get("id", "")
    nodes = graph.get("nodes", {})
    entry = graph.get("entryNodeId", "start")
    if entry not in nodes:
        errors.append(f"{source} ({gid}): entryNodeId '{entry}' not found in nodes.")

    for idx, eb in enumerate(graph.get("entryBranches") or [], start=1):
        eb_ctx = f"{source} ({gid} entryBranch #{idx})"
        target = eb.get("nextNodeId")
        if not target or target not in nodes:
            errors.append(f"{source} ({gid}): entryBranch #{idx} references missing node '{target}'.")
        if eb.get("condition"):
            errors.extend(
                validate_condition_expression(
                    eb["condition"],
                    eb_ctx,
                    items_by_id,
                    known_event_ids,
                    known_mail_ids,
                    known_paper_topics,
                    produced_flags,
                    produced_unlocks,
                    legacy_id_map,
                )
            )
        for flag in list(eb.get("requiredFlags") or []) + list(eb.get("forbiddenFlags") or []):
            validate_flag_produced(str(flag), eb_ctx, produced_flags, errors)

    def check_actions(acts: list[dict[str, Any]], ctx: str) -> None:
        validate_actions(acts, ctx, items_by_id, commissions_by_id, known_event_ids, errors)

    for nid, node in nodes.items():
        ctx = f"{source} ({gid}::{nid})"
        portrait_key = (node.get("portraitKey") or "").strip()
        if portrait_key:
            if known_portrait_keys:
                if not is_known_portrait_key(portrait_key, known_portrait_keys):
                    errors.append(f"{ctx}: portraitKey '{portrait_key}' does not match any customer portraitKey in customers.json.")
            elif not is_valid_key_format(portrait_key):
                errors.append(f"{ctx}: invalid portraitKey '{portrait_key}'.")

        expr = (node.get("expression") or "neutral").strip().lower()
        if expr not in VALID_EXPRESSION_SET:
            errors.append(
                f"{ctx}: unknown expression '{node.get('expression')}'. "
                f"Allowed: {', '.join(VALID_EXPRESSIONS)}."
            )

        next_id = node.get("nextNodeId")
        if next_id and next_id not in nodes:
            errors.append(f"{ctx}: nextNodeId '{next_id}' does not exist.")
        for bidx, br in enumerate(node.get("branches") or [], start=1):
            bctx = f"{ctx} branch #{bidx}"
            bnext = br.get("nextNodeId")
            if not bnext or bnext not in nodes:
                errors.append(f"{bctx}: nextNodeId '{bnext}' does not exist.")
            if br.get("condition"):
                errors.extend(
                    validate_condition_expression(
                        br["condition"],
                        bctx,
                        items_by_id,
                        known_event_ids,
                        known_mail_ids,
                        known_paper_topics,
                        produced_flags,
                        produced_unlocks,
                        legacy_id_map,
                    )
                )
            for flag in list(br.get("requiredFlags") or []) + list(br.get("forbiddenFlags") or []):
                validate_flag_produced(str(flag), bctx, produced_flags, errors)

        check_actions(node.get("onEnterActions") or [], ctx)
        choices = node.get("choices") or []
        has_resource_gated = False
        has_free_choice = False
        for idx, ch in enumerate(choices, start=1):
            cctx = f"{ctx} choice #{idx}"
            if not ch.get("text", "").strip():
                errors.append(f"{cctx}: choice text is empty.")
            cnext = ch.get("nextNodeId")
            if cnext and cnext not in nodes:
                errors.append(f"{cctx}: nextNodeId '{cnext}' does not exist.")
            req_item = ch.get("requireItemId")
            if req_item and req_item not in items_by_id:
                errors.append(f"{cctx}: requireItemId '{req_item}' does not exist in items.json.")
            for flag in list(ch.get("requiredFlags") or []) + list(ch.get("forbiddenFlags") or []):
                validate_flag_produced(str(flag), cctx, produced_flags, errors)
            for uid in ch.get("requiredUnlocked") or []:
                validate_unlock_produced(str(uid), cctx, produced_unlocks, legacy_id_map, errors)
            if known_event_ids is not None:
                for eid in (ch.get("requiredEvents") or []) + (ch.get("forbiddenEvents") or []):
                    if eid not in known_event_ids:
                        errors.append(f"{cctx}: references unknown event '{eid}'.")
            check_actions(ch.get("actions") or [], cctx)
            if is_choice_resource_gated(ch):
                has_resource_gated = True
            elif not is_choice_visibility_gated(ch):
                has_free_choice = True

        if (
            has_resource_gated
            and not has_free_choice
            and not has_complementary_free_choices(choices)
            and not next_id
            and not (node.get("branches") or [])
        ):
            errors.append(f"{ctx}: has choices without an unconditional resource-free fallback choice (soft-lock risk).")

    # Reachability & cycle exit checks
    if entry in nodes:
        entries = {entry}
        for eb in graph.get("entryBranches") or []:
            if eb.get("nextNodeId") in nodes:
                entries.add(eb["nextNodeId"])
        if extra_entry_nodes:
            for en in extra_entry_nodes:
                if en in nodes:
                    entries.add(en)

        def outgoing(n: dict[str, Any]) -> list[str]:
            targets: list[str] = []
            if n.get("nextNodeId"):
                targets.append(n["nextNodeId"])
            for br in n.get("branches") or []:
                if br.get("nextNodeId"):
                    targets.append(br["nextNodeId"])
            for ch in n.get("choices") or []:
                if ch.get("nextNodeId"):
                    targets.append(ch["nextNodeId"])
            return targets

        reachable = set(entries)
        queue = list(entries)
        while queue:
            cur_id = queue.pop(0)
            for t in outgoing(nodes[cur_id]):
                if t in nodes and t not in reachable:
                    reachable.add(t)
                    queue.append(t)

        for nid in nodes:
            if nid not in reachable:
                errors.append(f"{source} ({gid}::{nid}): unreachable from entry '{entry}'.")

        can_exit = set()
        for nid, n in nodes.items():
            chs = n.get("choices") or []
            if (not chs and not n.get("nextNodeId")) or any(not c.get("nextNodeId") for c in chs):
                can_exit.add(nid)

        changed = True
        while changed:
            changed = False
            for nid in reachable:
                if nid in can_exit:
                    continue
                if any(t in can_exit for t in outgoing(nodes[nid])):
                    can_exit.add(nid)
                    changed = True

        for nid in reachable:
            if nid not in can_exit:
                errors.append(f"{source} ({gid}::{nid}): has no path to exit (infinite dialogue cycle).")

    return errors


def load_reference_tables(
    data_dir: Path,
) -> tuple[
    dict[str, dict[str, Any]],
    set[str],
    set[str],
    set[str],
    list[dict[str, Any]],
    dict[str, dict[str, Any]],
    dict[int, dict[str, Any]],
    dict[str, Any],
    int,
]:
    items_path = data_dir / "items.json"
    comm_path = data_dir / "commissions.json"
    cust_path = data_dir / "customers.json"
    sched_path = data_dir / "schedule.json"
    mails_path = data_dir / "mails.json"
    papers_path = data_dir / "papers.json"
    rules_path = data_dir / "story_rules.json"
    config_path = data_dir / "config.json"

    items = {i["id"]: i for i in json.loads(items_path.read_text(encoding="utf-8"))} if items_path.exists() else {}
    comms = {c["id"] for c in json.loads(comm_path.read_text(encoding="utf-8"))} if comm_path.exists() else set()
    cust_list = json.loads(cust_path.read_text(encoding="utf-8")) if cust_path.exists() else []
    custs = {c["id"] for c in cust_list}
    portrait_keys = {c["portraitKey"].strip() for c in cust_list if c.get("portraitKey", "").strip()}
    sched = json.loads(sched_path.read_text(encoding="utf-8")) if sched_path.exists() else []
    mails = {m["id"]: m for m in json.loads(mails_path.read_text(encoding="utf-8"))} if mails_path.exists() else {}
    papers = {int(p["day"]): p for p in json.loads(papers_path.read_text(encoding="utf-8"))} if papers_path.exists() else {}
    story_rules = json.loads(rules_path.read_text(encoding="utf-8")) if rules_path.exists() else {}
    total_days = int(json.loads(config_path.read_text(encoding="utf-8")).get("totalDays", 20)) if config_path.exists() else 20
    return items, comms, custs, portrait_keys, sched, mails, papers, story_rules, total_days


def cmd_export(args: argparse.Namespace) -> int:
    json_dir = Path(args.json_dir)
    md_dir = Path(args.md_dir)
    md_dir.mkdir(parents=True, exist_ok=True)

    json_files = sorted(json_dir.glob("*.json"))
    if not json_files:
        print(f"No .json files found in {json_dir}", file=sys.stderr)
        return 1

    for jf in json_files:
        graph = json.loads(jf.read_text(encoding="utf-8"))
        md_text = format_markdown(graph)
        out_path = md_dir / f"{graph['id']}.md"
        with out_path.open("w", encoding="utf-8", newline="\n") as stream:
            stream.write(md_text)

    print(f"Exported {len(json_files)} dialogue(s) from {json_dir} -> {md_dir}")
    return 0


def collect_md_targets(paths: list[str], default_md_dir: Path) -> list[Path]:
    if not paths:
        return sorted(default_md_dir.glob("*.md"))
    found: list[Path] = []
    for raw in paths:
        p = Path(raw)
        if p.is_dir():
            found.extend(sorted(p.glob("*.md")))
        elif p.is_file():
            found.append(p)
        else:
            raise FileNotFoundError(f"Markdown path not found: {p}")
    return found


def dumps_dialogue_json(graph: dict[str, Any]) -> str:
    text = json.dumps(graph, ensure_ascii=False, indent=2)
    action_block_val_re = re.compile(
        r'\{\n\s+"type":\s*("[^"]+"),\n\s+"target":\s*("[^"]*"),\n\s+"amount":\s*(-?\d+),\n\s+"value":\s*("[^"]*")\n\s+\}'
    )
    text = action_block_val_re.sub(
        r'{ "type": \1, "target": \2, "amount": \3, "value": \4 }', text
    )
    action_block_re = re.compile(
        r'\{\n\s+"type":\s*("[^"]+"),\n\s+"target":\s*("[^"]*"),\n\s+"amount":\s*(-?\d+)\n\s+\}'
    )
    text = action_block_re.sub(r'{ "type": \1, "target": \2, "amount": \3 }', text)
    return text + "\n"


def cmd_import(args: argparse.Namespace) -> int:
    md_dir = Path(args.md_dir)
    json_dir = Path(args.json_dir)
    data_dir = Path(args.data_dir)
    json_dir.mkdir(parents=True, exist_ok=True)

    try:
        md_files = collect_md_targets(args.paths, md_dir)
    except FileNotFoundError as exc:
        print(str(exc), file=sys.stderr)
        return 1

    if not md_files:
        print("No Markdown (.md) dialogue files found to import.", file=sys.stderr)
        return 1

    items_by_id, comms_by_id, _, portrait_keys, schedule, mails_by_id, papers_by_day, _, _ = load_reference_tables(data_dir)
    event_ids = {e.get("id", "") for e in schedule if e.get("id")}
    mail_ids = set(mails_by_id.keys()) | {
        lid for m in mails_by_id.values() for lid in (m.get("legacyIds") or [])
    }
    paper_topics = {t for p in papers_by_day.values() for t in (p.get("topicTags") or [])}
    parsed_graphs: list[tuple[Path, dict[str, Any]]] = []
    errors: list[str] = []

    for mf in md_files:
        try:
            graph = parse_markdown(mf.read_text(encoding="utf-8"), source=str(mf), fallback_id=mf.stem)
            if items_by_id:
                errors.extend(
                    validate_dialogue_graph(
                        graph,
                        items_by_id,
                        comms_by_id,
                        str(mf),
                        portrait_keys,
                        event_ids,
                        None,
                        mail_ids,
                        paper_topics,
                    )
                )
            parsed_graphs.append((mf, graph))
        except ValueError as exc:
            errors.append(str(exc))

    if errors:
        for err in errors:
            print(f"[ERROR] {err}", file=sys.stderr)
        return 1

    for _, graph in parsed_graphs:
        out_path = json_dir / f"{graph['id']}.json"
        with out_path.open("w", encoding="utf-8", newline="\n") as stream:
            stream.write(dumps_dialogue_json(graph))

    print(f"Imported {len(parsed_graphs)} Markdown dialogue(s) -> {json_dir}")
    return 0


def load_extra_story_tables(
    data_dir: Path,
) -> tuple[list[dict[str, Any]], dict[str, Any], dict[str, Any]]:
    comm_path = data_dir / "commissions.json"
    texts_path = data_dir / "narrative_texts.json"
    endings_path = data_dir / "endings.json"

    comm_list = json.loads(comm_path.read_text(encoding="utf-8")) if comm_path.exists() else []
    narrative_texts = json.loads(texts_path.read_text(encoding="utf-8")) if texts_path.exists() else {}
    endings = json.loads(endings_path.read_text(encoding="utf-8")) if endings_path.exists() else {}
    return comm_list, narrative_texts, endings


def cmd_check(args: argparse.Namespace) -> int:
    data_dir = Path(args.data_dir)
    json_dir = Path(args.json_dir)
    md_dir = Path(args.md_dir)

    (
        items_by_id,
        comms_by_id,
        custs_by_id,
        portrait_keys,
        schedule,
        mails_by_id,
        papers_by_day,
        story_rules,
        total_days,
    ) = load_reference_tables(data_dir)
    commissions, narrative_texts, endings = load_extra_story_tables(data_dir)
    errors: list[str] = []

    known_event_ids: set[str] = set()
    events_by_id: dict[str, dict[str, Any]] = {}
    extra_entries_by_dialogue: dict[str, set[str]] = {}
    legacy_id_map: dict[str, str] = {}
    for evt in schedule:
        eid = evt.get("id", "")
        if not eid:
            errors.append("schedule.json: event with empty id.")
            continue
        if eid in known_event_ids:
            errors.append(f"schedule.json: duplicate event id '{eid}'.")
        known_event_ids.add(eid)
        events_by_id[eid] = evt
        for lid in evt.get("legacyIds") or []:
            if isinstance(lid, str) and lid.strip():
                known_event_ids.add(lid.strip())
                legacy_id_map[lid.strip()] = eid
        for route in evt.get("routes") or []:
            target_dlg = route.get("dialogueId") or evt.get("dialogueId")
            if target_dlg and route.get("entryNodeId"):
                extra_entries_by_dialogue.setdefault(target_dlg, set()).add(route["entryNodeId"])

    known_arc_ids = {a.get("id", "") for a in (story_rules.get("arcs") or []) if a.get("id")}
    known_mail_ids = set(mails_by_id.keys())
    for mid, mail in mails_by_id.items():
        for lid in mail.get("legacyIds") or []:
            if isinstance(lid, str) and lid.strip():
                known_mail_ids.add(lid.strip())
                legacy_id_map[lid.strip()] = mid
    known_paper_topics = {t for p in papers_by_day.values() for t in (p.get("topicTags") or [])}

    # Load all JSON dialogue graphs first so producedFlags / producedUnlocks span all tables and dialogues.
    json_graphs: dict[str, dict[str, Any]] = {}
    json_graph_sources: dict[str, str] = {}
    for jf in sorted(json_dir.glob("*.json")):
        graph = json.loads(jf.read_text(encoding="utf-8"))
        json_graphs[graph["id"]] = graph
        json_graph_sources[graph["id"]] = str(jf)

    produced_flags = collect_produced_flags(
        json_graphs, commissions, mails_by_id, schedule, narrative_texts, story_rules
    )
    produced_unlocks = collect_produced_unlocks(
        json_graphs, commissions, mails_by_id, schedule, legacy_id_map
    )

    for gid, graph in json_graphs.items():
        errors.extend(
            validate_dialogue_graph(
                graph,
                items_by_id,
                comms_by_id,
                json_graph_sources[gid],
                portrait_keys,
                known_event_ids,
                extra_entries_by_dialogue.get(gid),
                known_mail_ids,
                known_paper_topics,
                produced_flags,
                produced_unlocks,
                legacy_id_map,
            )
        )

    def lock_needs_unlock(lock_cfg: dict[str, Any] | None, implicit_requires_unlock: bool = False) -> bool:
        lo = lock_cfg or {}
        return bool(implicit_requires_unlock or lo.get("requiresUnlock") or (lo.get("unlockKey") or "").strip())

    def effective_unlock_key(lock_cfg: dict[str, Any] | None, default_key: str | None) -> str:
        lo = lock_cfg or {}
        override = (lo.get("unlockKey") or "").strip()
        return override or (default_key or "")

    for comm in commissions:
        cid = comm.get("id", "<unnamed>")
        cctx = f"commissions.json ({cid})"
        if int(comm.get("leadDays", 0)) <= 0:
            errors.append(f"{cctx}: non-positive leadDays {comm.get('leadDays')}.")
        if int(comm.get("fee", 0)) < 0:
            errors.append(f"{cctx}: negative fee {comm.get('fee')}.")
        if int(comm.get("outputQuantity", 1)) <= 0:
            errors.append(f"{cctx}: non-positive outputQuantity {comm.get('outputQuantity')}.")
        for inp in comm.get("inputs") or []:
            iid = (inp.get("itemId") or "").strip()
            if iid not in items_by_id:
                errors.append(f"{cctx}: unknown input item '{iid}'.")
            if int(inp.get("quantity", 0)) <= 0:
                errors.append(f"{cctx}: non-positive input quantity {inp.get('quantity')} for '{iid}'.")
        out_item = (comm.get("outputItemId") or "").strip()
        if out_item not in items_by_id:
            errors.append(f"{cctx}: unknown outputItemId '{out_item}'.")
        arc = comm.get("storyArcId")
        if arc and known_arc_ids and arc not in known_arc_ids:
            errors.append(f"{cctx}: unknown storyArcId '{arc}'.")

        comm_lock = comm.get("lock")
        comm_implicit_unlock = not comm.get("unlockedByDefault", True)
        if comm.get("time") is not None:
            validate_time_trigger(
                comm.get("time"),
                cctx,
                total_days,
                known_event_ids,
                known_mail_ids,
                produced_flags,
                produced_unlocks,
                legacy_id_map,
                errors,
                effective_unlock_key=effective_unlock_key(comm_lock, cid),
                lock_already_checks_unlock=lock_needs_unlock(comm_lock, comm_implicit_unlock),
            )
        for flag in comm.get("requiredFlags") or []:
            validate_flag_produced(str(flag), cctx, produced_flags, errors)
        validate_lock_references(
            comm_lock,
            cid,
            cctx,
            items_by_id,
            comms_by_id,
            known_event_ids,
            known_mail_ids,
            known_paper_topics,
            produced_flags,
            produced_unlocks,
            legacy_id_map,
            errors,
            implicit_requires_unlock=comm_implicit_unlock,
        )
        for uid in comm.get("onCompleteUnlocks") or []:
            if not isinstance(uid, str) or not uid.strip():
                errors.append(f"{cctx}: onCompleteUnlocks contains an empty unlock ID.")
        validate_actions(
            comm.get("onCompleteActions") or [],
            f"{cctx} onComplete",
            items_by_id,
            comms_by_id,
            known_event_ids,
            errors,
        )

    for evt in schedule:
        eid = evt.get("id", "<unnamed>")
        ectx = f"schedule.json ({eid})"
        cid = evt.get("customerId", "")
        did = evt.get("dialogueId", "")
        arc = evt.get("storyArcId")
        req_item = evt.get("requireInventoryItemId")
        time_cfg = evt.get("time") or {}
        lock_cfg = evt.get("lock") or {}

        even_only = bool(evt.get("evenDaysOnly") or time_cfg.get("evenDaysOnly"))
        odd_only = bool(evt.get("oddDaysOnly") or time_cfg.get("oddDaysOnly"))

        if cid not in custs_by_id:
            errors.append(f"{ectx}: unknown customerId '{cid}'.")
        if did not in json_graphs:
            errors.append(f"{ectx}: unknown dialogueId '{did}'.")
        if req_item and req_item not in items_by_id:
            errors.append(f"{ectx}: unknown requireInventoryItemId '{req_item}'.")
        if arc and known_arc_ids and arc not in known_arc_ids:
            errors.append(f"{ectx}: unknown storyArcId '{arc}'.")

        min_day, max_day = validate_time_trigger(
            time_cfg,
            ectx,
            total_days,
            known_event_ids,
            known_mail_ids,
            produced_flags,
            produced_unlocks,
            legacy_id_map,
            errors,
            fallback_obj=evt,
            effective_unlock_key=effective_unlock_key(lock_cfg, eid),
            lock_already_checks_unlock=lock_needs_unlock(lock_cfg),
        )
        for flag in list(evt.get("requiredFlags") or []) + list(evt.get("forbiddenFlags") or []):
            validate_flag_produced(str(flag), ectx, produced_flags, errors)
        for complete_flag in evt.get("completeOnFlags") or []:
            validate_flag_produced(str(complete_flag), f"{ectx} completeOnFlags", produced_flags, errors)
        validate_lock_references(
            lock_cfg,
            eid,
            ectx,
            items_by_id,
            comms_by_id,
            known_event_ids,
            known_mail_ids,
            known_paper_topics,
            produced_flags,
            produced_unlocks,
            legacy_id_map,
            errors,
        )

        topics = list(evt.get("requiredTodayTopics") or []) + list(lock_cfg.get("requiredTodayTopics") or [])
        if topics and papers_by_day:
            matched_day = any(
                (not even_only or d % 2 == 0)
                and (not odd_only or d % 2 != 0)
                and all(t in (papers_by_day[d].get("topicTags") or []) for t in topics)
                for d in range(min_day, min(max_day, total_days) + 1)
                if d in papers_by_day
            )
            if not matched_day:
                errors.append(
                    f"{ectx}: requiredTodayTopics {topics} never co-occur in papers.json within Days {min_day}..{max_day}."
                )

        for parent_id in evt.get("inheritFromEvents") or []:
            if parent_id not in known_event_ids:
                errors.append(f"{ectx}: inheritFromEvents references unknown event '{parent_id}'.")

        validate_temporal_consistency(
            ectx,
            min_day,
            max_day,
            time_cfg,
            lock_cfg,
            events_by_id,
            mails_by_id,
            legacy_id_map,
            errors,
            total_days=total_days,
        )

        for ridx, route in enumerate(evt.get("routes") or [], start=1):
            rctx = f"{ectx} route #{ridx}"
            rdid = route.get("dialogueId") or did
            if rdid not in json_graphs:
                errors.append(f"{rctx}: unknown dialogueId '{rdid}'.")
            elif route.get("entryNodeId") and route["entryNodeId"] not in json_graphs[rdid].get("nodes", {}):
                errors.append(
                    f"{rctx}: missing entryNodeId '{route['entryNodeId']}' in '{rdid}'."
                )
            if route.get("condition"):
                errors.extend(
                    validate_condition_expression(
                        route["condition"],
                        rctx,
                        items_by_id,
                        known_event_ids,
                        known_mail_ids,
                        known_paper_topics,
                        produced_flags,
                        produced_unlocks,
                        legacy_id_map,
                    )
                )
            if route.get("lock") is not None:
                validate_lock_references(
                    route.get("lock"),
                    eid,
                    rctx,
                    items_by_id,
                    comms_by_id,
                    known_event_ids,
                    known_mail_ids,
                    known_paper_topics,
                    produced_flags,
                    produced_unlocks,
                    legacy_id_map,
                    errors,
                )

        on_complete = evt.get("onComplete") or {}
        if on_complete:
            for uid in on_complete.get("unlockIds") or []:
                if not isinstance(uid, str) or not uid.strip():
                    errors.append(f"{ectx}: onComplete.unlockIds contains an empty unlock ID.")
            validate_actions(
                on_complete.get("actions") or [],
                f"{ectx} onComplete",
                items_by_id,
                comms_by_id,
                known_event_ids,
                errors,
            )

    for mid, mail in mails_by_id.items():
        mctx = f"mails.json ({mid})"
        if int(mail.get("day", 0)) < 1:
            errors.append(f"{mctx}: invalid day '{mail.get('day')}'.")
        att = mail.get("attachedItemId")
        if att:
            if att not in items_by_id:
                errors.append(f"{mctx}: unknown attachedItemId '{att}'.")
            if int(mail.get("attachedQuantity", 1)) <= 0:
                errors.append(f"{mctx}: non-positive attachedQuantity {mail.get('attachedQuantity')}.")
        arc = mail.get("storyArcId")
        if arc and known_arc_ids and arc not in known_arc_ids:
            errors.append(f"{mctx}: unknown storyArcId '{arc}'.")
        mail_lock = mail.get("lock")
        m_min_day, m_max_day = validate_time_trigger(
            mail.get("time"),
            mctx,
            total_days,
            known_event_ids,
            known_mail_ids,
            produced_flags,
            produced_unlocks,
            legacy_id_map,
            errors,
            fallback_obj={"minDay": mail.get("day", 1), "maxDay": total_days},
            effective_unlock_key=effective_unlock_key(mail_lock, mid),
            lock_already_checks_unlock=lock_needs_unlock(mail_lock),
        )
        for flag in mail.get("requiredFlags") or []:
            validate_flag_produced(str(flag), mctx, produced_flags, errors)
        validate_lock_references(
            mail_lock,
            mid,
            mctx,
            items_by_id,
            comms_by_id,
            known_event_ids,
            known_mail_ids,
            known_paper_topics,
            produced_flags,
            produced_unlocks,
            legacy_id_map,
            errors,
        )
        validate_temporal_consistency(
            mctx,
            m_min_day,
            m_max_day,
            mail.get("time"),
            mail_lock,
            events_by_id,
            mails_by_id,
            legacy_id_map,
            errors,
            total_days=total_days,
        )
        for uid in mail.get("onReadUnlocks") or []:
            if not isinstance(uid, str) or not uid.strip():
                errors.append(f"{mctx}: onReadUnlocks contains an empty unlock ID.")
        validate_actions(
            mail.get("onReadActions") or [],
            f"{mctx} onRead",
            items_by_id,
            comms_by_id,
            known_event_ids,
            errors,
        )

    # Dependency cycle checks for mails and scheduled events
    mail_dep_graph: dict[str, list[str]] = {}
    for mid, mail in mails_by_id.items():
        m_time = mail.get("time") or {}
        m_lock = mail.get("lock") or {}
        deps = (
            set(m_lock.get("requiredDeliveredMails") or [])
            | set(m_lock.get("requiredReadMails") or [])
            | set((m_time.get("minDaysAfterMailDelivered") or {}).keys())
        )
        mail_dep_graph[mid] = [
            resolve_canonical_id(d, legacy_id_map)
            for d in sorted(deps)
            if resolve_canonical_id(d, legacy_id_map) in mails_by_id
        ]
    detect_dependency_cycles(mail_dep_graph, "mails.json", errors)

    event_dep_graph: dict[str, list[str]] = {}
    for eid, evt in events_by_id.items():
        e_time = evt.get("time") or {}
        e_lock = evt.get("lock") or {}
        deps = set(e_lock.get("requiredCompletedEvents") or [])
        deps.update(e_time.get("minDaysAfterEvent") or {})
        deps.update(e_time.get("daysAfterEvent") or {})
        event_dep_graph[eid] = [
            resolve_canonical_id(d, legacy_id_map)
            for d in sorted(deps)
            if resolve_canonical_id(d, legacy_id_map) in events_by_id
        ]
    detect_dependency_cycles(event_dep_graph, "schedule.json", errors)

    seen_arcs: set[str] = set()
    for arc_entry in story_rules.get("arcs") or []:
        aid = (arc_entry.get("id") or "").strip()
        if not aid:
            errors.append("story_rules.json: arcs contains an entry with empty id.")
        elif aid in seen_arcs:
            errors.append(f"story_rules.json: duplicate arc id '{aid}'.")
        else:
            seen_arcs.add(aid)

    seen_recurring: set[str] = set()
    for rec in story_rules.get("recurringVisits") or []:
        rid = (rec.get("id") or "").strip()
        rctx = f"story_rules.json (recurringVisit '{rid or '<unnamed>'}')"
        if not rid:
            errors.append("story_rules.json: recurringVisits contains an entry with empty id.")
        elif rid in seen_recurring:
            errors.append(f"story_rules.json: duplicate recurringVisit id '{rid}'.")
        else:
            seen_recurring.add(rid)
        rcust = (rec.get("customerId") or "").strip()
        if rcust not in custs_by_id:
            errors.append(f"{rctx}: unknown customerId '{rcust}'.")
        if rec.get("requestItemId") and rec["requestItemId"] not in items_by_id:
            errors.append(f"{rctx}: unknown requestItemId '{rec['requestItemId']}'.")
        if rec.get("offerItemId") and rec["offerItemId"] not in items_by_id:
            errors.append(f"{rctx}: unknown offerItemId '{rec['offerItemId']}'.")
        rarc = rec.get("storyArcId")
        if rarc and known_arc_ids and rarc not in known_arc_ids:
            errors.append(f"{rctx}: unknown storyArcId '{rarc}'.")
        rec_lock = rec.get("lock")
        if rec.get("time") is not None:
            validate_time_trigger(
                rec.get("time"),
                rctx,
                total_days,
                known_event_ids,
                known_mail_ids,
                produced_flags,
                produced_unlocks,
                legacy_id_map,
                errors,
                effective_unlock_key=effective_unlock_key(rec_lock, rid),
                lock_already_checks_unlock=lock_needs_unlock(rec_lock),
            )
        if rec_lock is not None:
            validate_lock_references(
                rec_lock,
                rid,
                rctx,
                items_by_id,
                comms_by_id,
                known_event_ids,
                known_mail_ids,
                known_paper_topics,
                produced_flags,
                produced_unlocks,
                legacy_id_map,
                errors,
            )

    seen_directives: set[str] = set()
    for directive in story_rules.get("itemDirectives") or []:
        did_rule = (directive.get("id") or "").strip()
        dctx = f"story_rules.json (itemDirective '{did_rule or '<unnamed>'}')"
        if not did_rule:
            errors.append("story_rules.json: itemDirectives contains an entry with empty id.")
        elif did_rule in seen_directives:
            errors.append(f"story_rules.json: duplicate itemDirective id '{did_rule}'.")
        else:
            seen_directives.add(did_rule)
        ditem = (directive.get("itemId") or "").strip()
        if ditem not in items_by_id:
            errors.append(f"{dctx}: unknown itemId '{ditem}'.")
        boost_chance = float(directive.get("boostChance", 0.0))
        if boost_chance < 0.0 or boost_chance > 1.0:
            errors.append(f"{dctx}: invalid boostChance {boost_chance} (must be 0..1).")
        bmin = directive.get("boostMinDay")
        bmax = directive.get("boostMaxDay")
        if bmin is not None and bmax is not None and int(bmin) > int(bmax):
            errors.append(f"{dctx}: boostMinDay ({bmin}) > boostMaxDay ({bmax}).")
        for pday in directive.get("pityDays") or []:
            if int(pday) < 1 or int(pday) > total_days:
                errors.append(f"{dctx}: invalid pityDay {pday} (must be within 1..{total_days}).")
        darc = directive.get("storyArcId")
        if darc and known_arc_ids and darc not in known_arc_ids:
            errors.append(f"{dctx}: unknown storyArcId '{darc}'.")
        dir_lock = directive.get("lock")
        if directive.get("time") is not None:
            validate_time_trigger(
                directive.get("time"),
                dctx,
                total_days,
                known_event_ids,
                known_mail_ids,
                produced_flags,
                produced_unlocks,
                legacy_id_map,
                errors,
                effective_unlock_key=effective_unlock_key(dir_lock, did_rule),
                lock_already_checks_unlock=lock_needs_unlock(dir_lock),
            )
        if dir_lock is not None:
            validate_lock_references(
                dir_lock,
                did_rule,
                dctx,
                items_by_id,
                comms_by_id,
                known_event_ids,
                known_mail_ids,
                known_paper_topics,
                produced_flags,
                produced_unlocks,
                legacy_id_map,
                errors,
            )

    for pidx, pm in enumerate(story_rules.get("perspectiveMilestones") or [], start=1):
        pctx = f"story_rules.json (perspectiveMilestone #{pidx})"
        if int(pm.get("targetPerspective", 0)) < 0:
            errors.append(f"{pctx}: negative targetPerspective {pm.get('targetPerspective')}.")
        if pm.get("lock") is not None:
            validate_lock_references(
                pm.get("lock"),
                None,
                pctx,
                items_by_id,
                comms_by_id,
                known_event_ids,
                known_mail_ids,
                known_paper_topics,
                produced_flags,
                produced_unlocks,
                legacy_id_map,
                errors,
            )

    bankruptcy = endings.get("bankruptcy") or {}
    if endings and (not (bankruptcy.get("title") or "").strip() or not (bankruptcy.get("leadParagraph") or "").strip()):
        errors.append("endings.json: bankruptcy is missing title or leadParagraph.")
    good_ending = endings.get("goodEnding") or {}
    if endings and (not (good_ending.get("title") or "").strip() or not (good_ending.get("leadParagraph") or "").strip()):
        errors.append("endings.json: goodEnding is missing title or leadParagraph.")
    for ep in good_ending.get("epilogues") or []:
        epid = ep.get("id", "<unnamed>")
        epctx = f"endings.json (epilogue '{epid}')"
        if ep.get("conditionFlag"):
            validate_flag_produced(str(ep["conditionFlag"]), epctx, produced_flags, errors)
        if ep.get("lock") is not None:
            validate_lock_references(
                ep.get("lock"),
                None,
                epctx,
                items_by_id,
                comms_by_id,
                known_event_ids,
                known_mail_ids,
                known_paper_topics,
                produced_flags,
                produced_unlocks,
                legacy_id_map,
                errors,
            )
        for bidx, branch in enumerate(ep.get("branches") or [], start=1):
            bctx = f"{epctx} branch #{bidx}"
            if not (branch.get("text") or "").strip():
                errors.append(f"{bctx}: branch text is empty.")
            if branch.get("conditionFlag"):
                validate_flag_produced(str(branch["conditionFlag"]), bctx, produced_flags, errors)
            if branch.get("lock") is not None:
                validate_lock_references(
                    branch.get("lock"),
                    None,
                    bctx,
                    items_by_id,
                    comms_by_id,
                    known_event_ids,
                    known_mail_ids,
                    known_paper_topics,
                    produced_flags,
                    produced_unlocks,
                    legacy_id_map,
                    errors,
                )

    md_files = sorted(md_dir.glob("*.md")) if md_dir.exists() else []
    parsed_md_entries: list[tuple[Path, dict[str, Any]]] = []
    md_overlay_graphs = dict(json_graphs)
    for mf in md_files:
        try:
            md_graph = parse_markdown(mf.read_text(encoding="utf-8"), source=str(mf), fallback_id=mf.stem)
            parsed_md_entries.append((mf, md_graph))
            md_overlay_graphs[md_graph["id"]] = md_graph
        except ValueError as exc:
            errors.append(str(exc))

    md_produced_flags = collect_produced_flags(
        md_overlay_graphs, commissions, mails_by_id, schedule, narrative_texts, story_rules
    )
    md_produced_unlocks = collect_produced_unlocks(
        md_overlay_graphs, commissions, mails_by_id, schedule, legacy_id_map
    )

    # Authored expression packs must resolve the exact pose, even if the runtime
    # could otherwise fall back to a default image and mask a typo.
    characters_dir = REPO_ROOT / "assets" / "sprites" / "characters"
    for gid, graph in md_overlay_graphs.items():
        for nid, node in graph["nodes"].items():
            key = node.get("portraitKey") or ""
            if key not in portrait_keys:
                continue
            has_pack = (characters_dir / key).is_dir() or any(
                (characters_dir / f"{key}_{expr_name}.png").is_file()
                for expr_name in VALID_EXPRESSIONS
            )
            if not has_pack:
                continue
            expr = node.get("expression") or "neutral"
            if expr == "neutral":
                neutral_candidates = (
                    characters_dir / f"{key}.png",
                    characters_dir / f"{key}_neutral.png",
                    characters_dir / key / f"{key}_neutral.png",
                )
                if not any(path.is_file() for path in neutral_candidates):
                    errors.append(f"{gid}::{nid}: missing portrait expression {key}_neutral.png.")
                continue
            filename = f"{key}_{expr}.png"
            if not any(path.is_file() for path in (characters_dir / filename, characters_dir / key / filename)):
                errors.append(f"{gid}::{nid}: missing portrait expression {filename}.")

    for mf, md_graph in parsed_md_entries:
        errors.extend(
            validate_dialogue_graph(
                md_graph,
                items_by_id,
                comms_by_id,
                str(mf),
                portrait_keys,
                known_event_ids,
                extra_entries_by_dialogue.get(md_graph["id"]),
                known_mail_ids,
                known_paper_topics,
                md_produced_flags,
                md_produced_unlocks,
                legacy_id_map,
            )
        )
        gid = md_graph["id"]
        if gid not in json_graphs:
            errors.append(
                f"{mf}: Markdown dialogue '{gid}' has not been imported into {json_dir}/{gid}.json."
            )
        elif normalize_graph_for_compare(md_graph) != normalize_graph_for_compare(json_graphs[gid]):
            errors.append(
                f"{mf}: Out of sync with {json_dir}/{gid}.json (run 'python3 tools/dialogue_md.py import')."
            )

    if errors:
        for err in errors:
            print(f"[ERROR] {err}", file=sys.stderr)
        return 1

    print(
        f"OK: {len(json_graphs)} JSON dialogue(s), {len(md_files)} Markdown script(s), "
        f"{len(schedule)} scheduled event(s), and {len(mails_by_id)} mail(s) verified."
    )
    return 0


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description="Convert and validate Shopkeeper Markdown/JSON dialogues.")
    sub = parser.add_subparsers(dest="command", required=True)

    p_exp = sub.add_parser("export", help="Export data/dialogues/*.json -> data/dialogues_md/*.md")
    p_exp.add_argument("--json-dir", default=str(REPO_ROOT / "data" / "dialogues"))
    p_exp.add_argument("--md-dir", default=str(REPO_ROOT / "data" / "dialogues_md"))
    p_exp.set_defaults(func=cmd_export)

    p_imp = sub.add_parser("import", help="Import Markdown dialogue(s) -> data/dialogues/*.json")
    p_imp.add_argument("paths", nargs="*", help="Optional .md files or directories (defaults to --md-dir)")
    p_imp.add_argument("--md-dir", default=str(REPO_ROOT / "data" / "dialogues_md"))
    p_imp.add_argument("--json-dir", default=str(REPO_ROOT / "data" / "dialogues"))
    p_imp.add_argument("--data-dir", default=str(REPO_ROOT / "data"))
    p_imp.set_defaults(func=cmd_import)

    p_chk = sub.add_parser("check", help="Validate dialogue syntax, IDs, and Markdown/JSON sync")
    p_chk.add_argument("--data-dir", default=str(REPO_ROOT / "data"))
    p_chk.add_argument("--json-dir", default=str(REPO_ROOT / "data" / "dialogues"))
    p_chk.add_argument("--md-dir", default=str(REPO_ROOT / "data" / "dialogues_md"))
    p_chk.set_defaults(func=cmd_check)

    return parser


def main() -> int:
    parser = build_parser()
    args = parser.parse_args()
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main())
