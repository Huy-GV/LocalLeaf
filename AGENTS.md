# LocalLeaf contributor rules

## Privacy comes first

- Never commit personal information in any form. This covers source, examples, tests, comments, filenames, paths, screenshots, logs, binary metadata, commit messages and private email addresses.
- Create synthetic fixtures from scratch. Use neutral labels, reserved example domains and relative paths. Replacing names in real documents can still expose identifying details.
- Keep real documents, drafts, exports and private backups outside the repository. Put generated test and build files in the ignored `.scratch/` directory. Never force-add ignored files.
- Before committing, inspect `git status --short`, `git diff --cached` and both identities with `git var GIT_AUTHOR_IDENT` and `git var GIT_COMMITTER_IDENT`. For commits made on behalf of the owner, use their GitHub username and GitHub no-reply address as author and committer. Never substitute a generic project identity. An assistant may be credited only as a co-author. Check binary contents and metadata separately. If privacy is uncertain, leave the file out.
- If you find personal information in history, stop publishing and report the affected paths without quoting the data. A deletion commit leaves earlier versions accessible.

## Design and style

- Keep the two-layer MVVM design. Put WPF views, bindings and platform adapters in `app/`. Keep editing, storage and rendering logic in `core/` independent of WPF.
- Prefer constructor dependency injection. Wire services in `App.xaml.cs`. Keep dependencies explicit and avoid service locators and mutable global state.
- Apply SOLID principles. Give each type one responsibility, extend behaviour through composition, keep implementations interchangeable, use focused interfaces and depend on abstractions at I/O boundaries.
- Follow `.editorconfig`. Use `var` when the type can be inferred, always brace control flow and place braces on their own lines. Keep settings and user-facing text in configuration and resources.
- Preserve offline operation. Never fetch packages at runtime or send document content over the network.

## Verification

- Add automated coverage for changed behaviour and a regression test for each bug fix. Exercise WPF interactions through automation peers. Isolate drafts and preferences from the user's profile and keep test windows hidden.
- Run `dotnet test` before committing. Run `dotnet test -p:FullSuite=true` for rendering, file handling and integration changes. Use `.\Publish.ps1` to verify packaging changes. Report any skipped or failing checks.
