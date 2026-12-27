using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ScanAnhang
{
    /// <summary>A scanned page as a JPEG file, rotation in degrees clockwise.</summary>
    public sealed class ScanSeite
    {
        public string JpegPfad;
        public int Drehung;
    }

    public sealed class PdfFehler : Exception
    {
        public PdfFehler(string text) : base(text) { }
    }

    /// <summary>
    /// Appends JPEG images to an existing PDF as full A4 pages.
    /// Method: "incremental update" (PDF standard, section 7.5.6). The existing content
    /// is kept byte for byte; new objects and a new cross-reference section follow it.
    /// </summary>
    public static class PdfAnhang
    {
        const double A4Kurz = 595.28, A4Lang = 841.89;

        public static void Anhaengen(string quelle, IList<ScanSeite> seiten, string ziel)
        {
            byte[] daten = Lesen(quelle);
            var pdf = new PdfLeser(daten);
            PdfRef wurzelRef = pdf.SeitenWurzelRef;
            PdfDict wurzel = pdf.SeitenWurzel;
            int bisher = pdf.SeitenZahl;

            var kids = new List<object>((List<object>)pdf.Aufloesen(wurzel["/Kids"]));
            int nr = pdf.NaechsteNummer;
            var eintraege = new SortedDictionary<int, KeyValuePair<long, int>>();

            using (var aus = new FileStream(ziel, FileMode.Create, FileAccess.Write))
            {
                aus.Write(daten, 0, daten.Length);
                Text(aus, "\n");

                foreach (ScanSeite s in seiten)
                {
                    byte[] jpeg = Lesen(s.JpegPfad);
                    JpegInfo info = JpegInfo.Lesen(jpeg);
                    int bildNr = nr++, inhaltNr = nr++, seiteNr = nr++;

                    bool quer = info.Breite > info.Hoehe;
                    double pb = quer ? A4Lang : A4Kurz, ph = quer ? A4Kurz : A4Lang;
                    double f = Math.Min(pb / info.Breite, ph / info.Hoehe);
                    double b = info.Breite * f, h = info.Hoehe * f;

                    eintraege[bildNr] = Eintrag(aus, 0);
                    Text(aus, bildNr + " 0 obj\n<</Type/XObject/Subtype/Image/Width " + info.Breite + "/Height " + info.Hoehe +
                        "/ColorSpace/" + (info.Kanaele == 1 ? "DeviceGray" : "DeviceRGB") +
                        "/BitsPerComponent 8/Filter/DCTDecode/Length " + jpeg.Length + ">>\nstream\n");
                    aus.Write(jpeg, 0, jpeg.Length);
                    Text(aus, "\nendstream\nendobj\n");

                    string inhalt = "q " + Z(b) + " 0 0 " + Z(h) + " " + Z((pb - b) / 2) + " " + Z((ph - h) / 2) + " cm /Im0 Do Q";
                    eintraege[inhaltNr] = Eintrag(aus, 0);
                    Text(aus, inhaltNr + " 0 obj\n<</Length " + inhalt.Length + ">>\nstream\n" + inhalt + "\nendstream\nendobj\n");

                    int drehung = ((s.Drehung % 360) + 360) % 360;
                    string kasten = "[0 0 " + Z(pb) + " " + Z(ph) + "]";
                    eintraege[seiteNr] = Eintrag(aus, 0);
                    Text(aus, seiteNr + " 0 obj\n<</Type/Page/Parent " + wurzelRef + "/MediaBox" + kasten + "/CropBox" + kasten +
                        "/Rotate " + drehung + "/Resources<</XObject<</Im0 " + bildNr + " 0 R>>>>/Contents " + inhaltNr + " 0 R>>\nendobj\n");
                    kids.Add(new PdfRef(seiteNr, 0));
                }

                var neu = new PdfDict(wurzel);
                neu["/Kids"] = kids;
                neu["/Count"] = new PdfRoh((bisher + seiten.Count).ToString(CultureInfo.InvariantCulture));
                eintraege[wurzelRef.Nummer] = Eintrag(aus, wurzelRef.Generation);
                Text(aus, wurzelRef.Nummer + " " + wurzelRef.Generation + " obj\n" + PdfDict.AlsText(neu) + "\nendobj\n");

                Verzeichnis(aus, pdf, eintraege, nr);
            }

            // Self-check: read the file again before anyone gets it.
            int nachher = new PdfLeser(Lesen(ziel)).SeitenZahl;
            if (nachher != bisher + seiten.Count)
                throw new PdfFehler("Selbstprüfung: " + nachher + " statt " + (bisher + seiten.Count) + " Seiten.");
        }

        /// <summary>Also reads files that Word or a virus scanner still holds open for a moment.</summary>
        public static byte[] Lesen(string pfad)
        {
            for (int versuch = 1; ; versuch++)
            {
                try
                {
                    using (var ein = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var ms = new MemoryStream()) { ein.CopyTo(ms); return ms.ToArray(); }
                }
                catch (IOException) { if (versuch == 20) throw; }
                System.Threading.Thread.Sleep(500);
            }
        }

        static void Verzeichnis(Stream aus, PdfLeser pdf, SortedDictionary<int, KeyValuePair<long, int>> eintraege, int nr)
        {
            long start = aus.Position;
            var kopf = new PdfDict();
            foreach (string k in new[] { "/Root", "/Info", "/ID" })
                if (pdf.Trailer.Hat(k)) kopf[k] = pdf.Trailer[k];
            kopf["/Prev"] = new PdfRoh(pdf.StartXref.ToString(CultureInfo.InvariantCulture));

            if (pdf.NutztXrefStrom)
            {
                eintraege[nr] = new KeyValuePair<long, int>(start, 0);
                kopf["/Type"] = new PdfRoh("/XRef");
                kopf["/Size"] = new PdfRoh((nr + 1).ToString());
                kopf["/W"] = new PdfRoh("[1 4 2]");
            }
            else kopf["/Size"] = new PdfRoh(nr.ToString());

            // Group consecutive numbers into sections
            var abschnitte = new List<List<int>>();
            foreach (int n in eintraege.Keys)
            {
                if (abschnitte.Count == 0 || Letzte(abschnitte)[Letzte(abschnitte).Count - 1] != n - 1) abschnitte.Add(new List<int>());
                Letzte(abschnitte).Add(n);
            }

            if (pdf.NutztXrefStrom)
            {
                var index = new StringBuilder("[");
                var ms = new MemoryStream();
                foreach (var a in abschnitte)
                {
                    index.Append(a[0]).Append(' ').Append(a.Count).Append(' ');
                    foreach (int n in a)
                    {
                        long o = eintraege[n].Key; int g = eintraege[n].Value;
                        ms.Write(new[] { (byte)1, (byte)(o >> 24), (byte)(o >> 16), (byte)(o >> 8), (byte)o, (byte)(g >> 8), (byte)g }, 0, 7);
                    }
                }
                kopf["/Index"] = new PdfRoh(index.ToString().TrimEnd() + "]");
                kopf["/Length"] = new PdfRoh(ms.Length.ToString());
                Text(aus, nr + " 0 obj\n" + PdfDict.AlsText(kopf) + "\nstream\n");
                ms.WriteTo(aus);
                Text(aus, "\nendstream\nendobj\n");
            }
            else
            {
                Text(aus, "xref\n");
                foreach (var a in abschnitte)
                {
                    Text(aus, a[0] + " " + a.Count + "\n");
                    foreach (int n in a)
                        Text(aus, eintraege[n].Key.ToString("D10") + " " + eintraege[n].Value.ToString("D5") + " n\r\n");
                }
                Text(aus, "trailer\n" + PdfDict.AlsText(kopf) + "\n");
            }
            Text(aus, "startxref\n" + start + "\n%%EOF\n");
        }

        static List<int> Letzte(List<List<int>> l) { return l[l.Count - 1]; }
        static KeyValuePair<long, int> Eintrag(Stream s, int gen) { return new KeyValuePair<long, int>(s.Position, gen); }
        static string Z(double d) { return d.ToString("0.###", CultureInfo.InvariantCulture); }
        static void Text(Stream s, string t) { byte[] b = PdfLeser.Latin1.GetBytes(t); s.Write(b, 0, b.Length); }
    }

    public struct JpegInfo
    {
        public int Breite, Hoehe, Kanaele;

        public static JpegInfo Lesen(byte[] d)
        {
            int p = 2;
            while (p + 9 < d.Length)
            {
                if (d[p] != 0xFF) { p++; continue; }
                int m = d[p + 1];
                if (m == 0xFF) { p++; continue; }
                if (m >= 0xC0 && m <= 0xCF && m != 0xC4 && m != 0xC8 && m != 0xCC)
                    return new JpegInfo { Hoehe = d[p + 5] << 8 | d[p + 6], Breite = d[p + 7] << 8 | d[p + 8], Kanaele = d[p + 9] };
                p += (m == 0x01 || (m >= 0xD0 && m <= 0xD8)) ? 2 : 2 + (d[p + 2] << 8 | d[p + 3]);
            }
            throw new PdfFehler("Das Bild ist keine gültige JPEG-Datei.");
        }
    }

    // ------------------------------------------------------------------ Basic PDF objects

    public sealed class PdfRef
    {
        public readonly int Nummer, Generation;
        public PdfRef(int n, int g) { Nummer = n; Generation = g; }
        public override string ToString() { return Nummer + " " + Generation + " R"; }
    }

    /// <summary>Number, name, string etc. exactly as written in the file.</summary>
    public sealed class PdfRoh
    {
        public readonly string Text;
        public PdfRoh(string t) { Text = t; }
        public override string ToString() { return Text; }
    }

    public sealed class PdfDict
    {
        readonly List<string> reihenfolge = new List<string>();
        readonly Dictionary<string, object> werte = new Dictionary<string, object>();
        public PdfDict() { }
        public PdfDict(PdfDict d) { foreach (string k in d.reihenfolge) this[k] = d[k]; }
        public bool Hat(string k) { return werte.ContainsKey(k); }
        public object this[string k]
        {
            get { object o; return werte.TryGetValue(k, out o) ? o : null; }
            set { if (!werte.ContainsKey(k)) reihenfolge.Add(k); werte[k] = value; }
        }

        public static string AlsText(object o)
        {
            var d = o as PdfDict;
            if (d != null)
            {
                var sb = new StringBuilder("<<");
                foreach (string k in d.reihenfolge) sb.Append(k).Append(' ').Append(AlsText(d[k])).Append(' ');
                return sb.Append(">>").ToString();
            }
            var l = o as List<object>;
            if (l != null)
            {
                var sb = new StringBuilder("[");
                foreach (object e in l) sb.Append(AlsText(e)).Append(' ');
                return sb.Append("]").ToString();
            }
            return o == null ? "null" : o.ToString();
        }
    }

    /// <summary>Reads just as much PDF as is needed to append pages.</summary>
    public sealed class PdfLeser
    {
        public static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        struct Ort { public int Typ; public long A; public int B; }   // Type 1: at offset A, type 2: in object stream A

        readonly byte[] d;
        readonly Dictionary<int, Ort> orte = new Dictionary<int, Ort>();
        readonly Dictionary<int, Dictionary<int, object>> stroeme = new Dictionary<int, Dictionary<int, object>>();

        public PdfDict Trailer { get; private set; }
        public long StartXref { get; private set; }
        public bool NutztXrefStrom { get; private set; }
        public PdfRef SeitenWurzelRef { get; private set; }
        public PdfDict SeitenWurzel { get; private set; }
        public int SeitenZahl { get; private set; }

        public int NaechsteNummer
        {
            get
            {
                int max = Ganz(Trailer["/Size"]);
                foreach (int n in orte.Keys) if (n >= max) max = n + 1;
                return max;
            }
        }

        public PdfLeser(byte[] daten)
        {
            d = daten;
            int s = LetztesVorkommen("startxref");
            if (s < 0) throw new PdfFehler("startxref fehlt.");
            int p = s + 9;
            StartXref = long.Parse(Wort(ref p), CultureInfo.InvariantCulture);

            var gesehen = new HashSet<long>();
            long pos = StartXref;
            bool erster = true;
            while (pos >= 0 && gesehen.Add(pos))
            {
                PdfDict t = Abschnitt(pos, erster);
                if (erster) { Trailer = t; erster = false; }
                pos = t.Hat("/Prev") ? Ganz(t["/Prev"]) : -1;
            }
            if (Trailer.Hat("/Encrypt")) throw new PdfFehler("Die PDF ist verschlüsselt.");

            var katalog = Aufloesen(Trailer["/Root"]) as PdfDict;
            if (katalog == null) throw new PdfFehler("Katalog fehlt.");
            SeitenWurzelRef = katalog["/Pages"] as PdfRef;
            SeitenWurzel = Aufloesen(SeitenWurzelRef) as PdfDict;
            if (SeitenWurzel == null || !(Aufloesen(SeitenWurzel["/Kids"]) is List<object>)) throw new PdfFehler("Seitenbaum fehlt.");
            SeitenZahl = Ganz(Aufloesen(SeitenWurzel["/Count"]));
        }

        public object Aufloesen(object o)
        {
            for (int i = 0; i < 20 && o is PdfRef; i++) o = Objekt(((PdfRef)o).Nummer);
            return o;
        }

        // ---------------------------------------------------------- Cross-reference table

        PdfDict Abschnitt(long pos, bool erster)
        {
            int p = Position(pos);
            Leer(ref p);
            if (!Beginnt(p, "xref"))
            {
                if (erster) NutztXrefStrom = true;
                return XrefStrom(p, null);
            }
            p += 4;
            var frei = new HashSet<int>();
            while (true)
            {
                Leer(ref p);
                if (Beginnt(p, "trailer")) { p += 7; break; }
                int von = Zahl(ref p), anzahl = Zahl(ref p);
                for (int i = 0; i < anzahl; i++)
                {
                    long o = long.Parse(Wort(ref p), CultureInfo.InvariantCulture);
                    int g = Zahl(ref p);
                    bool belegt = Wort(ref p) == "n";
                    if (orte.ContainsKey(von + i)) continue;
                    orte[von + i] = new Ort { Typ = belegt ? 1 : 0, A = o, B = g };
                    if (!belegt) frei.Add(von + i);
                }
            }
            var t = Wert(ref p) as PdfDict;
            if (t == null) throw new PdfFehler("Trailer fehlt.");
            // Word writes a second index for objects that the table lists as free.
            if (t.Hat("/XRefStm")) { int q = Position(Ganz(t["/XRefStm"])); Leer(ref q); XrefStrom(q, frei); }
            return t;
        }

        PdfDict XrefStrom(int p, HashSet<int> ersetzbar)
        {
            PdfDict kopf; byte[] s = Strom(p, out kopf);
            var w = (List<object>)kopf["/W"];
            int w0 = Ganz(w[0]), w1 = Ganz(w[1]), w2 = Ganz(w[2]);
            var index = kopf["/Index"] as List<object> ?? new List<object> { new PdfRoh("0"), kopf["/Size"] };
            int q = 0;
            for (int k = 0; k + 1 < index.Count; k += 2)
            {
                int von = Ganz(index[k]), anzahl = Ganz(index[k + 1]);
                for (int i = 0; i < anzahl && q + w0 + w1 + w2 <= s.Length; i++)
                {
                    int typ = w0 == 0 ? 1 : (int)Feld(s, ref q, w0);
                    long a = Feld(s, ref q, w1);
                    int b = (int)Feld(s, ref q, w2);
                    int n = von + i;
                    if (!orte.ContainsKey(n) || (ersetzbar != null && ersetzbar.Contains(n)))
                        orte[n] = new Ort { Typ = typ, A = a, B = b };
                }
            }
            return kopf;
        }

        static long Feld(byte[] s, ref int q, int breite)
        {
            long v = 0;
            for (int i = 0; i < breite; i++) v = v << 8 | s[q++];
            return v;
        }

        // ---------------------------------------------------------- Objects

        object Objekt(int nr)
        {
            Ort o;
            if (!orte.TryGetValue(nr, out o)) return null;
            if (o.Typ == 1)
            {
                int p = Position(o.A);
                if (Zahl(ref p) != nr) throw new PdfFehler("Objekt " + nr + " steht nicht an seiner Position.");
                Zahl(ref p);
                if (Wort(ref p) != "obj") throw new PdfFehler("Objekt " + nr + " ist beschädigt.");
                return Wert(ref p);
            }
            if (o.Typ == 2)
            {
                Dictionary<int, object> inhalt;
                if (!stroeme.TryGetValue((int)o.A, out inhalt)) stroeme[(int)o.A] = inhalt = ObjektStrom((int)o.A);
                object wert;
                return inhalt.TryGetValue(nr, out wert) ? wert : null;
            }
            return null;
        }

        Dictionary<int, object> ObjektStrom(int nr)
        {
            Ort o = orte[nr];
            if (o.Typ != 1) throw new PdfFehler("Objektstrom fehlt.");
            PdfDict kopf; byte[] s = Strom(Position(o.A), out kopf);
            var teil = new PdfLeser(s, true);
            int anzahl = Ganz(Aufloesen(kopf["/N"])), erst = Ganz(Aufloesen(kopf["/First"])), p = 0;
            var erg = new Dictionary<int, object>();
            for (int i = 0; i < anzahl; i++)
            {
                int n = teil.Zahl(ref p), q = erst + teil.Zahl(ref p);
                erg[n] = teil.Wert(ref q);
            }
            return erg;
        }

        PdfLeser(byte[] teil, bool nurZerlegen) { d = teil; }

        byte[] Strom(int p, out PdfDict kopf)
        {
            Zahl(ref p); Zahl(ref p);
            if (Wort(ref p) != "obj") throw new PdfFehler("Datenstrom fehlt.");
            kopf = Wert(ref p) as PdfDict;
            Leer(ref p);
            if (kopf == null || !Beginnt(p, "stream")) throw new PdfFehler("Datenstrom fehlt.");
            p += 6;
            if (p < d.Length && d[p] == 13) p++;
            if (p < d.Length && d[p] == 10) p++;
            int laenge = Ganz(Aufloesen(kopf["/Length"]));
            if (laenge < 0 || p + laenge > d.Length) throw new PdfFehler("Datenstrom ist abgeschnitten.");

            object filter = Aufloesen(kopf["/Filter"]);
            var fl = filter as List<object>;
            if (fl != null && fl.Count <= 1) filter = fl.Count == 0 ? null : fl[0];
            if (filter == null) { var r = new byte[laenge]; Array.Copy(d, p, r, 0, laenge); return r; }
            if (filter.ToString() != "/FlateDecode") throw new PdfFehler("Unbekannte Komprimierung: " + PdfDict.AlsText(filter));

            var aus = new MemoryStream();
            using (var ein = new DeflateStream(new MemoryStream(d, p + 2, laenge - 2), CompressionMode.Decompress)) ein.CopyTo(aus);
            byte[] roh = aus.ToArray();
            object pa = Aufloesen(kopf["/DecodeParms"]);
            var pl = pa as List<object>;
            if (pl != null) pa = pl.Count > 0 ? Aufloesen(pl[0]) : null;
            var parms = pa as PdfDict;
            if (parms == null || !parms.Hat("/Predictor") || Ganz(parms["/Predictor"]) < 10) return roh;
            return PngZurueck(roh, parms.Hat("/Columns") ? Ganz(parms["/Columns"]) : 1);
        }

        static byte[] PngZurueck(byte[] roh, int spalten)
        {
            int zeilen = roh.Length / (spalten + 1);
            var aus = new byte[zeilen * spalten];
            for (int z = 0; z < zeilen; z++)
            {
                int art = roh[z * (spalten + 1)];
                for (int i = 0; i < spalten; i++)
                {
                    int x = roh[z * (spalten + 1) + 1 + i];
                    int links = i > 0 ? aus[z * spalten + i - 1] : 0;
                    int oben = z > 0 ? aus[(z - 1) * spalten + i] : 0;
                    int lo = i > 0 && z > 0 ? aus[(z - 1) * spalten + i - 1] : 0;
                    int v = 0;
                    if (art == 1) v = links;
                    else if (art == 2) v = oben;
                    else if (art == 3) v = (links + oben) / 2;
                    else if (art == 4)
                    {
                        int e = links + oben - lo, a = Math.Abs(e - links), b = Math.Abs(e - oben), c = Math.Abs(e - lo);
                        v = a <= b && a <= c ? links : b <= c ? oben : lo;
                    }
                    aus[z * spalten + i] = (byte)(x + v);
                }
            }
            return aus;
        }

        // ---------------------------------------------------------- Parsing

        object Wert(ref int p)
        {
            Leer(ref p);
            if (p >= d.Length) throw new PdfFehler("Unerwartetes Ende der PDF.");
            byte c = d[p];
            if (c == '<' && p + 1 < d.Length && d[p + 1] == '<')
            {
                p += 2;
                var dict = new PdfDict();
                while (true)
                {
                    Leer(ref p);
                    if (Beginnt(p, ">>")) { p += 2; return dict; }
                    if (p >= d.Length || d[p] != '/') throw new PdfFehler("Beschädigtes Wörterbuch.");
                    string k = Name(ref p);
                    dict[k] = Wert(ref p);
                }
            }
            if (c == '[')
            {
                p++;
                var liste = new List<object>();
                while (true)
                {
                    Leer(ref p);
                    if (p < d.Length && d[p] == ']') { p++; return liste; }
                    liste.Add(Wert(ref p));
                }
            }
            if (c == '/') return new PdfRoh(Name(ref p));
            if (c == '(' || c == '<')
            {
                int start = p, tiefe = 0;
                for (; p < d.Length; p++)
                {
                    if (c == '<') { if (d[p] == '>') { p++; break; } continue; }
                    if (d[p] == '\\') { p++; continue; }
                    if (d[p] == '(') tiefe++;
                    if (d[p] == ')' && --tiefe == 0) { p++; break; }
                }
                return new PdfRoh(Latin1.GetString(d, start, Math.Min(p, d.Length) - start));
            }
            string w = Wort(ref p);
            if (w.Length == 0) throw new PdfFehler("Unerwartetes Zeichen in der PDF.");
            int nr, gen, q = p;
            if (int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out nr) &&
                int.TryParse(Wort(ref q), NumberStyles.None, CultureInfo.InvariantCulture, out gen) && Wort(ref q) == "R")
            { p = q; return new PdfRef(nr, gen); }
            return new PdfRoh(w);
        }

        string Name(ref int p)
        {
            int start = p++;
            while (p < d.Length && !IstLeer(d[p]) && !IstTrenner(d[p])) p++;
            return Latin1.GetString(d, start, p - start);
        }

        string Wort(ref int p)
        {
            Leer(ref p);
            int start = p;
            while (p < d.Length && !IstLeer(d[p]) && !IstTrenner(d[p])) p++;
            return Latin1.GetString(d, start, p - start);
        }

        int Zahl(ref int p)
        {
            int z;
            string w = Wort(ref p);
            if (!int.TryParse(w, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out z)) throw new PdfFehler("Zahl erwartet, gefunden: " + w);
            return z;
        }

        static int Ganz(object o)
        {
            int z;
            if (o == null || !int.TryParse(o.ToString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out z)) throw new PdfFehler("Zahl fehlt in der PDF.");
            return z;
        }

        int Position(long p)
        {
            if (p < 0 || p >= d.Length) throw new PdfFehler("Position außerhalb der PDF.");
            return (int)p;
        }

        void Leer(ref int p)
        {
            while (p < d.Length)
            {
                if (IstLeer(d[p])) p++;
                else if (d[p] == '%') while (p < d.Length && d[p] != 10 && d[p] != 13) p++;
                else break;
            }
        }

        static bool IstLeer(byte b) { return b == 32 || b == 10 || b == 13 || b == 9 || b == 12 || b == 0; }
        static bool IstTrenner(byte b) { return b == '(' || b == ')' || b == '<' || b == '>' || b == '[' || b == ']' || b == '/' || b == '%' || b == '{' || b == '}'; }

        bool Beginnt(int p, string t)
        {
            if (p + t.Length > d.Length) return false;
            for (int i = 0; i < t.Length; i++) if (d[p + i] != t[i]) return false;
            return true;
        }

        int LetztesVorkommen(string t)
        {
            for (int p = d.Length - t.Length; p >= 0; p--) if (Beginnt(p, t)) return p;
            return -1;
        }
    }
}
