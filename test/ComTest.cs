using System; using ScanAnhang;
class C{ static void Main(){ Console.WriteLine(Com.ImHintergrund(()=>{
 object d=Com.Neu("Scripting.Dictionary"); Com.Rufe(d,"Add","a",7); Com.Rufe(d,"Add",1,"one");
 string r="Count "+Com.Hole(d,"Count")+" Item(a) "+Com.Hole(d,"Item","a")+" Item(1) "+Com.Hole(d,"Item",1);
 Com.Setze(d,"CompareMode",0==1?1:0); 
 object f=Com.Neu("Scripting.FileSystemObject"); 
 try{ Com.Rufe(f,"GetFile","C:\\missing.txt"); }catch(System.Runtime.InteropServices.COMException e){ r+=" COMException "+e.ErrorCode.ToString("X"); }catch(Exception e){ r+=" "+e.GetType().Name+" "+e.HResult.ToString("X"); }
 r+=" missing="+(Com.Neu("Does.NotExist")==null); Com.Frei(d); return r; }).Result); } }
