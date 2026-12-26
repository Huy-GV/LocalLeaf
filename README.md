# LocalLeaf

Write LaTeX and preview the PDF side by side on Windows, entirely offline. Your work stays on your machine. No account or upload is required.

<img width="1919" height="1033" alt="image" src="https://github.com/user-attachments/assets/f15fadff-3442-4578-ace7-de44850ea629" />


## Start writing

Open `dist/LocalLeaf.exe` on Windows x64 with the .NET 10 Desktop Runtime installed. Paste LaTeX or open a `.tex` file.

- The preview updates after three seconds of inactivity. Choose **Immediate**, **1-5 seconds** or **None** for manual rendering.
- Press **Ctrl+Enter** to render now. Use the page arrows and zoom controls to review the result.
- Press **Ctrl+S** to export the PDF or **Ctrl+Shift+S** to save the LaTeX source.

LocalLeaf restores your latest text even if compilation fails. It saves one unencrypted draft after 3.5 seconds of inactivity and on close. Opening another file replaces that draft. Save the source separately to keep it.

Tectonic and Poppler run locally. Only bundled TeX packages are available. Use **Packages** to check compatibility and open only trusted documents.

## Build and test

Use the .NET 10 SDK on Windows x64. Run `dotnet test` for the editor and session tests.

For offline rendering, supply `release/tectonic.exe`, a Tectonic directory bundle in `release/bundle/` and Poppler's `pdfinfo.exe`, `pdftoppm.exe` and their DLLs in `release/poppler/`. These files are outside Git.

Run `dotnet test -p:FullSuite=true` for integration tests. Run `.\Publish.ps1` to build and verify `dist/LocalLeaf.exe`.

LocalLeaf uses the MIT licence. Third-party tools, libraries and fonts retain their own licences.
