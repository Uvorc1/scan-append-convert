using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ScanAnhang
{
    static class Farben
    {
        public static readonly Color Grund = Color.FromArgb(238, 241, 245), Karte = Color.White, Rand = Color.FromArgb(208, 214, 222),
            Blau = Color.FromArgb(24, 90, 170), BlauHell = Color.FromArgb(38, 110, 196), Text = Color.FromArgb(28, 34, 42),
            Leise = Color.FromArgb(88, 97, 109), Gruen = Color.FromArgb(24, 118, 66), Aus = Color.FromArgb(226, 230, 235), AusText = Color.FromArgb(118, 126, 137);
    }

    /// <summary>Button with a clear colour: solid for the next step, outlined otherwise.</summary>
    sealed class Knopf : Button
    {
        bool kraeftig, darueber;
        public bool Kraeftig { get { return kraeftig; } set { kraeftig = value; Invalidate(); } }

        public Knopf(string text)
        {
            Text = text;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e) { darueber = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { darueber = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color flaeche = !Enabled ? Farben.Aus : kraeftig ? (darueber ? Farben.BlauHell : Farben.Blau) : (darueber ? Color.FromArgb(232, 240, 250) : Farben.Karte);
            Color schrift = !Enabled ? Farben.AusText : kraeftig ? Color.White : Farben.Blau;
            using (var b = new SolidBrush(flaeche)) e.Graphics.FillRectangle(b, ClientRectangle);
            using (var p = new Pen(!Enabled ? Farben.Aus : Farben.Blau)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, schrift,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3));
        }
    }

    /// <summary>White card with step number, heading and explanation.</summary>
    sealed class Karte : Panel
    {
        readonly string nummer;
        readonly float k;
        public readonly Label Titel, Info;
        bool erledigt, aktiv;

        public Karte(string nummer, string titel, float k)
        {
            this.nummer = nummer; this.k = k;
            Dock = DockStyle.Fill;
            BackColor = Farben.Karte;
            Margin = new Padding(0, 0, 0, (int)(10 * k));
            DoubleBuffered = true;
            ResizeRedraw = true;
            Titel = new Label { Text = titel, AutoSize = true, Location = new Point((int)(66 * k), (int)(15 * k)), Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Farben.Text };
            Info = new Label { AutoSize = false, AutoEllipsis = true, UseMnemonic = false, Location = new Point((int)(67 * k), (int)(43 * k)), Height = (int)(24 * k), ForeColor = Farben.Leise };
            Controls.Add(Titel); Controls.Add(Info);
        }

        public void Zustand(bool aktiv, bool erledigt) { this.aktiv = aktiv; this.erledigt = erledigt; Titel.ForeColor = aktiv || erledigt ? Farben.Text : Farben.AusText; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var p = new Pen(Farben.Rand)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var kreis = new RectangleF(16 * k, 18 * k, 36 * k, 36 * k);
            using (var b = new SolidBrush(erledigt ? Farben.Gruen : aktiv ? Farben.Blau : Farben.Aus)) g.FillEllipse(b, kreis);
            if (erledigt)
                using (var p = new Pen(Color.White, 3.4f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(p, new[] { new PointF(26 * k, 36.5f * k), new PointF(32 * k, 42.5f * k), new PointF(42.5f * k, 30 * k) });
            else
                using (var f = new Font("Segoe UI", 14f, FontStyle.Bold))
                using (var b = new SolidBrush(aktiv ? Color.White : Farben.AusText))
                using (var m = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(nummer, f, b, kreis, m);
        }
    }

    public sealed class HauptFenster : Form
    {
        readonly float k;
        readonly string temp = Path.Combine(Path.GetTempPath(), "ScanAnhang", Guid.NewGuid().ToString("N"));
        readonly List<ScanSeite> seiten = new List<ScanSeite>();
        string dokument, ergebnis;
        bool beschaeftigt, gesucht;

        Karte karte1, karte2, karte3;
        Knopf waehlen, scannen, erstellen, pdfAuf, ordnerAuf, neu, suchen, bildDazu;
        ComboBox scannerWahl, quelleWahl;
        CheckBox farbe;
        FlowLayoutPanel streifen;
        Label leer, status;
        ProgressBar balken;
        TextBox pdfName;
        LinkLabel einrichten, protokoll;

        int S(double v) { return (int)Math.Round(v * k); }

        public HauptFenster(string start)
        {
            using (Graphics g = CreateGraphics()) k = Math.Max(1f, g.DpiX / 96f);
            Directory.CreateDirectory(temp);
            Text = "ScanAnhang 1.3 – Scans an ein Dokument anhängen";
            Font = new Font("Segoe UI", 10f);
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Farben.Grund;
            ForeColor = Farben.Text;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle platz = Screen.PrimaryScreen.WorkingArea;
            MinimumSize = new Size(Math.Min(S(800), platz.Width), Math.Min(S(630), platz.Height));
            Size = new Size(Math.Min(S(940), platz.Width), Math.Min(S(750), platz.Height));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            Aufbau();
            Aktualisieren();

            Shown += async (s, e) =>
            {
                if (start != null && IstWord(start) && File.Exists(start)) DokumentSetzen(start);
                await ScannerSuchen(false);
            };
            AllowDrop = true;
            DragEnter += (s, e) => { if (!beschaeftigt && Abgelegt(e) != null) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => { string d = Abgelegt(e); if (!beschaeftigt && d != null) DokumentSetzen(d); };
            FormClosing += BeimSchliessen;
        }

        // ---------------------------------------------------------- Layout

        void Aufbau()
        {
            var raster = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(S(14), S(14), S(14), S(4)), BackColor = Farben.Grund };
            raster.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            raster.RowStyles.Add(new RowStyle(SizeType.Absolute, S(88)));
            raster.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            raster.RowStyles.Add(new RowStyle(SizeType.Absolute, S(126)));
            raster.RowStyles.Add(new RowStyle(SizeType.Absolute, S(30)));

            karte1 = new Karte("1", "Dokument auswählen", k);
            waehlen = NeuerKnopf("Dokument auswählen", 210, DokumentWaehlen);
            karte1.Controls.Add(waehlen);
            karte1.Layout += (s, e) => Rechts(karte1, waehlen);

            karte2 = new Karte("2", "Seiten scannen", k);
            scannen = NeuerKnopf("Seite scannen", 210, async () => await SeiteScannen());
            var optionen = new FlowLayoutPanel { WrapContents = false, BackColor = Farben.Karte, Height = S(38) };
            optionen.Controls.Add(new Label { Text = "Scanner:", AutoSize = true, Margin = new Padding(0, S(8), S(4), 0) });
            scannerWahl = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(210), Margin = new Padding(0, S(4), S(6), 0), AccessibleName = "Scanner" };
            scannerWahl.SelectedIndexChanged += (s, e) => Aktualisieren();
            optionen.Controls.Add(scannerWahl);
            suchen = NeuerKnopf("Neu suchen", 100, async () => await ScannerSuchen(true), 30);
            suchen.Margin = new Padding(0, S(3), S(14), 0);
            optionen.Controls.Add(suchen);
            quelleWahl = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(160), Margin = new Padding(0, S(4), S(14), 0), Visible = false, AccessibleName = "Wo liegt die Vorlage?" };
            quelleWahl.Items.AddRange(new object[] { "Von der Glasfläche", "Aus dem Einzug" });
            quelleWahl.SelectedIndex = 0;
            quelleWahl.SelectedIndexChanged += (s, e) => Aktualisieren();
            optionen.Controls.Add(quelleWahl);
            farbe = new CheckBox { Text = "In Farbe", Checked = true, AutoSize = true, Margin = new Padding(0, S(7), 0, 0) };
            optionen.Controls.Add(farbe);
            bildDazu = NeuerKnopf("Bilddatei hinzufügen", 170, async () => await BildHinzufuegen(), 30);

            streifen = new FlowLayoutPanel { AutoScroll = true, BackColor = Color.FromArgb(246, 248, 250), Padding = new Padding(S(8)) };
            leer = new Label { TextAlign = ContentAlignment.MiddleCenter, ForeColor = Farben.Leise, BackColor = streifen.BackColor };
            karte2.Controls.AddRange(new Control[] { scannen, optionen, bildDazu, leer, streifen });
            karte2.Layout += (s, e) =>
            {
                Rechts(karte2, scannen);
                int rand = S(16), oben = S(80), breite = karte2.Width - 2 * rand;
                bildDazu.Location = new Point(karte2.Width - rand - bildDazu.Width, oben + S(3));
                optionen.SetBounds(rand, oben, breite - bildDazu.Width - S(8), S(38));
                streifen.SetBounds(rand, oben + S(44), breite, Math.Max(S(40), karte2.Height - oben - S(44) - rand));
                leer.Bounds = streifen.Bounds;
            };

            karte3 = new Karte("3", "PDF erstellen", k);
            erstellen = NeuerKnopf("PDF erstellen", 210, async () => await PdfErstellen());
            pdfAuf = NeuerKnopf("PDF öffnen", 120, () => Oeffnen(ergebnis));
            ordnerAuf = NeuerKnopf("Ordner öffnen", 130, OrdnerOeffnen);
            neu = NeuerKnopf("Neues Dokument", 150, VonVorn);
            var nameText = new Label { Text = "Name der PDF:", AutoSize = true, Location = new Point(S(67), S(79)) };
            pdfName = new TextBox { MaxLength = 120, Top = S(75), Font = new Font("Segoe UI", 11f), AccessibleName = "Name der PDF" };
            var endung = new Label { Text = ".pdf", AutoSize = true, Top = S(79) };
            pdfName.TextChanged += (s, e) => NameGeaendert();
            pdfName.Leave += (s, e) => { if (dokument != null && pdfName.Text.Trim() == "") pdfName.Text = StandardName; };
            pdfName.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (erstellen.Visible) erstellen.PerformClick(); } };
            karte3.Controls.AddRange(new Control[] { erstellen, neu, ordnerAuf, pdfAuf, nameText, pdfName, endung });
            karte3.Layout += (s, e) =>
            {
                if (ergebnis == null) Rechts(karte3, erstellen); else Rechts(karte3, neu, ordnerAuf, pdfAuf);
                pdfName.Left = nameText.Right + S(6);
                pdfName.Width = Math.Max(S(120), Math.Min(S(460), karte3.Width - S(16) - endung.Width - S(4) - pdfName.Left));
                endung.Left = pdfName.Right + S(3);
            };

            var fuss = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Farben.Grund };
            status = new Label { AutoSize = true, Location = new Point(S(136), S(4)), ForeColor = Farben.Leise };
            balken = new ProgressBar { Style = ProgressBarStyle.Marquee, Bounds = new Rectangle(0, S(7), S(126), S(14)), Visible = false };
            einrichten = new LinkLabel { Text = "Desktop-Symbol anlegen", AutoSize = true, LinkColor = Farben.Blau, Visible = !Einrichtung.IstEingerichtet };
            einrichten.LinkClicked += (s, e) => Einrichten();
            protokoll = new LinkLabel { Text = "Protokoll", AutoSize = true, LinkColor = Farben.Leise };
            protokoll.LinkClicked += (s, e) => { Protokoll.Schreibe("Protokoll geöffnet"); Oeffnen(Protokoll.Datei); };
            fuss.Controls.AddRange(new Control[] { status, balken, einrichten, protokoll });
            fuss.Layout += (s, e) =>
            {
                protokoll.Location = new Point(fuss.Width - protokoll.Width, S(4));
                einrichten.Location = new Point(protokoll.Left - einrichten.Width - S(16), S(4));
            };

            raster.Controls.Add(karte1, 0, 0);
            raster.Controls.Add(karte2, 0, 1);
            raster.Controls.Add(karte3, 0, 2);
            raster.Controls.Add(fuss, 0, 3);
            Controls.Add(raster);
        }

        Knopf NeuerKnopf(string text, int breite, Action klick, int hoehe = 44)
        {
            var b = new Knopf(text) { Size = new Size(S(breite), S(hoehe)), Font = new Font("Segoe UI", hoehe > 40 ? 11f : 9.5f) };
            b.Click += (s, e) => klick();
            return b;
        }

        /// <summary>Arrange buttons from right to left; the text next to them gets the rest.</summary>
        void Rechts(Karte karte, params Knopf[] knoepfe)
        {
            int x = karte.Width - S(16);
            foreach (Knopf b in knoepfe) { x -= b.Width; b.Location = new Point(x, S(17)); x -= S(8); }
            karte.Info.Width = Math.Max(S(100), x - karte.Info.Left);
        }

        // ---------------------------------------------------------- State

        void Aktualisieren()
        {
            bool dok = dokument != null, hat = seiten.Count > 0, fertig = ergebnis != null;
            bool einzug = EinzugGewaehlt;

            karte1.Zustand(!dok, dok);
            karte1.Info.Text = dok ? Path.GetFileName(dokument) + "   (Ordner: " + Path.GetFileName(Path.GetDirectoryName(dokument)) + ")" : "Word- oder RTF-Dokument, an das die Scans angehängt werden.";
            waehlen.Text = dok ? "Anderes Dokument" : "Dokument auswählen";
            waehlen.Kraeftig = !dok;
            waehlen.Enabled = !beschaeftigt;

            karte2.Zustand(dok && !hat, hat);
            karte2.Info.Text = !dok ? "Bitte zuerst oben ein Dokument auswählen."
                : einzug ? "Seiten in den Einzug legen und auf „Seiten scannen“ klicken."
                : hat ? "Nächste Seite auflegen und weiter scannen, oder unten die PDF erstellen."
                : "Seite mit der Schrift nach unten auf die Glasfläche legen.";
            scannen.Text = einzug ? "Seiten scannen" : hat ? "Weitere Seite scannen" : "Seite scannen";
            scannen.Kraeftig = dok && !hat;
            scannen.Enabled = dok && !beschaeftigt && scannerWahl.SelectedItem != null;
            bildDazu.Enabled = dok && !beschaeftigt;
            suchen.Enabled = scannerWahl.Enabled = quelleWahl.Enabled = farbe.Enabled = !beschaeftigt;
            var gewaehlt = scannerWahl.SelectedItem as ScannerInfo;
            quelleWahl.Visible = gewaehlt != null && gewaehlt.HatEinzug;
            streifen.Visible = hat;
            leer.Visible = !hat;
            leer.Text = !gesucht ? "Der Scanner wird gesucht …"
                : scannerWahl.SelectedItem == null ? "Kein Scanner gefunden.\nBitte den Scanner einschalten und auf „Neu suchen“ klicken."
                : "Hier erscheinen die gescannten Seiten.";
            foreach (Control c in streifen.Controls) c.Enabled = !beschaeftigt;

            karte3.Zustand(dok && hat && !fertig, fertig);
            karte3.Titel.Text = fertig ? "Fertig!" : "PDF erstellen";
            karte3.Info.Text = fertig ? "Gespeichert: " + Path.GetFileName(ergebnis)
                : !dok || !hat ? "Zuerst mindestens eine Seite scannen."
                : (seiten.Count == 1 ? "1 Seite wird" : seiten.Count + " Seiten werden") + " angehängt. Das Dokument bleibt unverändert.";
            pdfName.Enabled = dok && !beschaeftigt;
            erstellen.Visible = !fertig;
            erstellen.Kraeftig = true;
            erstellen.Enabled = dok && hat && !beschaeftigt;
            pdfAuf.Visible = ordnerAuf.Visible = neu.Visible = fertig;
            pdfAuf.Kraeftig = true;
            pdfAuf.Enabled = ordnerAuf.Enabled = neu.Enabled = !beschaeftigt;
            karte3.PerformLayout();
        }

        bool EinzugGewaehlt
        {
            get { var s = scannerWahl.SelectedItem as ScannerInfo; return s != null && s.HatEinzug && quelleWahl.SelectedIndex == 1; }
        }

        /// <summary>Runs a longer task, shows progress and catches every error.</summary>
        async Task Arbeite(string text, Func<Task> arbeit)
        {
            if (beschaeftigt) return;
            beschaeftigt = true;
            status.Text = text;
            balken.Visible = true;
            UseWaitCursor = true;
            Aktualisieren();
            Exception fehler = null;
            try { await arbeit(); }
            catch (Exception e) { fehler = e; }
            beschaeftigt = false;
            status.Text = "";
            balken.Visible = false;
            UseWaitCursor = false;
            if (IsDisposed) return;
            Aktualisieren();
            if (fehler != null) Zeige(text, fehler);
            Vorwaerts();
        }

        /// <summary>Moves the keyboard focus to the next sensible step.</summary>
        void Vorwaerts()
        {
            foreach (Knopf b in new[] { waehlen, pdfAuf, scannen, erstellen })
                if (b.Visible && b.Enabled && b.Kraeftig) { b.Focus(); return; }
        }

        void Zeige(string wobei, Exception e)
        {
            Protokoll.Fehler(wobei, e);
            string t = e is Hinweis ? e.Message : "Das hat leider nicht geklappt.\n\n" + e.Message;
            MessageBox.Show(this, t, "ScanAnhang", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ---------------------------------------------------------- Step 1

        static bool IstWord(string pfad)
        {
            string e = (Path.GetExtension(pfad) ?? "").ToLowerInvariant();
            return e == ".docx" || e == ".doc" || e == ".docm" || e == ".rtf";
        }

        static string Abgelegt(DragEventArgs e)
        {
            var d = e.Data.GetData(DataFormats.FileDrop) as string[];
            return d != null && d.Length == 1 && IstWord(d[0]) ? d[0] : null;
        }

        void DokumentWaehlen()
        {
            using (var d = new OpenFileDialog { Title = "Dokument auswählen", Filter = "Word- und RTF-Dokumente|*.docx;*.doc;*.docm;*.rtf" })
                if (d.ShowDialog(this) == DialogResult.OK) DokumentSetzen(d.FileName);
        }

        void DokumentSetzen(string pfad)
        {
            dokument = Path.GetFullPath(pfad);
            pdfName.Text = StandardName;
            ergebnis = null;
            Aktualisieren();
            Vorwaerts();
        }

        // ---------------------------------------------------------- Step 2

        async Task ScannerSuchen(bool vonHand)
        {
            var vorher = scannerWahl.SelectedItem as ScannerInfo;
            string merk = vorher != null ? vorher.Id : Einstellung.Scanner;
            await Arbeite("Scanner wird gesucht …", async () =>
            {
                scannerWahl.Items.Clear();
                try
                {
                    List<ScannerInfo> liste = await Com.ImHintergrund(() => Scanner.Suchen());
                    foreach (ScannerInfo s in liste)
                    {
                        scannerWahl.Items.Add(s);
                        if (s.Id == merk) scannerWahl.SelectedItem = s;
                    }
                    if (scannerWahl.SelectedItem == null && liste.Count > 0) scannerWahl.SelectedIndex = 0;
                }
                catch (Exception e)
                {
                    // No error dialog at startup, the window already shows a hint.
                    if (vonHand) throw;
                    Protokoll.Fehler("Scannersuche", e);
                }
                finally { gesucht = true; }
            });
        }

        async Task SeiteScannen()
        {
            var s = (ScannerInfo)scannerWahl.SelectedItem;
            bool inFarbe = farbe.Checked, einzug = EinzugGewaehlt;
            Einstellung.Scanner = s.Id;
            await Arbeite("Es wird gescannt, bitte warten …", async () =>
                Hinzufuegen(await Com.ImHintergrund(() => Scanner.Scannen(s.Id, inFarbe, einzug, temp))));
        }

        async Task BildHinzufuegen()
        {
            string[] dateien;
            using (var d = new OpenFileDialog { Title = "Gescannte Bilddateien auswählen", Multiselect = true, Filter = "Bilder|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff" })
            {
                string gescannt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Scanned Documents");
                if (Directory.Exists(gescannt)) d.InitialDirectory = gescannt;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                dateien = d.FileNames;
            }
            await Arbeite("Bilder werden geladen …", async () => Hinzufuegen(await Com.ImHintergrund(() =>
            {
                var neue = new List<string>();
                foreach (string f in dateien)
                    try { neue.AddRange(Bilder.AlsJpeg(f, temp)); }
                    catch (Exception e) { throw new Hinweis("Diese Datei lässt sich nicht als Bild öffnen:\n" + Path.GetFileName(f), e); }
                return neue;
            })));
        }

        void Hinzufuegen(List<string> jpegs)
        {
            foreach (string j in jpegs) seiten.Add(new ScanSeite { JpegPfad = j });
            ergebnis = null;
            SeitenZeigen();
            if (streifen.Controls.Count > 0) streifen.ScrollControlIntoView(streifen.Controls[streifen.Controls.Count - 1]);
        }

        void SeitenZeigen()
        {
            streifen.SuspendLayout();
            var alte = new List<Control>();
            foreach (Control c in streifen.Controls) alte.Add(c);
            streifen.Controls.Clear();
            foreach (Control c in alte) c.Dispose();
            for (int i = 0; i < seiten.Count; i++) streifen.Controls.Add(SeitenKarte(i));
            streifen.ResumeLayout();
        }

        Control SeitenKarte(int i)
        {
            ScanSeite s = seiten[i];
            string name = "Seite " + (i + 1);
            var p = new Panel { Size = new Size(S(164), S(262)), BackColor = Farben.Karte, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(S(5)) };
            var bild = new PictureBox { Bounds = new Rectangle(S(6), S(6), S(150), S(156)), SizeMode = PictureBoxSizeMode.CenterImage, BackColor = Farben.Aus, Cursor = Cursors.Hand };
            Bitmap vorschau = Bilder.Vorschau(s.JpegPfad, bild.Width - S(8), bild.Height - S(8), s.Drehung);
            bild.Image = vorschau;
            bild.Disposed += (o, e) => vorschau.Dispose();
            bild.Click += (o, e) => Vergroessern(s, name);
            var titel = new Label { Text = name, Bounds = new Rectangle(S(6), S(166), S(150), S(22)), TextAlign = ContentAlignment.MiddleCenter };
            Knopf links = Klein("←", 6, 190, 34, name + " nach vorn", () => Tauschen(i, i - 1)); links.Enabled = i > 0;
            Knopf drehen = Klein("Drehen", 44, 190, 74, name + " drehen", () => { s.Drehung = (s.Drehung + 90) % 360; Geaendert(); });
            Knopf rechts = Klein("→", 122, 190, 34, name + " nach hinten", () => Tauschen(i, i + 1)); rechts.Enabled = i < seiten.Count - 1;
            Knopf weg = Klein("Löschen", 6, 224, 150, name + " löschen", () => { seiten.RemoveAt(i); File.Delete(s.JpegPfad); Geaendert(); });
            p.Controls.AddRange(new Control[] { bild, titel, links, drehen, rechts, weg });
            return p;
        }

        Knopf Klein(string text, int x, int y, int b, string beschreibung, Action klick)
        {
            Knopf kn = NeuerKnopf(text, b, () => BeginInvoke(klick), 30);
            kn.Location = new Point(S(x), S(y));
            kn.AccessibleName = beschreibung;
            return kn;
        }

        void Tauschen(int a, int b) { ScanSeite t = seiten[a]; seiten[a] = seiten[b]; seiten[b] = t; Geaendert(); }
        void Geaendert() { ergebnis = null; SeitenZeigen(); Aktualisieren(); }

        void Vergroessern(ScanSeite s, string name)
        {
            Rectangle platz = Screen.FromControl(this).WorkingArea;
            int h = platz.Height * 9 / 10 - S(40), b = Math.Min(platz.Width * 9 / 10, s.Drehung % 180 == 0 ? h * 3 / 4 : h * 14 / 10);
            using (var bild = Bilder.Vorschau(s.JpegPfad, b, h, s.Drehung))
            using (var f = new Form { Text = name + "  (Esc schließt)", ClientSize = new Size(bild.Width, bild.Height), StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, KeyPreview = true, AutoScaleMode = AutoScaleMode.None })
            {
                f.BackgroundImage = bild;
                f.BackgroundImageLayout = ImageLayout.None;
                f.Click += (o, e) => f.Close();
                f.KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) f.Close(); };
                f.ShowDialog(this);
            }
        }

        // ---------------------------------------------------------- Step 3

        string StandardName { get { return Path.GetFileNameWithoutExtension(dokument); } }

        /// <summary>Replace forbidden characters right away. A new name after creation allows another PDF.</summary>
        void NameGeaendert()
        {
            string sauber = Ablauf.ErlaubterName(pdfName.Text);
            if (sauber != pdfName.Text)
            {
                int stelle = pdfName.SelectionStart;
                pdfName.Text = sauber;          // raises this event again
                pdfName.SelectionStart = Math.Min(stelle, sauber.Length);
                status.Text = "Zeichen wie / : ? sind in Dateinamen nicht erlaubt.";
                return;
            }
            if (!beschaeftigt) status.Text = "";
            if (ergebnis != null) { ergebnis = null; Aktualisieren(); }
        }

        async Task PdfErstellen()
        {
            if (!File.Exists(dokument)) { Zeige("PDF erstellen", new Hinweis("Das Dokument wurde nicht mehr gefunden.\nBitte oben neu auswählen.")); return; }
            if (Word.IstGeoeffnet(dokument) && MessageBox.Show(this,
                "Das Dokument ist noch in einem anderen Programm geöffnet.\n\nNur gespeicherte Änderungen kommen in die PDF. Ist alles gespeichert?",
                "ScanAnhang", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            var auftrag = new List<ScanSeite>(seiten);
            string name = pdfName.Text;
            string fertig = null;
            await Arbeite("Die PDF wird erstellt, bitte warten …", async () =>
                fertig = await Com.ImHintergrund(() => Ablauf.Erstellen(dokument, auftrag, temp)));
            if (fertig == null) return;

            string ziel = Ablauf.FreierName(dokument, name);
            while (true)
            {
                try { Ablauf.Ablegen(fertig, ziel); break; }
                catch (Exception e)
                {
                    Protokoll.Fehler("Ablegen", e);
                    MessageBox.Show(this, "In diesem Ordner kann nicht gespeichert werden.\nBitte im nächsten Fenster einen anderen Ordner oder Namen wählen.", "ScanAnhang", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    using (var d = new SaveFileDialog { Title = "PDF speichern", Filter = "PDF|*.pdf", FileName = Path.GetFileName(ziel), OverwritePrompt = false, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
                    {
                        if (d.ShowDialog(this) != DialogResult.OK) return;
                        // Never overwrite existing files, number them instead
                        ziel = Ablauf.FreierName(d.FileName);
                    }
                }
            }
            File.Delete(fertig);
            ergebnis = ziel;
            Protokoll.Schreibe("PDF gespeichert, " + auftrag.Count + " Seite(n) angehängt");
            Aktualisieren();
            Vorwaerts();
        }

        void Oeffnen(string pfad)
        {
            try { Process.Start(new ProcessStartInfo(pfad) { UseShellExecute = true }); }
            catch (Exception e) { Zeige("Öffnen", new Hinweis("Die Datei konnte nicht geöffnet werden:\n" + pfad, e)); }
        }

        void OrdnerOeffnen()
        {
            try { Process.Start("explorer.exe", "/select,\"" + ergebnis + "\""); }
            catch (Exception e) { Zeige("Ordner öffnen", e); }
        }

        void VonVorn()
        {
            foreach (ScanSeite s in seiten) try { File.Delete(s.JpegPfad); } catch (IOException) { }
            seiten.Clear();
            dokument = ergebnis = null;
            pdfName.Text = "";
            SeitenZeigen();
            Aktualisieren();
        }

        // ---------------------------------------------------------- Misc

        void Einrichten()
        {
            try
            {
                Einrichtung.Ausfuehren();
                einrichten.Visible = false;
                MessageBox.Show(this, "Auf dem Desktop liegt jetzt das Symbol „ScanAnhang“.\nDas Programm startet künftig mit einem Doppelklick darauf.", "ScanAnhang", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception e) { Zeige("Desktop-Symbol", new Hinweis("Das Desktop-Symbol konnte nicht angelegt werden.", e)); }
        }

        void BeimSchliessen(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                if (beschaeftigt && gesucht) { e.Cancel = true; status.Text = "Bitte noch einen Moment warten …"; return; }
                if (seiten.Count > 0 && ergebnis == null && MessageBox.Show(this, "Die gescannten Seiten sind noch nicht als PDF gespeichert.\nTrotzdem beenden?", "ScanAnhang",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) { e.Cancel = true; return; }
            }
            try { Directory.Delete(temp, true); } catch (Exception) { }
        }
    }

    static class Einstellung
    {
        static readonly string datei = Path.Combine(Protokoll.Ordner, "Scanner.txt");
        public static string Scanner
        {
            get { try { return File.ReadAllText(datei); } catch (Exception) { return null; } }
            set { try { Directory.CreateDirectory(Protokoll.Ordner); File.WriteAllText(datei, value); } catch (Exception) { } }
        }
    }

    /// <summary>Copies the program to the user folder and creates shortcuts. Needs no administrator rights.</summary>
    static class Einrichtung
    {
        static readonly string ziel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ScanAnhang", "ScanAnhang.exe");

        public static bool IstEingerichtet { get { return string.Equals(Application.ExecutablePath, ziel, StringComparison.OrdinalIgnoreCase); } }

        public static void Ausfuehren()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ziel));
            File.WriteAllBytes(ziel, File.ReadAllBytes(Application.ExecutablePath));
            object shell = Com.Neu("WScript.Shell");
            foreach (var ort in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs })
            {
                object v = Com.Rufe(shell, "CreateShortcut", Path.Combine(Environment.GetFolderPath(ort), "ScanAnhang.lnk"));
                Com.Setze(v, "TargetPath", ziel);
                Com.Setze(v, "WorkingDirectory", Path.GetDirectoryName(ziel));
                Com.Setze(v, "Description", "Scans an ein Dokument anhängen");
                Com.Rufe(v, "Save");
            }
        }
    }

    static class Programm
    {
        [STAThread]
        static void Main(string[] args)
        {
#if SIMULATION
            Simulation.Einschalten();
#endif
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) =>
            {
                Protokoll.Fehler("Unerwartet", e.Exception);
                MessageBox.Show("Es ist ein unerwarteter Fehler aufgetreten.\n\n" + e.Exception.Message, "ScanAnhang", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            Protokoll.Schreibe("Start, Version " + Assembly.GetExecutingAssembly().GetName().Version + ", Windows " + Environment.OSVersion.Version);
            Application.Run(new HauptFenster(args.Length > 0 ? args[0] : null));
        }
    }
}
