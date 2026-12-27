using System; using System.IO; using System.Collections.Generic; using ScanAnhang;
class T{ static void Main(string[] a){ var s=new List<ScanSeite>{new ScanSeite{JpegPfad=a[0]},new ScanSeite{JpegPfad=a[1],Drehung=90}};
 for(int i=3;i<a.Length;i++){ var z=Path.Combine(a[2],Path.GetFileName(a[i])); try{ PdfAnhang.Anhaengen(a[i],s,z); Console.WriteLine("OK\t"+a[i]); }catch(Exception e){ File.Delete(z); Console.WriteLine("ERR\t"+a[i]+"\t"+e.GetType().Name+" "+e.Message);} } } }
