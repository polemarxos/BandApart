import onnx,sys,numpy as np
from onnx import helper as h,TensorProto as T
f,name=sys.argv[1:3];m=onnx.load(f);g=m.graph
by={o:n for n in g.node for o in n.output};ini={i.name:i for i in g.initializer}
try: inf=onnx.shape_inference.infer_shapes(onnx.load(f,load_external_data=False),data_prop=True)
except Exception as e: print(e);inf=m
sh={v.name:[d.dim_value for d in v.type.tensor_type.shape.dim] for v in list(inf.graph.value_info)+list(g.input)}
outs=[];keep=[];ins={};seen=set()
def up(t,depth):
    if t in ini or not t: return
    n=by.get(t)
    if n is None or (depth<=0 and n.op_type not in('Constant','Cast','DequantizeLinear') and t in sh and all(sh[t])): ins[t]=sh.get(t);return
    if id(n) in seen: return
    seen.add(id(n));keep.append(n)
    for i in n.input: up(i,depth-(n.op_type in('MatMul','Gemm','Tanh','Conv')))
for n in g.node:
    if n.op_type=='Mul':
        for i in range(2):
            s=by.get(n.input[i]);p=by.get(n.input[1-i])
            if s is not None and p is not None and s.op_type=='Sigmoid' and p.op_type=='Split' and by.get(s.input[0]) is p and len(outs)<12: up(n.output[0],int(sys.argv[3]) if len(sys.argv)>3 else 2);outs.append(n.output[0])
ids={id(n) for n in keep};nodes=[n for n in g.node if id(n) in ids];used={i for n in nodes for i in n.input}
G=h.make_graph(nodes,'p',[h.make_tensor_value_info(k,T.FLOAT,v) for k,v in ins.items()],[h.make_tensor_value_info(o,T.FLOAT,None) for o in outs],[ini[i] for i in used if i in ini])
M=h.make_model(G,opset_imports=list(m.opset_import));M.ir_version=m.ir_version;onnx.save(M,name+'_part.onnx',save_as_external_data=True,location=name+'_part.bin')
print(name,len(nodes),'steps',len(outs),'outputs, inputs',ins)
