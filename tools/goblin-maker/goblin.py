"""Makes every picture of the goblin.

python tools/goblin-maker/goblin.py                all 197 pictures
python tools/goblin-maker/goblin.py walk dead      only these moves
"""
import argparse
import os
import tempfile
from multiprocessing import get_context
from pathlib import Path

from PIL import Image

import brushwork
import puppet
from colours import ROOT
from moves import BREATH, MOVING, ROUND, STILL

OUT = ROOT / "game" / "assets" / "runtime" / "goblin-01" / "char" / "goblin"
FRONT = {"moving": ("sw", "w", "s"), "still": ("sw",)}
BACK = ("nw", "n")


def wanted(moves):
    for name in moves:
        if name == "dead":
            yield name, "sw", 0
            continue
        kind, count = ("moving", ROUND) if name in MOVING else ("still", BREATH)
        for view in (*FRONT[kind], *BACK):
            for number in range(count):
                yield name, view, number


def make(job):
    brushes, name, view, number = job
    if view in BACK:
        import render  # only here, because it starts Blender
        picture = render.picture(brushes, name, view, number)
    else:
        picture = puppet.picture(name, view, number)
    Image.fromarray(picture).save(OUT / f"sneak.{name}.{view}.{number}@1x.png")


def main():
    every = [*MOVING, *STILL, "dead"]
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("moves", nargs="*", metavar="move", help=", ".join(every))
    moves = parser.parse_args().moves or every
    if unknown := set(moves) - set(every):
        parser.error(f"no such move: {', '.join(sorted(unknown))}. There are {', '.join(every)}")

    OUT.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as folder:
        brushwork.write(Path(folder))
        jobs = [(Path(folder), *job) for job in wanted(moves)]
        with get_context("spawn").Pool(os.cpu_count()) as pool:
            pool.map(make, jobs, chunksize=1)
    print(f"{len(jobs)} pictures in {OUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
