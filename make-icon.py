#!/usr/bin/env python3
"""Draws app.ico, a window with a folded corner and a wave through it, with PNG entries at nine sizes, and
assets/minimal-ai.png, the same picture at 256 pixels. Needs Pillow: python make-icon.py

The shape sits on a grid of 32 in the teal of minimalsoftware.org, the sibling of the red page of
Minimal PDF. At every size its width and height are whole numbers of pixels and it sits in the middle,
so its straight sides fall between pixels and stay sharp. Only corners, slopes and the wave are smoothed.
"""
import io, math, os, struct
from PIL import Image, ImageDraw

TEAL = (29, 110, 123, 255)    # the block: #1D6E7B, the teal of minimalsoftware.org
LITE = (46, 147, 161, 255)    # the second tone: #2E93A1
WHITE = (255, 255, 255, 255)  # the line along the wave
K = 8                         # each pixel is drawn as 8 by 8 and averaged
MID, SWING = 0.55, 0.2        # where the wave runs in the block's height, and how far it swings

def snap(v): return int(v + 0.5)

def window(size):
    """The block: 28 by 22 on a grid of 32, in whole pixels. Returns the scale, left, top, width, height, radius."""
    s = size / 32
    h = 2 * snap(11 * s)
    w = 2 * snap(14 * s)
    return s, (size - w) // 2, (size - h) // 2, w, h, 1.5 * s

def layers(size, ground=TEAL):
    """A sheet of colour and the mask that cuts the shape out of it, both K times the size."""
    body = ground(size) if callable(ground) else Image.new('RGBA', (size * K, size * K), ground)
    mask = Image.new('L', body.size, 0)
    return body, ImageDraw.Draw(body), mask, ImageDraw.Draw(mask)

def rect(d, x0, y0, x1, y1, fill, r=0, corners=None):
    """A box from x0, y0 to x1, y1 in whole pixels of the final size; r rounds its corners."""
    if x1 > x0 and y1 > y0:
        d.rounded_rectangle([x0 * K, y0 * K, x1 * K - 1, y1 * K - 1], radius=r * K, fill=fill, corners=corners)

def finish(body, mask, size):
    big = Image.new('RGBA', body.size, (0, 0, 0, 0))
    big.paste(body, (0, 0), mask)
    return big.resize((size, size), Image.BOX)

def draw(size, ground=TEAL, tone=LITE):
    """The folded wave. The window as a block with its top right corner folded, as the red page of
    Minimal PDF folds, 6.5 units. The wave of the Minimal AI page is the edge between the two teals,
    with a thin white line along it, 1.5 units across and never under one pixel."""
    s, x0, y0, w, h, r = window(size)
    f = snap(6.5 * s)                    # where the fold meets the top and the right side
    x1 = x0 + w
    t = max(1, 1.5 * s)                  # the white line, measured across it and not straight down
    body, b, mask, m = layers(size, ground)
    rect(m, x0, y0, x1, y0 + h, 255, r)
    m.polygon([((x1 - f) * K, y0 * K), (x1 * K, y0 * K), (x1 * K, (y0 + f) * K)], fill=0)
    edge, over, under = [], [], []
    for i in range(w * K + 1):
        a = 2 * math.pi * i / (w * K)
        x, y = x0 * K + i, (y0 + h * MID - h * SWING * math.sin(a)) * K
        dy = -h * SWING * math.cos(a) * 2 * math.pi / w        # the slope of the wave here
        n = math.hypot(1, dy)
        ox, oy = -dy / n * t * K / 2, 1 / n * t * K / 2
        edge.append((x, y))
        over.append((x - ox, y - oy))
        under.append((x + ox, y + oy))
    b.polygon(edge + [(x1 * K, (y0 + h) * K), (x0 * K, (y0 + h) * K)], fill=tone)
    b.polygon(over + under[::-1], fill=WHITE)
    rect(b, x1 - f, y0 - f, x1 + f, y0 + f, tone, r)    # the folded corner lies on the block, under the cut
    return finish(body, mask, size)

def main():
    here = os.path.dirname(os.path.abspath(__file__))
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    pngs = []
    for size in sizes:
        buf = io.BytesIO()
        draw(size).save(buf, 'PNG')
        pngs.append(buf.getvalue())
    out = struct.pack('<HHH', 0, 1, len(sizes))
    offset = 6 + 16 * len(sizes)
    for size, png in zip(sizes, pngs):
        dim = 0 if size >= 256 else size
        out += struct.pack('<BBBBHHII', dim, dim, 0, 0, 1, 32, len(png), offset)
        offset += len(png)
    out += b''.join(pngs)
    with open(os.path.join(here, 'app.ico'), 'wb') as f: f.write(out)
    os.makedirs(os.path.join(here, 'assets'), exist_ok=True)
    with open(os.path.join(here, 'assets', 'minimal-ai.png'), 'wb') as f: f.write(pngs[-1])
    print('app.ico written:', len(out), 'bytes')

if __name__ == '__main__':
    main()
