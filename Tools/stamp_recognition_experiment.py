"""FB-24: synthetic offline template baseline. No dependencies, game or network calls.
Run python Tools/stamp_recognition_experiment.py; --examples prints held-out mistakes.
Labels describe drawing intent, not a property that can always be recovered from pixels.
"""
import argparse
from collections import Counter
import hashlib
import json
import math
from pathlib import Path
import random
import time

N = 32

def draw(kind, seed, style='solid'):
    rng = random.Random(seed)
    pixels = set()
    width = rng.choice((1, 2, 3))
    shift = rng.randint(-2, 2)
    def line(x0, y0, x1, y1):
        steps = max(abs(x1-x0), abs(y1-y0))*3+1
        for k in range(int(steps)+1):
            t = k/steps
            x, y = round(x0+(x1-x0)*t)+shift, round(y0+(y1-y0)*t)
            for dx in range(-width+1, width):
                for dy in range(-width+1, width):
                    if dx*dx+dy*dy <= (width-0.5)**2 and 0 <= x+dx < N and 0 <= y+dy < N:
                        pixels.add((x+dx, y+dy))
    def path(points):
        for a, b in zip(points, points[1:]):
            line(*a, *b)
    def circle(cx, cy, radius):
        points = [(cx+radius*math.cos(k*math.pi/24), cy+radius*math.sin(k*math.pi/24)) for k in range(49)]
        path(points)
    top = rng.randint(3, 7)
    if kind in ('positive', 'cactus_ambiguous'):
        # The ambiguous cactus intentionally has exactly the same silhouette for the same seed.
        bend = 4 if style == 'bent' else 0
        path([(12, 23), (12, top+3), (14+bend, top), (17+bend, top), (20, top+3), (20, 23)])
        circle(10, 24, 5)
        circle(22, 24, 5)
        if style == 'detail':
            line(16, top+1, 16, top+5)
        if style == 'broken':
            pixels = {p for p in pixels if rng.random() > 0.20}
    elif kind == 'cactus':
        path([(15, 28), (15, 5), (18, 5), (18, 28)])
        path([(15, 19), (6, 19), (6, 11)])
        path([(18, 15), (25, 15), (25, 7)])
    elif kind == 'mushroom':
        path([(5, 14), (10, top), (22, top), (27, 14), (5, 14)])
        path([(13, 14), (13, 27), (19, 27), (19, 14)])
    elif kind == 'rocket':
        path([(11, 25), (11, 10), (16, top), (21, 10), (21, 25), (11, 25)])
        path([(11, 17), (5, 28), (11, 25)])
        path([(21, 17), (27, 28), (21, 25)])
        circle(16, 13, 2)
    elif kind == 'key':
        circle(16, 9, 6)
        path([(16, 15), (16, 28), (23, 28), (23, 24)])
    elif kind == 'snowman':
        circle(16, 8, 4)
        circle(16, 17, 5)
        circle(16, 26, 5)
    elif kind == 'dumbbell':
        circle(7, 16, 5)
        circle(25, 16, 5)
        line(12, 16, 20, 16)
    elif kind == 'heart':
        path([(16, 27), (4, 13), (5, 7), (10, 5), (16, 10), (22, 5), (27, 7), (28, 13), (16, 27)])
    elif kind == 'letter_t':
        line(5, 6, 27, 6)
        line(16, 6, 16, 28)
    elif kind == 'flower':
        circle(16, 9, 5)
        line(16, 14, 16, 28)
        circle(10, 22, 4)
        circle(22, 22, 4)
    elif kind == 'blank':
        pass
    elif kind == 'noise':
        pixels = {(rng.randrange(N), rng.randrange(N)) for _ in range(120)}
    else:
        raise ValueError(kind)
    turns = rng.randrange(4)
    for _ in range(turns):
        pixels = {(N-1-y, x) for x, y in pixels}
    return pixels


def pack(pixels):
    raw = bytearray(128)
    for x, y in pixels:
        i = y*N+x
        raw[i >> 3] |= 1 << (i & 7)
    return bytes(raw)


def normalized(pixels):
    if not pixels:
        return 0
    left, bottom = min(x for x, y in pixels), min(y for x, y in pixels)
    width = max(x for x, y in pixels)-left+1
    height = max(y for x, y in pixels)-bottom+1
    scale = 15/max(width, height)
    result = 0
    for x, y in pixels:
        u = round((x-left)*scale + (15-(width-1)*scale)/2)
        v = round((y-bottom)*scale + (15-(height-1)*scale)/2)
        result |= 1 << (v*16+u)
    return result


def score(pixels, templates):
    value = normalized(pixels)
    if not value:
        return 0.0
    return max(2*(value & t).bit_count()/(value.bit_count()+t.bit_count()) for t in templates)


def samples(start, styles, count):
    kinds = ('positive', 'cactus', 'mushroom', 'rocket', 'key', 'snowman', 'dumbbell', 'heart',
             'letter_t', 'flower', 'blank', 'noise', 'cactus_ambiguous')
    return [(kind, style, start+i, draw(kind, start+i, style))
            for kind in kinds for style in (styles if kind in ('positive', 'cactus_ambiguous') else styles[:1])
            for i in range(count)]


def metrics(rows, threshold):
    counts = Counter()
    for kind, style, seed, pixels, value in rows:
        positive = kind == 'positive'
        predicted = value >= threshold
        counts[('TP' if predicted else 'FN') if positive else ('FP' if predicted else 'TN')] += 1
    tp, fn, fp, tn = (counts[k] for k in ('TP', 'FN', 'FP', 'TN'))
    return dict(counts), (tp/(tp+fn) + tn/(tn+fp))/2


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--examples', action='store_true')
    args = parser.parse_args()
    source = (Path(__file__).resolve().parents[1]/'Assets/BoxCo/Scripts/Visual/StampSlots.cs').read_text(encoding='utf-8-sig')
    assert 'Resolution = 32;' in source and 'mask[i >> 3] |= (byte)(1 << (i & 7));' in source
    templates = sorted({normalized(draw('positive', i)) for i in range(12)})
    dev = samples(1000, ('solid',), 12)
    test = samples(2000, ('bent', 'detail', 'broken'), 20)
    assert not {pack(p) for *_, p in dev} & {pack(p) for k, _, _, p in test if k == 'positive'}
    dev_rows = [(*row, score(row[-1], templates)) for row in dev]
    threshold = max((i/100 for i in range(1, 101)), key=lambda t: (metrics(dev_rows, t)[1], t))
    start = time.perf_counter()
    test_rows = [(*row, score(row[-1], templates)) for row in test]
    seconds = time.perf_counter()-start
    confusion, balanced = metrics(test_rows, threshold)
    errors = [(k, s, seed, p, v) for k, s, seed, p, v in test_rows if (v >= threshold) != (k == 'positive')]
    digest = hashlib.sha256(b''.join(k.encode()+s.encode()+str(seed).encode()+pack(p) for k, s, seed, p in test)).hexdigest()
    print(json.dumps(dict(templates=len(templates), dev=len(dev), test=len(test), threshold=threshold,
                         confusion=confusion, balanced_accuracy=round(balanced, 4),
                         unique_test_masks=len({pack(p) for *_, p in test}),
                         errors_by_kind=dict(Counter(k for k, *_ in errors)),
                         errors_by_positive_style=dict(Counter(s for k, s, *_ in errors if k == 'positive')),
                         test_sha256=digest, python_ms_per_mask=round(seconds*1000/len(test), 4)), indent=2))
    if args.examples:
        for kind in sorted({k for k, *_ in errors}):
            k, style, seed, pixels, value = next(row for row in errors if row[0] == kind)
            print(f'{k}/{style}/{seed}: score={value:.3f}; mask={pack(pixels).hex()}')
            for y in range(N):
                print(''.join('##' if (x, y) in pixels else '  ' for x in range(N)))


if __name__ == '__main__':
    main()
