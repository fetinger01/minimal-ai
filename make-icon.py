#!/usr/bin/env python3
"""Draws app.ico, a speech page, a block with a tail at its lower right, with PNG entries at nine sizes, and
assets/minimal-ai.png, the same picture at 256 pixels. Needs Pillow: python make-icon.py

The shape sits on a grid of 32 in the teal of minimalsoftware.org, the sibling of the red page of
Minimal PDF. At every size its width and height are whole numbers of pixels and it sits in the middle,
so its straight sides fall between pixels and stay sharp. Only corners and slopes are smoothed.
"""
import io, os, struct
from PIL import Image, ImageDraw

TEAL = (29, 110, 123, 255)    # the block: #1D6E7B, the teal of minimalsoftware.org
LITE = (46, 147, 161, 255)    # the second tone: #2E93A1
WHITE = (255, 255, 255, 255)  # inner details
K = 8                         # each pixel is drawn as 8 by 8 and averaged

def snap(v): return int(v + 0.5)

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
    """3 Speech page. The fold of the red page turned down into a tail, at the right so that the arrow
    Windows puts on a desktop shortcut, bottom left, does not cover it."""
    s = size / 32
    w = 2 * snap(14 * s)
    t = snap(6.5 * s)                    # the tail, as large as the fold
    hb = 2 * snap(11.5 * s) - t          # the height of the block above it
    x0, y0 = (size - w) // 2, (size - hb - t) // 2
    x1, yb = x0 + w, y0 + hb
    r = 1.5 * s
    body, b, mask, m = layers(size, ground)
    rect(m, x0, y0, x1, yb, 255, r, (True, True, False, True))
    tail = [(x1 * K - 1, yb * K), ((x1 - t) * K, yb * K), (x1 * K - 1, (yb + t) * K - 1)]
    m.polygon(tail, fill=255)
    b.polygon(tail, fill=tone)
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
