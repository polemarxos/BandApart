"""Makes BandApart/Assets/instrument.onnx: the network of the "MVSep Mega 53" instrument models (BS-RoFormer), with plain
steps and fixed sizes that DirectML can do. Needs numpy, onnx.

All published files (one per instrument) have the same 699 blocks of numbers in the same order. The app writes them one
after the other into one file, and this map says where each of them is in it. The spectrum is made by the app.
"""
import numpy as np, onnx
from onnx import helper as h, numpy_helper as nh, TensorProto as T

FRAMES, DIM, HEADS, HEAD, DEPTH, PARTS = 862, 256, 8, 64, 12, 8
BANDS = [2] * 24 + [4] * 12 + [12] * 8 + [24] * 8 + [48] * 8 + [128, 129]
B, WIDTH = len(BANDS), 4 * sum(BANDS)
WEIGHTS = 'instrument-weights.bin'
# The number of moments is written as -1 (work it out) although it is always FRAMES. ONNX Runtime keeps buffers of a known
# size for later, on the processor more than 5 GB of them. The app fixes the size "frames" for graphics cards.
ANY = lambda n: -1 if n == FRAMES else n

# the blocks in the order of the file: name, shape
blocks = []
for l in range(DEPTH):
    for a in range(2):
        p = f'l{l}.{a}.'
        blocks += [(p + 'freqs', (32,)), (p + 'n1', (DIM,)), (p + 'qkv', (3 * HEADS * HEAD, DIM)), (p + 'gw', (HEADS, DIM)), (p + 'gb', (HEADS,)),
                   (p + 'o', (DIM, HEADS * HEAD)), (p + 'n2', (DIM,)), (p + 'f1w', (4 * DIM, DIM)), (p + 'f1b', (4 * DIM,)), (p + 'f2w', (DIM, 4 * DIM)), (p + 'f2b', (DIM,))]
blocks += [('last', (DIM,))]
split = [(f'b{i}.' + n, s) for i, b in enumerate(BANDS) for n, s in (('n', (4 * b,)), ('w', (DIM, 4 * b)), ('b', (DIM,)))]
mask = [(f'm{i}.' + n, s) for i, b in enumerate(BANDS) for n, s in (('1w', (2 * DIM, DIM)), ('1b', (2 * DIM,)), ('2w', (8 * b, 2 * DIM)), ('2b', (8 * b,)))]
blocks += split + mask
where, at = {}, 0
for n, s in blocks:
    where[n] = (at, s); at += 2 * int(np.prod(s))

nodes, inits, seen, count = [], [], {}, [0]
def op(kind, *inputs, n=1, **k):
    out = [f't{count[0] + i}' for i in range(n)]; count[0] += n
    nodes.append(h.make_node(kind, list(inputs), out, **k)); return out[0] if n == 1 else out
def const(a):
    a = np.asarray(a); key = (a.tobytes(), a.shape, a.dtype.str)
    if key not in seen: seen[key] = f'c{len(seen)}'; inits.append(nh.from_array(a, seen[key]))
    return seen[key]
f32 = lambda v: const(np.float32(v))
i64 = lambda *v: const(np.int64(v))
def w(name, turn=False):
    """A block of the file as float32."""
    o, s = where[name]; t = T(); t.name = name; t.data_type = T.FLOAT16; t.dims.extend(s); t.data_location = T.EXTERNAL
    for k, v in (('location', WEIGHTS), ('offset', o), ('length', 2 * int(np.prod(s)))): e = t.external_data.add(); e.key = k; e.value = str(v)
    inits.append(t); x = op('Cast', name, to=T.FLOAT)
    return op('Transpose', x, perm=[1, 0]) if turn else x
def linear(x, weight, bias=None):
    y = op('MatMul', x, w(weight, True)); return op('Add', y, w(bias)) if bias else y
def norm(x, gamma, size):
    length = op('Sqrt', op('ReduceSum', op('Mul', x, x), i64(-1), keepdims=1))
    return op('Mul', op('Div', x, op('Max', length, f32(1e-12))), op('Mul', w(gamma), f32(np.sqrt(size))))
# within a head the even numbers come first, then the odd ones: then turning them needs no reshuffling
order = np.arange(3 * HEADS * HEAD).reshape(3, HEADS, 32, 2).transpose(0, 1, 3, 2)
order[2] = np.arange(2 * HEADS * HEAD, 3 * HEADS * HEAD).reshape(HEADS, 2, 32)
def turned(x, n):
    angle = np.outer(np.arange(n), 1 / 10000 ** (np.arange(0, 64, 2) / 64)); c, s = f32(np.cos(angle)), f32(np.sin(angle))
    if n == FRAMES:
        size = op('Slice', op('Shape', x), i64(2), i64(3), i64(0)); c, s = [op('Slice', z, i64(0), size, i64(0)) for z in (c, s)]
    a, b = op('Split', x, i64(32, 32), n=2, axis=-1)
    return op('Concat', op('Sub', op('Mul', a, c), op('Mul', b, s)), op('Add', op('Mul', b, c), op('Mul', a, s)), axis=-1)
def layer(x, p, batch, n):
    y = norm(x, p + 'n1', DIM)
    weight = op('Transpose', op('Gather', w(p + 'qkv'), const(order.reshape(-1).astype(np.int64)), axis=0), perm=[1, 0])
    q, k, v = op('Split', op('MatMul', y, weight), i64(512, 512, 512), n=3, axis=-1)
    q, k, v = [op('Transpose', op('Reshape', z, i64(ANY(batch), ANY(n), HEADS, HEAD)), perm=[0, 2, 1, 3]) for z in (q, k, v)]
    q, k = op('Mul', turned(q, n), f32(1 / 8)), turned(k, n)
    if n > 100:      # the table of all moments against all moments is big: a few bands at a time
        size = [B // PARTS + (i < B % PARTS) for i in range(PARTS)]
        qs, ks, vs = [op('Split', z, i64(*size), n=PARTS, axis=0) for z in (q, k, v)]
    else: qs, ks, vs = [q], [k], [v]
    r = []
    for a, b, c in zip(qs, ks, vs):
        if r:        # nothing of one group begins before the one before it is done, or all their tables are in memory together
            a = op('Add', a, op('Mul', op('Slice', r[-1], i64(0, 0, 0, 0), i64(1, 1, 1, 1), i64(0, 1, 2, 3)), f32(0)))
        r.append(op('MatMul', op('Softmax', op('MatMul', a, op('Transpose', b, perm=[0, 1, 3, 2])), axis=-1), c))
    r = op('Concat', *r, axis=0) if len(r) > 1 else r[0]
    gate = op('Sigmoid', op('Reshape', op('Transpose', linear(y, p + 'gw', p + 'gb'), perm=[0, 2, 1]), i64(ANY(batch), HEADS, ANY(n), 1)))
    r = op('Reshape', op('Transpose', op('Mul', r, gate), perm=[0, 2, 1, 3]), i64(ANY(batch), ANY(n), HEADS * HEAD))
    x = op('Add', x, linear(r, p + 'o'))
    y = linear(norm(x, p + 'n2', DIM), p + 'f1w', p + 'f1b')
    y = op('Mul', op('Mul', y, f32(0.5)), op('Add', op('Erf', op('Mul', y, f32(np.sqrt(0.5)))), f32(1)))
    return op('Add', x, linear(y, p + 'f2w', p + 'f2b'))

parts = op('Split', op('Reshape', 'x', i64(-1, WIDTH)), i64(*[4 * b for b in BANDS]), n=B, axis=1)
x = op('Concat', *[op('Reshape', linear(norm(p, f'b{i}.n', 4 * BANDS[i]), f'b{i}.w', f'b{i}.b'), i64(1, -1, DIM)) for i, p in enumerate(parts)], axis=0)
for l in range(DEPTH):
    x = op('Transpose', layer(x, f'l{l}.0.', B, FRAMES), perm=[1, 0, 2])
    x = op('Transpose', layer(x, f'l{l}.1.', FRAMES, B), perm=[1, 0, 2])
x = norm(x, 'last', DIM); out = []
for i, p in enumerate(op('Split', x, i64(*[1] * B), n=B, axis=0)):
    y = linear(op('Tanh', linear(op('Reshape', p, i64(-1, DIM)), f'm{i}.1w', f'm{i}.1b')), f'm{i}.2w', f'm{i}.2b')
    # not a * Sigmoid(b) with both out of one Split: ONNX Runtime takes that for a * Sigmoid(a) when it runs on DirectML
    half = i64(4 * BANDS[i], 4 * BANDS[i])
    out.append(op('Mul', op('Split', y, half, n=2, axis=1)[0], op('Split', op('Sigmoid', y), half, n=2, axis=1)[1]))
nodes.append(h.make_node('Reshape', [op('Concat', *out, axis=1), i64(1, -1, WIDTH)], ['mask']))
info = lambda n: h.make_tensor_value_info(n, T.FLOAT, [1, 'frames', WIDTH])
m = h.make_model(h.make_graph(nodes, 'instrument', [info('x')], [info('mask')], inits), opset_imports=[h.make_opsetid('', 17)]); m.ir_version = 8
open('instrument.onnx', 'wb').write(m.SerializeToString()); print(len(nodes), 'steps,', len(blocks), 'blocks,', at, 'bytes of weights, map', len(m.SerializeToString()))
