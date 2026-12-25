# LocalLeaf 1.2

LocalLeaf is a Windows desktop editor and PDF previewer built with C# and WPF on .NET 10. It runs Tectonic and Poppler locally. The application does not use a web server, remote PDF renderer or account.

## Working with the editor

1. Open **dist/LocalLeaf.exe** on Windows x64 with the .NET 10 Desktop Runtime installed. Keep a shortcut pointing to **dist/LocalLeaf.exe**. Publishing an update replaces the executable at that path. For a Start menu entry, copy the shortcut into **shell:programs** once.
2. Paste LaTeX on the left, drop a .tex file, or choose **Open**. Open the main file of a multi-file project to resolve relative inputs in its directory. Pasted standalone text in an untitled document has no project folder.
3. Choose **Immediate**, **1s**, **2s**, **3s**, **4s**, **5s** or **None** from **Auto-render**. The default is **3s**. Each edit restarts the delay. Opening a file renders it immediately unless you selected **None**, which waits for a manual render. Autosave stays on in every mode. Returning to the exact source and project folder of the current preview reuses that PDF. Press **Ctrl+Enter** or **Render** for an immediate rebuild, including after changes to external inputs or images. Press **Esc** to cancel a build.
4. Preview the pages on the right. Drag the centre divider, use the page arrows, select **Width** or **Fit**, or zoom using **+**, **−**, or **Ctrl+mouse wheel** over the preview. Ctrl+0 restores fit to width.
5. **Save PDF** (Ctrl+S) exports the full previewed document without recompiling it. **Save source** (Ctrl+Shift+S) separately writes a UTF-8 .tex file.

## Appearance

The three buttons on the toolbar select **System** (monitor), **Light** (sun) and **Dark** (moon). System is the default and follows the Windows app colour setting while LocalLeaf is open. The choice persists in **%LOCALAPPDATA%\LocalLeaf\appearance.json** independently of the document. The editor, syntax highlighting, build log and surrounding workspace change with the theme. The PDF retains its original page colours.

## Resume your last session

Open LocalLeaf normally to continue where you left off. It restores the editor text, including incomplete LaTeX, the caret position, the project folder when available and the selected render delay. When auto-render is on, a fresh preview follows. The app can restore your edits even if the original file was moved or deleted. Launching with an explicit .tex file takes priority.

LocalLeaf writes one rolling, unencrypted recovery file at **%LOCALAPPDATA%\TexDesk\Drafts\latest.json**. The previous TeX Desk path is retained so existing drafts reopen automatically. It updates after 3.5 seconds without a text change and immediately on normal close, independently of compilation. Normal close never asks you to save. The recovery copy is separate from the original source and PDF. A crash or forced termination can lose changes made since the last automatic save. Closing an empty editor replaces the previous text with an empty session. If a write fails on close, the app asks before discarding changes.

Opening another document replaces this recovery copy. When switching away from unsaved edits, choose **Yes** to save them separately, **No** to replace them, or **Cancel** to stay in the editor. Use **Save source** for anything you need to retain separately.

On the first launch after upgrading, if there is no session file, LocalLeaf can recover the newest timestamped draft written by the previous version. This older draft opens as untitled with auto-render off. **Drafts** still lets you browse old .tex copies. The new version leaves those files untouched.

## Highlighting and navigation

AvalonEdit runs inside the editor. LaTeX rules are embedded in the executable. Structural commands appear in purple, other commands in blue, options in teal, mathematics in pink and comments in muted green. The left margin shows line numbers and fold controls for multi-line environments. Folding only changes the display. An error with a main-source line number highlights that line until the next edit. Links and email addresses in the editor have no click actions.

## Offline operation

LocalLeaf requires no network connection. The single executable includes the UI, AvalonEdit, Tectonic, Poppler, a local TeX bundle and default settings. The .NET host extracts them to a per-build cache on first launch. A cold start or first render can take longer while the runtime unpacks and TeX prepares its format. The executable is independent of the original release folder. This build is intended for local use on your machine. Review the separate tool and font licences before distributing it. It passes a local directory bundle and the --only-cached and --untrusted options to Tectonic on every run. Missing resources cause a local error. The editor has no download mode. Poppler renders the generated PDF locally.

**Packages → Check offline** runs generated examples at 10, 11 and 12 pt. Additional package names can be checked with a comma-separated list. The checks cover article, Roboto, geometry, titlesec, xcolor, enumitem, iftex, hyperref and common maths fonts. A check does not install anything. See **View log** if your project uses resources absent from the bundle.

To add packages, prepare a compatible Tectonic directory bundle separately and copy it into **release/bundle** while the editor is closed. Rebuild the executable with **Publish.ps1** after changing this folder. Keep a backup of the existing folder. A directory bundle contains its SHA256SUM marker and the support files at the top level. You can prepare a larger bundle on a connected machine with a separate Tectonic installation using generic examples, without transferring the private project. If the data was prepared using Tectonic's v33 cache, take the populated folder under packages/bundles/data named with a 64-character digest and put that digest in a plain ASCII file named SHA256SUM in the copy. Use a matching version of Tectonic.

Use trusted files and keep the source, included files and drafts on local, non-synced storage. The app does not control operating-system sync, mapped drives or other programs. Offline compilation is not a security sandbox. XeTeX layout can differ from pdfLaTeX. The main input is passed via standard input and appears as texput.tex in compiler messages.

## Configuration and code layout

Change **app/settings.json** and republish to adjust the editor, delay, zoom range, preview size and compiler limits. The default render delay is controlled by RenderDelaySeconds (-1 for manual, 0 for immediate, or 1 through 5). AutosaveDelayMs defaults to 3500. Existing sessions with automatic rendering disabled reopen with None. The app validates settings at startup.

The solution has two application projects.

- **app** contains WPF views, dialogs, keyboard and mouse handling, AvalonEdit and bitmap display. App.xaml.cs constructs the services and injects them into the editor view model. MainWindow binds to its properties and commands.
- **core** targets .NET 10 without WPF. Editing contains the view model, commands and dialog contract. Storage handles atomic file writes and session recovery. Rendering runs Tectonic and Poppler and returns a PDF and PNG bytes.

Edit **core/Messages.resx** for messages, **app/Themes** for colours and controls, **app/Resources/LaTeX.xshd** for syntax rules and **core/Configuration/PackageCheck.tex** for the offline test document. Rebuild after changing these embedded resources. Compiler restrictions remain in code.

## Building from source on Windows x64

Open LocalLeaf.slnx with the .NET 10 SDK installed. The framework-dependent release requires the .NET 10 Desktop Runtime. The Git repository includes the pinned AvalonEdit 6.3.1.120 NuGet package in vendor, a local-only NuGet.Config, lock files and the MIT notices. The separate Tectonic and Poppler executables and the TeX resource bundle stay in the local **release** folder, outside version control.

1. Run `dotnet restore LocalLeaf.slnx --configfile NuGet.Config --locked-mode` from the extracted source root. Run `dotnet build LocalLeaf.slnx -c Release --no-restore` to compile all projects and enforce the style checks.
2. Place tectonic.exe and the prepared bundle directory under release. Use a writable local folder for the generated packages cache.
3. Place Poppler's pdfinfo.exe, pdftoppm.exe and required runtime DLLs under release/poppler.
4. Run **Publish.ps1** from PowerShell. The script uses the project’s offline package source, builds a framework-dependent single file, and runs its `--verify` mode with an isolated session. The check creates the WPF window handle, renders an 11 pt document and verifies that a preview image and export are available. A successful run writes **dist/LocalLeaf.exe**. The single-file profile omits the optional ILLink analyzer because its package is unavailable in the offline feed. Trimming is off.

## Automated tests

Run these commands from the solution directory on Windows.

- `dotnet test` runs the fast session and WPF tests. They exercise the actual editor, controls, render delays, independent autosave, system and manual themes, window close and reopen. A controllable compiler keeps a render in progress during close. No TeX bundle or interactive desktop input is needed.
- `dotnet test -p:FullSuite=true` also runs the real offline Tectonic and Poppler tools in **release**. It checks the test article, preview layout, zoom, folding, undo, delayed rendering, autosave, recovery, pagination, missing packages and PDF export.

**tests/LocalLeaf.Tests.csproj** launches an in-process WPF test executable on an STA thread. WPF automation peers invoke controls through their normal bindings. The executable exits with a failure code if an assertion fails. The suite runs as a single command without a NuGet test adapter, so individual cases do not appear in Test Explorer.

## Local build files

**.scratch/** is ignored by Git. It holds build outputs, intermediate files, restored packages, isolated test data and screenshots. The full suite writes layout snapshots to **.scratch/screenshots/** for debugging. Automated assertions determine the result. Tests use their own recovery directories and leave your editor session untouched. The installed app in **release/** runs independently of **.scratch/**.

## Code style

The SDK analyzers use **.editorconfig** and **Directory.Build.props**. A build fails on explicit local types where `var` can be inferred, missing control-flow braces, or incorrect brace placement. Run `dotnet format LocalLeaf.slnx --no-restore` to apply fixes.

The MIT licence in LICENSE.txt covers LocalLeaf's own code. AvalonEdit, the separate tools and TeX resources retain their respective licences.
