#!/usr/bin/env python3
"""Cross-platform build, dialogue Markdown conversion, test, and launch script for Shopkeeper.

Examples:
  ./run.sh                 # Convert Markdown -> Build C# -> Launch game (macOS / Linux)
  .\\run.bat                # Convert Markdown -> Build C# -> Launch game (Windows)
  ./run.sh md              # Only convert data/dialogues_md/*.md -> data/dialogues/*.json & validate
  ./run.sh export-md       # Export data/dialogues/*.json -> data/dialogues_md/*.md
  ./run.sh check           # Validate dialogue syntax, sync, and cross-table references
  ./run.sh build           # Convert Markdown + build Shopkeeper.csproj
  ./run.sh test            # Convert Markdown + run xUnit unit & 15-day simulation tests
  ./run.sh smoke           # Convert Markdown + build C# + run headless Godot smoke test
  ./run.sh editor          # Convert Markdown + build C# + open Godot Editor
"""

from __future__ import annotations

import argparse
import os
import shutil
import subprocess
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
RUNTIME_DIR = REPO_ROOT / "runtime"
CLI_PROJECT = REPO_ROOT / "tools" / "Shopkeeper.Cli" / "Shopkeeper.Cli.csproj"


def log_step(msg: str) -> None:
    print(f"==> {msg}", flush=True)


def find_dotnet() -> Path | None:
    env_bin = os.environ.get("DOTNET_BIN")
    if env_bin:
        p = Path(env_bin).expanduser()
        if p.is_file():
            return p

    which_bin = shutil.which("dotnet")
    if which_bin:
        return Path(which_bin)

    exe_name = "dotnet.exe" if sys.platform == "win32" else "dotnet"
    home = Path.home()
    candidates = [
        home / ".dotnet" / exe_name,
        Path("/usr/local/share/dotnet") / exe_name,
        Path("/opt/homebrew/bin") / exe_name,
        Path("C:/Program Files/dotnet/dotnet.exe"),
        Path("C:/Program Files (x86)/dotnet/dotnet.exe"),
    ]
    for cand in candidates:
        if cand.is_file():
            return cand
    return None


def ensure_godotsharp_link() -> None:
    """Ensures runtime/GodotSharp points to bundled GodotSharp nupkgs when unpacked in runtime/."""
    target_link = RUNTIME_DIR / "GodotSharp"
    if target_link.exists() or not RUNTIME_DIR.exists():
        return

    # macOS .app bundle: runtime/Godot_mono.app/Contents/Resources/GodotSharp
    for app_dir in sorted(RUNTIME_DIR.glob("*.app")):
        bundled = app_dir / "Contents" / "Resources" / "GodotSharp"
        if bundled.is_dir():
            try:
                target_link.symlink_to(bundled.relative_to(RUNTIME_DIR), target_is_directory=True)
                log_step(f"Linked runtime/GodotSharp -> {bundled.relative_to(RUNTIME_DIR)}")
            except OSError:
                pass
            return

    # Nested extracted archive folder: runtime/Godot_v4.7.2.../GodotSharp
    for sub in sorted(RUNTIME_DIR.iterdir()):
        if sub.is_dir():
            nested = sub / "GodotSharp"
            if nested.is_dir():
                try:
                    target_link.symlink_to(nested.relative_to(RUNTIME_DIR), target_is_directory=True)
                    log_step(f"Linked runtime/GodotSharp -> {nested.relative_to(RUNTIME_DIR)}")
                except OSError:
                    pass
                return


def resolve_app_bundle_binary(path: Path) -> Path:
    if path.is_dir() and path.suffix.lower() == ".app":
        macos_dir = path / "Contents" / "MacOS"
        if (macos_dir / "Godot").is_file():
            return macos_dir / "Godot"
        if macos_dir.is_dir():
            for child in sorted(macos_dir.iterdir()):
                if child.is_file() and os.access(child, os.X_OK):
                    return child
    return path


def find_godot(prefer_console: bool = False) -> Path | None:
    env_bin = os.environ.get("GODOT_BIN")
    if env_bin:
        resolved = resolve_app_bundle_binary(Path(env_bin).expanduser())
        if resolved.is_file():
            return resolved

    search_roots = []
    if RUNTIME_DIR.is_dir():
        search_roots.append(RUNTIME_DIR)
        search_roots.extend(sorted(d for d in RUNTIME_DIR.iterdir() if d.is_dir() and d.suffix.lower() != ".app"))

    if sys.platform == "win32":
        exes: list[Path] = []
        for root in search_roots:
            exes.extend(sorted(root.glob("*[Gg]odot*.exe")))
        if exes:
            def win_score(p: Path) -> tuple[int, int, str]:
                name = p.name.lower()
                is_console = "console" in name
                console_match = 0 if (is_console == prefer_console) else 1
                mono_match = 0 if "mono" in name else 1
                return (console_match, mono_match, name)

            exes.sort(key=win_score)
            return exes[0]

    elif sys.platform == "darwin":
        if RUNTIME_DIR.is_dir():
            apps = sorted(
                RUNTIME_DIR.glob("*.app"),
                key=lambda p: (0 if "mono" in p.name.lower() else 1, p.name.lower()),
            )
            for app in apps:
                bin_path = resolve_app_bundle_binary(app)
                if bin_path.is_file():
                    return bin_path

        for root in search_roots:
            for cand in sorted(root.glob("*[Gg]odot*")):
                if cand.is_file() and os.access(cand, os.X_OK):
                    return cand

    else:
        # Linux / BSD
        ignored_suffixes = {".pck", ".dll", ".so", ".json", ".import", ".uid", ".txt", ".md"}
        linux_bins: list[Path] = []
        for root in search_roots:
            for cand in sorted(root.glob("*[Gg]odot*")):
                if cand.is_file() and cand.suffix.lower() not in ignored_suffixes and os.access(cand, os.X_OK):
                    linux_bins.append(cand)
        if linux_bins:
            linux_bins.sort(key=lambda p: (0 if "mono" in p.name.lower() else 1, p.name.lower()))
            return linux_bins[0]

    for cmd_name in ("godot-mono", "godot4-mono", "godot4", "godot"):
        which_godot = shutil.which(cmd_name)
        if which_godot:
            return Path(which_godot)

    if sys.platform == "darwin":
        for app_path in (
            Path("/Applications/Godot_mono.app"),
            Path("/Applications/Godot.app"),
            Path.home() / "Applications" / "Godot_mono.app",
        ):
            bin_path = resolve_app_bundle_binary(app_path)
            if bin_path.is_file():
                return bin_path

    return None


def build_env(dotnet_bin: Path | None) -> dict[str, str]:
    env = os.environ.copy()
    if dotnet_bin is not None:
        dotnet_dir = str(dotnet_bin.parent)
        path_parts = env.get("PATH", "").split(os.pathsep)
        if dotnet_dir not in path_parts:
            env["PATH"] = dotnet_dir + os.pathsep + env.get("PATH", "")
        env.setdefault("DOTNET_ROOT", dotnet_dir)
    return env


def run_cmd(cmd: list[str], env: dict[str, str]) -> int:
    completed = subprocess.run(cmd, cwd=str(REPO_ROOT), env=env)
    return completed.returncode


def step_dialogue_tool(
    subcmd: str,
    dotnet_bin: Path | None,
    extra: list[str] | None = None,
    env: dict[str, str] | None = None,
) -> int:
    if dotnet_bin is None:
        print(
            "[ERROR] 'dotnet' SDK (.NET 8) was not found. Install .NET 8 SDK or set DOTNET_BIN.",
            file=sys.stderr,
        )
        return 1
    cmd = [
        str(dotnet_bin),
        "run",
        "--project",
        str(CLI_PROJECT),
        "-v",
        "quiet",
        "--",
        subcmd,
    ]
    if extra:
        cmd.extend(extra)
    return run_cmd(cmd, env or os.environ.copy())


def step_dotnet_build(env: dict[str, str], dotnet_bin: Path | None) -> int:
    if dotnet_bin is None:
        print(
            "[ERROR] 'dotnet' SDK (.NET 8) was not found. Install .NET 8 SDK or set DOTNET_BIN.",
            file=sys.stderr,
        )
        return 1
    ensure_godotsharp_link()
    log_step("Building C# project (Shopkeeper.csproj)...")
    return run_cmd([str(dotnet_bin), "build", "Shopkeeper.csproj", "--nologo", "-v", "minimal"], env)


def normalize_godot_run_args(raw_godot_args: list[str]) -> tuple[list[str], list[str], bool]:
    """Normalize `dev.py run` args into (engine_args, user_args, no_build)."""
    cleaned: list[str] = []
    no_build = False
    seen_sep = False
    for tok in raw_godot_args:
        if tok == "--":
            seen_sep = True
            cleaned.append(tok)
        elif not seen_sep and tok == "--no-build":
            no_build = True
        else:
            cleaned.append(tok)

    if cleaned and cleaned[0] == "--":
        cleaned = cleaned[1:]

    if "--" in cleaned:
        sep_idx = cleaned.index("--")
        engine_args = list(cleaned[:sep_idx])
        raw_user_args = list(cleaned[sep_idx + 1 :])
        user_args = []
        i = 0
        while i < len(raw_user_args):
            tok = raw_user_args[i]
            if tok == "--audio-driver":
                has_engine_audio = any(a == "--audio-driver" or a.startswith("--audio-driver=") for a in engine_args)
                if not has_engine_audio:
                    engine_args.append(tok)
                if i + 1 < len(raw_user_args) and not raw_user_args[i + 1].startswith("-"):
                    i += 1
                    if not has_engine_audio:
                        engine_args.append(raw_user_args[i])
            elif tok.startswith("--audio-driver="):
                if not any(a == "--audio-driver" or a.startswith("--audio-driver=") for a in engine_args):
                    engine_args.append(tok)
            else:
                user_args.append(tok)
            i += 1
    else:
        engine_args = []
        user_args = []
        i = 0
        while i < len(cleaned):
            tok = cleaned[i]
            if tok == "--smoke-test" or tok.startswith("--capture-screenshots="):
                user_args.append(tok)
            elif tok == "--capture-screenshots":
                user_args.append(tok)
                if i + 1 < len(cleaned) and not cleaned[i + 1].startswith("-"):
                    i += 1
                    user_args.append(cleaned[i])
            else:
                engine_args.append(tok)
            i += 1

    is_automated = (
        any(a == "--headless" for a in engine_args)
        or any(
            a in ("--smoke-test", "--capture-screenshots")
            or a.startswith("--capture-screenshots=")
            for a in user_args
        )
    )
    has_audio_driver = any(
        a == "--audio-driver" or a.startswith("--audio-driver=")
        for a in engine_args
    )
    if is_automated and not has_audio_driver:
        engine_args = [*engine_args, "--audio-driver", "Dummy"]

    return engine_args, user_args, no_build


def main(argv: list[str] | None = None) -> int:
    raw_args = list(sys.argv[1:] if argv is None else argv)

    # Default subcommand to 'run' when invoked with no positional subcommand (e.g., `./run.sh` or `./run.sh --no-build`)
    known_commands = {"run", "build", "test", "smoke", "md", "import", "export-md", "export", "check", "editor"}
    if not raw_args or (raw_args[0].startswith("-") and raw_args[0] not in ("-h", "--help")):
        raw_args = ["run", *raw_args]

    if raw_args[0] == "run" and not any(a in ("-h", "--help") for a in raw_args[1:]):
        cmd_name = "run"
        run_engine_args, run_user_args, run_no_build = normalize_godot_run_args(raw_args[1:])
        args = argparse.Namespace(command="run", no_build=run_no_build, godot_args=[])
    else:
        run_engine_args = []
        run_user_args = []
        parser = argparse.ArgumentParser(
            prog="run.sh / run.bat",
            description="Cross-platform Markdown dialogue converter, C# builder, test runner, and Godot launcher.",
        )
        sub = parser.add_subparsers(dest="command", required=True)

        p_run = sub.add_parser("run", help="Convert Markdown -> Build C# -> Launch game (default)")
        p_run.add_argument("--no-build", action="store_true", help="Skip dotnet build step")
        p_run.add_argument("godot_args", nargs=argparse.REMAINDER, help="Extra arguments forwarded to Godot")

        sub.add_parser("build", help="Convert Markdown dialogues + build Shopkeeper.csproj")
        sub.add_parser("test", help="Convert & check dialogues + run xUnit unit/simulation tests")

        p_smoke = sub.add_parser("smoke", help="Convert Markdown + build C# + run Godot headless smoke test")
        p_smoke.add_argument("--no-build", action="store_true", help="Skip dotnet build step")

        p_md = sub.add_parser("md", aliases=["import"], help="Import data/dialogues_md/*.md -> data/dialogues/*.json")
        p_md.add_argument("paths", nargs="*", help="Optional specific .md files or directories")

        sub.add_parser("export-md", aliases=["export"], help="Export data/dialogues/*.json -> data/dialogues_md/*.md")
        sub.add_parser("check", help="Validate Markdown/JSON sync and cross-table references")

        p_ed = sub.add_parser("editor", help="Convert Markdown + build C# + open Godot Editor")
        p_ed.add_argument("--no-build", action="store_true", help="Skip dotnet build step")

        args = parser.parse_args(raw_args)
        cmd_name = args.command

    dotnet_bin = find_dotnet()
    env = build_env(dotnet_bin)

    if cmd_name in ("md", "import"):
        log_step("Importing Markdown dialogues -> JSON...")
        return step_dialogue_tool("import", dotnet_bin, getattr(args, "paths", None), env)

    if cmd_name in ("export-md", "export"):
        log_step("Exporting JSON dialogues -> Markdown...")
        return step_dialogue_tool("export", dotnet_bin, env=env)

    if cmd_name == "check":
        log_step("Validating dialogue scripts & cross-table IDs...")
        return step_dialogue_tool("check", dotnet_bin, env=env)

    # All remaining commands start by syncing & validating Markdown dialogues -> JSON
    log_step("Syncing & validating Markdown dialogues (data/dialogues_md -> data/dialogues)...")
    rc = step_dialogue_tool("import", dotnet_bin, env=env)
    if rc != 0:
        return rc

    if cmd_name == "build":
        return step_dotnet_build(env, dotnet_bin)

    if cmd_name == "test":
        rc = step_dialogue_tool("check", dotnet_bin, env=env)
        if rc != 0:
            return rc
        if dotnet_bin is None:
            print("[ERROR] 'dotnet' SDK (.NET 8) not found. Install .NET 8 or set DOTNET_BIN.", file=sys.stderr)
            return 1
        ensure_godotsharp_link()
        log_step("Running C# unit & 15-day simulation tests (Shopkeeper.sln)...")
        return run_cmd([str(dotnet_bin), "test", "Shopkeeper.sln", "--nologo"], env)

    if not getattr(args, "no_build", False):
        rc = step_dotnet_build(env, dotnet_bin)
        if rc != 0:
            return rc

    prefer_console = cmd_name == "smoke"
    godot_bin = find_godot(prefer_console=prefer_console)
    if godot_bin is None:
        print(
            "[ERROR] Godot 4.7.2 .NET executable not found.\n"
            "Place Godot Mono inside ./runtime/ or set GODOT_BIN=/path/to/Godot.",
            file=sys.stderr,
        )
        return 1

    if cmd_name == "smoke":
        log_step(f"Running headless Godot smoke test ({godot_bin.name})...")
        return run_cmd([str(godot_bin), "--headless", "--audio-driver", "Dummy", "--path", ".", "--", "--smoke-test"], env)

    if cmd_name == "editor":
        log_step(f"Opening Godot Editor ({godot_bin.name})...")
        return run_cmd([str(godot_bin), "-e", "--path", "."], env)

    godot_cmd = [str(godot_bin), "--path", "."]
    if run_engine_args:
        godot_cmd.extend(run_engine_args)
    if run_user_args:
        godot_cmd.extend(["--", *run_user_args])

    log_step(f"Launching Shopkeeper ({godot_bin.name})...")
    return run_cmd(godot_cmd, env)


if __name__ == "__main__":
    raise SystemExit(main())
