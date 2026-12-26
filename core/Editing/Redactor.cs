using System.ComponentModel;
using System.Text;

namespace LocalLeaf.Core;

public sealed class RuleRow(Replacement rule) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? Edited;
    public string Find
    {
        get => rule.Find;
        set => Update(rule with { Find = value });
    }
    public string Replace
    {
        get => rule.Replace;
        set => Update(rule with { Replace = value });
    }
    public bool Enabled
    {
        get => rule.Enabled;
        set => Update(rule with { Enabled = value });
    }

    public int Count
    {
        get; internal set;
    }
    internal void Refresh() => PropertyChanged?.Invoke(this, new(nameof(Count)));
    internal Replacement Value => rule;

    private void Update(Replacement next)
    {
        if (rule == next)
        {
            return;
        }

        rule = next;
        PropertyChanged?.Invoke(this, new(null));
        Edited?.Invoke();
    }
}

public sealed record TextMatch(int Offset, int Length, RuleRow Rule);

public static class Redactor
{
    // Leftmost match wins. At the same offset, prefer the longest literal.
    public static List<TextMatch> Find(string text, IEnumerable<RuleRow> rows)
    {
        var byFirst = rows.Where(r => r.Enabled && !string.IsNullOrWhiteSpace(r.Find))
            .OrderByDescending(r => r.Find.Length).ToLookup(r => r.Find[0]);
        var matches = new List<TextMatch>();
        for (var i = 0; i < text.Length; i++)
        {
            foreach (var row in byFirst[text[i]])
            {
                if (text.AsSpan(i).StartsWith(row.Find, StringComparison.Ordinal))
                {
                    matches.Add(new(i, row.Find.Length, row));
                    i += row.Find.Length - 1;
                    break;
                }
            }
        }

        return matches;
    }

    public static string Apply(string text, IEnumerable<TextMatch> matches)
    {
        var result = new StringBuilder();
        var offset = 0;
        foreach (var match in matches)
        {
            var value = match.Rule.Replace;
            result.Append(text, offset, match.Offset - offset);
            result.Append(string.IsNullOrWhiteSpace(value) ? Messages.DefaultMask : value);
            offset = match.Offset + match.Length;
        }

        return result.Append(text, offset, text.Length - offset).ToString();
    }
}
