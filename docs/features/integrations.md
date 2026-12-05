# Integrations

ScanTalon can hand every saved document on: to another program, a web service, an e-mail address or a
folder. That includes saves from the window, from **Scan to folder**, from **Ctrl+Alt+S**, from the scanner's
panel, from the command line and from the local API. A step **before saving** can also decide the details,
the file name and the folder. Other programs can start scans themselves (see
[Control ScanTalon from other programs](#control-scantalon-from-other-programs)).

Set it up under **Save → After saving → Set up …** (also in the File menu). Pick a template, fill in your
address or program, and press **Test with the last saved file**.

![Actions after saving: a Paperless-ngx upload, an e-mail to an accounting inbox, a webhook and a folder](../screendumps/actions-paperless.png)

The receiver does not need to parse anything. Every action gets the same details in a fixed form:

```json
{
  "id": "cc353dbbb930a1f3efb8354c784f1a80cdff22f869cb86d448d425fb57561cad",
  "files": ["D:\\Archive\\2026-12-01 Faktura Example AS.pdf"],
  "kind": "Faktura",
  "sender": "Example AS",
  "date": "2026-12-01",
  "dueDate": "2026-12-15",
  "amount": "12500.00",
  "account": "12345678903",
  "kid": "1234567890128",
  "invoiceNumber": "2026-0417",
  "organisationNumber": "987654325",
  "profile": "Document",
  "pages": 2,
  "source": "panel",
  "text": "Faktura\nExample AS\n…"
}
```

- A detail that was not found is `null`. Dates are always `yyyy-MM-dd` and sums use a dot.
- `source` says where the scan or save was started: `app`, `shortcut`, `panel`, `commandline`, `api` or `folder` (a file from the watched folder).
- `id` is the SHA-256 of the file(s). The same document always has the same id, so a receiver can tell when
  it gets one twice (after **Try again**, or from the queue).
- `text` is the recognised text of the pages ScanTalon has read: for the name, the details or a searchable
  PDF. It is `null` when none was read. Reading costs nothing extra; turn on **Searchable PDF** for the text
  of every page.

## Placeholders

These can be used in arguments, web addresses, form fields, header values, e-mail subjects and folders:

| Placeholder | Value |
|---|---|
| `{file}` | the saved file (the first, when JPEG/PNG wrote one per page) |
| `{files}` | every file; on its own as an argument it gives one argument per file |
| `{folder}`, `{name}` | the file's folder, and its name without extension |
| `{kind}`, `{sender}` | "Faktura", "Example AS" |
| `{date}`, `{duedate}` | `2026-12-01`, `2026-12-15` |
| `{amount}`, `{account}`, `{kid}`, `{invoice}`, `{org}` | the numbers, without spaces or dots |
| `{profile}`, `{pages}`, `{source}`, `{id}` | the scan profile, the page count, where it was started, the id |
| `{json}` | all of the above as JSON, without the text |

In a web address, values are URL-encoded. In a folder, characters a folder name cannot have are removed.

## Run a program or script

The program is started with the arguments you give, in the folder of the file, without a window. It also
gets:

- the JSON on **standard input**;
- every value as an **environment variable**: `SCANTALON_FILE`, `SCANTALON_SENDER`,
  `SCANTALON_AMOUNT`, and so on (`SCANTALON_FILES` holds one file per line).

Exit code 0 means it worked. Anything else is shown in ScanTalon with the last line the program wrote,
and a **Try again** button.

**PowerShell** (`.ps1` is run with `powershell.exe -File` for you):

```powershell
# C:\Scripts\scanned.ps1 — arguments: "{file}"
$doc = [Console]::In.ReadToEnd() | ConvertFrom-Json
if ($doc.kind -eq 'Faktura') {
    Add-Content 'D:\Archive\invoices.csv' "$($doc.dueDate);$($doc.sender);$($doc.amount);$($doc.kid);$($args[0])"
}
```

**Python** (program `C:\Python\python.exe`, arguments `C:\Scripts\scanned.py`):

```python
import json, sys
doc = json.load(sys.stdin)
print(f"Got {doc['files'][0]} from {doc['sender']}")
```

The values come from text recognition, so they can hold any text. ScanTalon starts the program
directly, never through a shell, and passes each argument separately, so a value can never become a
command. Batch files (`.bat`, `.cmd`) are read by cmd.exe, so characters such as `&` and `|` are taken out
of the values for them. Reading the JSON or the environment variables is the safest choice.

## Send to a web address

All calls are `POST`. Two kinds:

- **Webhook with the details (JSON):** leave *File field* empty. The body is the JSON above, including
  the file's path. This suits n8n, Make, Zapier, Power Automate ("When an HTTP request is received"),
  Home Assistant and services of your own that can reach the file.
- **Upload the file:** set *File field* to the form field the service expects. Each file is sent as
  `multipart/form-data` together with the *form fields* (`name=value`, one per line). Without form fields,
  the JSON goes along in a field named `metadata`.

Every call carries these headers:

- `X-ScanTalon-Id`: the document's id.
- `X-ScanTalon-Timestamp` and `X-ScanTalon-Signature: sha256=<hex>`: only with a *signing secret*. The
  timestamp is the time of the call in Unix seconds. The signature is the HMAC-SHA256, with the secret as the
  key, of the timestamp, a dot and the exact body (`1765000000.{"id": …}`). Your receiver computes the same and
  compares, so it knows the call came from your ScanTalon and was not changed on the way. By refusing
  timestamps older than a few minutes, it also refuses a recorded call sent again.
- Your own *headers*, such as `Authorization: Bearer …`.

Headers and the secret are stored encrypted for your Windows user. A status outside 200–299 is shown with
the start of the server's answer. Redirects are not followed, as they would carry your headers and the
document to another address: a service that answers 301 or 308 needs its new address filled in. When the answer is JSON with a `url` or `link`, or has a `Location`
header, ScanTalon offers to **Open** it, in the test and in the log.

**Checking the signature** (Python, Flask):

```python
import hashlib, hmac, time
from flask import Flask, request, abort
app = Flask(__name__)

@app.post("/scans")
def scans():
    stamp = request.headers.get("X-ScanTalon-Timestamp", "")
    if not stamp.isdigit() or abs(time.time() - int(stamp)) > 300:
        abort(401)  # missing, or older than five minutes
    signed = stamp.encode() + b"." + request.get_data()
    expected = "sha256=" + hmac.new(b"my secret", signed, hashlib.sha256).hexdigest()
    if not hmac.compare_digest(expected, request.headers.get("X-ScanTalon-Signature", "")):
        abort(401)
    doc = request.get_json()
    return {"url": f"https://dms.example/documents/{doc['id']}"}, 201
```

**Paperless-ngx** (template included):

| Field | Value |
|---|---|
| Web address | `http://your-server:8000/api/documents/post_document/` |
| Headers | `Authorization: Token <your API token>` (Paperless: Profile → API token) |
| File field | `document` |
| Form fields | `title={name}` |

**Your own service** (ASP.NET Core minimal API, for example):

```csharp
app.MapPost("/scans", async (HttpRequest request) =>
{
    var form = await request.ReadFormAsync();
    var file = form.Files["file"];                       // File field: file
    var details = JsonDocument.Parse(form["metadata"]!); // the JSON above
    // …
    return Results.Created();
});
```

## Send by e-mail

![An e-mail action for the receipt inbox of an accounting program](../screendumps/actions-email.png)

This sends the file(s) as attachments through your mail provider's SMTP server. It suits the receipt
inbox of an accounting program (Fiken, Tripletex, PowerOffice Go and Conta each have an address for
receipts and invoices), a document archive that takes mail, or a person.

| Field | Value |
|---|---|
| Send to | one or more addresses, separated by commas |
| Mail server | `host:port`, such as `smtp.gmail.com:587` or `smtp.office365.com:587` |
| From | your address, which is also the sign-in |
| Password | with Gmail and Outlook.com, an *app password* from your account's security settings |
| Subject | placeholders welcome, such as `{kind} {sender} {amount}`; empty uses the file name |

Port 587 uses STARTTLS, as providers ask. Port 25 is for a relay on your own network, without
encryption. Port 465 is not supported; providers offer 587 too. Limit the action to invoices with
*Only when kind or sender contains* `Faktura`, and receipts go to accounting by themselves.

## Copy to a folder

This copies the file to another folder: a cloud folder, a network share, or the inbox of a program that
picks up files by itself. The folder may use placeholders, for example `D:\OneDrive\Bills\{sender}`. An
existing file is never replaced; the copy gets a number, "(2)".

### OneDrive, Google Drive, Dropbox and other cloud storage

ScanTalon has no cloud account of its own and needs none. The desktop app of the cloud service keeps a folder
on this computer in step with the cloud, and that is the most reliable way to get a scan there: the file is
on the computer first, so nothing is lost when the network is down, and the service uploads it when it can.

1. Install the service's desktop app and sign in: OneDrive is part of Windows; for Google Drive use *Google
   Drive for desktop*, for Dropbox the Dropbox app. Each makes a folder, such as
   `C:\Users\you\OneDrive`, `G:\My Drive` or `C:\Users\you\Dropbox`.
2. Either choose a folder inside it as the save folder, so every document goes there; or keep saving locally and
   add **Copy to a folder** with a folder inside it, such as `C:\Users\you\OneDrive\Scans\{sender}`, with a
   condition if only some documents should go to the cloud.
3. With **Files On-Demand** (OneDrive) or **Stream files** (Google Drive), the copy is uploaded and the
   space on the computer can be freed afterwards; the file stays in the folder as a link.

The same goes for a NAS or a company file share: use its network path, such as `\\nas\documents`.

## Before saving: decide the details, the name and the folder

Tick **Run before saving** on a program or web address, and ScanTalon asks it about each file before the
file is written. You can plug in your own classification, a customer register, or an AI service, and
ScanTalon does not need to know any of them.

The question is the JSON above, without `files` (nothing is written yet), with `"stage": "before"` and
`name`, the suggested file name. A program reads it on standard input and writes its answer to standard
output. A web address gets it as the body and answers in its response. The answer is JSON, and every
field is optional:

```json
{ "name": "2026-12-01 Example AS 2026-0417", "folder": "Accounts\\2026\\Example AS", "kind": "Faktura", "sender": "Example AS", "dueDate": "2026-12-15", "amount": "12500.00" }
```

- `name` is the file name without extension. Characters Windows does not allow are removed.
- `folder` is a folder under the save folder (`Accounts\2026`), or a full path on a drive (`D:\Accounts`). It
  overrides the archive rules. A network path (`\\server\share`), or a folder that climbs out of the save
  folder with `..`, is not used, because the answer may come from a service or from recognised text. To
  file on a network share, make it the save folder. A folder that cannot be made leaves the file in the save
  folder.
- `kind`, `sender`, `date`, `dueDate`, `amount`, `account`, `kid`, `invoiceNumber` and
  `organisationNumber` replace what ScanTalon read. `null` removes a detail.
- Amounts must be a JSON number or `"12500.00"`, and dates must be `"2026-12-15"`. Accounts and KIDs must pass
  their check digits. A value that does not is left out, so a mistake in the step can never put a wrong
  sum or account on a payment.
- Other lines a program writes before the JSON are ignored.

If the step fails or does not answer, the file is saved as ScanTalon would have named it, and you are
told. Several steps run in order, and each gets the details as the previous one left them.

```powershell
# C:\Scripts\name.ps1 — files invoices from known customers in their own folder
$q = [Console]::In.ReadToEnd() | ConvertFrom-Json
$customers = @{ '987654325' = 'Example AS' }
$name = $customers[$q.organisationNumber]
if ($name) { @{ sender = $name; folder = "Customers\$name" } | ConvertTo-Json -Compress }
```

## When the receiver cannot be reached

If a web address, a mail server or a folder cannot be reached right now, the document waits in a queue
and is handed on later by itself. That covers no network, a server that is off, busy or down (HTTP 408, 429
and 5xx, SMTP 4xx), and a network share or disk that is gone. Your receiver can answer 503 to say "try
again later".

- It is tried again after 1, 5 and 15 minutes, then every hour, and at once when the network comes back.
- The queue is kept on disk (`%LOCALAPPDATA%\ScanTalon\action-queue.json`, without any tokens), so it
  survives closing ScanTalon or restarting Windows. What is waiting is tried as soon as ScanTalon starts.
- **After a day without an answer, ScanTalon gives up** and tells you, with **Try again**. It also gives up
  at once if the receiver answers but refuses (401, 404 and the like), if the action was removed or turned
  off, or if the saved file was moved.
- The Save card shows what is waiting, with **Try now** and **Discard**.

An action is tried again as it is set up at that moment, so a corrected address or token applies.
Programs are not queued: a program that fails is reported at once. Use a webhook, e-mail or a folder when
the receiver may be away. Because a call can be made again, a receiver that must never get the same
document twice can recognise it by its `id`.

## Sent documents

**Save → After saving → the clock button** (or **File → Sent documents …**) lists the last 200 runs: when,
which action, which file, how it went and what the receiver answered. Select one to **Run again** (with the
action as it is set up now), **Open file**, or **Open** where the receiver put it. Tests and steps before
saving are listed too, so you can see what your step answered.

![Sent documents: what was handed on, where, and what the receiver answered](../screendumps/sent-documents.png)

## Sharing a setup

**Export …** in the actions dialog writes the actions to a JSON file. Passwords, signing secrets and the
values of headers are left out, but header names are kept. **Import …** adds the actions of such a file on
another computer. They come in turned off, without any secret the file may carry: read through each one
(it may run a program or send your documents somewhere), fill in your secrets, press **Test** and turn it
on. Web addresses and arguments are exported as they are. Some services (Slack, Teams, Make, Home
Assistant) put their key in the address itself, so look through the file before you share it.

## Control ScanTalon from other programs

**The command line** always works, also while ScanTalon runs in the background:

```
ScanTalon.exe --scan
ScanTalon.exe --scan --profile "Receipt"
```

The scan goes into the save folder, named and handed on as with Ctrl+Alt+S. This suits a desktop shortcut,
a Stream Deck button ("Open" action), AutoHotkey or Task Scheduler.

![Settings for control from other programs](../screendumps/remote-control.png)

**The local API** must be turned on under **File → Control from other programs …**. It listens on
`localhost` only (port 47110 unless you change it), so nothing on the network can reach it. Every request
needs the key shown there, as `Authorization: Bearer <key>` or `X-ScanTalon-Key: <key>`.

| Request | Answer |
|---|---|
| `GET /status` | `{"version", "scanner", "canScan", "busy", "waiting", "profiles"}` |
| `POST /scan` | scans into the save folder and answers when the file is saved, with its JSON. The body `{"profile": "Receipt"}` is optional. Answers 409 when busy or without a scanner, and 404 for an unknown profile. |
| `GET /last` | the JSON of the last saved document |
| `GET /last/file` | the last saved file itself |

```powershell
$key = '<key>'
$doc = Invoke-RestMethod -Method Post http://localhost:47110/scan -Headers @{ Authorization = "Bearer $key" } -Body '{"profile":"Receipt"}'
Invoke-WebRequest http://localhost:47110/last/file -Headers @{ Authorization = "Bearer $key" } -OutFile "$env:TEMP\scan.pdf"
```

In Home Assistant, a `rest_command` with the URL `http://<this computer>:47110/scan` will not work, as
the API only answers this computer. If another program already uses the port, on 127.0.0.1 or ::1, the
API does not start, and ScanTalon tells you, so the key is never sent to that program. Run a small relay on it, or start the scan with the command line over
SSH. A new key shuts out every program that has the old one.

## Conditions and order

Each action can be limited to documents whose kind or sender contains a text (for example "Faktura"), or
to one scan profile. Actions run one after the other, in the order listed. If one fails, the others still
run. The saved file stays where it is, whatever happens to the actions.
