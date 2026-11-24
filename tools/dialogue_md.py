#!/usr/bin/env python3
"""Markdown <-> JSON converter and static validator for Shopkeeper dialogues.

Usage:
  # Export existing JSON dialogues to editable Markdown scripts
  python3 tools/dialogue_md.py export

  # Import Markdown scripts (all in data/dialogues_md/ or specific .md files) into data/dialogues/*.json
  python3 tools/dialogue_md.py import
  python3 tools/dialogue_md.py import data/dialogues_md/sq3_zhou_steal.md

  # Validate Markdown syntax, JSON sync, and cross-table IDs (items/commissions/schedule)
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
    "advancequest": "AdvanceQuest",
    "setsonperspective": "SetSonPerspective",
    "recordneighborhelp": "RecordNeighborHelp",
}

TARGETLESS_ACTIONS = {"AdjustCash", "SetSonPerspective", "RecordNeighborHelp"}
UNIT_DEFAULT_ACTIONS = {"ClearFlag", "GiveMemorial", "UnlockCommission"}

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
)
VALID_EXPRESSION_SET = set(VALID_EXPRESSIONS)

KEY_FORMAT_RE = re.compile(r"^[a-z][a-z0-9_]*$")
NODE_META_RE = re.compile(r"^-\s*([a-zA-Z_]+)\s*:(.*)$")
CHOICE_HEADER_RE = re.compile(r"^-\s*\[(.*)\](?:\s*->\s*(\S+))?\s*$")
CHOICE_META_RE = re.compile(r"^\s+-\s*([a-zA-Z_]+)\s*:(.*)$")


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
                if nkey in ("next", "nextnodeid"):
                    current_node["nextNodeId"] = nval or None
                    seen_node_meta = True
                    continue
                raise ValueError(
                    f"{source}:{line_no}: Unknown node metadata key '{nm.group(1)}'. "
                    "Expected one of: speaker, portrait, expression, enter, next."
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
                    "requireItemId",
                    "requireItemCategory",
                    "requireMinCash",
                    "nextNodeId",
                    "actions",
                ):
                    if opt_key in ch and ch[opt_key] not in (None, [], ""):
                        oc[opt_key] = ch[opt_key]
                ordered_choices.append(oc)
            node["choices"] = ordered_choices

    return {
        "id": graph_id,
        "entryNodeId": entry_node_id,
        "nodes": nodes,
    }


def format_markdown(graph: dict[str, Any]) -> str:
    lines: list[str] = [
        "---",
        f"id: {graph['id']}",
        f"entry: {graph.get('entryNodeId', 'start')}",
        "---",
    ]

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
                    "requireItemId": c.get("requireItemId") or None,
                    "requireItemCategory": c.get("requireItemCategory") or None,
                    "requireMinCash": c.get("requireMinCash"),
                    "actions": [
                        {
                            "type": a["type"],
                            "target": a.get("target", ""),
                            "amount": a.get("amount", 1),
                        }
                        for a in (c.get("actions") or [])
                    ],
                }
            )
        norm_nodes[nid] = {
            "id": n.get("id", nid),
            "speaker": n.get("speaker", ""),
            "portraitKey": n.get("portraitKey", ""),
            "expression": n.get("expression", "neutral"),
            "text": n.get("text", ""),
            "onEnterActions": [
                {
                    "type": a["type"],
                    "target": a.get("target", ""),
                    "amount": a.get("amount", 1),
                }
                for a in (n.get("onEnterActions") or [])
            ],
            "choices": norm_choices,
            "nextNodeId": n.get("nextNodeId") or None,
        }
    return {
        "id": graph["id"],
        "entryNodeId": graph.get("entryNodeId", "start"),
        "nodes": norm_nodes,
    }


def validate_dialogue_graph(
    graph: dict[str, Any],
    items_by_id: dict[str, dict[str, Any]],
    commissions_by_id: set[str],
    source: str,
    known_portrait_keys: set[str] | None = None,
) -> list[str]:
    errors: list[str] = []
    gid = graph.get("id", "")
    nodes = graph.get("nodes", {})
    entry = graph.get("entryNodeId", "start")
    if entry not in nodes:
        errors.append(f"{source} ({gid}): entryNodeId '{entry}' not found in nodes.")

    def check_actions(acts: list[dict[str, Any]], ctx: str) -> None:
        for act in acts:
            atype = act["type"]
            target = act.get("target", "")
            if atype in ("GivePlayerItem", "TakePlayerItem"):
                if target not in items_by_id:
                    errors.append(f"{ctx}: {atype} references unknown item '{target}'.")
            elif atype == "GiveMemorial":
                if target not in items_by_id:
                    errors.append(f"{ctx}: GiveMemorial references unknown item '{target}'.")
                elif not items_by_id[target].get("isMemorial", False):
                    errors.append(f"{ctx}: GiveMemorial item '{target}' is not marked isMemorial.")
            elif atype == "UnlockCommission":
                if target not in commissions_by_id:
                    errors.append(f"{ctx}: UnlockCommission references unknown commission '{target}'.")
            elif atype in ("SetFlag", "ClearFlag", "AddFlagCounter", "AdvanceQuest") and not target:
                errors.append(f"{ctx}: {atype} requires a non-empty target.")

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
        check_actions(node.get("onEnterActions") or [], ctx)
        for idx, ch in enumerate(node.get("choices") or [], start=1):
            cctx = f"{ctx} choice #{idx}"
            if not ch.get("text", "").strip():
                errors.append(f"{cctx}: choice text is empty.")
            cnext = ch.get("nextNodeId")
            if cnext and cnext not in nodes:
                errors.append(f"{cctx}: nextNodeId '{cnext}' does not exist.")
            req_item = ch.get("requireItemId")
            if req_item and req_item not in items_by_id:
                errors.append(f"{cctx}: requireItemId '{req_item}' does not exist in items.json.")
            check_actions(ch.get("actions") or [], cctx)

    return errors


def load_reference_tables(
    data_dir: Path,
) -> tuple[dict[str, dict[str, Any]], set[str], set[str], set[str], list[dict[str, Any]]]:
    items_path = data_dir / "items.json"
    comm_path = data_dir / "commissions.json"
    cust_path = data_dir / "customers.json"
    sched_path = data_dir / "schedule.json"

    items = {i["id"]: i for i in json.loads(items_path.read_text(encoding="utf-8"))} if items_path.exists() else {}
    comms = {c["id"] for c in json.loads(comm_path.read_text(encoding="utf-8"))} if comm_path.exists() else set()
    cust_list = json.loads(cust_path.read_text(encoding="utf-8")) if cust_path.exists() else []
    custs = {c["id"] for c in cust_list}
    portrait_keys = {c["portraitKey"].strip() for c in cust_list if c.get("portraitKey", "").strip()}
    sched = json.loads(sched_path.read_text(encoding="utf-8")) if sched_path.exists() else []
    return items, comms, custs, portrait_keys, sched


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
        out_path.write_text(md_text, encoding="utf-8")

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

    items_by_id, comms_by_id, _, portrait_keys, _ = load_reference_tables(data_dir)
    parsed_graphs: list[tuple[Path, dict[str, Any]]] = []
    errors: list[str] = []

    for mf in md_files:
        try:
            graph = parse_markdown(mf.read_text(encoding="utf-8"), source=str(mf), fallback_id=mf.stem)
            if items_by_id:
                errors.extend(validate_dialogue_graph(graph, items_by_id, comms_by_id, str(mf), portrait_keys))
            parsed_graphs.append((mf, graph))
        except ValueError as exc:
            errors.append(str(exc))

    if errors:
        for err in errors:
            print(f"[ERROR] {err}", file=sys.stderr)
        return 1

    for _, graph in parsed_graphs:
        out_path = json_dir / f"{graph['id']}.json"
        out_path.write_text(dumps_dialogue_json(graph), encoding="utf-8")

    print(f"Imported {len(parsed_graphs)} Markdown dialogue(s) -> {json_dir}")
    return 0


def cmd_check(args: argparse.Namespace) -> int:
    data_dir = Path(args.data_dir)
    json_dir = Path(args.json_dir)
    md_dir = Path(args.md_dir)

    items_by_id, comms_by_id, custs_by_id, portrait_keys, schedule = load_reference_tables(data_dir)
    errors: list[str] = []

    json_graphs: dict[str, dict[str, Any]] = {}
    for jf in sorted(json_dir.glob("*.json")):
        graph = json.loads(jf.read_text(encoding="utf-8"))
        json_graphs[graph["id"]] = graph
        errors.extend(validate_dialogue_graph(graph, items_by_id, comms_by_id, str(jf), portrait_keys))

    for evt in schedule:
        eid = evt.get("id", "<unnamed>")
        cid = evt.get("customerId", "")
        did = evt.get("dialogueId", "")
        req_item = evt.get("requireInventoryItemId")
        if cid not in custs_by_id:
            errors.append(f"schedule.json ({eid}): unknown customerId '{cid}'.")
        if did not in json_graphs:
            errors.append(f"schedule.json ({eid}): unknown dialogueId '{did}'.")
        if req_item and req_item not in items_by_id:
            errors.append(f"schedule.json ({eid}): unknown requireInventoryItemId '{req_item}'.")

    md_files = sorted(md_dir.glob("*.md")) if md_dir.exists() else []
    for mf in md_files:
        try:
            md_graph = parse_markdown(mf.read_text(encoding="utf-8"), source=str(mf), fallback_id=mf.stem)
            errors.extend(validate_dialogue_graph(md_graph, items_by_id, comms_by_id, str(mf), portrait_keys))
            gid = md_graph["id"]
            if gid not in json_graphs:
                errors.append(
                    f"{mf}: Markdown dialogue '{gid}' has not been imported into {json_dir}/{gid}.json."
                )
            elif normalize_graph_for_compare(md_graph) != normalize_graph_for_compare(json_graphs[gid]):
                errors.append(
                    f"{mf}: Out of sync with {json_dir}/{gid}.json (run 'python3 tools/dialogue_md.py import')."
                )
        except ValueError as exc:
            errors.append(str(exc))

    if errors:
        for err in errors:
            print(f"[ERROR] {err}", file=sys.stderr)
        return 1

    print(
        f"OK: {len(json_graphs)} JSON dialogue(s), {len(md_files)} Markdown script(s), "
        f"and {len(schedule)} scheduled event(s) verified."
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
