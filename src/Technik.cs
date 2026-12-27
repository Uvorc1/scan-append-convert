using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace ScanAnhang
{
    /// <summary>Error with a text that can be understood without technical knowledge.</summary>
    public sealed class Hinweis : Exception
    {
        public Hinweis(string text, Exception ursache = null) : base(text, ursache) { }
    }

    public static class Protokoll
    {
        public static readonly string Ordner = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScanAnhang");
        public static readonly string Datei = Path.Combine(Ordner, "Protokoll.txt");
        static readonly object sperre = new object();

        public static void Schreibe(string text)
        {
            try
            {
                lock (sperre)
                {
                    Directory.CreateDirectory(Ordner);
                    if (File.Exists(Datei) && new FileInfo(Datei).Length > 500000) File.Delete(Datei);
                    File.AppendAllText(Datei, DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + "  " + text + Environment.NewLine);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static void Fehler(string wobei, Exception e)
        {
            for (; e != null; e = e.InnerException)
                Schreibe("FEHLER " + wobei + ": " + e.GetType().Name + " 0x" + e.HResult.ToString("X8") + " " + e.Message);
        }
    }

    /// <summary>Late-bound access to COM objects (scanner, Word).</summary>
    public static class Com
    {
        public static Func<string, object> Erzeuger = progId =>
        {
            Type t = Type.GetTypeFromProgID(progId);
            return t == null ? null : Activator.CreateInstance(t);
        };

        public static object Neu(string progId) { return Erzeuger(progId); }

        public static object Hole(object o, string name, params object[] args)
        { return Aufruf(o, name, BindingFlags.GetProperty | (args.Length > 0 ? BindingFlags.InvokeMethod : 0), args); }

        public static void Setze(object o, string name, object wert) { Aufruf(o, name, BindingFlags.SetProperty, new[] { wert }); }

        public static object Rufe(object o, string name, params object[] args) { return Aufruf(o, name, BindingFlags.InvokeMethod, args); }

        static object Aufruf(object o, string name, BindingFlags art, object[] args)
        {
            try { return o.GetType().InvokeMember(name, art, null, o, args); }
            catch (TargetInvocationException e) { if (e.InnerException != null) throw e.InnerException; throw; }
        }

        public static void Frei(object o)
        {
            try { if (o != null && Marshal.IsComObject(o)) Marshal.FinalReleaseComObject(o); } catch (Exception) { }
        }

        /// <summary>Runs work in its own STA thread so that the window stays responsive.</summary>
        public static Task<T> ImHintergrund<T>(Func<T> arbeit)
        {
            var fertig = new TaskCompletionSource<T>();
            var thread = new Thread(() =>
            {
                try
                {
                    WarteFilter.Einschalten();
                    fertig.SetResult(arbeit());
                }
                catch (Exception e) { fertig.SetException(e); }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return fertig.Task;
        }
    }

    /// <summary>Word rejects calls while it is busy. This filter retries them.</summary>
    [ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOleMessageFilter
    {
        [PreserveSig] int HandleInComingCall(int art, IntPtr task, int ticks, IntPtr info);
        [PreserveSig] int RetryRejectedCall(IntPtr task, int ticks, int grund);
        [PreserveSig] int MessagePending(IntPtr task, int ticks, int art);
    }

    sealed class WarteFilter : IOleMessageFilter
    {
        [DllImport("ole32.dll")] static extern int CoRegisterMessageFilter(IOleMessageFilter neu, out IOleMessageFilter alt);

        public static void Einschalten()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            IOleMessageFilter alt;
            CoRegisterMessageFilter(new WarteFilter(), out alt);
        }

        int IOleMessageFilter.HandleInComingCall(int art, IntPtr task, int ticks, IntPtr info) { return 0; }
        int IOleMessageFilter.RetryRejectedCall(IntPtr task, int ticks, int grund) { return ticks < 60000 ? 250 : -1; }
        int IOleMessageFilter.MessagePending(IntPtr task, int ticks, int art) { return 2; }
    }

    // ------------------------------------------------------------------ Scanner

    public sealed class ScannerInfo
    {
        public string Id, Name;
        public bool HatEinzug;
        public override string ToString() { return Name; }
    }

    /// <summary>Scanning through WIA, the same interface as Windows Fax and Scan.</summary>
    public static class Scanner
    {
        const string Bmp = "{B96B3CAB-0728-11D3-9D7B-0000F81EF32E}";
        const int KeinPapier = unchecked((int)0x80210003);

        public static List<ScannerInfo> Suchen()
        {
            var liste = new List<ScannerInfo>();
            foreach (object info in Geraete())
            {
                var s = new ScannerInfo { Id = (string)Com.Hole(info, "DeviceID"), Name = "Scanner" };
                object name = Eigenschaft(info, 7);
                if (name != null) s.Name = Convert.ToString(Com.Hole(name, "Value"));
                try
                {
                    object geraet = Com.Rufe(info, "Connect");
                    object kann = Eigenschaft(geraet, 3086);
                    int bits = kann == null ? 0 : Convert.ToInt32(Com.Hole(kann, "Value"));
                    s.HatEinzug = (bits & 1) != 0;
                    Protokoll.Schreibe("Scanner gefunden: " + s.Name + ", Fähigkeiten " + bits);
                    Com.Frei(geraet);
                }
                catch (Exception e) { Protokoll.Fehler("Verbindung zu " + s.Name, e); }
                liste.Add(s);
            }
            return liste;
        }

        static List<object> Geraete()
        {
            var liste = new List<object>();
            object verwaltung = Com.Neu("WIA.DeviceManager");
            if (verwaltung == null) throw new Hinweis("Die Scan-Funktion von Windows fehlt auf diesem Computer.");
            object infos = Com.Hole(verwaltung, "DeviceInfos");
            int n = Convert.ToInt32(Com.Hole(infos, "Count"));
            for (int i = 1; i <= n; i++)
            {
                object info = Com.Hole(infos, "Item", i);
                if (Convert.ToInt32(Com.Hole(info, "Type")) == 1) liste.Add(info);
            }
            return liste;
        }

        /// <summary>Scans one page from the flatbed or all pages from the feeder.</summary>
        public static List<string> Scannen(string id, bool farbe, bool einzug, string ordner)
        {
            var seiten = new List<string>();
            try
            {
                object info = Geraete().Find(g => (string)Com.Hole(g, "DeviceID") == id);
                if (info == null) throw new Hinweis("Der Scanner wurde nicht gefunden.\nBitte prüfen, ob er eingeschaltet und verbunden ist.");
                object geraet = Com.Rufe(info, "Connect");
                Einstellen(geraet, 3088, einzug ? 1 : 2, "Quelle");
                if (einzug) Einstellen(geraet, 3096, 1, "Seiten");

                object quelle = Com.Hole(Com.Hole(geraet, "Items"), "Item", 1);
                Einstellen(quelle, 6146, farbe ? 1 : 2, "Farbe");
                int dx = Einstellen(quelle, 6147, 300, "dpi waagerecht");
                int dy = Einstellen(quelle, 6148, 300, "dpi senkrecht");
                Einstellen(quelle, 6149, 0, "Start waagerecht");
                Einstellen(quelle, 6150, 0, "Start senkrecht");
                Einstellen(quelle, 6151, Hoechstens(quelle, 6151, (int)(8.268 * (dx > 0 ? dx : 300))), "Breite");
                Einstellen(quelle, 6152, Hoechstens(quelle, 6152, (int)(11.693 * (dy > 0 ? dy : 300))), "Höhe");

                do
                {
                    object bild;
                    try { bild = Com.Rufe(quelle, "Transfer", Bmp); }
                    catch (Exception e)
                    {
                        if (einzug && seiten.Count > 0 && e.HResult == KeinPapier) break;   // feeder is empty: done
                        if (seiten.Count == 0) throw;
                        Protokoll.Fehler("Einzug nach Seite " + seiten.Count, e);
                        throw new Hinweis("Nach " + seiten.Count + " Seiten ist ein Fehler aufgetreten.\n\n" + Text(e), e);
                    }
                    string roh = Path.Combine(ordner, Guid.NewGuid().ToString("N") + ".roh");
                    Com.Rufe(bild, "SaveFile", roh);
                    Com.Frei(bild);
                    seiten.AddRange(Bilder.AlsJpeg(roh, ordner));
                    File.Delete(roh);
                }
                while (einzug && seiten.Count < 200);

                Com.Frei(quelle);
                Com.Frei(geraet);
                Protokoll.Schreibe("Gescannt: " + seiten.Count + " Seite(n)");
                return seiten;
            }
            catch (Hinweis) { throw; }
            catch (Exception e) { throw new Hinweis(Text(e), e); }
        }

        public static string Text(Exception e)
        {
            switch ((uint)e.HResult)
            {
                case 0x80210002: return "Im Scanner steckt Papier fest.\nBitte das Papier entfernen und erneut versuchen.";
                case 0x80210003: return "Im Einzug liegt kein Papier.\nBitte die Seiten einlegen und erneut versuchen.";
                case 0x80210016: return "Am Scanner ist eine Klappe offen.\nBitte schließen und erneut versuchen.";
                case 0x80210006:
                case 0x8021000D: return "Der Scanner wird gerade benutzt.\nBitte andere Scan-Programme schließen, kurz warten und erneut versuchen.";
                case 0x80210007: return "Der Scanner wärmt sich noch auf.\nBitte einen Moment warten und erneut versuchen.";
                case 0x80210005:
                case 0x8021000A:
                case 0x80210015: return "Der Scanner ist nicht erreichbar.\nBitte prüfen, ob er eingeschaltet und verbunden ist.";
                default: return "Das Scannen hat nicht geklappt.\nBitte den Scanner aus- und wieder einschalten und erneut versuchen.\n\nTipp: Mit „Bilddatei hinzufügen“ lässt sich auch ein Scan aus Windows-Fax und -Scan verwenden.";
            }
        }

        static object Eigenschaft(object o, int id)
        {
            object alle = Com.Hole(o, "Properties");
            int n = Convert.ToInt32(Com.Hole(alle, "Count"));
            for (int i = 1; i <= n; i++)
            {
                object e = Com.Hole(alle, "Item", i);
                if (Convert.ToInt32(Com.Hole(e, "PropertyID")) == id) return e;
            }
            return null;
        }

        /// <summary>Sets a value and returns what actually applies afterwards. Drivers may refuse.</summary>
        static int Einstellen(object o, int id, int wert, string name)
        {
            object e = Eigenschaft(o, id);
            if (e == null) return 0;
            try { Com.Setze(e, "Value", wert); }
            catch (Exception f) { Protokoll.Schreibe(name + " = " + wert + " abgelehnt (0x" + f.HResult.ToString("X8") + ")"); }
            try { return Convert.ToInt32(Com.Hole(e, "Value")); } catch (Exception) { return 0; }
        }

        static int Hoechstens(object o, int id, int wunsch)
        {
            try
            {
                int max = Convert.ToInt32(Com.Hole(Eigenschaft(o, id), "SubTypeMax"));
                return max > 0 && max < wunsch ? max : wunsch;
            }
            catch (Exception) { return wunsch; }
        }
    }

    // ------------------------------------------------------------------ Images

    public static class Bilder
    {
        const int MaxKante = 3508;   // A4 at 300 dpi

        /// <summary>Converts an image file into JPEG pages. Multi-page TIFFs yield several pages.</summary>
        public static List<string> AlsJpeg(string pfad, string ordner)
        {
            var erg = new List<string>();
            using (var strom = new MemoryStream(File.ReadAllBytes(pfad)))
            using (Image bild = Image.FromStream(strom))
            {
                var ebene = new FrameDimension(bild.FrameDimensionsList[0]);
                int anzahl = bild.RawFormat.Equals(ImageFormat.Tiff) ? bild.GetFrameCount(ebene) : 1;
                for (int i = 0; i < anzahl; i++)
                {
                    if (anzahl > 1) bild.SelectActiveFrame(ebene, i);
                    int vermerk = Vermerk(bild);
                    string ziel = Path.Combine(ordner, Guid.NewGuid().ToString("N") + ".jpg");
                    double f = Math.Min(1.0, (double)MaxKante / Math.Max(bild.Width, bild.Height));
                    bool direkt = f == 1.0 && vermerk == 0 && (bild.PixelFormat == PixelFormat.Format24bppRgb || bild.PixelFormat == PixelFormat.Format8bppIndexed);
                    if (direkt) Speichern(bild, ziel);
                    else using (Bitmap neu = Gezeichnet(bild, (int)Math.Round(bild.Width * f), (int)Math.Round(bild.Height * f), vermerk)) Speichern(neu, ziel);
                    erg.Add(ziel);
                }
            }
            return erg;
        }

        /// <summary>Phone photos carry their rotation only as a tag (EXIF 274).</summary>
        static int Vermerk(Image bild)
        {
            if (Array.IndexOf(bild.PropertyIdList, 274) < 0) return 0;
            byte[] w = bild.GetPropertyItem(274).Value;
            // Depending on the camera the value is in the first or the second byte
            switch (w[0] | (w.Length > 1 ? w[1] : 0)) { case 3: return 180; case 6: return 90; case 8: return 270; default: return 0; }
        }

        /// <summary>Actually rotates a JPEG page, for consumers that cannot take a rotation value.</summary>
        public static string Gedreht(ScanSeite s, string ordner)
        {
            if (s.Drehung % 360 == 0) return s.JpegPfad;
            string ziel = Path.Combine(ordner, Guid.NewGuid().ToString("N") + ".jpg");
            using (var strom = new MemoryStream(File.ReadAllBytes(s.JpegPfad)))
            using (Image bild = Image.FromStream(strom))
            using (Bitmap neu = Gezeichnet(bild, bild.Width, bild.Height, s.Drehung)) Speichern(neu, ziel);
            return ziel;
        }

        /// <summary>Draws the image at b x h pixels and rotates it clockwise.</summary>
        static Bitmap Gezeichnet(Image bild, int b, int h, int drehung)
        {
            b = Math.Max(1, b); h = Math.Max(1, h);
            bool quer = drehung % 180 != 0;
            var neu = new Bitmap(quer ? h : b, quer ? b : h, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(neu))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TranslateTransform(neu.Width / 2f, neu.Height / 2f);
                g.RotateTransform(drehung);
                g.DrawImage(bild, new RectangleF(-b / 2f, -h / 2f, b, h));
            }
            return neu;
        }

        static void Speichern(Image bild, string ziel)
        {
            ImageCodecInfo codec = Array.Find(ImageCodecInfo.GetImageEncoders(), c => c.MimeType == "image/jpeg");
            using (var p = new EncoderParameters(1))
            {
                p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
                bild.Save(ziel, codec, p);
            }
        }

        public static Bitmap Vorschau(string jpeg, int maxB, int maxH, int drehung)
        {
            using (var strom = new MemoryStream(File.ReadAllBytes(jpeg)))
            using (Image bild = Image.FromStream(strom))
            {
                bool quer = drehung % 180 != 0;
                double f = Math.Min((double)(quer ? maxH : maxB) / bild.Width, (double)(quer ? maxB : maxH) / bild.Height);
                return Gezeichnet(bild, (int)(bild.Width * f), (int)(bild.Height * f), drehung);
            }
        }
    }

    // ------------------------------------------------------------------ Word

    public static class Word
    {
        /// <summary>True if another program (usually Word) has the document open.</summary>
        public static bool IstGeoeffnet(string dokument)
        {
            try { using (new FileStream(dokument, FileMode.Open, FileAccess.Read, FileShare.None)) return false; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>
        /// Converts a copy of the document to PDF using the installed Word.
        /// With "seiten" Word first inserts the scans into the copy as full pages.
        /// </summary>
        public static void AlsPdf(string dokument, string pdf, string ordner, IList<ScanSeite> seiten = null)
        {
            // Keep the file name in case the document contains it as a field.
            string eigener = Path.Combine(ordner, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(eigener);
            string kopie = Path.Combine(eigener, Path.GetFileName(dokument));
            using (var von = new FileStream(dokument, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var nach = new FileStream(kopie, FileMode.CreateNew)) von.CopyTo(nach);

            HashSet<int> vorher = WordProzesse();
            bool zuLange = false;
            // If Word hangs for more than three minutes, only the process started here is killed.
            using (new Timer(_ => { zuLange = true; EigeneBeenden(vorher); }, null, 180000, Timeout.Infinite))
            {
                object word = null, dok = null;
                try
                {
                    word = Com.Neu("Word.Application");
                    if (word == null) throw new Hinweis("Microsoft Word wurde auf diesem Computer nicht gefunden.");
                    Com.Setze(word, "Visible", false);
                    Com.Setze(word, "DisplayAlerts", 0);
                    try { Com.Setze(word, "AutomationSecurity", 3); } catch (Exception e) { Protokoll.Fehler("Makros abschalten", e); }
                    Protokoll.Schreibe("Word " + Com.Hole(word, "Version"));

                    object alle = Com.Hole(word, "Documents");
                    // Name, confirm conversions, read-only, add to recent files, password.
                    // The password is ignored for unprotected documents and otherwise prevents an invisible prompt.
                    dok = Com.Rufe(alle, "Open", kopie, false, true, false, "-");
                    if (seiten != null) foreach (ScanSeite s in seiten) SeiteEinfuegen(dok, Bilder.Gedreht(s, eigener));
                    Com.Rufe(dok, "ExportAsFixedFormat", pdf, 17);
                    if (!File.Exists(pdf)) throw new Hinweis("Word hat keine PDF erzeugt.");
                    Protokoll.Schreibe("Word-Export fertig, " + new FileInfo(pdf).Length / 1024 + " KB");
                }
                catch (Hinweis) { throw; }
                catch (Exception e)
                {
                    throw new Hinweis(zuLange
                        ? "Word hat zu lange nicht geantwortet.\nBitte Word einmal öffnen, offene Meldungen bestätigen, Word schließen und erneut versuchen."
                        : "Word konnte das Dokument nicht umwandeln.\nBitte prüfen, ob es sich in Word normal und ohne Kennwort öffnen lässt.", e);
                }
                finally
                {
                    if (dok != null) { try { Com.Setze(dok, "Saved", true); Com.Rufe(dok, "Close"); } catch (Exception) { } Com.Frei(dok); }
                    if (word != null) { try { Com.Rufe(word, "Quit"); } catch (Exception) { } Com.Frei(word); }
                }
            }
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        /// <summary>New A4 section without header and footer, with the scan floating over the whole page.</summary>
        static void SeiteEinfuegen(object dok, string jpeg)
        {
            JpegInfo info = JpegInfo.Lesen(PdfAnhang.Lesen(jpeg));
            bool quer = info.Breite > info.Hoehe;
            float pb = quer ? 841.9f : 595.3f, ph = quer ? 595.3f : 841.9f;
            float f = Math.Min(pb / info.Breite, ph / info.Hoehe), b = info.Breite * f, h = info.Hoehe * f;

            object ende = Com.Hole(dok, "Content");
            Com.Rufe(ende, "Collapse", 0);
            Com.Rufe(ende, "InsertBreak", 2);                       // section break, next page
            object abschnitt = Com.Hole(Com.Hole(dok, "Sections"), "Last");
            object bereich = Com.Hole(abschnitt, "Range");
            // Do not carry over a list or style from the end of the document
            Versuche("Vorlage", () => Com.Setze(bereich, "Style", -1));
            Versuche("Nummerierung", () => Com.Rufe(Com.Hole(bereich, "ListFormat"), "RemoveNumbers"));
            foreach (string art in new[] { "Headers", "Footers" })
                for (int i = 1; i <= 3; i++)
                {
                    object zeile = Com.Hole(Com.Hole(abschnitt, art), "Item", i);
                    Com.Setze(zeile, "LinkToPrevious", false);
                    Com.Rufe(Com.Hole(zeile, "Range"), "Delete");
                }
            object seite = Com.Hole(abschnitt, "PageSetup");
            Com.Setze(seite, "PageWidth", pb);
            Com.Setze(seite, "PageHeight", ph);

            object bild = Com.Rufe(Com.Hole(dok, "Shapes"), "AddPicture", jpeg, false, true, 0f, 0f, b, h, bereich);
            Com.Setze(Com.Hole(bild, "WrapFormat"), "Type", 3);     // float in front of the text
            Com.Setze(bild, "RelativeHorizontalPosition", 1);       // measured from the page edge
            Com.Setze(bild, "RelativeVerticalPosition", 1);
            Com.Setze(bild, "Left", (pb - b) / 2);
            Com.Setze(bild, "Top", (ph - h) / 2);
        }

        static void Versuche(string wobei, Action a) { try { a(); } catch (Exception e) { Protokoll.Fehler(wobei, e); } }

        static HashSet<int> WordProzesse()
        {
            var ids = new HashSet<int>();
            foreach (Process p in Process.GetProcessesByName("WINWORD")) using (p) ids.Add(p.Id);
            return ids;
        }

        static void EigeneBeenden(HashSet<int> vorher)
        {
            foreach (Process p in Process.GetProcessesByName("WINWORD"))
                using (p)
                    try { if (!vorher.Contains(p.Id) && p.MainWindowHandle == IntPtr.Zero) { p.Kill(); Protokoll.Schreibe("Word nach Zeitüberschreitung beendet"); } }
                    catch (Exception e) { Protokoll.Fehler("Word beenden", e); }
        }
    }

    // ------------------------------------------------------------------ Workflow

    public static class Ablauf
    {
        /// <summary>Replaces characters that Windows does not allow in file names.</summary>
        public static string ErlaubterName(string name)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in name) sb.Append(c < 32 || "\\/:*?\"<>|".IndexOf(c) >= 0 ? '-' : c);
            return sb.ToString();
        }

        /// <summary>
        /// Free name next to the document: "Letter.pdf", otherwise "Letter (2).pdf" etc.
        /// Without a custom name the name of the document is used.
        /// </summary>
        public static string FreierName(string dokument, string wunsch = null)
        {
            string ordner = Path.GetDirectoryName(dokument), name = ErlaubterName(wunsch ?? "").Trim().TrimEnd('.', ' ');
            if (name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            name = name.TrimEnd('.', ' ');
            if (name == "") name = Path.GetFileNameWithoutExtension(dokument);
            // Device names reserved by Windows
            if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) name = "_" + name;
            string pfad = Path.Combine(ordner, name + ".pdf");
            for (int i = 2; File.Exists(pfad); i++) pfad = Path.Combine(ordner, name + " (" + i + ").pdf");
            return pfad;
        }

        /// <summary>Creates the finished PDF in the temporary folder and returns its path.</summary>
        public static string Erstellen(string dokument, IList<ScanSeite> seiten, string ordner)
        {
            string ausWord = Path.Combine(ordner, Guid.NewGuid().ToString("N") + ".pdf");
            string fertig = Path.Combine(ordner, Guid.NewGuid().ToString("N") + ".pdf");
            Word.AlsPdf(dokument, ausWord, ordner);
            try { PdfAnhang.Anhaengen(ausWord, seiten, fertig); }
            catch (Exception e)
            {
                Protokoll.Fehler("Anhängen", e);
                Beschreiben(ausWord);
                Protokoll.Schreibe("Zweiter Weg: Word fügt die Scans selbst ein");
                fertig = Path.Combine(ordner, Guid.NewGuid().ToString("N") + ".pdf");
                try { Word.AlsPdf(dokument, fertig, ordner, seiten); }
                catch (Exception f)
                {
                    Protokoll.Fehler("Zweiter Weg", f);
                    throw new Hinweis("Die Scans konnten nicht an die PDF angehängt werden.\n\nGrund: " + e.Message +
                        "\nZweiter Versuch: " + (f.InnerException ?? f).Message + "\n\nBitte den Text unter „Protokoll“ weitergeben.", e);
                }
            }
            try { File.Delete(ausWord); } catch (IOException) { }
            return fertig;
        }

        /// <summary>Logs the technical structure of the PDF, no content.</summary>
        static void Beschreiben(string pdf)
        {
            try
            {
                byte[] d = PdfAnhang.Lesen(pdf);
                string text = PdfLeser.Latin1.GetString(d);
                Protokoll.Schreibe("PDF: " + d.Length + " Bytes, Kopf " + text.Substring(0, Math.Min(8, text.Length)).Trim());
                for (int p = text.IndexOf("trailer", StringComparison.Ordinal); p >= 0; p = text.IndexOf("trailer", p + 7, StringComparison.Ordinal))
                    Protokoll.Schreibe("PDF " + p + ": " + Druckbar(text.Substring(p, Math.Min(260, text.Length - p))));
                int q = text.LastIndexOf("startxref", StringComparison.Ordinal);
                if (q >= 0) Protokoll.Schreibe("PDF " + q + ": " + Druckbar(text.Substring(q)));
            }
            catch (Exception e) { Protokoll.Fehler("PDF beschreiben", e); }
        }

        static string Druckbar(string t)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in t.Length > 260 ? t.Substring(0, 260) : t) sb.Append(c >= 32 && c < 127 ? c : ' ');
            return sb.ToString();
        }

        /// <summary>Stores the finished file without ever overwriting anything.</summary>
        public static void Ablegen(string fertig, string ziel)
        {
            bool angelegt = false;
            try
            {
                using (var nach = new FileStream(ziel, FileMode.CreateNew, FileAccess.Write))
                {
                    angelegt = true;
                    using (var von = File.OpenRead(fertig)) von.CopyTo(nach);
                }
            }
            catch (Exception)
            {
                if (angelegt) try { File.Delete(ziel); } catch (Exception) { }
                throw;
            }
        }
    }
}
