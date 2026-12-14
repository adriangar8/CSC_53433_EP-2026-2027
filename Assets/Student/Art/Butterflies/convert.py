"""Turns the two downloaded butterfly GLB files into the small JSON meshes KingdomButterflies reads.

Unity has no GLB importer in this project. Run from the project root:
    python -I Assets/Student/Art/Butterflies/convert.py AssetCandidates/Butterflies Assets/Student/Art/Butterflies

Output frame (Unity, left-handed): x to the side, y up, z forward; wingspan 1; wings laid flat, so that the
game can set any wing angle. Colours are sRGB (the project renders in Gamma space).
"""
import json, math, struct, sys

def read_glb(path):
    b = open(path, 'rb').read()
    n = struct.unpack('<I', b[12:16])[0]
    return json.loads(b[20:20 + n]), b[20 + n + 8:]

def read(j, data, index):
    a = j['accessors'][index]
    view = j['bufferViews'][a['bufferView']]
    fmt = {5121: 'B', 5123: 'H', 5125: 'I', 5126: 'f'}[a['componentType']]
    size = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[a['type']]
    item = struct.calcsize(fmt) * size
    start = view.get('byteOffset', 0) + a.get('byteOffset', 0)
    stride = view.get('byteStride', item)
    return [struct.unpack_from('<' + fmt * size, data, start + i * stride) for i in range(a['count'])]

def srgb(c):
    return 12.92 * c if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055

def face_normals(position, index):
    total = [[0.0, 0.0, 0.0] for _ in position]
    for k in range(0, len(index), 3):
        a, b, c = (position[index[k + i]] for i in range(3))
        u = [b[i] - a[i] for i in range(3)]
        v = [c[i] - a[i] for i in range(3)]
        face = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
        for i in range(3):
            for axis in range(3):
                total[index[k + i]][axis] += face[axis]
    return [[x / (math.sqrt(sum(y * y for y in n)) or 1) for x in n] for n in total]

def convert(source, target, frame, wing, texture_to=None):
    j, data = read_glb(source)
    verts, tris = [], []
    for node_index, node in enumerate(j['nodes']):
        if 'mesh' not in node:
            continue
        assert not any(k in node for k in ('matrix', 'translation', 'rotation', 'scale', 'children'))
        for prim in j['meshes'][node['mesh']]['primitives']:
            material = j['materials'][prim.get('material', 0)]
            pbr = material.get('pbrMetallicRoughness', {})
            textured = 'baseColorTexture' in pbr
            colour = [srgb(c) for c in pbr.get('baseColorFactor', [1, 1, 1, 1])[:3]]
            attr = prim['attributes']
            position = read(j, data, attr['POSITION'])
            index = [i[0] for i in read(j, data, prim['indices'])]
            normal = read(j, data, attr['NORMAL']) if 'NORMAL' in attr else face_normals(position, index)
            uv = read(j, data, attr['TEXCOORD_0']) if textured else [(0, 0)] * len(position)
            base = len(verts)
            for p, n, t in zip(position, normal, uv):
                p, n = frame(p), frame(n)
                verts.append({'p': [-p[0], p[1], p[2]], 'n': [-n[0], n[1], n[2]], 'uv': [t[0], 1 - t[1]],
                              'c': colour + [1 if textured else 0], 'wing': wing(node_index, material)})
            for k in range(0, len(index), 3):                      # mirrored x: reverse the winding
                tris += [base + index[k], base + index[k + 2], base + index[k + 1]]
            if textured and texture_to:
                image = j['images'][j['textures'][pbr['baseColorTexture']['index']]['source']]
                view = j['bufferViews'][image['bufferView']]
                start = view.get('byteOffset', 0)
                ext = '.png' if image['mimeType'] == 'image/png' else '.jpg'
                open(texture_to + ext, 'wb').write(data[start:start + view['byteLength']])

    wings = [v for v in verts if v['wing']]
    body = [v for v in verts if not v['wing']]
    hinge = 0.6 * max(abs(v['p'][0]) for v in body if abs(v['p'][0]) < 0.12 * max(abs(w['p'][0]) for w in wings)) \
        if body else 0
    span = max(abs(v['p'][0]) for v in wings)
    rests, rootHeights = [], []
    for side in (1, -1):                                             # lay each side flat: a file may be tilted
        half = [v for v in wings if (v['p'][0] >= 0) == (side > 0)]
        # least-squares line y = y0 + slope * out through the wing, as seen from the front
        pts = [(abs(v['p'][0]) - hinge, v['p'][1]) for v in half if abs(v['p'][0]) > hinge]
        mx, my = sum(x for x, _ in pts) / len(pts), sum(y for _, y in pts) / len(pts)
        slope = sum((x - mx) * (y - my) for x, y in pts) / sum((x - mx) ** 2 for x, _ in pts)
        height, rest = my - slope * mx, math.atan(slope)
        rests.append(rest)
        rootHeights.append(height)
        cos, sin = math.cos(rest), math.sin(rest)
        for v in half:
            out, up = abs(v['p'][0]) - hinge, v['p'][1] - height
            if out > 0:
                v['p'][0] = side * (hinge + out * cos + up * sin)
                v['p'][1] = height - out * sin + up * cos
                nx, ny = side * v['n'][0], v['n'][1]
                v['n'][0], v['n'][1] = side * (nx * cos + ny * sin), -nx * sin + ny * cos
            else:
                v['p'][1] = height + up * cos
    height = sum(rootHeights) / 2
    scale = 1 / (2 * max(abs(v['p'][0]) for v in wings))
    middle = (max(v['p'][2] for v in body) + min(v['p'][2] for v in body)) / 2
    for v in verts:
        p = v['p']
        v['p'] = [p[0] * scale, (p[1] - height) * scale, (p[2] - middle) * scale]

    r = lambda values: [round(x, 5) for x in values]
    json.dump({'hinge': round(hinge * scale, 5),
               'positions': r(x for v in verts for x in v['p']),
               'normals': r(x for v in verts for x in v['n']),
               'uvs': r(x for v in verts for x in v['uv']),
               'colours': r(x for v in verts for x in v['c']),
               'wings': [v['wing'] for v in verts],
               'triangles': tris}, open(target, 'w'), separators=(',', ':'))
    print(target, 'verts', len(verts), 'tris', len(tris) // 3, 'rest angles', [round(math.degrees(a), 1) for a in rests],
          'hinge', round(hinge * scale, 3))

if __name__ == '__main__':
    src, out = sys.argv[1], sys.argv[2]
    # Swallowtail: the file has up = +x, forward = +y. Its four wings are nodes 3 to 6.
    convert(src + '/4_Swallowtail_sirkitree.glb', out + '/Swallowtail.json',
            lambda v: (v[2], v[0], v[1]), lambda node, material: 1 if 3 <= node <= 6 else 0)
    # Tiger: already up = +y, forward = +z. Its wings are the textured material.
    convert(src + '/3_TigerButterfly_PolyByGoogle.glb', out + '/Tiger.json',
            lambda v: v, lambda node, material: 1 if material['name'] == 'lambert2SG' else 0, out + '/Tiger')
