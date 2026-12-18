using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>A project's file following a folder moved: every path it names from its folder names where that is now, the
/// moved project's paths out of it and another project's into it alike, and what names no file of its own (an SDK's
/// import, a property) stays as written.</summary>
public sealed class ProjectEditsTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_move_is_followed_by_every_path_a_project_names_escaped_as_msbuild_reads_it() => Cases.AllApart<ProjectEditsTests>(
        ("a project moved deeper follows its imports and hint paths and another projects import into it follows it", test => test.A_project_moved_deeper_follows_its_imports_and_hint_paths_and_another_projects_import_into_it_follows_it()),
        ("each file a list names follows its move the rest of the list as written", test => test.Each_file_a_list_names_follows_its_move_the_rest_of_the_list_as_written()),
        ("a linked file renamed takes its links name along and one moved or linked by another name keeps it", test => test.A_linked_file_renamed_takes_its_links_name_along_and_one_moved_or_linked_by_another_name_keeps_it()),
        ("a file whose name holds an ampersand is named escaped as it moves and the project still reads as xml", test => test.A_file_whose_name_holds_an_ampersand_is_named_escaped_as_it_moves_and_the_project_still_reads_as_xml()),
        ("a reference to a project in a folder of msbuilds own characters is read back as that project", test => test.A_reference_to_a_project_in_a_folder_of_msbuilds_own_characters_is_read_back_as_that_project()),
        ("a move follows paths written escaped and escapes the paths it writes", test => test.A_move_follows_paths_written_escaped_and_escapes_the_paths_it_writes()),
        ("a folder with a quote in its name is written escaped only inside a condition", test => test.A_folder_with_a_quote_in_its_name_is_written_escaped_only_inside_a_condition()),
        ("a file named beside an item follows it through a folder of msbuilds own characters", test => test.A_file_named_beside_an_item_follows_it_through_a_folder_of_msbuilds_own_characters()),
        ("an empty folder of msbuilds own characters is kept by a folder item msbuild reads and let go with its group", test => test.An_empty_folder_of_msbuilds_own_characters_is_kept_by_a_folder_item_msbuild_reads_and_let_go_with_its_group()),
        ("an assembly reference goes beside the others separated as they are and its removal leaves the project as it was", test => test.An_assembly_reference_goes_beside_the_others_separated_as_they_are_and_its_removal_leaves_the_project_as_it_was()),
        ("an existing file comes in as the type its kind is in the project and by an item only where the project lists its files one by one", test => test.An_existing_file_comes_in_as_the_type_its_kind_is_in_the_project_and_by_an_item_only_where_the_project_lists_its_files_one_by_one()));

    private void A_project_moved_deeper_follows_its_imports_and_hint_paths_and_another_projects_import_into_it_follows_it()
    {
        const string App = """
            <Project Sdk="Microsoft.NET.Sdk">
              <Import Project="..\..\build\common.props" Condition="Exists('..\..\build\common.props')" />
              <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk" />
              <Import Project="$(MSBuildThisFileDirectory)..\..\build\common.props" />
              <ImportGroup>
                <Import Project="../../build/targets/*.targets" />
              </ImportGroup>
              <Import Project="App.props" />
              <ItemGroup>
                <Reference Include="Native">
                  <HintPath>..\..\lib\Native.dll</HintPath>
                </Reference>
                <Reference Include="Other" HintPath="..\..\lib\Other.dll" />
                <ProjectReference Include="..\Lib\Lib.csproj" />
              </ItemGroup>
            </Project>

            """;
        const string Tool = """
            <Project Sdk="Microsoft.NET.Sdk">
              <Import Project="..\App\App.props" />
              <Import Project="..\..\build\common.props" />
              <ItemGroup>
                <Reference Include="Shared" HintPath="..\App\lib\Shared.dll" />
              </ItemGroup>
            </Project>

            """;
        const string Lib = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <Import Project=\"..\\..\\build\\common.props\" />\n</Project>\n";
        Write("src/App/App.csproj", App);
        Write("src/Tool/Tool.csproj", Tool);
        Write("src/Lib/Lib.csproj", Lib);
        string from = Path.Combine(root, "src", "App");
        string to = Path.Combine(root, "src", "apps", "App");
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        Directory.Move(from, to);
        (string, string)[] moves = [(from, to)];

        string app = Path.Combine(to, "App.csproj");
        Assert.True(ProjectEdits.MoveItems(app, moves), "The moved project did not change, so every path it names outside its folder is one level short");
        Assert.Equal(App.Replace("\"..\\..\\build", "\"..\\..\\..\\build", StringComparison.Ordinal)
            .Replace("'..\\..\\build", "'..\\..\\..\\build", StringComparison.Ordinal)
            .Replace("\"../../build/targets", "\"../../../build/targets", StringComparison.Ordinal)
            .Replace("$(MSBuildThisFileDirectory)..\\..\\build", "$(MSBuildThisFileDirectory)..\\..\\..\\build", StringComparison.Ordinal)
            .Replace("..\\..\\lib\\", "..\\..\\..\\lib\\", StringComparison.Ordinal)
            .Replace("..\\Lib\\Lib.csproj", "..\\..\\Lib\\Lib.csproj", StringComparison.Ordinal), File.ReadAllText(app));

        string tool = Path.Combine(root, "src", "Tool", "Tool.csproj");
        Assert.True(ProjectEdits.MoveItems(tool, moves), "Tool's import of a file in the moved folder did not follow it, so Tool no longer builds");
        Assert.Equal(Tool.Replace("..\\App\\", "..\\apps\\App\\", StringComparison.Ordinal), File.ReadAllText(tool));

        string lib = Path.Combine(root, "src", "Lib", "Lib.csproj");
        Assert.False(ProjectEdits.MoveItems(lib, moves), "A project naming nothing in the moved folder was written");
        Assert.Equal(Lib, File.ReadAllText(lib));
    }

    /// <summary>Each file a list names (A.cs;B.cs) follows its move as the build splits the list, at a semicolon written as a
    /// reference too, the rest of it, its spaces and the other names, as written; an Exclude's list follows as well.</summary>
    private void Each_file_a_list_names_follows_its_move_the_rest_of_the_list_as_written()
    {
        const string App = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <Compile Include="..\Linked\Alpha.cs;..\Linked\Beta.cs" />
                <None Include="A.txt&#59; B&amp;C.txt ;D.txt" Exclude="Old\E.txt;F.txt" />
              </ItemGroup>
            </Project>

            """;
        string project = Path.Combine(root, "App", "App.csproj");
        Directory.CreateDirectory(Path.GetDirectoryName(project)!);
        File.WriteAllText(project, App);

        Assert.True(ProjectEdits.MoveItems(project, [(Path.Combine(root, "Linked", "Beta.cs"), Path.Combine(root, "Linked", "Parts", "Beta.cs")),
            (Path.Combine(root, "App", "B&C.txt"), Path.Combine(root, "App", "Notes", "B&C.txt")), (Path.Combine(root, "App", "F.txt"), Path.Combine(root, "App", "Old", "F.txt"))]),
            "The project did not follow the files its lists name, so the build looks for each where it was (CS2001)");
        Assert.Equal(App.Replace("..\\Linked\\Beta.cs", "..\\Linked\\Parts\\Beta.cs", StringComparison.Ordinal)
            .Replace(" B&amp;C.txt ", " Notes/B&amp;C.txt ", StringComparison.Ordinal).Replace(";F.txt", ";Old/F.txt", StringComparison.Ordinal), File.ReadAllText(project));
    }

    /// <summary>A linked file renamed is shown by its new name: a Link naming it by its file's name, as an attribute or an
    /// element, takes the new name in its folder, where one naming it otherwise, or a file moved keeping its name, stays.</summary>
    private void A_linked_file_renamed_takes_its_links_name_along_and_one_moved_or_linked_by_another_name_keeps_it()
    {
        const string App = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <Compile Include="..\Linked\Shared.cs" Link="Linked\Shared.cs" />
                <Compile Include="..\Linked\Other.cs" Link="Linked\Named.cs" />
                <None Include="..\Art\logo.png">
                  <Link>Images/logo.png</Link>
                </None>
                <None Include="..\Art\icon.png">
                  <Link>icon.png</Link>
                </None>
              </ItemGroup>
            </Project>

            """;
        Write("App/App.csproj", App);
        string project = Path.Combine(root, "App", "App.csproj");

        Assert.True(ProjectEdits.MoveItems(project, [(Path.Combine(root, "Linked", "Shared.cs"), Path.Combine(root, "Linked", "SharedThing.cs")),
            (Path.Combine(root, "Linked", "Other.cs"), Path.Combine(root, "Linked", "Other2.cs")), (Path.Combine(root, "Art", "logo.png"), Path.Combine(root, "Art", "Old", "logo.png")),
            (Path.Combine(root, "Art", "icon.png"), Path.Combine(root, "Art", "app icon.png"))]),
            "The project did not follow its linked files renamed and moved");
        Assert.Equal(App.Replace("..\\Linked\\Shared.cs\" Link=\"Linked\\Shared.cs", "..\\Linked\\SharedThing.cs\" Link=\"Linked\\SharedThing.cs", StringComparison.Ordinal)
            .Replace("..\\Linked\\Other.cs", "..\\Linked\\Other2.cs", StringComparison.Ordinal)
            .Replace("..\\Art\\logo.png", "..\\Art\\Old\\logo.png", StringComparison.Ordinal)
            .Replace("..\\Art\\icon.png", "..\\Art\\app icon.png", StringComparison.Ordinal).Replace(">icon.png<", ">app icon.png<", StringComparison.Ordinal), File.ReadAllText(project));
    }

    /// <summary>A file a project names, renamed to a name holding an ampersand, is named escaped, so the project still reads
    /// as XML and names it; and one already named escaped is found by its name and followed as it moves.</summary>
    private void A_file_whose_name_holds_an_ampersand_is_named_escaped_as_it_moves_and_the_project_still_reads_as_xml()
    {
        const string App = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <Compile Include="A.cs" />
                <Compile Include="A.Designer.cs" DependentUpon="A.cs" />
                <Compile Include='Tom&amp;Jerry.cs' />
                <None Include="Tom&amp;Jerry.json">
                  <DependentUpon>Tom&amp;Jerry.cs</DependentUpon>
                </None>
              </ItemGroup>
            </Project>

            """;
        Write("App/App.csproj", App);
        string folder = Path.Combine(root, "App");
        string project = Path.Combine(folder, "App.csproj");

        Assert.True(ProjectEdits.MoveItems(project, [(Path.Combine(folder, "A.cs"), Path.Combine(folder, "A&B.cs"))]), "The project did not follow A.cs renamed to A&B.cs");
        string renamed = App.Replace("\"A.cs\"", "\"A&amp;B.cs\"", StringComparison.Ordinal);
        Assert.Equal(renamed, File.ReadAllText(project));
        Assert.Equal(["A&B.cs", "A.Designer.cs", "Tom&Jerry.cs", "Tom&Jerry.json", "A&B.cs", "Tom&Jerry.cs"], Named(project));

        Assert.True(ProjectEdits.MoveItems(project, [(Path.Combine(folder, "Tom&Jerry.cs"), Path.Combine(folder, "Cartoons", "Tom&Jerry.cs"))]),
            "The project did not follow Tom&Jerry.cs, which it names as Tom&amp;Jerry.cs, into Cartoons, so it names a file no longer there");
        Assert.Equal(renamed.Replace("'Tom&amp;Jerry.cs'", "'Cartoons/Tom&amp;Jerry.cs'", StringComparison.Ordinal)
            .Replace(">Tom&amp;Jerry.cs<", ">Cartoons/Tom&amp;Jerry.cs<", StringComparison.Ordinal), File.ReadAllText(project));
        Assert.Equal(["A&B.cs", "A.Designer.cs", "Cartoons/Tom&Jerry.cs", "Tom&Jerry.json", "A&B.cs", "Cartoons/Tom&Jerry.cs"], Named(project));
    }

    [Fact]
    public void Files_left_out_of_a_projects_build_are_left_out_of_every_build_once() => Cases.AllApart<ProjectEditsTests>(
        ("files left out of a projects build are removed once in an item group of their own", test => test.Files_left_out_of_a_projects_build_are_removed_once_in_an_item_group_of_their_own()),
        ("a removal with a condition of its own leaves the files in other builds so one for every build is added", test => test.A_removal_with_a_condition_of_its_own_leaves_the_files_in_other_builds_so_one_for_every_build_is_added()),
        ("a folder of msbuilds own characters is left out by a glob msbuild reads and once only", test => test.A_folder_of_msbuilds_own_characters_is_left_out_by_a_glob_msbuild_reads_and_once_only()));

    private void Files_left_out_of_a_projects_build_are_removed_once_in_an_item_group_of_their_own()
    {
        const string Game = """
            <Project Sdk="Godot.NET.Sdk/4.7.2">
              <PropertyGroup>
                <TargetFramework>net8.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup Condition="'$(Configuration)' == 'Debug'">
                <Compile Remove="script_templates/**" />
              </ItemGroup>
            </Project>

            """;
        Write("Game.csproj", Game);
        string project = Path.Combine(root, "Game.csproj");

        Assert.False(ProjectEdits.RemovesCompiled(project, "script_templates"), "A removal under a condition was read as every build's");
        Assert.Null(ProjectEdits.RemoveCompiled(project, "script_templates"));
        Assert.True(ProjectEdits.RemovesCompiled(project, "script_templates"), "The removal written was not read back");
        string removed = Game.Replace("""
              </ItemGroup>
            </Project>
            """, """
              </ItemGroup>
              <ItemGroup>
                <Compile Remove="script_templates/**" />
              </ItemGroup>
            </Project>
            """, StringComparison.Ordinal);
        Assert.Equal(removed, File.ReadAllText(project));
        Assert.Null(ProjectEdits.RemoveCompiled(project, "script_templates"));
        Assert.True(removed == File.ReadAllText(project), "The files were removed again, so each write of the templates adds an item group to the project");
    }

    private void A_removal_with_a_condition_of_its_own_leaves_the_files_in_other_builds_so_one_for_every_build_is_added()
    {
        const string Game = """
            <Project Sdk="Godot.NET.Sdk/4.7.2">
              <ItemGroup>
                <Compile Remove="script_templates/**" Condition="'$(Configuration)' == 'Release'" />
              </ItemGroup>
            </Project>

            """;
        Write("Game.csproj", Game);
        string project = Path.Combine(root, "Game.csproj");

        Assert.False(ProjectEdits.RemovesCompiled(project, "script_templates"), "A removal under its own condition was read as every build's, so Debug builds the templates");
        Assert.Null(ProjectEdits.RemoveCompiled(project, "script_templates"));
        Assert.Equal(Game.Replace("""
              </ItemGroup>
            </Project>
            """, """
              </ItemGroup>
              <ItemGroup>
                <Compile Remove="script_templates/**" />
              </ItemGroup>
            </Project>
            """, StringComparison.Ordinal), File.ReadAllText(project));
    }

    /// <summary>A reference into a folder MSBuild would misread is written so it reads back, and read back for what follows.</summary>
    private void A_reference_to_a_project_in_a_folder_of_msbuilds_own_characters_is_read_back_as_that_project()
    {
        Write("App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");
        Write("odd;100%41$@/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");
        string app = Path.Combine(root, "App", "App.csproj");
        string lib = Path.Combine(root, "odd;100%41$@", "Lib.csproj");

        Assert.Null(ProjectEdits.AddReference(app, lib));
        Assert.Equal([@"..\odd%3B100%2541%24%40\Lib.csproj"], Named(app));
        Assert.NotNull(ProjectEdits.AddReference(app, lib));
        Assert.Null(ProjectEdits.RemoveReference(app, lib));
        Assert.Empty(Named(app));
    }

    private void A_folder_of_msbuilds_own_characters_is_left_out_by_a_glob_msbuild_reads_and_once_only()
    {
        Write("Game.csproj", "<Project Sdk=\"Godot.NET.Sdk/4.7.2\">\n</Project>\n");
        string project = Path.Combine(root, "Game.csproj");
        const string Folder = "game;one%41/script_templates";

        Assert.False(ProjectEdits.RemovesCompiled(project, Folder), "The folder is left out by nothing yet");
        Assert.Null(ProjectEdits.RemoveCompiled(project, Folder));
        Assert.Contains("<Compile Remove=\"game%3Bone%252541/script_templates/**\" />", File.ReadAllText(project), StringComparison.Ordinal);
        Assert.True(ProjectEdits.RemovesCompiled(project, Folder), "The removal written was not read back, so each write of the templates adds another");
    }

    /// <summary>A path written escaped is read as the folder it names, and one moving into a folder of such a name is
    /// written so MSBuild reads it: what follows a move once followed none of these.</summary>
    private void A_move_follows_paths_written_escaped_and_escapes_the_paths_it_writes()
    {
        const string App = """
            <Project Sdk="Microsoft.NET.Sdk">
              <Import Project="..\old%3Bone\common.props" Condition="Exists('..\old%3Bone\common.props')" />
              <ItemGroup>
                <ProjectReference Include="..\old%3Bone\Lib.csproj" />
                <Compile Remove="../old%3Bone/gen/**" />
                <None Include="..\old%3Bone\a.txt;..\old%3Bone\b.txt" />
                <None Include="$(Shared)\old%3Bone\c.txt" />
                <Reference Include="Native">
                  <HintPath>..\old%3Bone\Native.dll</HintPath>
                </Reference>
              </ItemGroup>
            </Project>

            """;
        Write("App/App.csproj", App);
        Write("old;one/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");
        string from = Path.Combine(root, "old;one");
        string to = Path.Combine(root, "new@two%");
        Directory.Move(from, to);

        Assert.True(ProjectEdits.MoveItems(Path.Combine(root, "App", "App.csproj"), [(from, to)]), "No path followed the folder, so each names a folder no longer there");
        Assert.Equal("""
            <Project Sdk="Microsoft.NET.Sdk">
              <Import Project="..\new%40two%25\common.props" Condition="Exists('..\new%40two%25\common.props')" />
              <ItemGroup>
                <ProjectReference Include="..\new%40two%25\Lib.csproj" />
                <Compile Remove="../new%40two%2525/gen/**" />
                <None Include="..\new%40two%25\a.txt;..\new%40two%25\b.txt" />
                <None Include="$(Shared)\old%3Bone\c.txt" />
                <Reference Include="Native">
                  <HintPath>..\new%40two%25\Native.dll</HintPath>
                </Reference>
              </ItemGroup>
            </Project>

            """, File.ReadAllText(Path.Combine(root, "App", "App.csproj")));
    }

    private void A_folder_with_a_quote_in_its_name_is_written_escaped_only_inside_a_condition()
    {
        const string App = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <Import Project=\"..\\old\\common.props\" Condition=\"Exists('..\\old\\common.props')\" />\n</Project>\n";
        Write("App/App.csproj", App);
        Write("old/common.props", "<Project />\n");
        string from = Path.Combine(root, "old");
        string to = Path.Combine(root, "Bob's");
        Directory.Move(from, to);

        Assert.True(ProjectEdits.MoveItems(Path.Combine(root, "App", "App.csproj"), [(from, to)]), "The import did not follow its folder");
        Assert.Equal("<Project Sdk=\"Microsoft.NET.Sdk\">\n  <Import Project=\"..\\Bob's\\common.props\" Condition=\"Exists('..\\Bob%27s\\common.props')\" />\n</Project>\n",
            File.ReadAllText(Path.Combine(root, "App", "App.csproj")));
    }

    /// <summary>What an item names beside its file is read and written escaped as the file is.</summary>
    private void A_file_named_beside_an_item_follows_it_through_a_folder_of_msbuilds_own_characters()
    {
        const string App = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <Compile Include="Forms\Main.Designer.cs" DependentUpon="Main.cs" />
              </ItemGroup>
            </Project>

            """;
        Write("App.csproj", App);
        Write("Forms/Main.Designer.cs", "// designer\n");
        Write("Forms/Main.cs", "// code\n");
        string from = Path.Combine(root, "Forms", "Main.cs");
        string to = Path.Combine(root, "Forms", "a;b", "Main.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Move(from, to);

        Assert.True(ProjectEdits.MoveItems(Path.Combine(root, "App.csproj"), [(from, to)]), "The designer file's DependentUpon names a file no longer there");
        Assert.Contains("DependentUpon=\"a%3Bb/Main.cs\"", File.ReadAllText(Path.Combine(root, "App.csproj")), StringComparison.Ordinal);
    }

    /// <summary>An empty folder is kept by a Folder item escaped as MSBuild reads it, in an item group of its own, the next
    /// after it; letting them go takes the group with them, so the file is as it was, and an item under a condition, which
    /// only some builds see, is never taken.</summary>
    private void An_empty_folder_of_msbuilds_own_characters_is_kept_by_a_folder_item_msbuild_reads_and_let_go_with_its_group()
    {
        const string App = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup Condition="'$(Configuration)' == 'Debug'">
                <Folder Include="Traces\" />
              </ItemGroup>
            </Project>

            """;
        Write("App/App.csproj", App);
        string project = Path.Combine(root, "App", "App.csproj");
        string odd = Path.Combine(root, "App", "odd;100%41$@");
        string monthly = Path.Combine(root, "App", "Reports", "Monthly");

        Assert.True(ProjectEdits.KeepFolders(project, [odd, monthly], _ => false), "No Folder item was written for the empty folders");
        Assert.Equal(App.Replace("</Project>", """
              <ItemGroup>
                <Folder Include="odd%3B100%2541%24%40\" />
                <Folder Include="Reports\Monthly\" />
              </ItemGroup>
            </Project>
            """, StringComparison.Ordinal), File.ReadAllText(project));
        Assert.Equal([odd, monthly], ProjectEdits.FoldersKept(File.ReadAllText(project), project));
        Assert.False(ProjectEdits.KeepFolders(project, [monthly], _ => false), "A folder kept already was written again");

        Assert.True(ProjectEdits.KeepFolders(project, [], _ => true), "The folders let go of kept their items");
        Assert.Equal(App, File.ReadAllText(project));
    }

    /// <summary>Visual Studio's form, beside a reference every build sees (a conditioned one passed over) with its HintPath's
    /// separators, in a group of its own where the project has none, refused by its name or file once there, and its
    /// removal leaving the bytes as they were.</summary>
    private void An_assembly_reference_goes_beside_the_others_separated_as_they_are_and_its_removal_leaves_the_project_as_it_was()
    {
        const string Referencing = "<Project Sdk=\"Microsoft.NET.Sdk\">\r\n\r\n  <ItemGroup>\r\n    <Reference Include=\"Charts\">\r\n      <HintPath>../libs/Charts.dll</HintPath>\r\n"
            + "    </Reference>\r\n  </ItemGroup>\r\n\r\n  <ItemGroup Condition=\"'$(Configuration)' == 'Debug'\">\r\n    <Reference Include=\"Probe\" HintPath=\"..\\libs\\Probe.dll\" />\r\n  </ItemGroup>\r\n\r\n</Project>\r\n";
        const string Plain = "<Project Sdk=\"Microsoft.NET.Sdk\">\n\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n\n</Project>\n";
        Write("App/App.csproj", Referencing);
        Write("Lib/Lib.csproj", Plain);
        string app = Path.Combine(root, "App", "App.csproj");
        string lib = Path.Combine(root, "Lib", "Lib.csproj");
        string vendor = Path.Combine(root, "libs", "odd;100%", "Vendor.dll");

        Assert.Null(ProjectEdits.AddAssemblyReference(app, vendor, "Vendor"));
        Assert.Equal(Referencing.Replace("    </Reference>\r\n", "    </Reference>\r\n    <Reference Include=\"Vendor\">\r\n      <HintPath>../libs/odd%3B100%25/Vendor.dll</HintPath>\r\n    </Reference>\r\n",
            StringComparison.Ordinal), File.ReadAllText(app));
        Assert.Equal("App already references vendor", ProjectEdits.AddAssemblyReference(app, Path.Combine(root, "other", "Vendor.dll"), "vendor")?.English);
        Assert.Equal("App already references Copy", ProjectEdits.AddAssemblyReference(app, vendor, "Copy")?.English);
        Assert.Null(ProjectEdits.RemoveAssemblyReference(app, "vendor"));
        Assert.Equal(Referencing, File.ReadAllText(app));
        Assert.Equal("App does not reference Vendor", ProjectEdits.RemoveAssemblyReference(app, "Vendor")?.English);

        Assert.Null(ProjectEdits.AddAssemblyReference(lib, vendor, "Vendor"));
        Assert.Equal(Plain.Replace("\n</Project>", "\n  <ItemGroup>\n    <Reference Include=\"Vendor\">\n      <HintPath>..\\libs\\odd%3B100%25\\Vendor.dll</HintPath>\n    </Reference>\n  </ItemGroup>\n\n</Project>",
            StringComparison.Ordinal), File.ReadAllText(lib));
        Assert.Null(ProjectEdits.RemoveAssemblyReference(lib, "Vendor"));
        Assert.Equal(Plain, File.ReadAllText(lib));
    }

    private void An_existing_file_comes_in_as_the_type_its_kind_is_in_the_project_and_by_an_item_only_where_the_project_lists_its_files_one_by_one()
    {
        const string Listing = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="Program.cs" />
                <PackageReference Include="Avalonia" Version="12.0.0" />
              </ItemGroup>
            </Project>

            """;
        Write("App/App.csproj", Listing);
        string app = Path.Combine(root, "App", "App.csproj");
        string At(string relative) => Path.Combine(root, "App", relative);
        ProjectModel listing = ProjectModel.Unevaluated(app) with
        {
            Evaluated = new EvaluatedProject
            {
                Path = app,
                Items = [new(MSBuildNames.Compile, At("Program.cs")), new(MSBuildNames.None, At("readme.md")), new("AvaloniaXaml", At("App.axaml")),
                    new(MSBuildNames.Compile, Path.Combine(root, "Shared", "Linked.cs"), "Linked.cs")],
            },
        };

        Assert.True(ExistingItems.ListsOneByOne(listing, Listing, MSBuildNames.Compile), "A copy into a project naming each of its C# files would build without it");
        Assert.False(ExistingItems.ListsOneByOne(listing, Listing, MSBuildNames.None), "A copy the project's wildcard takes is given an item too, so it is in the project twice");
        Assert.True(ExistingItems.ListsOneByOne(ProjectModel.Unevaluated(app), Listing, MSBuildNames.Compile), "A project turning its SDK's wildcard for code off, holding no file yet, is taken to have it");
        Assert.False(ExistingItems.ListsOneByOne(ProjectModel.Unevaluated(app), "<Project Sdk=\"Microsoft.NET.Sdk\" />", MSBuildNames.Compile), "An SDK's project not yet evaluated is taken to list its files one by one");
        Assert.Equal([new AddedItem(MSBuildNames.Compile, At("Main.cs")), new AddedItem(MSBuildNames.Compile, At("Main.Designer.cs"), DependentUpon: "Main.cs")],
            ExistingItems.Needed(listing, Listing, [At("Main.cs"), At("Main.Designer.cs"), At("Program.cs"), At("notes.md")], new Dictionary<string, string> { [At("Main.Designer.cs")] = At("Main.cs") }));
        Assert.True(ExistingItems.Needed(ProjectModel.Unevaluated(app), Listing.Replace("Program.cs", "Code\\**\\*.cs", StringComparison.Ordinal), [At("Code/New.cs"), At("New.cs")], new Dictionary<string, string>())
            is [{ Path: var apart }] && apart == At("New.cs"), "A file the project's own wildcard takes is named too, or one it does not is left out");
        Assert.True(ExistingItems.ListsOneByOne(ProjectModel.Unevaluated(app), "<Project ToolsVersion=\"15.0\">\n</Project>\n", MSBuildNames.Compile),
            "A project of no SDK, whose files are only those it names, is taken to have wildcards");
        Assert.Equal(["AvaloniaXaml", MSBuildNames.Compile, MSBuildNames.None, MSBuildNames.EmbeddedResource],
            [ExistingItems.TypeOf(listing, At("Views/Main.axaml")), ExistingItems.TypeOf(listing, At("Util.cs")), ExistingItems.TypeOf(listing, At("notes.txt")),
                ExistingItems.TypeOf(listing, At("Strings.resx"))]);
        Assert.True(ExistingItems.Holds(listing, Listing, Path.Combine(root, "Shared", "Linked.cs")), "A file the project links already is linked again");

        Assert.Null(ProjectEdits.AddItems(app, [new(MSBuildNames.Compile, At("Util.cs")), new(MSBuildNames.Compile, Path.Combine(root, "Shared", "Odd;100%.cs"), Path.Combine("Models", "Odd;100%.cs")),
            new(MSBuildNames.Compile, At("Program.cs")), new(MSBuildNames.Compile, At("Form;1.Designer.cs"), DependentUpon: "Form;1.cs")]));
        Assert.Equal(Listing.Replace("<Compile Include=\"Program.cs\" />", "<Compile Include=\"Program.cs\" />\n    <Compile Include=\"Util.cs\" />\n"
            + "    <Compile Include=\"..\\Shared\\Odd%3B100%25.cs\" Link=\"Models\\Odd%3B100%25.cs\" />\n"
            + "    <Compile Include=\"Form%3B1.Designer.cs\" DependentUpon=\"Form%3B1.cs\" />", StringComparison.Ordinal), File.ReadAllText(app));

        const string Leaving = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <Compile Remove=\"Draft.cs\" />\n  </ItemGroup>\n</Project>\n";
        Write("Lib/Lib.csproj", Leaving);
        string lib = Path.Combine(root, "Lib", "Lib.csproj");
        Assert.Null(ProjectEdits.AddItems(lib, [new(MSBuildNames.Compile, Path.Combine(root, "Lib", "Draft.cs"), Wildcarded: true)]));
        Assert.True(File.ReadAllText(lib) == "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n",
            $"A file the SDK's wildcard takes back once its Remove goes was named again, so the SDK finds it twice:\n{File.ReadAllText(lib)}");

        const string Program = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n  </PropertyGroup>\n  <ItemGroup>\n"
            + "    <Compile Include=\"Domain.fs\" />\n    <Compile Include=\"Program.fs\" />\n  </ItemGroup>\n</Project>\n";
        Write("Fs/Fs.fsproj", Program);
        string fs = Path.Combine(root, "Fs", "Fs.fsproj");
        Assert.Null(ProjectEdits.AddItems(fs, [new(MSBuildNames.Compile, Path.Combine(root, "Fs", "Util.fs")), new(MSBuildNames.Compile, Path.Combine(root, "Fs", "More.fs"))]));
        Assert.True(File.ReadAllText(fs) == Program.Replace("    <Compile Include=\"Program.fs\" />", "    <Compile Include=\"Util.fs\" />\n    <Compile Include=\"More.fs\" />\n    <Compile Include=\"Program.fs\" />", StringComparison.Ordinal),
            $"An F# program's new files went after the file F# runs as the program, where F# compiles nothing:\n{File.ReadAllText(fs)}");

        const string Declaring = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <Compile Include=\"Notes.fs\" />\n    <Compile Include=\"Main.fs\" />\n  </ItemGroup>\n</Project>\n";
        Write("Fx/Fx.fsproj", Declaring);
        Write("Fx/Main.fs", "module Main\n\n[<EntryPoint>]\nlet main _ = 0\n");
        Write("Fx/Notes.fs", "module Notes\n\nlet note = 1\n");
        string fx = Path.Combine(root, "Fx", "Fx.fsproj");
        Assert.Null(ProjectEdits.AddItems(fx, [new(MSBuildNames.Compile, Path.Combine(root, "Fx", "Util.fs")), new(MSBuildNames.None, Path.Combine(root, "Fx", "build.fsx"))]));
        Assert.True(File.ReadAllText(fx) == Declaring.Replace("    <Compile Include=\"Main.fs\" />", "    <Compile Include=\"Util.fs\" />\n    <Compile Include=\"Main.fs\" />", StringComparison.Ordinal)
            .Replace("  </ItemGroup>\n</Project>", "  </ItemGroup>\n  <ItemGroup>\n    <None Include=\"build.fsx\" />\n  </ItemGroup>\n</Project>", StringComparison.Ordinal),
            $"A new file went after the file declaring the entry point:\n{File.ReadAllText(fx)}");

        Write("Fl/Lib.fs", "module Lib\n\n// [<EntryPoint>] would make it a program\nlet value = 1\n");

        const string Library = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <Compile Include=\"Lib.fs\" />\n  </ItemGroup>\n</Project>\n";
        Write("Fl/Fl.fsproj", Library);
        string fl = Path.Combine(root, "Fl", "Fl.fsproj");
        Assert.Null(ProjectEdits.AddItems(fl, [new(MSBuildNames.Compile, Path.Combine(root, "Fl", "Util.fs"))]));
        Assert.Equal(Library.Replace("    <Compile Include=\"Lib.fs\" />", "    <Compile Include=\"Lib.fs\" />\n    <Compile Include=\"Util.fs\" />", StringComparison.Ordinal), File.ReadAllText(fl));
    }

    /// <summary>The paths a project's items name, as XML reads them: each Include, then each DependentUpon.</summary>
    private static string[] Named(string project)
    {
        System.Xml.Linq.XDocument read = System.Xml.Linq.XDocument.Parse(File.ReadAllText(project));
        return [.. read.Descendants().Select(e => (string?)e.Attribute("Include")).OfType<string>(),
            .. read.Descendants().Select(e => (string?)e.Attribute("DependentUpon") ?? (e.Name.LocalName == "DependentUpon" ? e.Value : null)).OfType<string>()];
    }

    private void Write(string relative, string text)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
