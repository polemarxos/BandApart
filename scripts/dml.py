import onnx,onnxruntime as ort,numpy as np,zipfile,time,soundfile as sf
z=zipfile.ZipFile('strings.ckpt');r=z.infolist()[0].filename.split('/')[0]
open('instrument-weights.bin','wb').write(b''.join(z.read(f'{r}/data/{i}') for i in range(699)))
x=sf.read('tests/strings-sax.flac',dtype='float32')[0].T[:,:440832];x=np.pad(x,((0,0),(0,440832-x.shape[1])))
w=np.hanning(2049)[:-1];p=np.pad(x,((0,0),(1024,1024)),mode='reflect')
S=np.stack([np.fft.rfft(np.stack([c[i*512:i*512+2048]*w for i in range(862)])) for c in p]) # 2 t f
X=np.stack([S[0].real,S[0].imag,S[1].real,S[1].imag],-1).reshape(1,862,4100).astype('f4')
base=onnx.load('BandApart/Assets/instrument.onnx',load_external_data=False)
print('providers',ort.get_available_providers())
def sess(m,dml,opt=None,fix=True):
    onnx.save(m,'t.onnx');so=ort.SessionOptions();so.enable_mem_pattern=False;so.enable_cpu_mem_arena=False
    if fix: so.add_free_dimension_override_by_name('frames',862)
    if opt is not None: so.graph_optimization_level=opt
    s=ort.InferenceSession('t.onnx',so,providers=[('DmlExecutionProvider',{'device_id':0})] if dml else ['CPUExecutionProvider']);assert not dml or 'Dml' in s.get_providers()[0],s.get_providers();return s
def cmp(m,names,label,**k):
    t=time.time();a=sess(m,False,**k).run(names,{'x':X});t1=time.time();b=sess(m,True,**k).run(names,{'x':X});print(f'== {label}: cpu {t1-t:.0f}s dml {time.time()-t1:.0f}s',flush=True);out=[]
    for n,u,v in zip(names,a,b):
        out.append((n,u.shape,float(np.abs(u).max()),float(np.abs(v).max()),float(np.abs(u-v).max())))
    return out
by={o:n for n in base.graph.node for o in n.output}
def cut(names):
    m=onnx.ModelProto();m.CopyFrom(base);del m.graph.output[:]
    keep=set();st=list(names)
    while st:
        t=st.pop();n=by.get(t)
        if n is None or id(n) in keep: continue
        keep.add(id(n));st+=n.input
    ns=[n for n in base.graph.node if id(n) in keep];del m.graph.node[:];m.graph.node.extend(ns);used={i for n in ns for i in n.input}
    ini=[i for i in m.graph.initializer if i.name in used];del m.graph.initializer[:];m.graph.initializer.extend(ini)
    for n in names: m.graph.output.append(onnx.helper.make_tensor_value_info(n,onnx.TensorProto.FLOAT,None))
    return m
def show(l,all=False):
    for q in l:
        if all or not q[4]<=1e-2*max(1e-6,q[2]): print('  ',by[q[0]].op_type,q,flush=True)
lay=[n.output[0] for n in base.graph.node if n.op_type=='Transpose' and [list(a.ints) for a in n.attribute if a.name=='perm']==[[1,0,2]]]
print(len(lay),'layers')
show(cmp(cut(lay[1:2]),lay[1:2],'end of layer 1'),True)
first=[];dep={'x'};skip={'Cast','Shape','Slice','Gather'}
for n in base.graph.node:
    if any(i in dep for i in n.input): dep.update(n.output);first+=[o for o in n.output if n.op_type not in skip]
    if n.output[0]==lay[1]: break
print(len(first),'values')
for i in range(0,len(first),60): show(cmp(cut(first[i:i+60]),first[i:i+60],f'values {i}'))
show(cmp(base,['mask'],'whole'),True)
