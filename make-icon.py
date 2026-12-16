#!/usr/bin/env python3
"""Draws app.ico, a red window with one tab, with PNG entries at nine sizes, and
assets/minimal-ai.png, the same picture at 256 pixels. Needs Pillow: python make-icon.py

The window is 28 by 22 on a grid of 32, in the colours of the Minimal PDF icon. At every size its
width and height are even numbers of pixels and it sits in the middle, so its sides fall between
pixels and stay sharp. Only the corners are smoothed.
"""
import io, os, struct
from PIL import Image, ImageDraw

RED = (228, 103, 74, 255)    # the window: #E4674A, the coral of minimalsoftware.org
DEEP = (180, 71, 45, 255)    # the row beside the tab: #B4472D
K = 8                        # each pixel is drawn as 8 by 8 and averaged

def snap(v): return int(v + 0.5)

def draw(size):
    s = size / 32
    h = 2 * snap(11 * s)
    w = 2 * snap(14 * s)
    x0, y0 = (size - w) // 2, (size - h) // 2
    row = max(1, snap(6 * s))            # the height of the row of tabs
    tab = snap(11 * s)                   # the width of the tab in front
    r = 1.5 * s
    big = Image.new('RGBA', (size * K, size * K), (0, 0, 0, 0))
    mask = Image.new('L', big.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle([x0 * K, y0 * K, (x0 + w) * K - 1, (y0 + h) * K - 1], radius=r * K, fill=255)
    body = Image.new('RGBA', big.size, RED)
    ImageDraw.Draw(body).rectangle([(x0 + tab) * K, y0 * K, (x0 + w) * K, (y0 + row) * K - 1], fill=DEEP)
    big.paste(body, (0, 0), mask)
    return big.resize((size, size), Image.BOX)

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
