using System.Text;

namespace LocalLeaf.Core;

public sealed class DocumentViewModel : ViewModelBase
{
    private readonly DocumentState document;
    private readonly IEditorDialogs dialogs;
    private readonly IDocumentFiles files;
    private string? original = "";
    private bool sessionActive;

    public DocumentViewModel(
        DocumentState document,
        IEditorDialogs dialogs,
        IDocumentFiles files,
        DraftViewModel draftViewModel,
        OperationsViewModel operationsViewModel,
        PreviewViewModel previewViewModel,
        RedactionViewModel redactionViewModel)
    {
        this.document = document;
        this.dialogs = dialogs;
        this.files = files;
        DraftViewModel = draftViewModel;
        OperationsViewModel = operationsViewModel;
        PreviewViewModel = previewViewModel;
        RedactionViewModel = redactionViewModel;
        Status = previewViewModel.ShowSetup ? Messages.NeedBundle : Messages.Opening;
        previewViewModel.StatusChanged += Message;
        redactionViewModel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(RedactionViewModel.Redacting))
            {
                previewViewModel.HideSetup();
                Changed(nameof(ActivePanelViewModel));
            }
        };

        Open = operationsViewModel.Command(() => Choose(null));
        OpenDraft = operationsViewModel.Command(() => Choose(draftViewModel.Folder));
        SaveSource = operationsViewModel.Command(() => WriteSource(), () => !IsEmpty);
        Export = operationsViewModel.Command(SavePdf, () => previewViewModel.HasPreview && !previewViewModel.Stale);
    }

    public OperationsViewModel OperationsViewModel
    {
        get;
    }
    public DraftViewModel DraftViewModel
    {
        get;
    }
    public PreviewViewModel PreviewViewModel
    {
        get;
    }
    public RedactionViewModel RedactionViewModel
    {
        get;
    }
    public ViewModelBase ActivePanelViewModel => RedactionViewModel.Redacting ? RedactionViewModel : PreviewViewModel;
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
            if (OperationsViewModel.IsClosing || value == RenderDelaySeconds || value is < RenderDelay.None or > RenderDelay.Maximum)
            {
                return;
            }

            document.RenderDelaySeconds = value;
            Changed();
            sessionActive = true;
            DraftViewModel.Save(Snapshot);
            PreviewViewModel.DelayChanged();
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
        OperationsViewModel.RefreshCommands();
        RedactionViewModel.RefreshMatches();
    }

    public void Initialize(string? startupFile)
    {
        Session? state = null;
        try
        {
            state = DraftViewModel.Read();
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
        PreviewViewModel.Reset();
        DocumentLoaded?.Invoke();
        DocumentChanged();
    }

    public void Edit(string text)
    {
        if (OperationsViewModel.IsClosing || Text == text)
        {
            return;
        }

        sessionActive = true;
        document.Text = text;
        DocumentChanged();
        PreviewViewModel.Edited();
        Schedule();
    }

    private void Schedule()
    {
        DraftViewModel.Schedule(() => Snapshot);
        PreviewViewModel.ScheduleRender();
    }

    private void StopDelay()
    {
        PreviewViewModel.CancelScheduledRender();
        DraftViewModel.Cancel();
    }

    public bool TryClose()
    {
        if (!OperationsViewModel.IsClosing)
        {
            StopDelay();
            RedactionViewModel.FlushRules();
            if (sessionActive && !DraftViewModel.Save(Snapshot) && !dialogs.ConfirmLoss(DraftViewModel.DraftError!))
            {
                return false;
            }

            OperationsViewModel.Close();
        }

        return OperationsViewModel.IsIdle;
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
        if (!OperationsViewModel.IsIdle || OperationsViewModel.IsClosing)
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
            DraftViewModel.Save(Snapshot);
            PreviewViewModel.RenderOnOpen();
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
            DraftViewModel.Save(Snapshot);
            PreviewViewModel.ScheduleRender();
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
            var pdf = PreviewViewModel.Preview!.Pdf;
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
