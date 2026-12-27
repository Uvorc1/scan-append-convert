// Checks every reference in the EXE against the reference assemblies of .NET Framework 4.8.
using System; using System.Linq; using System.Collections.Generic; using Mono.Cecil;
class R:BaseAssemblyResolver{ public string D; Dictionary<string,AssemblyDefinition> c=new Dictionary<string,AssemblyDefinition>();
 public override AssemblyDefinition Resolve(AssemblyNameReference n,ReaderParameters p){ AssemblyDefinition a; if(!c.TryGetValue(n.Name,out a)) c[n.Name]=a=AssemblyDefinition.ReadAssembly(System.IO.Path.Combine(D,n.Name+".dll"),new ReaderParameters{AssemblyResolver=this}); return a; }
 public override AssemblyDefinition Resolve(AssemblyNameReference n){ return Resolve(n,null);} }
class A{ static int Main(string[] a){ var r=new R{D=a[1]}; var m=ModuleDefinition.ReadModule(a[0],new ReaderParameters{AssemblyResolver=r}); int n=0,f=0;
 foreach(var x in m.GetMemberReferences()){ n++; object o=null; try{ var me=x as MethodReference; if(me!=null) o=me.Resolve(); else o=((FieldReference)x).Resolve(); }catch(Exception e){ Console.WriteLine(e.Message);} if(o==null){ f++; Console.WriteLine("MISSING "+x.FullName);} }
 foreach(var t in m.GetTypeReferences()){ n++; if(t.Resolve()==null){f++;Console.WriteLine("MISSING "+t.FullName);} }
 Console.WriteLine(n+" references checked, "+f+" missing"); return f; } }
