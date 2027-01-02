using System.Globalization;
using System.Resources;
using Passenger.TextTemplates;
using Passenger.Workspace.CustomTools;

namespace Passenger.TextTemplates
{
    /// <summary>The files Entity Framework's templates make beside their own, a class for each entity, handed to the IDE rather than
    /// written: it writes them, puts them in the project under the template and takes out those whose entity is gone.</summary>
    public static class EntityFiles
    {
        /// <summary>Where EF6.Utility's file manager begins the files and where it writes each, in C# and Visual Basic alike, and what
        /// stands there instead, on the same lines. A project's own copy of it is met the same way.</summary>
        private const string Begins = "files.Reverse()", Writes = " CreateFile(fileName, content)";

        /// <summary>What was made, null until a file manager began.</summary>
        internal static List<MadeFile>? Made { get; private set; }

        internal static string Taken(string include) => include.Contains("class EntityFrameworkTemplateFileManager", StringComparison.OrdinalIgnoreCase)
            ? include.Replace(Begins, $"{typeof(EntityFiles).FullName}.{nameof(Begin)}(files)", StringComparison.Ordinal).Replace(Writes, $" {typeof(EntityFiles).FullName}.{nameof(Write)}(fileName, content)", StringComparison.Ordinal) : include;

        public static void Begin<T>(List<T> files)
        {
            Made ??= [];
            files.Reverse();
        }

        public static void Write(string path, string text)
        {
            string whole = Path.GetFullPath(path);
            Made!.RemoveAll(m => m.Path == whole);
            Made.Add(new MadeFile(whole, text));
        }
    }
}

namespace Microsoft.Data.Entity.Design.Templates
{
    /// <summary>The words Entity Framework's templates write at a file's head and report a mistake with, under the name they ask for,
    /// and as its own tools have them, so a file made again keeps its head.</summary>
    public static class TemplateResources
    {
        public static ResourceManager ResourceManager { get; } = new Texts();

        private sealed class Texts : ResourceManager
        {
            public override string? GetString(string name, CultureInfo? culture) => name switch
            {
                "Template_CaseInsensitiveEntitySetConflict" => "The EntitySet '{0}.{1}' differs only in case from an existing EntitySet, and is not compatible with the current language option.",
                "Template_CaseInsensitiveMemberConflict" => "The Member '{0}.{1}' differs only in case from an existing Member, and is not compatible with the current language option.",
                "Template_CaseInsensitiveTypeConflict" => "The Type '{0}' is not unique.  This may be caused by the types only differing in case which is not compatible with the current language option.",
                "Template_GeneratedCodeCommentLine1" => "    This code was generated from a template.",
                "Template_GeneratedCodeCommentLine2" => "    Manual changes to this file may cause unexpected behavior in your application.",
                "Template_GeneratedCodeCommentLine3" => "    Manual changes to this file will be overwritten if the code is regenerated.",
                "Template_ReplaceVsItemTemplateToken" => "Please overwrite the replacement token '$edmxInputFile$' with the actual name of the .edmx file you would like to generate from.",
                _ => null,
            };

            public override string? GetString(string name) => GetString(name, null);
        }
    }
}
