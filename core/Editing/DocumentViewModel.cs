using System.Text;

namespace LocalLeaf.Core;

public sealed class DocumentViewModel : ViewModelBase
{
    private readonly DocumentState document;
    private readonly IEditorDialogs dialogs;
    private readonly IDocumentFiles files;
    private string? original = "";
    private bool sessionActive;

    public DocumentViewModel(DocumentState document, DocumentOperations operations, IEditorDialogs dialogs,
        IDocumentFiles files, DraftViewModel drafts, PreviewViewModel preview, RedactionViewModel redaction)
    {
        this.document = document;
        this.dialogs = dialogs;
        this.files = files;
        Drafts = drafts;
        Operations = operations;
        Rendering = preview;
        Redaction = redaction;
        Status = preview.ShowSetup ? Messages.NeedBundle : Messages.Opening;
        preview.StatusChanged += Message;
        redaction.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(Redaction.Redacting))
            {
                preview.HideSetup();
                Changed(nameof(ActivePanel));
            }
        };

        Open = operations.Command(() => Choose(null));
        OpenDraft = operations.Command(() => Choose(drafts.Folder));
        SaveSource = operations.Command(() => WriteSource(), () => !IsEmpty);
        Export = operations.Command(SavePdf, () => preview.HasPreview && !preview.Stale);
    }

    public DocumentOperations Operations
    {
        get;
    }
    public DraftViewModel Drafts
    {
        get;
    }
    public PreviewViewModel Rendering
    {
        get;
    }
    public RedactionViewModel Redaction
    {
        get;
    }
    public ViewModelBase ActivePanel => Redaction.Redacting ? Redaction : Rendering;
    public event Action? DocumentLoaded;
    public EditorCommand Open
    {
        get;
    }
    public EditorCommand OpenDraft
    {
        get;
    }
    public EditorCommand SaveSource
    {
        get;
    }
    public EditorCommand Export
    {
        get;
    }
    public string Text => document.Text;
    public int Caret
    {
        get; set;
    }
    public bool IsEmpty => Text.Length == 0;
    public string FileHint => document.Source ?? Messages.Unsaved;
    public string FileLabel => Text == original ? FileName : string.Format(Messages.Modified, FileName);
    private string FileName => Path.GetFileName(document.Source) ?? Messages.Untitled;
    public string Status
    {
        get;
        private set => SetProperty(ref field, value);
    }
    public bool HasError
    {
        get;
        private set => SetProperty(ref field, value);
    }
    public IReadOnlyList<RenderDelay> RenderDelays => RenderDelay.Choices;
    private Session Snapshot => new(Text, document.Source, Text != original, document.AutoRender, Caret, RenderDelaySeconds);

    public int RenderDelaySeconds
    {
        get => document.RenderDelaySeconds;
        set
        {
            if (Operations.IsClosing || value == RenderDelaySeconds || value is < RenderDelay.None or > RenderDelay.Maximum)
            {
                return;
            }

            document.RenderDelaySeconds = value;
            Changed();
            sessionActive = true;
            Drafts.Save(Snapshot);
            Rendering.DelayChanged();
        }
    }

    private void Message(string text, bool error = false)
    {
        Status = text;
        HasError = error;
    }

    private void DocumentChanged()
    {
        Changed(nameof(Text));
        Changed(nameof(FileLabel));
        Changed(nameof(FileHint));
        Changed(nameof(IsEmpty));
        Operations.RefreshCommands();
        Redaction.RefreshMatches();
    }

    public void Initialize(string? startupFile)
    {
        Session? state = null;
        try
        {
            state = Drafts.Read();
            if (state is { AutoRender: false })
            {
                document.RenderDelaySeconds = RenderDelay.None;
            }
            else if (state?.RenderDelaySeconds is int seconds and >= 0 and <= RenderDelay.Maximum)
            {
                document.RenderDelaySeconds = seconds;
            }
        }
        catch (Exception ex)
        {
            Message(string.Format(Messages.RestoreFailed, ex.Message), true);
        }

        Changed(nameof(RenderDelaySeconds));
        if (startupFile != null)
        {
            LoadFile(startupFile);
        }

        if (sessionActive || state == null)
        {
            return;
        }

        try
        {
            // Keep the recovered text even when the project has moved.
            var path = state.Source;
            if (path != null && (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
                !path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase) || !Directory.Exists(Path.GetDirectoryName(path))))
            {
                path = null;
            }

            SetDocument(state.Text, path, state.Modified || path != state.Source, state.Caret);
            Schedule();
            Message(Messages.SessionRestored);
        }
        catch (Exception ex)
        {
            Message(string.Format(Messages.RestoreFailed, ex.Message), true);
        }
    }

    private void SetDocument(string text, string? path, bool modified, int caret)
    {
        sessionActive = true;
        document.Text = text;
        document.Source = path;
        original = modified ? null : text;
        Caret = Math.Clamp(caret, 0, text.Length);
        Rendering.Reset();
        DocumentLoaded?.Invoke();
        DocumentChanged();
    }

    public void Edit(string text)
    {
        if (Operations.IsClosing || Text == text)
        {
            return;
        }

        sessionActive = true;
        document.Text = text;
        DocumentChanged();
        Rendering.Edited();
        Schedule();
    }

    private void Schedule()
    {
        Drafts.Schedule(() => Snapshot);
        Rendering.ScheduleRender();
    }

    private void StopDelay()
    {
        Rendering.CancelScheduledRender();
        Drafts.Cancel();
    }

    public bool TryClose()
    {
        if (!Operations.IsClosing)
        {
            StopDelay();
            Redaction.FlushRules();
            if (sessionActive && !Drafts.Save(Snapshot) && !dialogs.ConfirmLoss(Drafts.DraftError!))
            {
                return false;
            }

            Operations.Close();
        }

        return Operations.IsIdle;
    }

    private void Choose(string? folder)
    {
        try
        {
            if (dialogs.Open(folder) is { } path)
            {
                LoadFile(path);
            }
        }
        catch (Exception ex)
        {
            Message(ex.Message, true);
        }
    }

    public void LoadFile(string path)
    {
        if (!Operations.IsIdle || Operations.IsClosing)
        {
            return;
        }

        try
        {
            if (!path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(Messages.ChooseTex);
            }

            var text = files.Read(path);
            if (Text != original)
            {
                var choice = dialogs.ConfirmReplace();
                if (choice == ReplaceChoice.Cancel || (choice == ReplaceChoice.Save && !WriteSource()))
                {
                    return;
                }
            }

            StopDelay();
            SetDocument(text, Path.GetFullPath(path), false, 0);
            Drafts.Save(Snapshot);
            Rendering.RenderOnOpen();
        }
        catch (Exception ex)
        {
            Message(ex.Message, true);
        }
    }

    private bool WriteSource()
    {
        try
        {
            if (dialogs.Destination(document.Source, false) is not { } path)
            {
                return false;
            }

            files.Save(path, Encoding.UTF8.GetBytes(Text), ".tex");
            document.Source = path;
            original = Text;
            DocumentChanged();
            Drafts.Save(Snapshot);
            Rendering.ScheduleRender();
            Message(string.Format(Messages.SourceSaved, document.Source));
            return true;
        }
        catch (Exception ex)
        {
            Message(ex.Message, true);
            return false;
        }
    }

    private void SavePdf()
    {
        try
        {
            var pdf = Rendering.Preview!.Pdf;
            if (dialogs.Destination(document.Source, true) is { } path)
            {
                files.Save(path, pdf, ".pdf");
                Message(string.Format(Messages.PdfSaved, path));
            }
        }
        catch (Exception ex)
        {
            Message(ex.Message, true);
        }
    }
}
