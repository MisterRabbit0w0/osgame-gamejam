# OSGame-Gamejam

## Name

name isn't determined yet, use ShopKeeper temporarily.

## Compile and Run

Place [Godot Engine - .NET v4.7.2](https://godotengine.org/download/) in `./runtime/` (or set `GODOT_BIN`), then use the cross-platform launcher in the root directory (converts Markdown dialogues, builds C#, and launches the game):

```bash
# macOS / Linux
./run.sh

# Windows (PowerShell / CMD)
.\run.bat
```

Other subcommands (`test`, `smoke`, `build`, `md`, `export-md`, `check`, `editor`): see [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and [docs/DIALOGUE_GUIDE.md](docs/DIALOGUE_GUIDE.md).

## Develop

use Godot v4.7.2 + C#

You can add `GEMINI_API_KEY` in `.env` file to call gemini models to generate image and music.
