using System;using System.IO;using System.Linq;using System.Reflection;using System.Runtime.InteropServices;using Microsoft.ML.OnnxRuntime;using Microsoft.ML.OnnxRuntime.Tensors;
unsafe class P{ static int FR=96;static bool nofuse;
 [DllImport("dxgi")] static extern int CreateDXGIFactory2(uint f,ref Guid g,out IntPtr p);
 [DllImport("d3d12")] static extern int D3D12CreateDevice(IntPtr a,int level,ref Guid g,out IntPtr p);
 [DllImport("DirectML")] static extern int DMLCreateDevice(IntPtr d,uint f,ref Guid g,out IntPtr p);
 static void H(int h,string w){if(h<0)throw new Exception(w+" 0x"+h.ToString("X"));}
 static IntPtr dml,queue;
 static void Device(){
  var g=new Guid("1bc6ea02-ef36-464f-bf0c-21ca39e5168a");H(CreateDXGIFactory2(0,ref g,out var f),"factory");
  var ga=new Guid("29038f61-3839-4626-91fd-086879011a05");IntPtr a;H(((delegate* unmanaged[Stdcall]<IntPtr,Guid*,IntPtr*,int>)(*(void***)f)[27])(f,&ga,&a),"warp");
  var gd=new Guid("189819f1-1db6-4b57-be54-1821339b85f7");H(D3D12CreateDevice(a,0xb000,ref gd,out var d),"device");
  var gq=new Guid("0ec870a6-5d7e-4c22-8cfc-5baae07616ed");int* desc=stackalloc int[4]{2,0,0,0};IntPtr q;H(((delegate* unmanaged[Stdcall]<IntPtr,int*,Guid*,IntPtr*,int>)(*(void***)d)[8])(d,desc,&gq,&q),"queue");queue=q;
  var gm=new Guid("6dbd6437-96fd-423f-a98c-ae5e7c2a573f");H(DMLCreateDevice(d,0,ref gm,out dml),"dml");}
 static InferenceSession Open(string m,bool gpu,bool basic){
  var so=new SessionOptions{EnableCpuMemArena=false,EnableMemoryPattern=false};so.AddFreeDimensionOverrideByName("frames",FR);if(basic)so.GraphOptimizationLevel=GraphOptimizationLevel.ORT_DISABLE_ALL;
  if(gpu){if(nofuse)so.AddSessionConfigEntry("ep.dml.disable_graph_fusion","1");
   var nm=typeof(SessionOptions).Assembly.GetType("Microsoft.ML.OnnxRuntime.NativeMethods");const BindingFlags B=BindingFlags.Static|BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
   var fld=nm.GetFields(B).First(x=>x.FieldType.Name=="OrtApi");object api=fld.GetValue(null);IntPtr get=(IntPtr)api.GetType().GetField("GetExecutionProviderApi",B).GetValue(api);
   IntPtr ep;var name=Marshal.StringToHGlobalAnsi("DML");IntPtr st=((delegate* unmanaged[Stdcall]<IntPtr,uint,IntPtr*,IntPtr>)get)(name,24,&ep);if(st!=IntPtr.Zero)throw new Exception("no DML api");
   var h=typeof(SessionOptions).GetProperty("Handle",B).GetValue(so);IntPtr hp=h is SafeHandle s?s.DangerousGetHandle():(IntPtr)h;
   st=((delegate* unmanaged[Stdcall]<IntPtr,IntPtr,IntPtr,IntPtr>)((void**)ep)[1])(hp,dml,queue);if(st!=IntPtr.Zero)throw new Exception("append failed");}
  return new InferenceSession(m,so);}
 static void Main(string[] a){
  Device();Console.WriteLine("device ready");var x=MemoryMarshal.Cast<byte,float>(File.ReadAllBytes("x.bin")).ToArray();
  foreach(var m0 in a){bool basic=m0.StartsWith("raw:");var m=basic?m0[4..]:m0;nofuse=m0.StartsWith("nofuse:");if(nofuse)m=m0[7..];
   try{var c=System.Diagnostics.Stopwatch.StartNew();using var s1=Open(m,false,basic);var im=s1.InputMetadata["x"].Dimensions;bool wh=m.Contains("whole");if(wh)im=new[]{1,FR,4100};im=im.Select(d=>d<1?3:d).ToArray();var rn=new Random(3);var xx=wh?x:Enumerable.Range(0,im.Aggregate(1,(p,q)=>p*q)).Select(_=>(float)(rn.NextDouble()*2-1)).ToArray();var inp=new[]{NamedOnnxValue.CreateFromTensor("x",new DenseTensor<float>(xx,im))};using var r1=s1.Run(inp);var t1=c.Elapsed.TotalSeconds;c.Restart();using var s2=Open(m,true,basic);using var r2=s2.Run(inp);
   Console.WriteLine($"== {m0} cpu {t1:0}s dml {c.Elapsed.TotalSeconds:0}s");var q2=r2.ToDictionary(v=>v.Name,v=>((DenseTensor<float>)v.Value).Buffer.ToArray());int shown=0;
   foreach(var v in r1){var t=(DenseTensor<float>)v.Value;var u=t.Buffer.ToArray();var w=q2[v.Name];double mu=0,mw=0,e=0;for(int i=0;i<u.Length;i++){mu=Math.Max(mu,Math.Abs(u[i]));mw=Math.Max(mw,Math.Abs(w[i]));e=Math.Max(e,Math.Abs(u[i]-w[i]));}
    if(r1.Count<3||!(e<=0.01*Math.Max(1e-6,mu))){if(shown++<14)Console.WriteLine($"   {v.Name} [{string.Join(",",t.Dimensions.ToArray())}] cpu {mu:g4} dml {mw:g4} diff {e:g4}");}}
   Console.WriteLine($"   {shown} of {r1.Count} shown");}catch(Exception ex){Console.WriteLine($"== {m0} {ex.Message}");}}
 }}
