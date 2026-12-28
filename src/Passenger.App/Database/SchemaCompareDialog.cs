using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Database;

/// <summary>Asks which schema to make as the chosen one is: a connection of the same database kind, its database and its
/// schema (MySQL's schema is its database; SQLite's file is its one schema).</summary>
public sealed class SchemaCompareDialog : IdeWindow
{
    /// <summary>The schema chosen to be made as the source is.</summary>
    public sealed record Answer(DatabaseSource Target, string Database, string Schema);

    private readonly FormDropDown target = new() { Name = "CompareTarget" };
    private readonly TextBox database = new() { Name = "CompareDatabase" };
    private readonly TextBox schema = new() { Name = "CompareSchema" };

    public SchemaCompareDialog(DatabaseSource source, string sourceDatabase, string sourceSchema, IReadOnlyList<DatabaseSource> targets)
    {
        this[ShownWords.TitleProperty] = DatabaseWords.CompareSchemasTitle;
        DialogWidths.Fix(this, DialogWidths.Form);
        target.ItemsSource = DropDown.Choices(targets.Select(t => t.Choice));
        StackPanel fields = new() { Spacing = FormRows.Between };
        FormRows.Scope(fields);
        Words from = sourceSchema.Length > 0 && sourceSchema != sourceDatabase ? DatabaseWords.CompareSchemaNamed(Containers.ContainerSecrets.InSaid(sourceDatabase), sourceSchema)
            : Words.Verbatim(Containers.ContainerSecrets.InSaid(sourceDatabase));
        fields.Children.Add(FormRows.Read(DatabaseWords.SourceLabel, DatabaseWords.CompareSource(from, source.Named)));
        fields.Children.Add(FormRows.Of(DatabaseWords.TargetLabel, target));
        Grid databaseRow = FormRows.Of(DatabaseWords.DatabaseLabel, database);
        databaseRow.IsVisible = !source.Engine.IsFile;
        fields.Children.Add(databaseRow);
        Grid schemaRow = FormRows.Of(DatabaseWords.SchemaLabel, schema);
        schemaRow.IsVisible = source.Engine is { NamesSchemas: true, SchemaIsDatabase: false };
        fields.Children.Add(schemaRow);
        target.SelectionChanged += (_, _) =>
        {
            if (target.SelectedIndex >= 0)
            {
                database.Text = targets[target.SelectedIndex].Database;
            }
        };
        schema.Text = sourceSchema;
        target.SelectedIndex = targets.Count > 1 && targets[0].Id == source.Id ? 1 : 0;
        Button compare = DialogFooter.Default(DatabaseWords.CompareButton);
        compare.Name = "CompareSchemas";
        compare.Click += (_, _) =>
        {
            if (target.SelectedIndex >= 0 && database.Text?.Trim() is { Length: > 0 } named)
            {
                string chosenSchema = source.Engine.SchemaIsDatabase ? named : !source.Engine.NamesSchemas ? string.Empty : schema.Text?.Trim() ?? string.Empty;
                Close(new Answer(targets[target.SelectedIndex], named, chosenSchema));
            }
        };
        Content = DialogFooter.Page(new StackPanel
        {
            [DialogFooter.InsetProperty] = true,
            Spacing = FormRows.Between,
            Children =
            {
                fields,
                MutedText.Wrapped(DatabaseWords.CompareNote),
            },
        }, DialogFooter.OkCancel(compare, () => Close(null)));
        FirstKeys = compare;
    }
}
