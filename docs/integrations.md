# Integrations: handing saved documents on

ScanTalon can hand every saved document on to another program, a web service or a folder. That
includes saves from the window, from **Scan to folder**, from **Ctrl+Alt+S** and from the scanner's panel.
Set it up under **Save → After saving → Set up …** (also in the File menu). Pick a template, fill in your
address or program, and press **Test with the last saved file**.

The receiver does not need to parse anything. Every action gets the same details in a fixed form:

```json
{
  "files": ["D:\Archive\2026-12-01 Faktura Example AS.pdf"],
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
  "source": "panel"
}
```

A detail that was not found is `null`. Dates are always `yyyy-MM-dd` and sums use a dot. `source` says
where the scan or save was started: `app`, `shortcut` or `panel`.

## Placeholders

These can be used in arguments, web addresses, form fields, header values and folders:

| Placeholder | Value |
|---|---|
| `{file}` | the saved file (the first, when JPEG/PNG wrote one per page) |
| `{files}` | every file; on its own as an argument it gives one argument per file |
| `{folder}`, `{name}` | the file's folder, and its name without extension |
| `{kind}`, `{sender}` | "Faktura", "Example AS" |
| `{date}`, `{duedate}` | `2026-12-01`, `2026-12-15` |
| `{amount}`, `{account}`, `{kid}`, `{invoice}`, `{org}` | the numbers, without spaces or dots |
| `{profile}`, `{pages}`, `{source}` | the scan profile, the page count, where it was started |
| `{json}` | all of the above as JSON |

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

*Headers* such as `Authorization: Bearer …` are stored encrypted for your Windows user. A status outside
200–299 is shown with the start of the server's answer.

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

## Copy to a folder

This copies the file to another folder: a cloud folder, a network share, or the inbox of a program that
picks up files by itself. The folder may use placeholders, for example `D:\OneDrive\Bills\{sender}`. An
existing file is never replaced; the copy gets a number, "(2)".

## When the receiver cannot be reached

If a web address or a folder cannot be reached right now, the document waits in a queue and is handed
on later by itself. That covers no network, a server that is off, busy or down (HTTP 408, 429 and 5xx),
and a network share or disk that is gone. Your receiver can answer 503 to say "try again later".

- It is tried again after 1, 5 and 15 minutes, then every hour, and at once when the network comes back.
- The queue is kept on disk (`%LOCALAPPDATA%\ScanTalon\action-queue.json`, without any tokens), so it
  survives closing ScanTalon or restarting Windows. What is waiting is tried as soon as ScanTalon starts.
- **After a day without an answer, ScanTalon gives up** and tells you, with **Try again**. It also gives up
  at once if the receiver answers but refuses (401, 404 and the like), if the action was removed or turned
  off, or if the saved file was moved.
- The Save card shows what is waiting, with **Try now** and **Discard**.

An action is tried again as it is set up at that moment, so a corrected address or token applies.
Programs are not queued: a program that fails is reported at once. Use a webhook or a folder when the
receiver may be away. Because a call can be made again, a receiver that must never get the same document
twice can recognise it by the file path in the JSON.

## Conditions and order

Each action can be limited to documents whose kind or sender contains a text (for example "Faktura"), or
to one scan profile. Actions run one after the other, in the order listed. If one fails, the others still
run. The saved file stays where it is, whatever happens to the actions.
