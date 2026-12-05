# Saving

The *Save* part of the panel on the left decides what a save produces: the format, the file name, the
folder, and what happens to the file afterwards.

![The save options: format, quality, file name, save folder, archive rules and actions after saving](../screendumps/save-options.png)

## Formats

| Format | For |
|---|---|
| **PDF** | Everyday documents, one file for all pages. JPEG pages are embedded without being compressed again. |
| **PDF/A** | Archiving: PDF/A-1b, self-contained and meant to open the same way in many years. |
| **JPEG**, **PNG** | One picture per page. |
| **TIFF** | One file with all pages, for programs that want TIFF. |

*Image quality* trades file size against detail, and ScanTalon shows an estimate of the file size before
you save.

## Searchable PDF

With **Searchable PDF (text recognition)** turned on, Windows' built-in text recognition lays invisible text
over each page, so the PDF can be searched and its text copied. It works offline. The language follows the
Windows language packs (Settings → Time & language → Language). Norwegian is used when it is installed.

## PDF details

**PDF details** sets the title, the author and an optional password. With a password the PDF is encrypted
(AES-256) and cannot be opened without it. The password is never stored. PDF/A cannot have a password.

## File names

The file name comes from a pattern. The default, `{docdate} {title}`, gives names like
`2026-12-01 Faktura Eksempel Kontor AS.pdf`.

| Placeholder | Value |
|---|---|
| `{docdate}` | The date written in the document, or today |
| `{date}`, `{time}` | Today's date and the time |
| `{title}` | The kind of document and the sender, read from the text |
| `{n}` | The number of the file when a stack is split |
| `{profile}` | The scan profile |

An existing file is never replaced: the new one gets a number, "(2)".

## Where it goes

- **Save** (`Ctrl+S`) asks where to save, starting in the folder of the archive rule that fits.
- With **Save without asking** turned on, it goes straight into the save folder, or the folder of the
  [archive rule](document-details.md#archive-rules) that fits.
- **Save selected pages as …** saves only the pages selected in the list.
- **Open** and **Show in folder** open the last saved file, and **File → Recent** lists the latest ones.

## Splitting a stack

*Split into several files* saves one stack as several files:

- **At blank pages:** a blank page starts a new file. Meant for one-sided scanning, as the blank backs of
  two-sided documents would split them too.
- **At separator sheets:** print separator sheets with **File → Print separator sheet …** and put one between
  the documents. The sheet carries a QR code that ScanTalon recognises; the sheet and its blank back are
  left out.

## E-mail and print

- **E-mail** opens a new message in your mail program with the file attached.
- **Print** prints the pages.

## After saving

The saved file can be handed on by itself: to a program or script, a web address, an e-mail address or
another folder. See [Integrations](integrations.md).
