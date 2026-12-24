using System.IO;

namespace IrisToys;

/// <summary>O que o último "Renomear" fez, para poder desfazer.</summary>
internal sealed record RenameBatch(IReadOnlyList<(string From, string To)> Steps, IReadOnlyList<string> Inputs, int Count);

/// <summary>Renomeia tudo ou nada: numa falha, o que já mudou volta ao nome antigo.</summary>
internal static class RenameEngine
{
    /// <summary>Vale enquanto o app estiver aberto.</summary>
    public static RenameBatch? Last { get; private set; }

    public static string Sibling(string path, string name) => Path.Combine(Path.GetDirectoryName(path)!, name);

    /// <param name="changes">Caminho atual e nome novo, já validados pelo <see cref="RenamePlanner"/>.</param>
    /// <param name="inputs">O que o usuário escolheu, para voltar à mesma lista ao desfazer.</param>
    public static void Apply(IReadOnlyList<(string Path, string NewName)> changes, IReadOnlyList<string> inputs)
    {
        var steps = new List<(string From, string To)>();
        Transaction(steps, () =>
        {
            // De dentro para fora: renomear a pasta antes invalidaria o caminho do que está nela.
            foreach (var level in changes.GroupBy(c => Depth(c.Path)).OrderByDescending(g => g.Key))
                ApplyLevel(level, steps);
        });
        Last = new RenameBatch(steps, inputs, changes.Count);
    }

    public static RenameBatch Undo()
    {
        var batch = Last ?? throw new InvalidOperationException("Nada para desfazer.");
        var done = new List<(string From, string To)>();
        Transaction(done, () =>
        {
            foreach (var (from, to) in batch.Steps.Reverse()) Move(to, from, done);
        });
        Last = null;
        return batch;
    }

    private static void ApplyLevel(IEnumerable<(string Path, string NewName)> level, List<(string From, string To)> steps)
    {
        var moves = level.Select(c => (From: c.Path, To: Sibling(c.Path, c.NewName))).ToList();
        var leaving = moves.Select(m => m.From).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Quem quer um nome ainda ocupado por outro item da lista espera ele sair.
        var ready = new Stack<(string From, string To)>();
        var waiting = new Dictionary<string, (string From, string To)>(StringComparer.OrdinalIgnoreCase);
        foreach (var move in moves)
        {
            if (leaving.Contains(move.To) && !move.To.Equals(move.From, StringComparison.OrdinalIgnoreCase))
                waiting[move.To] = move;
            else
                ready.Push(move);
        }

        while (true)
        {
            while (ready.TryPop(out var move))
            {
                Move(move.From, move.To, steps);
                if (waiting.Remove(move.From, out var next)) ready.Push(next);
            }
            if (waiting.Count == 0) return;

            // Sobrou um ciclo (a vira b, b vira a): tira um do caminho com um nome provisório.
            var stuck = waiting.First().Value;
            var temporary = Sibling(stuck.From, $"~iris-{Guid.NewGuid():N}");
            Move(stuck.From, temporary, steps);
            waiting[stuck.To] = (temporary, stuck.To);
            if (waiting.Remove(stuck.From, out var freed)) ready.Push(freed);
        }
    }

    private static void Transaction(List<(string From, string To)> steps, Action work)
    {
        try
        {
            work();
        }
        catch (Exception e)
        {
            var stuck = 0;
            for (var i = steps.Count - 1; i >= 0; i--)
            {
                try { MoveItem(steps[i].To, steps[i].From); }
                catch (Exception r) when (r is IOException or UnauthorizedAccessException) { stuck++; }
            }
            throw new IOException(stuck == 0
                ? $"Nenhum nome foi alterado.\n{e.Message}"
                : $"Houve uma falha e {stuck} item(ns) não voltaram ao nome antigo. Confira a pasta.\n{e.Message}", e);
        }
    }

    private static void Move(string from, string to, List<(string From, string To)> steps)
    {
        try
        {
            MoveItem(from, to);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"{Path.GetFileName(from)}: {e.Message}", e);
        }
        steps.Add((from, to));
    }

    // Nenhum dos dois sobrescreve: se o destino existir, dá erro.
    private static void MoveItem(string from, string to)
    {
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }

    private static int Depth(string path) => path.Count(c => c == Path.DirectorySeparatorChar);
}
