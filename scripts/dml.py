import onnx,numpy as np,zipfile,time,soundfile as sf
z=zipfile.ZipFile('strings.ckpt');r=z.infolist()[0].filename.split('/')[0]
open('instrument-weights.bin','wb').write(b''.join(z.read(f'{r}/data/{i}') for i in range(699)))
x=sf.read('tests/strings-sax.flac',dtype='float32')[0].T[:,:440832];x=np.pad(x,((0,0),(0,440832-x.shape[1])))
w=np.hanning(2049)[:-1];p=np.pad(x,((0,0),(1024,1024)),mode='reflect')
S=np.stack([np.fft.rfft(np.stack([c[i*512:i*512+2048]*w for i in range(862)])) for c in p]) # 2 t f
X=np.stack([S[0].real,S[0].imag,S[1].real,S[1].imag],-1).reshape(1,862,4100).astype('f4')
X=X[:,200:296];X.tofile('x.bin')
