using System.Globalization;
using Passenger.App.Database;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>A SQL file's completion, from its console's connection as it stands (<see cref="SqlCompletions"/>): the columns
/// of the tables its statement names, after a table's name or alias and a dot its columns, every table and view, the
/// schemas and the database's keywords; a file of no connection, or one not opened yet this session, its keywords alone.
/// A name typed as a word's first letter, or a dot after a name, opens the list. Reformat Code lays its statements out by
/// its database (<see cref="SqlFormatter"/>), a selection's statements alone, indented and broken as the file is. A
/// MongoDB console's completion is its shell's (<see cref="ShellCompletions"/>), a $ opening the list too.</summary>
internal sealed class SqlAssist(AssistContext context, CodeCompletion completion) : LanguageAssist
{
    /// <summary>A SQL file's database and what its connection holds, where it is a console; null for a file of none.</summary>
    public Func<OpenDocument, (DatabaseKind Kind, Task<SqlCatalog?> Catalog)?>? Live { get; set; }

    /// <summary>The console's or definition's connection without asking for its catalog. Holding the navigation gesture never connects.</summary>
    public Func<OpenDocument, DatabaseSource?>? Connection { get; set; }

    public Func<OpenDocument, DatabaseSource, SqlChecks.ObjectName, Task>? ShowDefinition { get; set; }

    public DatabaseSource? SourceOf(OpenDocument document) => document.Language == Language.Sql
        && Connection?.Invoke(document) is { Engine.SpeaksSql: true } source ? source : null;

    public Action? DeclarationAt(OpenDocument document, int offset)
    {
        if (SourceOf(document) is not { } source || ShowDefinition is not { } show)
        {
            return null;
        }
        (int from, string text) = Around(document, offset, source.Kind);
        return SqlChecks.ObjectAt(text, offset - from, source.Kind) is { } name
            ? () => IdeErrors.Observe(show(document, source, name)) : null;
    }

    public override Task<Action?> DefinitionAsync(int offset)
    {
        if (context.Editors.ActiveFile is not { } file || SourceOf(file) is null)
        {
            return NowhereToGo;
        }
        return Task.FromResult<Action?>(DeclarationAt(file, offset) ?? (() => context.Say(Refusals.NoDeclaration)));
    }

    /// <summary>How Reformat Code writes keywords, as Settings leaves it.</summary>
    public SqlKeywordCase Keywords { get; set; }

    private readonly Dictionary<CompletionItem, SqlCompletions.Candidate> offered = [];

    private static bool Owns(OpenDocument? document) => document is not null && SqlConsole.Speaks(document.Language);

    private static bool IsShell(OpenDocument document) => document.Language == Language.MongoDb;

    private static bool IsRedis(OpenDocument document) => document.Language == Language.Redis;

    public override bool Typed(string text)
    {
        if (context.Editors.Active is not { } typed || !Owns(typed))
        {
            return false;
        }
        TextSnapshot written = context.Editor.Document.Snapshot;
        int caret = context.Caret;
        bool shell = IsShell(typed);
        bool redis = IsRedis(typed);
        bool startsName = text.Length == 1 && (SqlNames.Starts(text[0]) || shell && text[0] == '$')
            && (caret < 2 || (redis ? char.IsWhiteSpace(written[caret - 2]) : !NamePart(written[caret - 2])));
        bool afterDot = text == "." && caret >= 2 && (NamePart(written[caret - 2]) || written[caret - 2] is '"' or ']' or '`' || shell && written[caret - 2] == ')');
        if ((startsName || afterDot && !redis) && !InLiteral(typed, caret, Around(typed, caret, null)))
        {
            IdeErrors.Observe(completion.Start(null));
        }
        return true;
    }

    /// <summary>The statement the caret stands in, with what comes before it from a statement's start, read as the file's
    /// database reads it (<see cref="SqlPlaces"/>): what a key reads, never the whole file.</summary>
    private static (int From, string Text) Around(OpenDocument document, int caret, DatabaseKind? kind) =>
        SqlPlaces.Of(document.Text).Around(caret, IsShell(document) ? DatabaseKind.MongoDb : IsRedis(document) ? DatabaseKind.Redis : kind);

    public override async Task<bool> CompleteAsync(string? trigger, bool incomplete)
    {
        if (context.Editors.Active is not { } shown || !Owns(shown))
        {
            return false;
        }
        CancellationTokenSource cancel = completion.Asking();
        TextSnapshot asked = shown.Text.Snapshot;
        (DatabaseKind Kind, Task<SqlCatalog?> Catalog)? live = Live?.Invoke(shown);
        SqlCatalog? catalog = live is { } known ? await known.Catalog : null;
        if (await OvertakenAsync(context, shown, asked, cancel, trigger, incomplete) is { } answered)
        {
            return answered;
        }
        (int from, string text) around = Around(shown, context.Caret, live?.Kind ?? DatabaseKind.Sqlite);
        if (InLiteral(shown, context.Caret, around))
        {
            completion.Close();
            return true;
        }
        (int from, string text) = around;
        int caret = context.Caret - from;
        (int start, IReadOnlyList<SqlCompletions.Candidate> candidates) = IsShell(shown) ? ShellCompletions.At(text, caret, catalog)
            : IsRedis(shown) ? RedisCompletions.At(text, caret, catalog)
            : SqlCompletions.At(text, caret, live?.Kind ?? DatabaseKind.Sqlite, catalog);
        start += from;
        if (candidates.Count == 0)
        {
            completion.Close();
            return true;
        }
        offered.Clear();
        List<CompletionItem> items = [];
        foreach (SqlCompletions.Candidate candidate in candidates)
        {
            CompletionItem item = new()
            {
                Label = candidate.Label,
                Kind = candidate.Kind switch
                {
                    SqlCompletions.Kind.Column => CompletionItemKind.Field,
                    SqlCompletions.Kind.Table => CompletionItemKind.Class,
                    SqlCompletions.Kind.Schema => CompletionItemKind.Module,
                    _ => CompletionItemKind.Keyword,
                },
                Said = candidate.Detail,
                SortText = string.Create(CultureInfo.InvariantCulture, $"{(int)candidate.Kind}{items.Count:D6}"),
            };
            offered[item] = candidate;
            items.Add(item);
        }
        // A Redis key holds the punctuation its naming takes (user:42, cart.items).
        completion.Open(new CodeCompletion.Completion(items, start, [], false) { Own = this, WordCharacters = IsRedis(shown) ? "_$:.-{}*@#/" : "_$" });
        return true;
    }

    public override void Commit(CompletionItem item, int start)
    {
        TextSnapshot text = context.Editor.Document.Snapshot;
        int end = context.Caret;
        if (context.Editors.Active is { } shown && IsRedis(shown))
        {
            (int from, string read) = Around(shown, end, null);
            end = from + RedisCommands.WordAt(read, end - from).End;
        }
        while (end < text.Length && NamePart(text[end]))
        {
            end++;
        }
        string insert = offered.TryGetValue(item, out SqlCompletions.Candidate candidate) ? candidate.Insert : item.Label;
        WriteOver(context, insert, start, end);
    }

    public override async Task<CodeActions.Reformatted?> FormatAsync(OpenDocument document, TextRange? within)
    {
        if (!Owns(document) || IsShell(document) || IsRedis(document))
        {
            return null;
        }
        Words what = ActionTitles.Reformat;
        if (CodeActions.Reformatted.ReadOnly(document, what) is { } refused)
        {
            return refused;
        }
        document.ReadConventions();
        using ChangeTracker asked = new(document.Text);
        string text = asked.Snapshot.ToString();
        DatabaseKind kind = Live?.Invoke(document)?.Kind ?? DatabaseKind.Sqlite;
        (int start, int end) = (0, text.Length);
        if (within is { } range)
        {
            List<(int Start, int End)> touched = [.. SqlText.Statements(text, kind).Where(s => s.End >= range.Start && s.Start <= range.End)];
            if (touched.Count == 0)
            {
                return CodeActions.Reformatted.Apply(context.Editors, document, asked, [], what);
            }
            (start, end) = (touched[0].Start, touched[^1].End);
        }
        string part = text[start..end];
        SqlFormatOptions options = new(document.Indentation.Options, Keywords);
        string eol = document.LineEnding;
        // The text's breaks are '\n' to the formatter, a "\r\n" file's written back as its own.
        string laid = await BackgroundWork.Run(() => SqlFormatter.Format(part.ReplaceLineEndings("\n"), kind, options));
        List<TextEdit> edits = laid == part.ReplaceLineEndings("\n") ? [] : LineEndings.Fit(asked.Snapshot, [new TextEdit(start, end - start, laid)], eol);
        return CodeActions.Reformatted.Apply(context.Editors, document, asked, edits, what);
    }

    public override Words? Describe(CompletionItem item) => offered.TryGetValue(item, out SqlCompletions.Candidate candidate)
        ? AssistWords.NameIs(Words.Verbatim(candidate.Label), candidate.Detail) : null;

    private static bool NamePart(char c) => SqlNames.Continues(c);

    /// <summary>Whether the caret stands in a string or a comment, where nothing is offered, read from where
    /// <paramref name="around"/> begins, a statement's start.</summary>
    private static bool InLiteral(OpenDocument document, int caret, (int From, string Text) around)
    {
        (int from, string text) = around;
        caret -= from;
        bool shell = IsShell(document);
        bool redis = IsRedis(document);
        int i = 0;
        while (i < caret)
        {
            int? skipped = shell ? DocumentShell.Skipped(text, i) : redis ? RedisCommands.Skipped(text, i)
                : text[i] is '\'' or '-' or '/' ? SqlText.Skipped(text, i, DatabaseKind.Postgres) : null;
            if (skipped is { } past)
            {
                // A line comment that runs to the caret holds it.
                bool line = text[i] == '-' || redis && text[i] == '#' || shell && text[i] == '/' && i + 1 < text.Length && text[i + 1] == '/';
                if (past > caret || past == caret && line)
                {
                    return true;
                }
                i = past;
            }
            else
            {
                i++;
            }
        }
        return false;
    }
}
