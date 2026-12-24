"""Makes the pictures of the monsters and the Hobgoblin: python3 make.py [name...]   Needs numpy, scipy, scikit-image, pillow and opencv."""
import importlib, sys, time
from multiprocessing import Pool
from kit import *

# The files that each make one or more characters.
WHO = ['barnaby', 'hobgoblin', 'orc', 'skeleton', 'trapsmith', 'ooze', 'weaver', 'vespera', 'custodian', 'rooks', 'murk']
OUT = REPO / 'game/assets/runtime/monsters-01/char'


def one(job):
    name, key = job
    done = importlib.import_module(name).MAKES[key]()
    folder, who = key.split('/')
    d = OUT / folder
    d.mkdir(parents=True, exist_ok=True)
    for old in d.glob(f'{who}.*.png'):
        old.unlink()
    cut = []
    for key, a in done.items():
        Image.fromarray(a).save(d / f'{who}.{key}@1x.png')
        if a[0, :, 3].any() or a[-1, :, 3].any() or a[:, 0, 3].any() or a[:, -1, 3].any():
            cut.append(key)
    return who, done, cut


if __name__ == '__main__':
    t = time.time()
    jobs = [(name, key) for name in sys.argv[1:] or WHO for key in importlib.import_module(name).MAKES]
    with Pool(4) as pool:
        for name, done, cut in pool.imap_unordered(one, jobs):
            rows = {}
            for key, a in done.items():
                rows.setdefault(key.rsplit('.', 1)[0], []).append(a)
            wide = max(map(len, rows.values()))
            empty = np.zeros_like(next(iter(done.values())))
            (HERE / 'out').mkdir(exist_ok=True)
            sheet([a for r in rows.values() for a in r + [empty] * (wide - len(r))], wide, 2, HERE / f'out/{name}.png')
            print(f'{name}: {len(done)} pictures', f'TOUCHING THE EDGE: {cut}' if cut else '', f'{time.time() - t:.0f} s')
