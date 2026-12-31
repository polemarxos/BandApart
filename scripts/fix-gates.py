"""Rewrites one kind of step in an ONNX file: python fix-gates.py in.onnx out.onnx (needs onnx).

  a, b = Split(y); a * Sigmoid(b)     becomes     a, b = Split(y); p, q = Split(Sigmoid(y)); a * q

Both mean the same, but ONNX Runtime 1.24 on DirectML gives wrong numbers for the first one when it joins the steps."""
import sys
import onnx
from onnx import helper as h

m = onnx.load(sys.argv[1], load_external_data=False)
g = m.graph
by = {o: n for n in g.node for o in n.output}
out, done = [], 0
for n in g.node:
    s = by.get(n.input[0]) if n.op_type == 'Sigmoid' else None
    if s is not None and s.op_type == 'Split':
        k, r = list(s.output).index(n.input[0]), n.output[0]
        out.append(h.make_node('Sigmoid', [s.input[0]], [r + '_all']))
        parts = [r if i == k else f'{r}_{i}' for i in range(len(s.output))]
        x = h.make_node('Split', [r + '_all'] + list(s.input[1:]), parts)
        x.attribute.extend(s.attribute)
        out.append(x)
        done += 1
    else:
        out.append(n)
del g.node[:]
g.node.extend(out)
open(sys.argv[2], 'wb').write(m.SerializeToString())
print(done, 'changed,', len(out), 'steps')
