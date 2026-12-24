using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace IrisToys;

public enum RenamePart { Name, Extension, Both }

public enum RenameCase { Keep, Lower, Upper, Title, Sentence }

internal sealed record RenameRules(
    string Search, string Replace, bool UseRegex, bool MatchCase, bool AllMatches, RenamePart Part, RenameCase Case);

internal readonly record struct RenameItem(string Path, bool IsFolder, bool Include);

internal readonly record struct RenameResult(string NewName, string? Error);

/// <summary>Calcula os nomes novos e aponta conflitos, sem tocar nos arquivos.</summary>
internal static partial class RenamePlanner
{
    private static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();

    // {n}, {n:001} (começo e número de casas) e {data}
    [GeneratedRegex(@"\{n(?::(?<start>\d{1,9}))?\}|\{data\}")]
    private static partial Regex Token();

    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\..*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Reserved();

    /// <exception cref="ArgumentException">Expressão regular inválida.</exception>
    /// <exception cref="RegexMatchTimeoutException">Expressão regular lenta demais.</exception>
    public static RenameResult[] Plan(IReadOnlyList<RenameItem> items, RenameRules rules)
    {
        var options = RegexOptions.CultureInvariant | (rules.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
        var search = rules.Search.Length == 0
            ? null
            : new Regex(rules.UseRegex ? rules.Search : Regex.Escape(rules.Search), options, TimeSpan.FromMilliseconds(300));

        var results = new RenameResult[items.Count];
        var counter = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var old = Path.GetFileName(items[i].Path);
            var name = items[i].Include ? NewName(items[i], old, search, rules, ref counter) : old;
            results[i] = new RenameResult(name, name == old ? null : InvalidReason(name));
        }
        MarkConflicts(items, results);
        return results;
    }

    private static string NewName(RenameItem item, string old, Regex? search, RenameRules rules, ref int counter)
    {
        // ".gitignore" e pastas não têm extensão a separar.
        var dot = item.IsFolder ? -1 : old.LastIndexOf('.');
        var (stem, ext) = dot > 0 ? (old[..dot], old[(dot + 1)..]) : (old, "");
        var part = rules.Part switch
        {
            RenamePart.Name => stem,
            RenamePart.Extension => ext,
            _ => old,
        };
        if (rules.Part == RenamePart.Extension && dot <= 0) return old;

        if (search is not null)
        {
            if (!search.IsMatch(part)) return old;
            part = ReplaceMatches(part, search, rules, item, counter++);
        }
        else if (rules.Replace.Length > 0)
        {
            part = Expand(rules.Replace, item, counter++, piece => piece); // busca vazia troca tudo
        }
        part = ChangeCase(part, rules.Case);

        return rules.Part switch
        {
            RenamePart.Name => dot > 0 ? $"{part}.{ext}" : part,
            RenamePart.Extension => part.Length == 0 ? stem : $"{stem}.{part}",
            _ => part,
        };
    }

    private static string ReplaceMatches(string text, Regex search, RenameRules rules, RenameItem item, int index)
    {
        var previousEnd = -1;
        return search.Replace(text, match =>
        {
            // ".*" também casa com o vazio no fim do texto; sem isto a troca sairia duas vezes.
            if (match.Length == 0 && match.Index == previousEnd) return "";
            previousEnd = match.Index + match.Length;
            return Expand(rules.Replace, item, index, piece => rules.UseRegex ? match.Result(piece) : piece);
        }, rules.AllMatches ? -1 : 1);
    }

    /// <summary>Troca {n} e {data}; o texto entre eles passa por <paramref name="literal"/> em separado,
    /// para "$1{n}" não virar o grupo 11.</summary>
    private static string Expand(string template, RenameItem item, int index, Func<string, string> literal)
    {
        var text = new StringBuilder();
        var position = 0;
        foreach (Match token in Token().Matches(template))
        {
            text.Append(literal(template[position..token.Index]));
            position = token.Index + token.Length;
            var start = token.Groups["start"];
            text.Append(token.Value == "{data}"
                ? File.GetLastWriteTime(item.Path).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : ((start.Success ? long.Parse(start.Value, CultureInfo.InvariantCulture) : 1) + index)
                    .ToString(CultureInfo.InvariantCulture).PadLeft(start.Success ? start.Length : 1, '0'));
        }
        return text.Append(literal(template[position..])).ToString();
    }

    private static string ChangeCase(string text, RenameCase change)
    {
        var culture = CultureInfo.CurrentCulture;
        var lower = text.ToLower(culture);
        return change switch
        {
            RenameCase.Lower => lower,
            RenameCase.Upper => text.ToUpper(culture),
            RenameCase.Title => culture.TextInfo.ToTitleCase(lower),
            RenameCase.Sentence when lower.Length > 0 => char.ToUpper(lower[0], culture) + lower[1..],
            _ => text,
        };
    }

    private static string? InvalidReason(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "O nome ficaria vazio";
        if (name.IndexOfAny(InvalidChars) >= 0) return "Tem caractere que o Windows não aceita";
        if (name[^1] is '.' or ' ') return "Termina em ponto ou espaço";
        if (name.Length > 255) return "Nome longo demais";
        return Reserved().IsMatch(name) ? "Nome reservado do Windows" : null;
    }

    private static void MarkConflicts(IReadOnlyList<RenameItem> items, RenameResult[] results)
    {
        var leaving = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < items.Count; i++)
        {
            if (!Changes(i)) continue;
            leaving.Add(items[i].Path);
            var target = RenameEngine.Sibling(items[i].Path, results[i].NewName);
            targets[target] = targets.GetValueOrDefault(target) + 1;
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (!Changes(i) || results[i].Error is not null) continue;
            var target = RenameEngine.Sibling(items[i].Path, results[i].NewName);
            if (targets[target] > 1)
                results[i] = results[i] with { Error = "Nome repetido na lista" };
            else if (!leaving.Contains(target) && Path.Exists(target))
                results[i] = results[i] with { Error = "Já existe um item com esse nome" };
        }

        bool Changes(int i) => results[i].NewName != Path.GetFileName(items[i].Path);
    }
}
