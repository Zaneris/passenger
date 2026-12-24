using System.Xml;
using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Evaluation.Context;
using Microsoft.Build.Exceptions;
using Passenger.Core;

namespace Passenger.Host;

/// <summary>What builds of one project would work from, as MSBuild evaluates it once for each set of global properties
/// asked (its configurations and platforms): some properties' values, every item of some types with its metadata, and the
/// names of its targets. The project's text may be one given in place of the disk's, so a change of it is read before
/// anything is written. Nothing is kept: the files it takes in are read as they are.</summary>
internal static class Makes
{
    public static MakesAnswer Run(MakesParams asked, CancellationToken cancel)
    {
        using ProjectCollection collection = new(ToolsetDefinitionLocations.Default);
        try
        {
            if (asked.Text is { } text)
            {
                using XmlReader reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
                ProjectRootElement.Create(reader, collection, preserveFormatting: true).FullPath = asked.Project;
            }
            EvaluationContext context = EvaluationContext.Create(EvaluationContext.SharingPolicy.Shared);
            List<ProjectMakes> each = [];
            foreach (IReadOnlyDictionary<string, string> properties in asked.Each)
            {
                cancel.ThrowIfCancellationRequested();
                each.Add(Read(asked, collection, context, properties));
            }
            return new MakesAnswer(each, null);
        }
        catch (Exception error) when (error is InvalidProjectFileException or XmlException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return new MakesAnswer([], error is InvalidProjectFileException invalid ? invalid.BaseMessage : error.Message);
        }
    }

    private static ProjectMakes Read(MakesParams asked, ProjectCollection collection, EvaluationContext context, IReadOnlyDictionary<string, string> properties)
    {
        Project project = Evaluation.Load(asked.Project, collection, context, properties, null);
        try
        {
            return new ProjectMakes(
                asked.Names.ToDictionary(n => n, project.GetPropertyValue, StringComparer.Ordinal),
                [.. asked.Types.SelectMany(type => project.GetItems(type)).Select(item => new MadeItem(item.ItemType, item.EvaluatedInclude,
                    item.GetMetadataValue(MSBuildNames.FullPath), item.Metadata.ToDictionary(m => m.Name, m => m.EvaluatedValue, StringComparer.OrdinalIgnoreCase),
                    item.Xml.ContainingProject == project.Xml))],
                [.. project.Targets.Where(t => t.Value.FullPath != project.FullPath).Select(t => t.Key)]);
        }
        finally
        {
            collection.UnloadProject(project);
        }
    }
}
