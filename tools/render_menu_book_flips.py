"""Rebuild the menu flip sheets from the supplied main_menu_book source folder."""

import argparse
from pathlib import Path
import sys


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    args = parser.parse_args()
    sys.path.insert(0, str(args.source.resolve()))
    import book_flip_art as flip

    output = Path(__file__).resolve().parents[1] / "assets/sprites/main_menu_book"
    original_bookmark = flip.ba.draw_bookmark

    def lit_bookmark(index: int):
        bookmark = original_bookmark(index)
        light = 1.24 if index == selected else 0.85
        bookmark.px = [
            [tuple(min(255, round(channel * light)) for channel in pixel[:3]) + (pixel[3],)
             for pixel in row]
            for row in bookmark.px
        ]
        return bookmark

    flip.ba.draw_bookmark = lit_bookmark
    for selected in range(3):
        sheet = flip.render_sheet(selected + 1)
        path = output / f"book_flip_{selected + 1}.png"
        path.write_bytes(flip.ba.encode_png(sheet))
        print(path.name, sheet.w, sheet.h)


if __name__ == "__main__":
    main()
