using System.Globalization;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.ExpressionEvaluator;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

public partial class ManagedDebugger
{
    private bool SupportsTable(ICorDebugValue value) => value.UnwrapDebugValue() switch
    {
        ICorDebugArrayValue { Rank: 1 } => true,
        ICorDebugObjectValue { Type: CorElementType.CLASS } obj =>
            StoredOf(obj) is { Kind: StoredKind.List } || TablePresentationOf(obj.ExactType) is not null,
        _ => false,
    };

    private DapTablePresentation? TablePresentationOf(ICorDebugType type)
    {
        if (_presentations.Count == 0)
        {
            return null;
        }
        for (ICorDebugType? current = type; current is { Type: CorElementType.CLASS }; current = current.Base)
        {
            ICorDebugClass declared = current.Class;
            IMetaDataImport metadata = declared.Module.GetMetaDataInterface<IMetaDataImport>();
            string name = metadata.GetTypeDefProps(declared.Token).szTypeDef;
            if (PresentationOf(declared, name)?.Table is { } table)
            {
                return table;
            }
        }
        return null;
    }

    /// <summary>One page of a table for a value held at the current stop.</summary>
    public async Task<VariableTableResponse> ReadVariableTableAsync(VariableTableArguments request)
    {
        RequireStop();
        if (request.Start < 0 || _variableManager.GetReference(request.VariablesReference) is not
            { ReferenceKind: StoredReferenceKind.StackVariable, ObjectValue: { } value } reference)
        {
            throw new DebuggerException(DebuggerWords.TableUnavailable);
        }
        using EvaluationHandleScope held = new();
        ICorDebugValue root = value is ICorDebugReferenceValue { IsNull: false } item
            ? held.CreateOwnedHandle(item) : value;
        bool wasExplicit = EvalStatus.Explicit;
        EvalStatus.Explicit = true;
        try
        {
            ICorDebugValue actual = root.UnwrapDebugValue();
            if (actual is ICorDebugArrayValue { Rank: 1 } array)
            {
                return await ReadCollection(checked((int)array.Count), array.ExactType.FirstTypeParameter,
                    row => ((ICorDebugArrayValue)root.UnwrapDebugValue()).GetElementAtPosition(row));
            }
            if (actual is ICorDebugObjectValue { Type: CorElementType.CLASS } obj)
            {
                if (StoredOf(obj) is { Kind: StoredKind.List } list)
                {
                    return await ReadCollection(list.Count, obj.ExactType.FirstTypeParameter,
                        row => StoredOf(root.UnwrapDebugValueToObject())?.Items?.GetElementAtPosition(row)
                            ?? throw new DebuggerException(DebuggerWords.TableUnavailable));
                }
                if (TablePresentationOf(obj.ExactType) is { } table)
                {
                    return await ReadPresentedTable(table, root, reference, request.Start);
                }
            }
            throw new DebuggerException(DebuggerWords.TableUnavailable);
        }
        finally
        {
            EvalStatus.Explicit = wasExplicit;
        }

        Task<VariableTableResponse> ReadCollection(int count, ICorDebugType element, Func<int, ICorDebugValue> at)
        {
            string[] properties = [.. TableProperties(element)];
            return ReadTablePage(properties.Length == 0 ? [string.Empty] : properties, count, request.Start, ReadRow);

            async Task<string?[]> ReadRow(int row)
            {
                if (properties.Length == 0)
                {
                    return [await TableCell(at(row), reference)];
                }
                string?[] cells = new string?[properties.Length];
                for (int column = 0; column < cells.Length; column++)
                {
                    // A getter can run the program, so reread the element before reading each cell.
                    ICorDebugValue current = at(row);
                    if (current is ICorDebugReferenceValue { IsNull: true })
                    {
                        cells[column] = "null";
                        continue;
                    }
                    using EvaluationResult evaluated = await EvaluateOn(current, RowExpressions.Name(properties[column]), reference);
                    cells[column] = evaluated.Value is { } cell ? await TableCell(cell, reference) : evaluated.Text ?? evaluated.Error?.English;
                }
                return cells;
            }
        }
    }

    private static IEnumerable<string> TableProperties(ICorDebugType element)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (ICorDebugType? current = element; current is { Type: CorElementType.CLASS or CorElementType.VALUETYPE }; current = current.Base)
        {
            ICorDebugClass type = current.Class;
            IMetaDataImport metadata = type.Module.GetMetaDataInterface<IMetaDataImport>();
            foreach (mdProperty property in metadata.EnumProperties(type.Token))
            {
                (string name, _, _, nint signature, int length, _, _, _, _, mdMethodDef getter, _, _) = metadata.GetPropertyProps(property);
                if (getter.IsNil)
                {
                    continue;
                }
                CorMethodAttr attributes = metadata.GetMethodProps(getter).pdwAttr;
                if (attributes.IsMdPublic() && !attributes.IsMdStatic()
                    && !TakesParameters(signature, length) && BrowsableOf(metadata, property) is not System.Diagnostics.DebuggerBrowsableState.Never
                    && (SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) is not SyntaxKind.None) && seen.Add(name))
                {
                    yield return name;
                }
            }
        }
    }

    private async Task<VariableTableResponse> ReadPresentedTable(DapTablePresentation table, ICorDebugValue root, VariablesReference reference, int start)
    {
        int count = await ReadCount(table.RowCount);
        string[] columns = new string[await ReadCount(table.ColumnCount)];
        for (int column = 0; column < columns.Length; column++)
        {
            using EvaluationResult name = await EvaluateOn(root, Indexed(table.ColumnName, column), reference);
            columns[column] = name.Text ?? (name.Value?.UnwrapDebugValue() as ICorDebugStringValue)?.String
                ?? throw new DebuggerException(name.Error ?? DebuggerWords.TableUnavailable);
        }
        return await ReadTablePage(columns, count, start, ReadRow);

        async Task<string?[]> ReadRow(int row)
        {
            using EvaluationResult read = await EvaluateOn(root, Indexed(table.Row, row), reference);
            string?[] cells = new string?[columns.Length];
            if (read.Value?.UnwrapDebugValue() is ICorDebugArrayValue array && array.Count == columns.Length)
            {
                for (int column = 0; column < cells.Length; column++)
                {
                    ICorDebugArrayValue current = (ICorDebugArrayValue)read.Value.UnwrapDebugValue();
                    cells[column] = await TableCell(current.GetElementAtPosition(column), reference);
                }
            }
            else if (cells.Length > 0)
            {
                cells[0] = (read.Error ?? DebuggerWords.TableUnavailable).English;
            }
            return cells;
        }

        async Task<int> ReadCount(string expression)
        {
            using EvaluationResult count = await EvaluateOn(root, expression, reference);
            return count.Value?.UnwrapDebugValue() is ICorDebugGenericValue { Type: CorElementType.I4 } number
                && BitConverter.ToInt32(number.GetValueAsBytes()) is int value and >= 0 ? value
                : throw new DebuggerException(count.Error ?? DebuggerWords.TableUnavailable);
        }
    }

    private static async Task<VariableTableResponse> ReadTablePage(IReadOnlyList<string> columns, int count, int start, Func<int, Task<string?[]>> readRow)
    {
        string?[][] rows = new string?[Math.Clamp(count - start, 0, VariableTableArguments.PageSize)][];
        for (int offset = 0; offset < rows.Length; offset++)
        {
            rows[offset] = await readRow(start + offset);
        }
        return new VariableTableResponse(columns, count, rows);
    }

    private static string Indexed(string expression, int index) =>
        expression.Replace("{0}", index.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    private Task<EvaluationResult> EvaluateOn(ICorDebugValue value, string expression, VariablesReference reference)
    {
        CompiledExpressionEvaluationContext context = new(_process!.GetThread(reference.ThreadId.Value), reference.ThreadId, reference.FrameStackDepth, value);
        return _expressionEvaluator!.Evaluate(expression, context);
    }

    private async Task<string> TableCell(ICorDebugValue value, VariablesReference reference)
    {
        FormattedValue shown = await FormatCorDebugValueAsync(ResolveCorDebugValue(value), reference.ThreadId, reference.FrameStackDepth, escapeStringValue: false);
        return shown.Value;
    }
}
