# Document details and archiving

ScanTalon reads the first pages of a document and finds what kind of document it is, who sent it, and the
details you need to pay or file it. Everything is read on your own computer, with Windows' built-in text
recognition. Nothing is sent anywhere.

![An invoice with its details read: sender, amount, due date, account, KID, invoice number and date](../screendumps/document-details.png)

## The details

| Detail | Read from |
|---|---|
| Kind and sender | The document type ("Faktura", "Invoice", "Kvittering" …) and the largest name at the top of the page |
| Amount to pay | The amount next to "Å betale", "Total", "Amount due" and the like |
| Due date and date | Dates next to their labels ("Forfallsdato", "Fakturadato", "Due date") |
| Account and KID | Norwegian account numbers and KID references, accepted only when their check digits are right |
| Invoice number | The number next to "Fakturanummer", "Invoice no." and the like |
| Organisation number | Accepted only when its check digit is right |

Numbers with check digits are never guessed: one that fails its check is shown as *Not found*, so a misread
digit can never end up in a payment.

- **Copy** a single detail with the button next to it.
- **Copy for payment** puts what the online bank asks for on the clipboard: the account, the KID and the
  amount. With Windows' clipboard history turned on (Settings → System → Clipboard), they are three entries:
  `Ctrl+V` pastes the account, and `Win+V` offers the KID and the amount. Without it, they are one text.
- **Correct** a detail with the pencil. ScanTalon remembers the label next to the right value for that
  sender ("betales senest", for instance), and looks for it first on that sender's next document.
- The details are written into the **PDF's properties** (subject, keywords and custom fields such as
  *Sender* and *Amount*), so a document archive can read them.

## File names

The suggested file name is built from the details, for example `2026-12-01 Faktura Eksempel Kontor AS.pdf`.
See [File names](saving.md#file-names).

## Archive rules

Archive rules file each saved document in a folder by its kind and sender. Open them with **Rules …** under
*Save*.

![Archive rules for invoices, receipts and one sender](../screendumps/archive-rules.png)

- A rule applies when the kind or sender contains its text, ignoring case. The first rule that fits is used.
- The folder is inside the save folder, unless it starts with a drive. It may hold `{sender}`, `{kind}`,
  `{year}` and `{month}`, so `Bills\{year}\{sender}` files an invoice from December 2026 in
  `Bills\2026\Eksempel Kontor AS`.
- When you save a document through the save dialog and pick a folder yourself, ScanTalon remembers that
  folder for the sender. Learned rules come after your own.
- **File by archive rules** turns the rules on and off.

A [step before saving](integrations.md#before-saving-decide-the-details-the-name-and-the-folder) can also
decide the folder, with your own script or service.
