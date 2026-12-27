"""Loads DEFRIB.obj as two paddle meshes in Unity space.

Each paddle is centred on its body, in metres: +Z out of the contact plate, +Y towards the buttons.
"""
import numpy as np

SCALE = 0.01  # the model is in centimetres


def load(path):
    v, vt, vn, faces = [], [], [], []
    with open(path) as f:
        for line in f:
            p = line.split()
            if not p:
                continue
            if p[0] == "v":
                v.append([float(x) for x in p[1:4]])
            elif p[0] == "vt":
                vt.append([float(x) for x in p[1:3]])
            elif p[0] == "vn":
                vn.append([float(x) for x in p[1:4]])
            elif p[0] == "f":
                faces.append([tuple(int(x) - 1 for x in q.split("/")) for q in p[1:4]])
    v, vt, vn = np.array(v), np.array(vt), np.array(vn)

    # The paddles sit at different heights in the file: APEX (charge button, right hand) below z = 5, STERNUM above.
    halves = {"left": [], "right": []}
    for face in faces:
        z = np.mean([v[c[0]][2] for c in face])
        halves["right" if z < 5 else "left"].append(face)
    return {side: _build(v, vt, vn, fs) for side, fs in halves.items()}


def _build(v, vt, vn, faces):
    index, corners, tris = {}, [], []
    for face in faces:
        tri = []
        for c in face:
            if c not in index:
                index[c] = len(corners)
                corners.append(c)
            tri.append(index[c])
        tris.append(tri[::-1])  # mirroring x flips the winding
    c = np.array(corners)
    mirror = np.array([-1.0, 1.0, 1.0])
    pos = v[c[:, 0]] * mirror * SCALE
    nrm = vn[c[:, 2]] * mirror
    nrm /= np.linalg.norm(nrm, axis=1, keepdims=True)
    uv = vt[c[:, 1]]
    pos -= (pos.min(0) + pos.max(0)) / 2
    tris = np.array(tris)
    return dict(pos=pos, nrm=nrm, uv=uv, tan=_tangents(pos, nrm, uv, tris), tris=tris)


def _tangents(pos, nrm, uv, tris):
    tan, bit = np.zeros_like(pos), np.zeros_like(pos)
    for t in tris:
        e1, e2 = pos[t[1]] - pos[t[0]], pos[t[2]] - pos[t[0]]
        d1, d2 = uv[t[1]] - uv[t[0]], uv[t[2]] - uv[t[0]]
        det = d1[0] * d2[1] - d2[0] * d1[1]
        if abs(det) < 1e-12:
            continue
        tan[t] += (e1 * d2[1] - e2 * d1[1]) / det
        bit[t] += (e2 * d1[0] - e1 * d2[0]) / det
    tan -= nrm * np.sum(nrm * tan, axis=1, keepdims=True)
    length = np.linalg.norm(tan, axis=1, keepdims=True)
    fallback = np.cross(nrm, np.where(np.abs(nrm[:, 1:2]) < 0.9, [[0.0, 1.0, 0.0]], [[1.0, 0.0, 0.0]]))
    tan = np.where(length > 1e-9, tan / np.maximum(length, 1e-9), fallback / np.linalg.norm(fallback, axis=1, keepdims=True))
    w = np.where(np.sum(np.cross(nrm, tan) * bit, axis=1) < 0, -1.0, 1.0)
    return np.column_stack([tan, w])
