using System; using System.IO; using ScanAnhang;
class N{ static void Main(){ Directory.CreateDirectory("/tmp/nt"); File.WriteAllText("/tmp/nt/Exists.pdf",""); 
 foreach(var w in new[]{null,""," . ","Invoice May","Invoice.pdf","27/12: a?","Exists","exists.PDF.","con","Version 1.5"}) Console.WriteLine("["+w+"] -> "+Path.GetFileName(Ablauf.FreierName("/tmp/nt/Letter.docx",w))); } }