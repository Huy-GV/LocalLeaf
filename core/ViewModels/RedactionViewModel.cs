using System.Collections.ObjectModel;
using System.Text;

namespace LocalLeaf.Core;

public sealed class RedactionViewModel : ViewModelBase
{
    private readonly DocumentState document;
    private readonly OperationsViewModel operationsViewModel;
    private readonly ICompiler compiler;
    private readonly IEditorDialogs dialogs;
    private readonly IDocumentFiles files;
    private readonly IRedactionStore rulesStore;

    public RedactionViewModel(DocumentState document, OperationsViewModel operationsViewModel, ICompiler compiler,
        IEditorDialogs dialogs, IDocumentFiles files, IRedactionStore rulesStore)
    {
        this.document = document;
        this.operationsViewModel = operationsViewModel;
        this.compiler = compiler;
        this.dialogs = dialogs;
        this.files = files;
        this.rulesStore = rulesStore;
        operationsViewModel.PropertyChanged += (_, _) => Changed(nameof(CanExportCopy));
        Cancel = operationsViewModel.Command(operationsViewModel.Cancel, allowBusy: true);
    }

    public EditorCommand Cancel
    {
        get;
    }

    private void Notify()
    {
        Changed(nameof(Matches));
        Changed(nameof(HasMatches));
        Changed(nameof(ActiveMatch));
        Changed(nameof(MatchLabel));
        Changed(nameof(RuleStatus));
        Changed(nameof(CopyStatus));
        Changed(nameof(CanExportCopy));
        Changed(nameof(CanEditRules));
        Changed(nameof(CanEdit));
        Changed(nameof(ExportingCopy));
    }

    private readonly Debouncer writeRules = new();
    private bool rulesLoaded;
    private bool dirtyRules;
    private bool invalidRules;
    private int currentMatch = -1;
    public ObservableCollection<RuleRow> Rules { get; } = [];
    public IReadOnlyList<TextMatch> Matches
    {
        get; private set;
    } = [];
    public TextMatch? ActiveMatch => currentMatch < 0 ? null : Matches[currentMatch];
    public event Action<TextMatch?>? HighlightsChanged;
    public bool Redacting
    {
        get; private set;
    }
    public bool NormalMode => !Redacting;
    public bool ExportingCopy
    {
        get; private set;
    }
    public bool CanEdit => !ExportingCopy;
    public bool CanEditRules => rulesLoaded && CanEdit;
    public bool CanExportCopy => operationsViewModel.IsIdle && Redacting && !invalidRules && Matches.Count > 0;
    public bool HasMatches => Matches.Count > 0;
    public string MatchLabel => currentMatch < 0 ? string.Format(Messages.TotalMatches, Matches.Count)
        : string.Format(Messages.MatchIndex, currentMatch + 1, Matches.Count);
    public string RuleStatus
    {
        get; private set;
    } = "";
    public string CopyStatus
    {
        get; private set;
    } = "";

    public void ToggleRedaction()
    {
        if (operationsViewModel.IsClosing || ExportingCopy)
        {
            return;
        }

        if (Redacting)
        {
            FlushRules();
            Redacting = false;
            Changed(nameof(Redacting));
            Changed(nameof(NormalMode));
            Matches = [];
            currentMatch = -1;
            HighlightsChanged?.Invoke(null);
            Notify();
            return;
        }

        Redacting = true;
        Changed(nameof(Redacting));
        Changed(nameof(NormalMode));
        if (!rulesLoaded)
        {
            try
            {
                foreach (var rule in rulesStore.Read())
                {
                    Attach(rule);
                }

                rulesLoaded = true;
                RuleStatus = Messages.RulesLocal;
            }
            catch (Exception)
            {
                RuleStatus = Messages.RulesReadError;
                Notify();
                return;
            }
        }

        if (Rules.Count == 0)
        {
            Attach(new("", ""));
        }

        RefreshMatches();
    }

    private RuleRow Attach(Replacement rule)
    {
        var row = new RuleRow(rule);
        row.Edited += RulesChanged;
        Rules.Add(row);
        return row;
    }

    public RuleRow? AddRule(string find = "")
    {
        if (!Redacting)
        {
            ToggleRedaction();
        }

        if (!CanEditRules)
        {
            return null;
        }

        var existing = Rules.FirstOrDefault(r => r.Find == find);
        if (existing != null)
        {
            return existing;
        }

        var blank = Rules.FirstOrDefault(r => r.Find.Length == 0 && r.Replace.Length == 0);
        if (blank != null)
        {
            blank.Find = find;
            return blank;
        }

        var row = Attach(new(find, ""));
        RulesChanged();
        return row;
    }

    public void RemoveRule(RuleRow row)
    {
        row.Edited -= RulesChanged;
        Rules.Remove(row);
        RulesChanged();
    }

    private void RulesChanged()
    {
        dirtyRules = true;
        writeRules.Cancel();
        invalidRules = Rules.Any(r => string.IsNullOrWhiteSpace(r.Find) && (r.Find.Length + r.Replace.Length > 0))
            || Rules.Where(r => r.Find.Length > 0).GroupBy(r => r.Find).Any(g => g.Count() > 1);
        RuleStatus = invalidRules ? Messages.InvalidRules : Messages.RulesPending;
        if (!invalidRules)
        {
            writeRules.Schedule(TimeSpan.FromMilliseconds(400), FlushRules);
        }

        RefreshMatches();
    }

    internal void FlushRules()
    {
        writeRules.Cancel();
        if (!dirtyRules || invalidRules)
        {
            return;
        }

        try
        {
            rulesStore.Save(Rules.Where(r => r.Find.Length > 0).Select(r => r.Value).ToArray());
            dirtyRules = false;
            RuleStatus = Messages.RulesLocal;
        }
        catch (Exception)
        {
            RuleStatus = Messages.RulesWriteError;
        }

        Notify();
    }

    internal void RefreshMatches()
    {
        if (!Redacting)
        {
            return;
        }

        currentMatch = -1;
        CopyStatus = "";
        Matches = Redactor.Find(document.Text, Rules);
        foreach (var row in Rules)
        {
            row.Count = 0;
        }

        foreach (var match in Matches)
        {
            match.Rule.Count++;
        }

        foreach (var row in Rules)
        {
            row.Refresh();
        }

        HighlightsChanged?.Invoke(null);
        Notify();
    }

    public void NavigateMatch(int step, RuleRow? rule = null)
    {
        if (!HasMatches || rule?.Count == 0)
        {
            return;
        }

        var remaining = Matches.Count;
        do
        {
            currentMatch = currentMatch < 0 && step < 0 ? Matches.Count - 1
                : (currentMatch + step + Matches.Count) % Matches.Count;
        } while (rule != null && ActiveMatch!.Rule != rule && --remaining > 0);
        HighlightsChanged?.Invoke(ActiveMatch);
        Notify();
    }

    public async Task ExportCopyAsync(bool pdf)
    {
        if (!CanExportCopy || operationsViewModel.IsClosing)
        {
            return;
        }

        await operationsViewModel.RunAsync(token => WriteCopyAsync(pdf, token));
    }

    private async Task WriteCopyAsync(bool pdf, CancellationToken token)
    {
        FlushRules();
        var destination = Path.Combine(Path.GetDirectoryName(document.Source) ??
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "redacted.tex");
        ExportingCopy = true;
        CopyStatus = Messages.CopyWorking;
        Notify();
        try
        {
            var text = Redactor.Apply(document.Text, Matches);
            var path = dialogs.Destination(destination, pdf);
            if (path == null)
            {
                CopyStatus = "";
                return;
            }

            if (document.Source != null && Path.GetFullPath(path).Equals(Path.GetFullPath(document.Source), StringComparison.OrdinalIgnoreCase))
            {
                CopyStatus = Messages.KeepOriginal;
                return;
            }

            var bytes = pdf
                ? (await compiler.CompileAsync(text, null, 1, token)).Pdf
                : Encoding.UTF8.GetBytes(text);
            token.ThrowIfCancellationRequested();
            files.Save(path, bytes, pdf ? ".pdf" : ".tex");
            CopyStatus = Messages.CopySaved;
        }
        catch (OperationCanceledException)
        {
            CopyStatus = Messages.Cancelled;
        }
        catch (Exception)
        {
            // Compiler output can contain private text. Keep it out of logs and the regular preview.
            CopyStatus = Messages.CopyFailed;
        }
        finally
        {
            ExportingCopy = false;
            Notify();
        }
    }
}
