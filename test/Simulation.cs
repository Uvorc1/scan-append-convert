using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO; using System.Runtime.InteropServices; using System.Threading;
namespace ScanAnhang {
 public static class Simulation { public static string F(string n){ return Environment.GetEnvironmentVariable(n)??""; }
  public static void Einschalten(){ Com.Erzeuger = id => { switch(id){ case "WIA.DeviceManager": return new SMan(); case "Word.Application": if(F("SIM_WORD")=="missing") return null; return new SWord(); } return null; }; } }
 public class SList { readonly object[] a; public SList(params object[] x){a=x;} public int Count{get{return a.Length;}} public object Item(object i){ return a[(int)i-1]; } }
 public class SProp { public int PropertyID{get;set;} object v; public bool Starr; public int SubTypeMax{get;set;} public SProp(int i,object x,int m=0,bool s=false){PropertyID=i;v=x;SubTypeMax=m;Starr=s;} public object Value{get{return v;} set{ if(Starr) throw new COMException("no",unchecked((int)0x80070057)); v=value;}} }
 public class SMan { public SList DeviceInfos{get{ var m=Simulation.F("SIM_SCANNER"); return m=="missing"?new SList():new SList(new SInfo("Webcam",2),new SInfo("Demo Scanner",1),new SInfo("Second Scanner",1)); }} }
 public class SInfo { string n; public int Type{get;set;} public SInfo(string x,int t){n=x;Type=t;} public string DeviceID{get{return n;}} public SList Properties{get{return new SList(new SProp(2,"x"),new SProp(7,n));}} public object Connect(){ return new SDev(); } }
 public class SDev { public SList Properties{get;private set;} public SList Items{get;private set;} public SProp Quelle=new SProp(3088,2);
  public SDev(){ Properties=new SList(new SProp(3086,Simulation.F("SIM_FEEDER")=="1"?3:2),Quelle,new SProp(3096,0)); Items=new SList(new SItem(this)); } }
 public class SItem { SDev d; int n; static int z; public SList Properties{get;private set;} public SItem(SDev x){ d=x; Properties=new SList(new SProp(6146,2),new SProp(6147,75),new SProp(6148,75),new SProp(6149,0,0,true),new SProp(6150,0),new SProp(6151,1,2550),new SProp(6152,1,3500)); }
  public object Transfer(string f){ Thread.Sleep(700); var m=Simulation.F("SIM_SCANNER"); if(m=="busy") throw new COMException("busy",unchecked((int)0x80210006));
   if((int)d.Quelle.Value==1 && ++n>3) throw new COMException("empty",unchecked((int)0x80210003));
   z++; int b=(int)((SProp)Properties.Item(6)).Value,h=(int)((SProp)Properties.Item(7)).Value; return new SBild(z,b,h); } }
 public class SBild { int z,b,h; public SBild(int a,int x,int y){z=a;b=x;h=y;} public void SaveFile(string p){ using(var i=new Bitmap(b,h,System.Drawing.Imaging.PixelFormat.Format24bppRgb)) using(var g=Graphics.FromImage(i)) using(var f=new Font("Open Sans",120,GraphicsUnit.Pixel)){ g.Clear(Color.White); g.DrawString("Beispielseite "+z,f,Brushes.Black,200,250); for(int y=600;y<2600;y+=110) g.FillRectangle(Brushes.Gray,200,y,1200+(y*37)%800,34); i.Save(p,System.Drawing.Imaging.ImageFormat.Bmp);} } }
 public class SWord { public bool Visible{get;set;} public int DisplayAlerts{get;set;} public int AutomationSecurity{get;set;} public string Version{get{return "Simulation";}} public object Documents{get{return new SDocs();}} public void Quit(){ Console.WriteLine("Word closed"); } }
 public class SDocs { public object Open(object p,object a,object r,object z,object k){ if(Simulation.F("SIM_WORD")=="broken") throw new COMException("broken",unchecked((int)0x800A1436)); Console.WriteLine("Word opens "+p); return new SDok{P=(string)p}; } }
 public class SAll { public static void L(string s){ Console.WriteLine("  Word: "+s); } }
 public class SRange:SAll { public void Collapse(int d){L("Collapse "+d);} public void InsertBreak(int t){L("InsertBreak "+t);} public object Style{get{return 0;} set{L("Style "+value);}} public object ListFormat{get{return new SListF();}} public void Delete(){L("Delete");} }
 public class SListF:SAll { public void RemoveNumbers(){L("RemoveNumbers");} }
 public class SHF:SAll { public bool LinkToPrevious{get{return true;} set{L("LinkToPrevious "+value);}} public object Range{get{return new SRange();}} }
 public class SPage:SAll { public float PageWidth{get;set;} public float PageHeight{get;set;} }
 public class SSec:SAll { public object Range{get{return new SRange();}} public SList Headers{get{return new SList(new SHF(),new SHF(),new SHF());}} public SList Footers{get{return Headers;}} public object PageSetup{get{return new SPage();}} }
 public class SSecs { public object Last{get{return new SSec();}} }
 public class SWrap { public int Type{get;set;} }
 public class SShape { public object WrapFormat{get{return new SWrap();}} public int RelativeHorizontalPosition{get;set;} public int RelativeVerticalPosition{get;set;} public float Left{get;set;} public float Top{get;set;} }
 public class SShapes:SAll { public SDok D; public object AddPicture(string f,bool l,bool s,float x,float y,float b,float h,object a){ L("AddPicture "+b+"x"+h); D.Bilder.Add(f); return new SShape(); } }
 public class SDok { public string P; public List<string> Bilder=new List<string>(); public bool Saved{get;set;} public void Close(){} public object Content{get{return new SRange();}} public object Sections{get{return new SSecs();}} public object Shapes{get{return new SShapes{D=this};}}
  static void R(string c,string a){ Process.Start(new ProcessStartInfo(c,a){UseShellExecute=false}).WaitForExit(); }
  public void ExportAsFixedFormat(string z,int f){ string o=Path.GetDirectoryName(P),q=Path.ChangeExtension(P,".pdf"); R("soffice","--headless --convert-to pdf --outdir \""+o+"\" \""+P+"\"");
   if(Bilder.Count>0){ R("convert","\""+string.Join("\" \"",Bilder.ToArray())+"\" -page A4 \""+o+"/b.pdf\""); R("qpdf","--empty --pages \""+q+"\" \""+o+"/b.pdf\" -- \""+z+"\""); }
   else if(Simulation.F("SIM_PDF")!="") { R("qpdf","--encrypt a b 256 -- \""+q+"\" \""+z+"\""); } else File.Move(q,z); } }
}
