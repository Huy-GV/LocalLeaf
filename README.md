# LocalLeaf

Write LaTeX, preview the PDF and redact a copy for sharing, all offline on Windows. LocalLeaf runs Tectonic and Poppler on your machine. No account or upload is required.

<img width="1919" height="1021" alt="LocalLeaf showing LaTeX source alongside the rendered PDF" src="https://github.com/user-attachments/assets/6f08e988-7011-41a9-8634-986f6c2ee9ef" />

## Edit and preview

Open `dist/LocalLeaf.exe` on Windows x64 with the .NET 10 Desktop Runtime installed. Paste LaTeX or open a `.tex` file. If you cloned this repository, follow [Build and test](#build-and-test) first.

The preview updates three seconds after you stop typing. Choose **Immediate**, a delay of **1–5 seconds**, or **None** for manual rendering. Press **Ctrl+Enter** to render now. Use **Packages** in the status bar to check which packages work offline.

LocalLeaf saves one recovery draft after 3.5 seconds of inactivity and on close, even when compilation fails. Opening another document replaces the draft. Save the source separately to keep it.

## Redact a copy

1. Choose **Redact** or right-click selected text to create a rule. **Redact on** means the rules panel has replaced the preview.
2. Enter the text to find and its replacement. Leave the replacement blank to use `REDACTED`. Use **Add rule** below the list for more entries.
3. Review highlighted matches with the arrows or click a rule’s count to jump between occurrences. Uncheck a rule to skip it.
4. Choose **Export TeX** or **Export PDF**. PDF export compiles the edited copy in a temporary folder and requires a self-contained document. Close the panel to return to your original preview.

| Shortcut | Editing | Redact on |
| --- | --- | --- |
| Ctrl+S | Save PDF | Export redacted PDF |
| Ctrl+Shift+S | Save source | Export redacted TeX |

**Review the copy before sharing.** Matching is literal and case-sensitive, including comments and link targets. The longest match at each position wins. Replacements are applied once. Images, external files and text split across LaTeX commands can still reveal personal information.

The draft and rules are stored locally in plain text. Rules apply across documents and live in `%LOCALAPPDATA%\LocalLeaf\redaction-rules.json`. Use the bin button to delete a rule.

## Build and test

Use the .NET 10 SDK on Windows x64. Run `dotnet test` for the editor and session tests.

For offline rendering, supply `release/tectonic.exe`, a Tectonic directory bundle in `release/bundle/` and Poppler's `pdfinfo.exe`, `pdftoppm.exe` and their DLLs in `release/poppler/`. These files are outside Git.

Run `dotnet test -p:FullSuite=true` for integration tests. Run `.\Publish.ps1` to build and verify `dist/LocalLeaf.exe`.

LocalLeaf uses the MIT licence. Third-party tools, libraries and fonts retain their own licences.
