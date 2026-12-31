import onnx,numpy as np,zipfile,time,soundfile as sf
z=zipfile.ZipFile('strings.ckpt');r=z.infolist()[0].filename.split('/')[0]
open('instrument-weights.bin','wb').write(b''.join(z.read(f'{r}/data/{i}') for i in range(699)))
x=sf.read('tests/strings-sax.flac',dtype='float32')[0].T[:,:440832];x=np.pad(x,((0,0),(0,440832-x.shape[1])))
w=np.hanning(2049)[:-1];p=np.pad(x,((0,0),(1024,1024)),mode='reflect')
S=np.stack([np.fft.rfft(np.stack([c[i*512:i*512+2048]*w for i in range(862)])) for c in p]) # 2 t f
X=np.stack([S[0].real,S[0].imag,S[1].real,S[1].imag],-1).reshape(1,862,4100).astype('f4')
base=onnx.load('BandApart/Assets/instrument.onnx',load_external_data=False)
X.tofile('x.bin')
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
lay=[n.output[0] for n in base.graph.node if n.op_type=='Transpose' and [list(a.ints) for a in n.attribute if a.name=='perm']==[[1,0,2]]]
first=[];dep={'x'};skip={'Cast','Shape','Slice','Gather'}
for n in base.graph.node:
    if any(i in dep for i in n.input):
        dep.update(n.output)
        if n.op_type not in skip: first+=list(n.output)
    if n.output[0]==lay[1]: break
f=open('names.txt','w')
def save(m,n): onnx.save(m,n+'.onnx');f.write(n+'.onnx\n')
save(cut(lay[:1]),'layer0');save(cut(lay[1:2]),'layer1')
for i in range(0,len(first),60): save(cut(first[i:i+60]),f'v{i}')
save(base,'whole')
for n in base.graph.node:
    for o in n.output:
        if o in first: print(o,n.op_type,list(n.input))
