# ScanAnhang

A small Windows program that appends scanned pages to a Word or RTF document and saves the result as a single PDF. It is made for people without technical knowledge: one window, three steps.

The name is German for "scan attachment". The user interface and most identifiers in the code are German; comments and documentation are English.

![The program after creating a PDF](docs/screenshot.png)

*Taken from the simulation. On Windows, fonts and drop-down boxes look slightly different.*

## Why it exists

Attaching a scan to a letter usually takes many steps: scan with Windows Fax and Scan, save the image, insert it in Word, export a PDF, put it in the right folder. ScanAnhang reduces this to three steps.

## How to use it

1. **Choose a document** ("Dokument auswählen"). Supported are `.docx`, `.doc`, `.docm` and `.rtf`. You can also drag the file into the window.
2. **Scan pages** ("Seite scannen"). Every page appears as a preview and can be rotated, moved, deleted or enlarged with a click. "Bilddatei hinzufügen" adds existing scans or photos (JPG, PNG, BMP, TIFF).
3. **Create the PDF** ("PDF erstellen"). The name is prefilled with the name of the document and can be changed. The PDF is saved in the folder of the document.

What you can rely on:

- The original document is never modified. Word works on a copy.
- Existing PDFs are never overwritten. The new one is named `Letter (2).pdf`, for example.
- The program itself sends nothing to the internet.

## Requirements

- Windows 11, which includes the required .NET Framework 4.8
- Microsoft Word installed on the computer; the browser version is not enough
- A scanner set up in Windows with a WIA driver. If it works with Windows Fax and Scan, the driver is there.

## Installation

1. Build `ScanAnhang.exe` as described under [Building](#building) and start it.
2. If Windows warns about an unknown app, that is because the program is not signed. Choose "More info" and "Run anyway" only if you trust the file, for example because you built it yourself.
3. Click **Desktop-Symbol anlegen** in the program. It copies itself to `%LOCALAPPDATA%\Programs\ScanAnhang` and creates shortcuts on the desktop and in the start menu. Administrator rights are not needed.

**Update:** close the program, start the new EXE and click "Desktop-Symbol anlegen" again.

**Remove:** delete the shortcuts and the folders `%LOCALAPPDATA%\Programs\ScanAnhang` and `%LOCALAPPDATA%\ScanAnhang`.

## Troubleshooting

| Problem | Solution |
|---|---|
| No scanner found | Switch the scanner on, check the connection, click "Neu suchen" |
| Scanner is busy | Close other scanning programs |
| Scanning does not work at all | Scan with Windows Fax and Scan, then use "Bilddatei hinzufügen" |
| Word cannot convert the document | Check that it opens in Word normally and without a password |
| Folder is read-only | The program asks for another location |

The link **Protokoll** at the bottom right opens the log file `%LOCALAPPDATA%\ScanAnhang\Protokoll.txt`. It contains technical details but no document content. Error messages can contain file names, so check the log before posting it in public.

## How it works

```mermaid
flowchart LR
    D[Document] -->|copy| W[Word exports a PDF]
    S[Scanner or image file] --> J[JPEG pages]
    W --> A[Append pages]
    J --> A
    A --> P[PDF next to the document]
    A -.->|if that fails| Z[Word inserts the scans itself]
    Z -.-> P
```

- **Scanning:** uses WIA, the same interface as Windows Fax and Scan. The default is A4 at 300 dpi. If the scanner reports a document feeder, you can choose between flatbed and feeder.
- **Converting:** Word runs invisibly in the background with macros disabled. If it does not answer within three minutes, only the process started by the program is ended.
- **Appending:** own code without third-party libraries. New pages are added as an incremental update, so the existing PDF content is kept byte for byte. The program then reads the file again as a check.
- **Fallback:** if appending fails, Word inserts the scans into the copy and exports it again.

## Project structure

| Path | Content |
|---|---|
| `src/Fenster.cs` | User interface, program start, desktop shortcut |
| `src/Technik.cs` | Scanner, images, Word, workflow, log |
| `src/PdfAnhang.cs` | Reading PDFs and appending pages |
| `src/Version.cs`, `src/ScanAnhang.*` | Version, icon, manifest |
| `test/Simulation.cs` | Simulated scanner and simulated Word |
| `test/*Test.cs`, `test/ApiCheck.cs` | Individual checks |
| `build.cmd`, `build.sh` | Building on Windows and Linux |
| `LIESMICH.txt` | Short user guide in German |

## Building

### On Windows

Double-click `build.cmd`. It uses the compiler that ships with Windows and places `ScanAnhang.exe` next to the script. This script has not been tried on a Windows computer yet.

That compiler only supports C# 5, so the code avoids newer syntax such as `$"…"` or `?.`.

### On Linux

```sh
sudo apt install mono-mcs mono-runtime libmono-system-windows-forms4.0-cil libmono-cecil-private-cil libgdiplus gcc binutils-mingw-w64-x86-64 git
./build.sh
test/check.sh                 # PDF files can be passed as arguments
```

On the first run, `build.sh` downloads the .NET Framework 4.8 reference assemblies and builds against them. This matters because Mono has methods that do not exist on Windows. `test/check.sh` must report "0 missing" before a build is handed on.

### Simulation

`mono out/Simulation.exe document.docx` runs the program on Linux without a scanner or Word. The conversion needs LibreOffice. Environment variables reproduce special cases:

| Variable | Effect |
|---|---|
| `SIM_SCANNER=missing` or `busy` | No scanner, or scanner in use |
| `SIM_FEEDER=1` | Scanner with document feeder |
| `SIM_WORD=missing` or `broken` | Word is missing or cannot open the document |
| `SIM_PDF=1` | Appending fails and the fallback is used (needs `qpdf` and ImageMagick) |

## Test status

Tested:

- Appending to 1,176 sample PDFs: 1,111 processed, 65 rejected, mostly damaged or encrypted files
- The full workflow in the simulation with Word and RTF documents, including the error cases above
- Conversion with real Word on a Windows computer

Still open:

- Appending scans on a Windows computer since the fix in version 1.1
- RTF documents with real Word
- The fallback with real Word
- Scanning from a real document feeder

## Versions

| Version | Change |
|---|---|
| 1.3 | PDF name can be chosen, default is the name of the document |
| 1.2 | RTF documents |
| 1.1 | Fixed appending on Windows, fallback through Word, clearer messages |
| 1.0 | First version |

## Ideas

- Cropping margins
- Text recognition to make scans searchable
- Processing several documents in a row

## License

[MIT](LICENSE)
