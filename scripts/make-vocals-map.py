"""Makes BandApart/Assets/vocals-big.onnx from melband_roformer_vocals.onnx (needs onnx, onnxruntime, numpy).

The published file calculates its own sizes with thousands of small steps and uses Einsum, which DirectML leaves to the
processor. This writes the same network with fixed sizes and plain steps. The spectrum before and after it is made by the
app. The weights stay in the published file; the result only says where each of them is. Run it in the folder of that file.
Then: python fix-gates.py mel_core.onnx vocals-big.onnx
"""
import onnxruntime as ort,time
so=ort.SessionOptions(); so.graph_optimization_level=ort.GraphOptimizationLevel.ORT_ENABLE_BASIC
so.optimized_model_filepath='basic.onnx'; so.enable_cpu_mem_arena=False
so.add_session_config_entry('session.optimized_model_external_initializers_file_name','basic.data')
so.add_session_config_entry('session.optimized_model_external_initializers_min_size_in_bytes','1024')
t=time.time(); s=ort.InferenceSession('melband_roformer_vocals.onnx',so,providers=['CPUExecutionProvider']); print(ort.__version__,time.time()-t)
del s
import onnx,mmap,collections,numpy as np
from onnx import helper as h,numpy_helper as nh,TensorProto as T
m=onnx.load('basic.onnx',load_external_data=False);data=np.memmap('basic.data',dtype=np.uint8,mode='r')
def arr(i):
    if i.data_location!=T.EXTERNAL: return nh.to_array(i)
    e={x.key:x.value for x in i.external_data}
    return np.frombuffer(data[int(e['offset']):int(e['offset'])+int(e['length'])].tobytes(),dtype=h.tensor_dtype_to_np_dtype(i.data_type)).reshape(list(i.dims))
import hashlib;g=m.graph
ini={i.name:i for i in g.initializer}
IN='/model/Reshape_output_0'
OUT=[n for n in g.node if n.output[0].endswith('mask_estimators.0/Concat_output_0')][0].output[0]
prod={o:n for n in g.node for o in n.output}
keep=set();st=[OUT]
while st:
    t=st.pop()
    if t==IN or t not in prod: continue
    n=prod[t]
    if id(n) in keep: continue
    keep.add(id(n)); st+=[i for i in n.input if i]
nodes=[n for n in g.node if id(n) in keep]
def infer(nodes):
    used={i for n in nodes for i in n.input}
    # only small constants matter for shapes
    G=h.make_graph(nodes,'core',[h.make_tensor_value_info(IN,T.FLOAT,[1,801,7916])]+[h.make_tensor_value_info(i,ini[i].data_type,list(ini[i].dims)) for i in used if i in ini and ini[i].data_location==T.EXTERNAL],[h.make_tensor_value_info(OUT,T.FLOAT,[1,801,7916])],[ini[i] for i in used if i in ini and ini[i].data_location!=T.EXTERNAL])
    M=h.make_model(G,opset_imports=[h.make_opsetid('',17)]);M.ir_version=8
    s=onnx.shape_inference.infer_shapes(M,strict_mode=True,data_prop=True)
    sh={v.name:[d.dim_value if d.HasField('dim_value') else None for d in v.type.tensor_type.shape.dim] for v in list(s.graph.value_info)+list(s.graph.input)+list(s.graph.output)}
    return M,sh
ei=[i for i in ini if ini[i].data_location==T.EXTERNAL]
M,sh=infer(nodes)
miss=[o for n in nodes for o in n.output if o not in sh or None in sh[o]]
print('nodes',len(nodes),'unknown shapes',len(miss))
ren={};out=[];stat=collections.Counter()
R=lambda x:R(ren[x]) if x in ren else x
for n in nodes:
    n=onnx.NodeProto.FromString(n.SerializeToString())
    for i in range(len(n.input)): n.input[i]=R(n.input[i])
    if n.op_type=='Slice':
        if 0 in sh[n.output[0]]: stat['empty']+=1; continue
        if sh[n.output[0]]==sh[n.input[0]]: ren[n.output[0]]=n.input[0]; stat['same']+=1; continue
    if n.op_type=='Concat':
        k=[i for i in n.input if not(i in sh and 0 in sh[i])]
        if len(k)==1: ren[n.output[0]]=k[0]; stat['concat1']+=1; continue
        del n.input[:]; n.input.extend(k)
    if n.op_type=='Expand':      # Div broadcasts by itself
        ren[n.output[0]]=n.input[0]; stat['expand']+=1; continue
    if n.op_type=='Einsum':
        q=n.attribute[0].s.decode().replace(' ','')
        if q=='bhid,bhjd->bhij':
            t=n.input[1]+'_T'; out.append(h.make_node('Transpose',[n.input[1]],[t],perm=[0,1,3,2])); out.append(h.make_node('MatMul',[n.input[0],t],[n.output[0]]))
        elif q=='bhij,bhjd->bhid': out.append(h.make_node('MatMul',list(n.input),[n.output[0]]))
        else: raise Exception(q)
        stat['einsum']+=1; continue
    out.append(n)
assert OUT not in ren
# attention: scale q instead of the big table, and work through the 60 bands of the time attention in 4 parts
use=collections.defaultdict(list)
for n in out:
    for i in n.input: use[i].append(n)
by={o:n for n in out for o in n.output}
SM=[n for n in out if n.op_type=='Softmax'];new={};drop=set()
PARTS=4
for z,sm in enumerate(SM):
    mul=by[sm.input[0]];assert mul.op_type=='Mul'
    dots=by[mul.input[0]];assert dots.op_type=='MatMul'
    kt=by[dots.input[1]];assert kt.op_type=='Transpose'
    res,=use[sm.output[0]];assert res.op_type=='MatMul' and len(use[mul.output[0]])==len(use[dots.output[0]])==len(use[kt.output[0]])==1
    q,k,v=dots.input[0],kt.input[0],res.input[1];sc=mul.input[1];P='a%d_'%z
    L=[h.make_node('Mul',[q,sc],[P+'q'])]
    big=sh[q][2]==801
    c=PARTS if big else 1
    if big:
        sz=P+'n';ini[sz]=nh.from_array(np.full(c,sh[q][0]//c,np.int64),sz)
        for a_,src in(('q',P+'q'),('k',k),('v',v)): L.append(h.make_node('Split',[src,sz],[P+a_+str(i) for i in range(c)],axis=0))
    for i in range(c):
        qi,ki,vi=(P+'q%d'%i,P+'k%d'%i,P+'v%d'%i) if big else (P+'q',k,v)
        L+=[h.make_node('Transpose',[ki],[P+'t%d'%i],perm=[0,1,3,2]),h.make_node('MatMul',[qi,P+'t%d'%i],[P+'d%d'%i]),h.make_node('Softmax',[P+'d%d'%i],[P+'s%d'%i],axis=-1),
            h.make_node('MatMul',[P+'s%d'%i,vi],[P+'r%d'%i if big else res.output[0]])]
    if big: L.append(h.make_node('Concat',[P+'r%d'%i for i in range(c)],[res.output[0]],axis=0))
    new[id(res)]=L;drop|={id(mul),id(dots),id(kt),id(sm)}
    stat['big' if big else 'small']+=1
out=[x for n in out for x in (new[id(n)] if id(n) in new else [] if id(n) in drop else [n])]
print(stat)
M,sh=infer(out)
assert not [o for n in out for o in n.output if o not in sh or None in sh[o] or 0 in sh[o]]
# short names
nm={IN:'x',OUT:'mask'};c=0
for n in out:
    n.name=''
    for o in n.output:
        if o not in nm: nm[o]='t%d'%c;c+=1
used=[];s=set()
for n in out:
    for i in n.input:
        if i in ini and i not in s: s.add(i);used.append(i)
f=open('melband_roformer_vocals.onnx','rb');mm=mmap.mmap(f.fileno(),0,access=mmap.ACCESS_READ)
inits=[];emb=0;ext=0;uniq={}
for i in used:
    a=arr(ini[i]);b=a.tobytes()
    key=(hashlib.sha256(b).digest(),a.shape,a.dtype.str)
    if key in uniq: nm[i]=uniq[key]; continue
    nm[i]=uniq[key]='w%d'%len(uniq)
    if len(b)>=1024 and (p:=mm.find(b[:4096] if len(b)>4096 else b))>=0 and mm[p:p+len(b)]==b:
        t=T();t.name=nm[i];t.data_type=T.FLOAT;t.dims.extend(a.shape);assert a.dtype==np.float32
        t.data_location=T.EXTERNAL
        for k,v in(('location','melband_roformer_vocals.onnx'),('offset',str(p)),('length',str(len(b)))): e=t.external_data.add();e.key=k;e.value=v
        ext+=len(b)
    else: t=nh.from_array(a,nm[i]);emb+=len(b);len(b)>4000 and print('embedded',a.shape)
    inits.append(t)
for n in out:
    for l in(n.input,n.output):
        for j in range(len(l)):
            if l[j]: l[j]=nm[l[j]]
G=h.make_graph(out,'vocals',[h.make_tensor_value_info('x',T.FLOAT,[1,801,7916])],[h.make_tensor_value_info('mask',T.FLOAT,[1,801,7916])],inits)
M=h.make_model(G,opset_imports=[h.make_opsetid('',17)]);M.ir_version=8
open('mel_core.onnx','wb').write(M.SerializeToString())
print(len(out),collections.Counter(n.op_type for n in out)); print('embedded',emb,'external',ext,'file',len(M.SerializeToString()))
print('max rank',max(len(v) for v in sh.values()),'offset%4',collections.Counter(int(t.external_data[1].value)%4 for t in inits if t.external_data))
