"""Draws the inventory icon. Usage: python render_icon.py <model folder> <out.png>"""
import os
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import paddles  # noqa: E402

SIZE, SUPERSAMPLE = 256, 4


def rotation(x, y, z):
    x, y, z = np.radians([x, y, z])
    rx = np.array([[1, 0, 0], [0, np.cos(x), -np.sin(x)], [0, np.sin(x), np.cos(x)]])
    ry = np.array([[np.cos(y), 0, np.sin(y)], [0, 1, 0], [-np.sin(y), 0, np.cos(y)]])
    rz = np.array([[np.cos(z), -np.sin(z), 0], [np.sin(z), np.cos(z), 0], [0, 0, 1]])
    return rz @ rx @ ry


def main():
    folder, out = sys.argv[1:3]
    texture = np.asarray(Image.open(os.path.join(folder, "defibrillator_d.tga")).convert("RGB")).astype(float) / 255
    size = SIZE * SUPERSAMPLE
    image, depth = np.zeros((size, size, 4)), np.full((size, size), 1e9)
    light = np.array([-0.4, 0.6, -0.7]) / np.linalg.norm([0.4, 0.6, 0.7])
    meshes = paddles.load(os.path.join(folder, "DEFRIB.obj"))
    for side, offset, turn in (("left", (-0.05, 0.012, 0), (-20, 18, 12)), ("right", (0.05, -0.012, 0), (-20, -18, -12))):
        m, r = meshes[side], rotation(*turn)
        points, normals = m["pos"] @ r.T + offset, m["nrm"] @ r.T
        screen = np.column_stack([size / 2 + points[:, 0] / 0.21 * size, size / 2 - points[:, 1] / 0.21 * size])
        for t in m["tris"]:
            a, b, c = screen[t]
            det = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
            if abs(det) < 1e-9:
                continue
            lo, hi = np.floor(screen[t].min(0)).astype(int), np.ceil(screen[t].max(0)).astype(int)
            x, y = np.meshgrid(np.arange(lo[0], hi[0] + 1), np.arange(lo[1], hi[1] + 1))
            u = ((b[1] - c[1]) * (x - c[0]) + (c[0] - b[0]) * (y - c[1])) / det
            v = ((c[1] - a[1]) * (x - c[0]) + (a[0] - c[0]) * (y - c[1])) / det
            inside = (u >= 0) & (v >= 0) & (u + v <= 1) & (x >= 0) & (y >= 0) & (x < size) & (y < size)
            x, y, w = x[inside], y[inside], np.column_stack([u[inside], v[inside], 1 - u[inside] - v[inside]])
            z = w @ points[t][:, 2]
            near = z < depth[y, x]
            x, y, w = x[near], y[near], w[near]
            depth[y, x] = z[near]
            uv, n = w @ m["uv"][t], w @ normals[t]
            shade = 0.55 + 0.9 * np.clip(n @ light, 0, 1)
            color = texture[((1 - uv[:, 1]) % 1 * 2047).astype(int), (uv[:, 0] % 1 * 2047).astype(int)]
            image[y, x, :3] = np.clip(color ** 0.75 * shade[:, None] * 1.3, 0, 1)
            image[y, x, 3] = 1
    # Average premultiplied so the edges stay clean.
    image[..., :3] *= image[..., 3:]
    small = image.reshape(SIZE, SUPERSAMPLE, SIZE, SUPERSAMPLE, 4).mean((1, 3))
    small[..., :3] /= np.maximum(small[..., 3:], 1e-6)
    Image.fromarray((small * 255).astype(np.uint8), "RGBA").save(out)


if __name__ == "__main__":
    main()
