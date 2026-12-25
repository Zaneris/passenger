using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Passenger.App.Packages;
using Passenger.App.Unity;
using Passenger.Core;
using Passenger.Host;
using Passenger.Unity.Analyzers;
using Passenger.Workspace;

namespace Passenger.UnitTests.Unity;

/// <summary>Unity as Passenger reads it from its files alone: a running program told as Unity's editor on its project or a
/// player by the executable's layout, a project by its version file, Unity's messages, which Unity calls by name, kept
/// from the language server's findings of unused members and parameters, and Passenger's package as an install writes it.</summary>
public sealed class UnityTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public Task Unity_is_read_from_its_files_alone() => Cases.AllApartAsync<UnityTests>(
        ("A program is told as Unitys editor on its project or a player by its executables layout", test => test.A_program_is_told_as_Unitys_editor_on_its_project_or_a_player_by_its_executables_layout()),
        ("A project is found by its version file from any folder in it and its editor version read", test => test.A_project_is_found_by_its_version_file_from_any_folder_in_it_and_its_editor_version_read()),
        ("An editor is found wherever Unity Hub says one is and once however many ways lead to it", test => test.An_editor_is_found_wherever_Unity_Hub_says_one_is_and_once_however_many_ways_lead_to_it()),
        ("Unitys versions are ordered as Unity releases them", test => test.Unitys_versions_are_ordered_as_Unity_releases_them()),
        ("The configuration Unity last compiled the editors code in is read from its compilation data with every read of its folder",
            test => test.The_configuration_Unity_last_compiled_the_editors_code_in_is_read_from_its_compilation_data_with_every_read_of_its_folder()),
        ("The projects Unity compiles are told in both its ways of writing them", test => test.The_projects_Unity_compiles_are_told_in_both_its_ways_of_writing_them()),
        ("Unitys messages are kept from findings of unused members and parameters and nothing else is", test => test.Unitys_messages_are_kept_from_findings_of_unused_members_and_parameters_and_nothing_else_is()),
        ("Unitys messages are offered where a scripts member begins and written with their types as the file names them",
            test => test.Unitys_messages_are_offered_where_a_scripts_member_begins_and_written_with_their_types_as_the_file_names_them()),
        ("A projects compiler options are the ones Unitys editor last compiled its assembly with", test => test.A_projects_compiler_options_are_the_ones_Unitys_editor_last_compiled_its_assembly_with()),
        ("A Unity editors messages are written and read as its Visual Studio Editor package does", test => test.A_Unity_editors_messages_are_written_and_read_as_its_Visual_Studio_Editor_package_does()),
        ("Passengers package is written where it differs and a newer copy is left as it is", test => test.Passengers_package_is_written_where_it_differs_and_a_newer_copy_is_left_as_it_is()),
        ("A player is built into the projects Builds and read back as the package says it and an editors log is where it writes it",
            test => test.A_player_is_built_into_the_projects_Builds_and_read_back_as_the_package_says_it_and_an_editors_log_is_where_it_writes_it()),
        ("A test assembly is told by its definition naming NUnit and nothing else is", test => test.A_test_assembly_is_told_by_its_definition_naming_NUnit_and_nothing_else_is()),
        ("A value typed for a GameObjects property is read as its kind takes it or said what it takes",
            test => test.A_value_typed_for_a_GameObjects_property_is_read_as_its_kind_takes_it_or_said_what_it_takes()),
        ("A GameObjects property takes the typed editor its kind does and what it gives is set as the package sets it",
            test => test.A_GameObjects_property_takes_the_typed_editor_its_kind_does_and_what_it_gives_is_set_as_the_package_sets_it()),
        ("An assets main object or a prefabs root takes its files name written as Unity writes it",
            test => test.An_assets_main_object_or_a_prefabs_root_takes_its_files_name_written_as_Unity_writes_it()),
        ("A new script is written as Unitys template writes it in its root namespace with a meta of an id of its own",
            test => test.A_new_script_is_written_as_Unitys_template_writes_it_in_its_root_namespace_with_a_meta_of_an_id_of_its_own()),
        ("A platforms player is exported only where the editors build support builds it on CoreCLR and asked of the package as the export reads it",
            test => test.A_platforms_player_is_exported_only_where_the_editors_build_support_builds_it_on_CoreCLR_and_asked_of_the_package_as_the_export_reads_it()),
        ("A projects packages are listed from its manifest and lock file and a change writes its line alone",
            test => test.A_projects_packages_are_listed_from_its_manifest_and_lock_file_and_a_change_writes_its_line_alone()),
        ("A registry a pin and a tested package are written into the manifest where they stand", test => test.A_registry_a_pin_and_a_tested_package_are_written_into_the_manifest_where_they_stand()),
        ("A login of Unitys goes only to the registry at the address it is kept for", test => test.A_login_of_Unitys_goes_only_to_the_registry_at_the_address_it_is_kept_for()),
        ("A Git packages newer versions are its repositorys tags written as its own", test => test.A_Git_packages_newer_versions_are_its_repositorys_tags_written_as_its_own()),
        ("A registrys answers are read as the npm protocol gives them and a version is offered only to an editor it takes",
            test => test.A_registrys_answers_are_read_as_the_npm_protocol_gives_them_and_a_version_is_offered_only_to_an_editor_it_takes()));

    /// <summary>A Unity 7 project's manifest as a person writes one (a registry's version, a folder, a tarball, a Git
    /// repository, a module, two scoped registries, a comment), and its lock file as Unity wrote one: each package with its
    /// version and where it comes from, those only others bring in with what brings them, the embedded one the project's own
    /// whatever the manifest names; each package's registry its closest scope's, else Unity's; and a change of a line
    /// written where it stands, one added after the last and one taken out with its line, every other character kept.</summary>
    private Task A_projects_packages_are_listed_from_its_manifest_and_lock_file_and_a_change_writes_its_line_alone()
    {
        const string Manifest = """
            {
              // Kept as written.
              "dependencies": {
                "com.example.kit": "1.2.0",
                "com.example.tools.physics": "file:../Physics",
                "com.example.art": "file:../art-1.0.0.tgz",
                "com.example.net": "https://github.com/example/net.git?path=/Package#v2.0.0",
                "com.unity.modules.ui": "1.0.0",
                "net.passenger-ide.unity": "1.0.0"
              },
              "scopedRegistries": [
                { "name": "General", "url": "https://example.com/registry", "scopes": [ "com.example" ] },
                { "name": "Physics", "url": "https://physics.example.com", "scopes": [ "com.example.tools.physics", "com.example.tools.phys" ] }
              ]
            }
            """;
        const string Lock = """
            {
              "dependencies": {
                "com.example.kit": { "version": "1.2.3", "depth": 0, "source": "registry", "dependencies": { "com.example.core": "1.0.0" }, "url": "https://example.com/registry" },
                "com.example.core": { "version": "1.0.4", "depth": 1, "source": "registry", "dependencies": {}, "url": "https://example.com/registry" },
                "com.example.net": { "version": "https://github.com/example/net.git?path=/Package#v2.0.0", "depth": 0, "source": "git", "dependencies": {}, "hash": "1a2b3c" },
                "com.unity.modules.ui": { "version": "1.0.0", "depth": 0, "source": "builtin", "dependencies": {} }
              }
            }
            """;
        (UnityManifest manifest, Words? problem) = UnityManifest.Read(Manifest);
        Assert.Null(problem);
        IReadOnlyList<UnityPackageEntry> listed = UnityPackageEntry.Of(manifest, UnityPackagesLock.Read(Lock), [("net.passenger-ide.unity", "1.0.0")]);
        Assert.Equal<(string, string, UnityPackageSource, bool, string)>(
        [
            ("com.example.art", "file:../art-1.0.0.tgz", UnityPackageSource.LocalTarball, true, ""),
            ("com.example.core", "1.0.4", UnityPackageSource.Registry, false, "com.example.kit"),
            ("com.example.kit", "1.2.0", UnityPackageSource.Registry, true, ""),
            ("com.example.net", "https://github.com/example/net.git?path=/Package#v2.0.0", UnityPackageSource.Git, true, ""),
            ("com.example.tools.physics", "file:../Physics", UnityPackageSource.Local, true, ""),
            ("com.unity.modules.ui", "1.0.0", UnityPackageSource.Builtin, true, ""),
            ("net.passenger-ide.unity", "1.0.0", UnityPackageSource.Embedded, false, ""),
        ], listed.Select(p => (p.Name, p.Version, p.Source, p.Direct, string.Join(",", p.BroughtBy))));
        Assert.True(listed.Single(p => p.Name == "net.passenger-ide.unity") is { Transitive: false } && listed.Single(p => p.Name == "com.example.core").Transitive,
            "An embedded package was read as one others bring in, or one others bring in as the project's own");
        Assert.True(listed.Single(p => p.Name == "com.example.kit") is { Resolved: "1.2.3", Unresolved: false }
            && listed.Where(p => p.Unresolved).Select(p => p.Name).SequenceEqual(["com.example.art", "com.example.tools.physics"]),
            $"What Unity resolved above what the manifest asks for was read as unresolved, or what it has yet to resolve as resolved: {string.Join(", ", listed.Where(p => p.Unresolved).Select(p => p.Name))}");
        // A package the manifest names no more: Unity has yet to take it and what only it brought out, which is listed no more.
        (UnityManifest dropped, _) = UnityManifest.Read(UnityManifest.With(Manifest, "com.example.kit", null).Text!);
        IReadOnlyList<UnityPackageEntry> after = UnityPackageEntry.Of(dropped, UnityPackagesLock.Read(Lock), [("net.passenger-ide.unity", "1.0.0")]);
        Assert.True(!after.Any(p => p.Name is "com.example.kit" or "com.example.core") && UnityPackageEntry.Dropped(dropped, UnityPackagesLock.Read(Lock), []) == 1,
            $"A package taken out of the manifest, or what only it brought in, is still listed: {string.Join(", ", after.Select(p => p.Name))}");
        // One moved in the manifest is listed at what it asks for, unresolved until the lock file holds it so.
        (UnityManifest moved, _) = UnityManifest.Read(UnityManifest.With(Manifest, "com.example.kit", "2.0.0").Text!);
        Assert.True(UnityPackageEntry.Of(moved, UnityPackagesLock.Read(Lock), []).Single(p => p.Name == "com.example.kit") is { Version: "2.0.0", Resolved: "1.2.3", Unresolved: true },
            "A package moved in the manifest is not listed at what it now asks for, unresolved");
        Cases.Each<(string Name, string Registry)>(
        [
            ("com.example.kit", "https://example.com/registry"),
            ("com.example.tools.physics", "https://physics.example.com"),
            ("com.example.tools.physics.joints", "https://physics.example.com"),
            ("com.example.tools.physicsx", "https://example.com/registry"),
            ("com.examples", UnityManifest.UnityRegistry),
            ("com.unity.timeline", UnityManifest.UnityRegistry),
        ], row => Assert.True(manifest.RegistryOf(row.Name) == row.Registry, $"{row.Name} was taken from {manifest.RegistryOf(row.Name)}, not its closest scope's {row.Registry}"));
        Assert.Equal("https://own.example.com", UnityManifest.Read("""{ "registry": "https://own.example.com", "dependencies": {} }""").Manifest.RegistryOf("com.unity.timeline"));
        Assert.NotNull(UnityManifest.Read("[]").Problem);
        Assert.NotNull(UnityManifest.Read("{ \"dependencies\": ").Problem);

        Cases.Each<(string Name, string? Given, string Line, bool Kept)>(
        [
            ("com.example.kit", "1.3.0", "\"com.example.kit\": \"1.3.0\",", true),
            ("com.unity.timeline", "1.8.13", "\"com.unity.timeline\": \"1.8.13\"", true),
            ("com.example.art", null, "com.example.art", false),
        ], row =>
        {
            (string? text, Words? unwritten) = UnityManifest.With(Manifest, row.Name, row.Given);
            Assert.True(text is not null && unwritten is null, $"{row.Name} could not be set: {unwritten?.English}");
            Assert.True(text.Contains(row.Line, StringComparison.Ordinal) == row.Kept && text.Contains("// Kept as written.", StringComparison.Ordinal)
                && text.Split('\n').Length == Manifest.Split('\n').Length + (row.Given is null ? -1 : 0) + (manifest.Dependencies.Any(d => d.Name == row.Name) ? 0 : 1)
                && UnityManifest.Read(text).Manifest.Dependencies.FirstOrDefault(d => d.Name == row.Name)?.Given == row.Given,
                $"Setting {row.Name} to {row.Given ?? "nothing"} wrote:\n{text}");
        });
        return Task.CompletedTask;
    }

    /// <summary>A manifest's scoped registries changed one at a time, what a registry holds that Passenger doesn't know, a
    /// comment and every other registry kept; and a package pinned and its tests loaded, both gone with the package, as Unity
    /// resolves nothing of a manifest that pins a package it lacks.</summary>
    private Task A_registry_a_pin_and_a_tested_package_are_written_into_the_manifest_where_they_stand()
    {
        const string Manifest = """
            {
              "dependencies": {
                "com.example.kit": "1.2.0",
                "com.example.art": "1.0.0"
              },
              "scopedRegistries": [
                // The company's.
                { "name": "General", "url": "https://example.com/registry", "scopes": [ "com.example" ], "overrideBuiltIns": true },
                { "name": "Physics", "url": "https://physics.example.com", "scopes": [ "com.physics" ] }
              ]
            }
            """;
        IReadOnlyList<UnityScopedRegistry> had = UnityManifest.Read(Manifest).Manifest.Scoped;
        string Named(string? text) => string.Join("; ", UnityManifest.Read(text ?? "[]").Manifest.Scoped.Select(r => $"{r.Name} {r.Url} {string.Join(",", r.Scopes)}"));
        string changed = UnityManifest.WithRegistry(Manifest, had[0].At, had[0] with { Name = "Company", Scopes = ["com.example", "com.company"] }).Text!;
        Assert.True(Named(changed) == "Company https://example.com/registry com.example,com.company; Physics https://physics.example.com com.physics"
            && changed.Contains("overrideBuiltIns", StringComparison.Ordinal) && changed.Contains("// The company's.", StringComparison.Ordinal)
            && changed.Contains("""{ "name": "Physics", "url": "https://physics.example.com", "scopes": [ "com.physics" ] }""", StringComparison.Ordinal),
            $"A registry changed lost what the manifest held beside it:\n{changed}");
        string added = UnityManifest.WithRegistry(Manifest, null, new UnityScopedRegistry("Tools", "https://tools.example.com", ["com.tools"])).Text!;
        Assert.True(Named(added).EndsWith("; Tools https://tools.example.com com.tools", StringComparison.Ordinal) && added.StartsWith(Manifest[..Manifest.IndexOf("com.physics", StringComparison.Ordinal)], StringComparison.Ordinal),
            $"A registry added changed those before it:\n{added}");
        string gone = UnityManifest.WithRegistry(Manifest, had[1].At, null).Text!;
        Assert.True(Named(gone) == "General https://example.com/registry com.example" && gone.Contains("overrideBuiltIns", StringComparison.Ordinal), $"A registry taken out took more with it:\n{gone}");
        Assert.True(Named(UnityManifest.WithRegistry("{ }", null, had[0]).Text) == "General https://example.com/registry com.example", "A manifest naming no registry took none");
        Assert.True(UnityManifest.WithRegistry("""{ "scopedRegistries": {} }""", null, had[0]) is { Text: null, Problem: not null }, "Registries that are no list were written over");

        string pinned = UnityManifest.WithListed(Manifest, UnityManifest.PinnedMember, "com.example.kit", true).Text!;
        pinned = UnityManifest.WithListed(pinned, UnityManifest.TestablesMember, "com.example.kit", true).Text!;
        pinned = UnityManifest.WithListed(pinned, UnityManifest.TestablesMember, "com.example.art", true).Text!;
        Assert.True(UnityManifest.WithListed(pinned, UnityManifest.PinnedMember, "com.example.kit", true).Text == pinned, "A package pinned already was pinned again");
        UnityManifest read = UnityManifest.Read(pinned).Manifest;
        Assert.True(read.Pinned.SequenceEqual(["com.example.kit"]) && read.Testables.SequenceEqual(["com.example.kit", "com.example.art"]), $"What was pinned and tested reads otherwise:\n{pinned}");
        read = UnityManifest.Read(UnityManifest.With(pinned, "com.example.kit", null).Text!).Manifest;
        Assert.True(read.Pinned.Count == 0 && read.Testables.SequenceEqual(["com.example.art"]), "A package taken out is still pinned, which Unity refuses the whole manifest for");
        Assert.True(UnityManifest.Read(UnityManifest.With(pinned, "com.example.kit", "2.0.0").Text!).Manifest.Pinned.Count == 1, "A pinned package moved to another version is pinned no more");
        return Task.CompletedTask;
    }

    /// <summary>The logins of an .upmconfig.toml as Unity documents one: each given as its kind says to requests of the registry
    /// at its very address, and to no other host, port, scheme or registry of the host, nor to another server the registry
    /// sends a request to.</summary>
    private Task A_login_of_Unitys_goes_only_to_the_registry_at_the_address_it_is_kept_for()
    {
        UnityLogins logins = UnityLogins.Of("/home/person/.upmconfig.toml", """
            [npmAuth."https://registry.example.com/company/"]
            token = "a-token"
            email = "person@example.com"
            alwaysAuth = true

            [npmAuth."http://localhost:4873"]
            _auth = "cGVyc29uOnBhc3M="

            [npmAuth."https://broken.example.com"]
            token = "two words"

            [other]
            token = "no-login"
            """);
        Cases.Each<(string Registry, string? Asked, string? Given)>(
        [
            ("https://registry.example.com/company/", null, "Bearer a-token"),
            ("https://REGISTRY.example.com/company/", null, "Bearer a-token"),
            ("http://localhost:4873/", null, "Basic cGVyc29uOnBhc3M="),
            ("https://registry.example.com/another/", null, null),
            ("https://registry.example.com/companyx/", null, null),
            ("https://registry.example.com/", null, null),
            ("https://registry.example.com:8443/company/", null, null),
            ("http://registry.example.com/company/", null, null),
            ("https://registry.example.com.evil.example/company/", null, null),
            ("https://registry.example.com@evil.example/company/", null, null),
            ("https://registry.example.com/company/", "https://evil.example/company/kit", null),
            ("https://broken.example.com/", null, null),
        ], row =>
        {
            Uri registry = new(row.Registry);
            using HttpRequestMessage request = new(HttpMethod.Get, row.Asked is { } asked ? new Uri(asked) : new Uri(registry, "com.example.kit"));
            bool given = logins.Give(request, registry);
            Assert.True(request.Headers.Authorization?.ToString() == row.Given && given == row.Given is not null,
                $"A request of {request.RequestUri} for the registry {row.Registry} was given {(request.Headers.Authorization is null ? "no login" : "a login")}");
        }, row => $"{row.Registry} {row.Asked}");
        return Task.CompletedTask;
    }

    /// <summary>A Git package's address apart (its repository, the folder in it kept, its revision), and what its repository's
    /// tags offer it: those written as the tag it asks for, newest first, a prerelease only where asked; nothing newer for a
    /// branch, a commit or a tag its maker moves.</summary>
    private Task A_Git_packages_newer_versions_are_its_repositorys_tags_written_as_its_own()
    {
        string[] tags = ["v1.9.0", "v1.10.0", "v2.0.0-rc.1", "1.99.0", "kit/3.0.0", "nightly", "v1"];
        Cases.Each<(string Given, bool Prerelease, string Repository, string Offered, string? Newer)>(
        [
            ("https://example.com/net.git?path=/Package#v1.9.0", false, "https://example.com/net.git", "v1.10.0 v1.9.0", "https://example.com/net.git?path=/Package#v1.10.0"),
            ("https://example.com/net.git#v1.9.0", true, "https://example.com/net.git", "v2.0.0-rc.1 v1.10.0 v1.9.0", "https://example.com/net.git#v2.0.0-rc.1"),
            ("git+ssh://git@example.com/net.git#kit/2.0.0", false, "ssh://git@example.com/net.git", "kit/3.0.0", "git+ssh://git@example.com/net.git#kit/3.0.0"),
            ("git@example.com:net.git#v1.10.0", false, "git@example.com:net.git", "v1.10.0 v1.9.0", null),
            ("https://example.com/net.git", false, "https://example.com/net.git", "1.99.0 v1.10.0 v1.9.0", null),
            ("https://example.com/net.git#main", false, "https://example.com/net.git", "1.99.0 v1.10.0 v1.9.0", null),
            ("https://example.com/net.git#v1", false, "https://example.com/net.git", "1.99.0 v1.10.0 v1.9.0", null),
            ("https://example.com/net.git#0123456789abcdef0123456789abcdef01234567", false, "https://example.com/net.git", "1.99.0 v1.10.0 v1.9.0", null),
        ], row =>
        {
            UnityGitAddress address = UnityGitAddress.Of(row.Given);
            string? newer = address.Newer(tags, row.Prerelease) is { } tag ? address.At(tag) : null;
            Assert.True(address.Repository == row.Repository && string.Join(' ', address.Offered(tags, row.Prerelease)) == row.Offered && newer == row.Newer,
                $"{row.Given} asks {address.Repository}, is offered {string.Join(' ', address.Offered(tags, row.Prerelease))} and moved to {newer ?? "nothing"}");
        }, row => $"{row.Given} {row.Prerelease}");
        return Task.CompletedTask;
    }

    /// <summary>A registry's answers as npm's protocol gives them (a package's document, a search, a listing of every
    /// package), its versions newest first, and the newest version offered only to an editor its least version takes.</summary>
    private Task A_registrys_answers_are_read_as_the_npm_protocol_gives_them_and_a_version_is_offered_only_to_an_editor_it_takes()
    {
        byte[] document = System.Text.Encoding.UTF8.GetBytes("""
            {
              "name": "com.example.kit", "dist-tags": { "latest": "1.10.0" },
              "versions": {
                "1.2.0": { "name": "com.example.kit", "version": "1.2.0", "unity": "2022.3", "description": "Old" },
                "1.10.0": { "name": "com.example.kit", "version": "1.10.0", "unity": "7000.0", "displayName": "Kit", "description": "Tools for kits" },
                "2.0.0-pre.1": { "name": "com.example.kit", "version": "2.0.0-pre.1", "unity": "7000.0" },
                "1.11.0": { "name": "com.example.kit", "version": "1.11.0", "unity": "7000.1" }
              }
            }
            """);
        UnityPackageDocument? read = UnityRegistryAnswers.Document(document);
        Assert.True(read is { Name: "com.example.kit", DisplayName: "Kit", Description: "Tools for kits", Latest: "1.10.0" }, $"The document read as {read}");
        Assert.Equal(["1.11.0", "1.10.0", "1.2.0"], read.Offered(prerelease: false));
        Assert.Equal(["2.0.0-pre.1", "1.11.0", "1.10.0", "1.2.0"], read.Offered(prerelease: true));
        // Editors against the least Unity each version asks: an alpha of the line it names, a later line, an earlier one, one before all, none.
        (string? Editor, bool Prerelease, string? Newest)[] offered = [("7000.0.0a9", false, "1.10.0"), ("7000.0.0a9", true, "2.0.0-pre.1"), ("7000.1.2f1", false, "1.11.0"), ("6000.3.1f1", false, "1.2.0"), ("2021.3.0f1", false, null), (null, false, "1.11.0")];
        Cases.Each(offered, row => Assert.True(read.NewestFor(row.Editor, row.Prerelease) == row.Newest,
            $"An editor of {row.Editor ?? "no known version"} was offered {read.NewestFor(row.Editor, row.Prerelease)}, not {row.Newest}"));
        Assert.Null(UnityRegistryAnswers.Document("[]"u8.ToArray()));
        IReadOnlyList<UnityRegistryPackage> found = UnityRegistryAnswers.Search("""
            { "objects": [ { "package": { "name": "com.example.kit", "version": "1.10.0", "displayName": "Kit", "description": "Tools" } }, { "package": { "version": "1" } } ], "total": 2 }
            """u8.ToArray());
        Assert.Equal([new UnityRegistryPackage("com.example.kit", "1.10.0", "Kit", "Tools")], found);
        IReadOnlyList<UnityRegistryPackage> all = UnityRegistryAnswers.All("""
            { "_updated": 99, "com.example.kit": { "name": "com.example.kit", "description": "Tools for kits", "dist-tags": { "latest": "1.10.0" } },
              "com.example.art": { "name": "com.example.art", "description": "Pictures" } }
            """u8.ToArray(), "kit tools");
        Assert.Equal([new UnityRegistryPackage("com.example.kit", "1.10.0", "com.example.kit", "Tools for kits")], all);
        return Task.CompletedTask;
    }

    /// <summary>Unity 7's own files as they lie on a Mac with its Mac support alone (the variations it carries, the
    /// modules Unity Hub lists beside it): its Mac player CoreCLR's, a module bringing a CoreCLR player named where it is not
    /// installed, a platform whose modules name no CoreCLR refused, an installed one carrying IL2CPP alone refused naming it,
    /// and an editor with no Hub list beside it naming no module; and the batch export's arguments as the package reads them.</summary>
    private Task A_platforms_player_is_exported_only_where_the_editors_build_support_builds_it_on_CoreCLR_and_asked_of_the_package_as_the_export_reads_it()
    {
        IReadOnlyList<UnityModule> modules = UnityPlatforms.ReadModules("""
            [{"id":"android","name":"Android Build Support","parent":""},{"id":"android-sdk-ndk-tools","name":"Android SDK & NDK Tools","parent":"android"},
             {"id":"ios","name":"iOS Build Support","parent":""},{"id":"linux-il2cpp","name":"Linux Build Support (IL2CPP)","parent":""},
             {"id":"linux-server","name":"Linux Dedicated Server Build Support","parent":""},{"id":"windows-coreclr","name":"Windows Build Support (CoreCLR)","parent":""},
             {"id":"linux-coreclr","name":"Linux Build Support (CoreCLR)","parent":""},{"id":"mac-server-coreclr","name":"Mac Dedicated Server Build Support (CoreCLR)","parent":""},
             {"id":"mac-il2cpp","name":"Mac Build Support (IL2CPP)","parent":""},{"id":"mac-server","name":"Mac Dedicated Server Build Support","parent":""},
             {"id":"webgl","name":"Web Build Support","parent":""}]
            """)!;
        string[] mac = ["coreclr", "CoreCLRShared", "macos_arm64_player_development_coreclr", "macos_arm64_player_nondevelopment_coreclr"];
        Cases.Each<(string Platform, string[]? Variations, IReadOnlyList<UnityModule>? Modules, UnityPlayerSupport Support, string? Named)>(
        [
            ("macOS", mac, modules, UnityPlayerSupport.Builds, null),
            ("macOS Server", mac, modules, UnityPlayerSupport.NotInstalled, "Mac Dedicated Server Build Support (CoreCLR)"),
            ("Windows", null, modules, UnityPlayerSupport.NotInstalled, "Windows Build Support (CoreCLR)"),
            ("Linux", null, modules, UnityPlayerSupport.NotInstalled, "Linux Build Support (CoreCLR)"),
            ("Linux Server", null, modules, UnityPlayerSupport.NoCoreClr, null),
            ("Android", null, modules, UnityPlayerSupport.NoCoreClr, null),
            ("Android", ["il2cpp"], modules, UnityPlayerSupport.OtherBackend, "IL2CPP"),
            ("Linux", ["linux64_player_development_il2cpp"], modules, UnityPlayerSupport.OtherBackend, "IL2CPP"),
            ("Windows Server", ["win64_server_development_coreclr"], modules, UnityPlayerSupport.Builds, null),
            ("tvOS", null, modules, UnityPlayerSupport.NoCoreClr, null),
            ("Windows", null, null, UnityPlayerSupport.Unlisted, null),
        ], row =>
        {
            UnityPlatformSupport judged = UnityPlatforms.Judge(UnityPlatforms.Named(row.Platform)!, row.Variations, row.Modules);
            string? named = judged.Module ?? (judged.Support == UnityPlayerSupport.OtherBackend ? string.Join(", ", judged.Backends) : null);
            Assert.True(judged.Support == row.Support && named == row.Named, $"{row.Platform}'s player was judged {judged.Support} ({named}), where its editor's files say {row.Support} ({row.Named})");
        }, row => $"{row.Platform} {string.Join(' ', row.Variations ?? [])}");
        string project = Path.Combine(root, "Probe");
        UnityPlatform server = UnityPlatforms.Named("macOS Server")!;
        IReadOnlyList<string> export = UnityPlayers.ExportArguments(project, new UnityPlayerAsk(Path.Combine(project, "Out", "Probe.app"), server, ["Assets/B.unity", "Assets/A.unity"], Development: false));
        Assert.True(export.SkipWhile(w => w != "-executeMethod").Skip(1).FirstOrDefault() == UnityPlayers.ExportMethod
            && export.SkipWhile(w => w != "-passengerTarget").Skip(1).FirstOrDefault() == "StandaloneOSX" && export.Contains("-passengerServer") && export.Contains("-passengerRelease")
            && export.Where((w, i) => i > 0 && export[i - 1] == "-passengerScene").SequenceEqual(["Assets/B.unity", "Assets/A.unity"]) && export.Contains("-nographics"),
            $"A batch export, which opens no window, is asked as {string.Join(' ', export)}");
        Assert.True(UnityPlayers.ExportArguments(project, new UnityPlayerAsk("/p/Probe.app")).SequenceEqual(UnityPlayers.BatchArguments(project, "/p/Probe.app")),
            "A start's player of this machine is no longer built as its configuration builds it");
        return Task.CompletedTask;
    }

    /// <summary>A script New Item makes in a Unity project, as Unity 7's Create menu was seen to write one: its markers filled,
    /// a line of white space marked to stay kept, the root namespace (an assembly definition's, else the project's Editor
    /// settings') wrapping it with each line but the blank ones indented, the project's own template over Passenger's, in
    /// "\n" lines with no mark before them; one for the editor alone in an Editor folder; its .meta two lines of an id of its
    /// own; and the editor's arguments that make a project, cloned from a template, with nothing shown.</summary>
    private Task A_new_script_is_written_as_Unitys_template_writes_it_in_its_root_namespace_with_a_meta_of_an_id_of_its_own()
    {
        string project = Path.Combine(root, "Orbit");
        Directory.CreateDirectory(Path.Combine(project, "ProjectSettings"));
        File.WriteAllText(Path.Combine(project, "ProjectSettings", "EditorSettings.asset"), "EditorSettings:\n  m_ProjectGenerationRootNamespace: Game\n");
        string enemies = Directory.CreateDirectory(Path.Combine(project, "Assets", "Gameplay", "Enemies")).FullName;
        File.WriteAllText(Path.Combine(project, "Assets", "Gameplay", "Gameplay.asmdef"), """{ "name": "Gameplay", "rootNamespace": "Orbit.Gameplay" }""");
        Cases.Each<(string Folder, string Space)>([(Path.Combine(project, "Assets"), "Game"), (enemies, "Orbit.Gameplay")], row =>
            Assert.True(UnityScripts.RootNamespace(project, row.Folder) == row.Space,
                $"A script in {row.Folder} takes the root namespace '{UnityScripts.RootNamespace(project, row.Folder)}', not '{row.Space}', so Unity's own would differ"));
        string template = UnityScripts.Own(UnityScriptKind.ScriptableObject);
        Assert.Equal("using UnityEngine;\n\n[CreateAssetMenu(fileName = \"Stats\", menuName = \"Scriptable Objects/Stats\")]\npublic class Stats : ScriptableObject\n{\n    \n}\n",
            UnityScripts.Text(template, "Stats", string.Empty));
        Assert.Equal("using UnityEngine;\n\nnamespace Game\n{\n    [CreateAssetMenu(fileName = \"Stats\", menuName = \"Scriptable Objects/Stats\")]\n    public class Stats : ScriptableObject\n    {\n    \n    }\n}\n",
            UnityScripts.Text(template, "Stats", "Game"));
        Assert.Contains("[CustomEditor(typeof(Ship))]\npublic class ShipEditor : Editor", UnityScripts.Text(UnityScripts.Own(UnityScriptKind.Editor), "ShipEditor", string.Empty), StringComparison.Ordinal);
        Directory.CreateDirectory(Path.Combine(project, "Assets", UnityScripts.TemplatesFolder));
        File.WriteAllText(Path.Combine(project, "Assets", UnityScripts.TemplatesFolder, "81-C# Script-NewMonoBehaviourScript.cs.txt"), "// #SCRIPTNAME#, the team's own\r\n");
        Assert.Equal("// Ship, the team's own\n", UnityScripts.Text(UnityScripts.TemplateOf(UnityScriptKind.MonoBehaviour, project, null), "Ship", "Game"));
        string assets = Path.Combine(project, "Assets");
        Cases.Each<(string Folder, string To)>(
        [
            (Path.Combine(assets, "Scripts"), Path.Combine(assets, "Scripts", "Editor")),
            (Path.Combine(assets, "Editor"), Path.Combine(assets, "Editor")),
            (Path.Combine(assets, "Editor", "Tools"), Path.Combine(assets, "Editor", "Tools")),
            (Path.Combine(assets, "LevelEditor"), Path.Combine(assets, "LevelEditor", "Editor")),
            (assets, Path.Combine(assets, "Editor")),
        ], row => Assert.True(UnityScripts.EditorFolderIn(project, row.Folder) == row.To,
            $"An editor script made in {row.Folder} goes in {UnityScripts.EditorFolderIn(project, row.Folder)}, not {row.To}, so a player build takes in code of the editor's"));
        Assert.True(UnityScripts.ForEditorAlone(UnityScriptKind.Editor) && UnityScripts.ForEditorAlone(UnityScriptKind.EditorWindow)
            && !UnityScripts.ForEditorAlone(UnityScriptKind.MonoBehaviour) && !UnityScripts.ForEditorAlone(UnityScriptKind.ScriptableObject),
            "Only the custom Editor and EditorWindow are scripts for the editor alone");
        Assert.Matches("^fileFormatVersion: 2\\nguid: [0-9a-f]{32}$", CompanionFiles.UnityMade(new Random(7)));
        Assert.NotEqual(CompanionFiles.UnityMade(new Random(7)), CompanionFiles.UnityMade(new Random(8)));
        Assert.Equal(["-createProject", project, "-cloneFromTemplate", "urp.tgz", "-batchmode", "-nographics", "-quit", "-logFile", "made.log"],
            UnityNewProjects.Arguments(project, "urp.tgz", "made.log"));
        return Task.CompletedTask;
    }

    /// <summary>The object a Unity asset's file names takes the file's name as Unity 7's rename gives it, its m_Name written as
    /// Unity wrote each of these: a native asset's main object (its .meta's mainObjectFileID), a prefab's root GameObject (its
    /// transform's with no parent, a child's name kept); plain, single-quoted where YAML would read a plain one otherwise, and
    /// double-quoted with escapes past ASCII. An asset of another importer, or already so named, is left.</summary>
    private Task An_assets_main_object_or_a_prefabs_root_takes_its_files_name_written_as_Unity_writes_it()
    {
        const string ClipMeta = "fileFormatVersion: 2\nguid: 54e64c9606477488c963b504424eebe3\nNativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 7400000\n";
        const string PrefabMeta = "fileFormatVersion: 2\nguid: 5a142eb29e2c04947956d63441a3cd92\nPrefabImporter:\n  externalObjects: {}\n";
        const string ScriptMeta = "fileFormatVersion: 2\nguid: 439faf0918d6e48739baf1b0203da842\nMonoImporter:\n  executionOrder: 0\n";
        static string Clip(string written) => $"%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!74 &7400000\nAnimationClip:\n  m_ObjectHideFlags: 0\n  m_Name: {written}\n  serializedVersion: 10\n";
        static string Prefab(string written) => "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n"
            + "--- !u!1 &9047687151427919559\nGameObject:\n  m_Component:\n  - component: {fileID: 8935603701448574511}\n  m_Name: Child\n"
            + $"--- !u!1 &239040833899734388\nGameObject:\n  m_Component:\n  - component: {{fileID: 7778710508389448954}}\n  m_Name: {written}\n"
            + "--- !u!4 &8935603701448574511\nTransform:\n  m_GameObject: {fileID: 9047687151427919559}\n  m_Father: {fileID: 7778710508389448954}\n"
            + "--- !u!4 &7778710508389448954\nTransform:\n  m_GameObject: {fileID: 239040833899734388}\n  m_Children:\n  - {fileID: 8935603701448574511}\n  m_Father: {fileID: 0}\n";
        Cases.Each<(string Meta, string Asset, string Name, string? After)>(
        [
            (ClipMeta, Clip("Clip"), "Walk", Clip("Walk")),
            (ClipMeta, Clip("Clip"), "Walk 1", Clip("Walk 1")),
            (ClipMeta, Clip("Clip"), "Odd 'x' [y]", Clip("'Odd ''x'' [y]'")),
            (ClipMeta, Clip("Clip"), "#Hash", Clip("'#Hash'")),
            (ClipMeta, Clip("Clip"), "-Lead", Clip("-Lead")),
            (ClipMeta, Clip("Clip"), "It's", Clip("It's")),
            (ClipMeta, Clip("Clip"), "Ünï cödé", Clip("\"\\xDCn\\xEF c\\xF6d\\xE9\"")),
            (ClipMeta, Clip("Clip"), "e\U0001F600 \u65E5", Clip("\"e\\U0001F600 \\u65E5\"")),
            (ClipMeta, Clip("'#Hash'"), "#Hash", null),
            (ClipMeta, Clip("\"\\u03A9mega\""), "\u03A9mega", null),
            (PrefabMeta, Prefab("Thing"), "Other", Prefab("Other")),
            (ScriptMeta, Clip("Clip"), "Walk", null),
        ], row =>
        {
            string? after = UnityAssetNames.Named(row.Meta, row.Asset, row.Name) is { } edit ? row.Asset[..edit.Start] + edit.Text + row.Asset[(edit.Start + edit.Length)..] : null;
            Assert.True(after == row.After, $"Renamed {row.Name}, the asset became\n{after ?? "(unchanged)"}\nnot\n{row.After ?? "(unchanged)"}\nso Unity warns its object's name does not match its file, or reads another");
        }, row => $"{row.Name} {row.Meta.Split('\n')[2]}");
        return Task.CompletedTask;
    }

    /// <summary>A GameObject's property as the Live Visual Tree's typed editors take it, from the kind and value the package
    /// read: a bool's check box, a number's field, an enum's, layer's or tag's names, a color's swatch, a vector's axes; and
    /// what an editor gives sent as the package sets that kind. A name with a comma, which a choice can't list, is text.</summary>
    private Task A_GameObjects_property_takes_the_typed_editor_its_kind_does_and_what_it_gives_is_set_as_the_package_sets_it()
    {
        string[] layers = ["Default", "TransparentFX", "", "", "", "UI"];
        Cases.Each<(string Kind, IReadOnlyList<string> Choices, string Held, App.Godot.GodotEditing Editing, string Shown, object? Given, string? Sent)>(
        [
            ("Boolean", [], "true", App.Godot.GodotEditing.Check, "", false, "false"),
            ("Integer", [], "12", App.Godot.GodotEditing.Axes, "", 40L, "40"),
            ("Integer", [], "12", App.Godot.GodotEditing.Axes, "", 100000.0, "100000"),
            ("Integer", [], "12", App.Godot.GodotEditing.Axes, "", 2.5, null),
            ("Float", [], "1", App.Godot.GodotEditing.Axes, "", 2.5, "2.5"),
            ("Enum", ["World", "Self"], "1", App.Godot.GodotEditing.Choice, "World=0 Self=1", 0L, "0"),
            ("Layer", layers, "5", App.Godot.GodotEditing.Choice, "Default=0 TransparentFX=1 UI=5", 1L, "1"),
            ("Tag", ["Untagged", "Player"], "\"Player\"", App.Godot.GodotEditing.Choice, "Untagged=Untagged Player=Player", "Untagged", "\"Untagged\""),
            ("Enum", ["Near, Far", "Off"], "0", App.Godot.GodotEditing.Text, "", 1L, "1"),
            ("Color", [], "[1, 0.5, 0, 1]", App.Godot.GodotEditing.Colour, "", new App.Godot.GodotMath(GodotType.Color, [0, 1, 0, 1]), "[0,1,0,1]"),
            ("Vector3Int", [], "[1, 2, 3]", App.Godot.GodotEditing.Axes, "x y z", new App.Godot.GodotMath(GodotType.Vector3I, [4, 5, 6]), "[4,5,6]"),
            ("Vector2", [], "[0.5, 1]", App.Godot.GodotEditing.Axes, "x y", "(1, 2)", null),
        ], row =>
        {
            using System.Text.Json.JsonDocument held = System.Text.Json.JsonDocument.Parse(row.Held);
            UnitySetting setting = new(1, "m_Value", row.Kind, row.Choices, UnityValues.Held(held.RootElement));
            App.Godot.GodotProperty typed = UnityValues.Typed(setting) ?? throw new Xunit.Sdk.XunitException($"A {row.Kind} holding {row.Held} takes no editor");
            App.Godot.GodotHint hint = App.Godot.GodotHints.Of(typed);
            string shown = hint.Editing == App.Godot.GodotEditing.Choice ? string.Join(' ', hint.Choices.Select(c => $"{c.Name}={c.Value}")) : string.Join(' ', hint.Axes.Where(a => a.Length > 0));
            Assert.True(hint.Editing == row.Editing && shown == row.Shown && typed.Name == "1:m_Value",
                $"A {row.Kind} holding {row.Held} takes {hint.Editing} ({shown}) as {typed.Name}, not {row.Editing} ({row.Shown}), so the person edits it as another kind");
            Assert.True(UnityValues.Given(setting, row.Given)?.ToJsonString() == row.Sent,
                $"{row.Given} given a {row.Kind} is sent as {UnityValues.Given(setting, row.Given)?.ToJsonString() ?? "nothing"}, not {row.Sent ?? "nothing"}, so the editor sets another value");
        }, row => $"{row.Kind} {row.Held} given {row.Given}");
        Assert.Null(UnityValues.Typed(new UnitySetting(0, "m_Value", "Integer", [])));
        return Task.CompletedTask;
    }

    /// <summary>Text typed in the Live Visual Tree for a GameObject's property in Play mode is read as the package sets it: a
    /// vector or a color as Unity writes it (a color's alpha left out), a layer by name or number, an enum by its place among
    /// its names in any letter case, a tag by itself; text of another kind says what the property takes.</summary>
    private Task A_value_typed_for_a_GameObjects_property_is_read_as_its_kind_takes_it_or_said_what_it_takes()
    {
        string[] layers = ["Default", "TransparentFX", "", "", "", "UI"];
        Cases.Each<(string Kind, IReadOnlyList<string> Choices, string Text, string? Read, string? Wanted)>(
        [
            ("Integer", [], " 40 ", "40", null),
            ("Integer", [], "4.5", null, "a whole number"),
            ("Float", [], "2.5e1", "25", null),
            ("Boolean", [], "False", "false", null),
            ("Vector3", [], "(1.00, -2.50, 0.00)", "[1,-2.5,0]", null),
            ("Vector2Int", [], "(1, 2.5)", null, "2 whole numbers separated by commas"),
            ("Color", [], "RGBA(1.000, 0.500, 0.000)", "[1,0.5,0,1]", null),
            ("Layer", layers, "ui", "5", null),
            ("Layer", layers, "3", "3", null),
            ("Enum", ["Perspective", "Orthographic"], "orthographic", "1", null),
            ("Tag", ["Untagged", "Player"], "Enemy", null, "Untagged or Player"),
        ], row =>
        {
            (System.Text.Json.Nodes.JsonNode? value, Words? wanted) = UnityValues.Read(new UnitySetting(0, "m_Value", row.Kind, row.Choices), row.Text);
            Assert.True(value?.ToJsonString() == row.Read && wanted?.English == row.Wanted,
                $"'{row.Text}' for a {row.Kind} was read as {value?.ToJsonString() ?? "nothing"} ({wanted?.English}), so the editor is sent the wrong value or a typo is set");
        }, row => $"{row.Kind} {row.Text}");
        return Task.CompletedTask;
    }

    /// <summary>An assembly definition makes a test assembly where it names NUnit among its precompiled references, as the
    /// Test Framework's own asks, or TestAssemblies as older ones do; a plain one, or one Unity could not read, does not.</summary>
    private Task A_test_assembly_is_told_by_its_definition_naming_NUnit_and_nothing_else_is()
    {
        Cases.Each<(string Name, string Text, bool Tests)>(
        [
            ("the framework's", """{ "name": "Probe.Tests", "references": ["UnityEngine.TestRunner", "UnityEditor.TestRunner"], "overrideReferences": true, "precompiledReferences": ["nunit.framework.dll"], "defineConstraints": ["UNITY_INCLUDE_TESTS"], }""", true),
            ("an older one", """{ "name": "Old.Tests", "optionalUnityReferences": ["TestAssemblies"] }""", true),
            ("a plain one", """{ "name": "Game", "references": ["Unity.Mathematics"], "precompiledReferences": ["Newtonsoft.Json.dll"] }""", false),
            ("an unreadable one", """{ "name": "Half", """, false),
        ], row => Assert.True(UnityAssemblyDefinitions.HoldsTests(row.Text) == row.Tests, $"{row.Name} was {(row.Tests ? "not " : string.Empty)}told as a test assembly, so its tests are {(row.Tests ? "never listed" : "looked for")}"),
            row => row.Name);
        return Task.CompletedTask;
    }

    /// <summary>The player goes under the project's Builds/Passenger, named for the project as this system's players are, a batch
    /// build asks the package's method for it, the package's line of what it built is read back (a CoreCLR player alone a
    /// debugger reaches), and an editor's log is the file its -logFile names, else Unity's own place, none for its output.</summary>
    private Task A_player_is_built_into_the_projects_Builds_and_read_back_as_the_package_says_it_and_an_editors_log_is_where_it_writes_it()
    {
        string project = Path.Combine(root, "Probe");
        string output = UnityPlayers.OutputIn(project);
        Assert.True(PathNames.Same(Path.GetDirectoryName(output)!, Path.Combine(project, "Builds", "Passenger"))
            && Path.GetFileNameWithoutExtension(output) == "Probe", $"Probe's player goes to {output}, not Builds/Passenger/Probe, where Unity builds it");
        Assert.True(UnityPlayers.ProgramIn(Path.Combine(root, "Probe.app")) == Path.Combine(root, "Probe.app", "Contents", "MacOS", "Probe")
            && UnityPlayers.ProgramIn(Path.Combine(root, "Probe.exe")) == Path.Combine(root, "Probe.exe"), "A player's program is not where its build puts it");
        IReadOnlyList<string> batch = UnityPlayers.BatchArguments(project, output);
        Assert.True(batch.SkipWhile(w => w != "-executeMethod").Skip(1).FirstOrDefault() == UnityPlayers.BatchMethod
            && batch.SkipWhile(w => w != UnityPlayers.OutputFlag).Skip(1).FirstOrDefault() == output && batch.Contains("-batchmode") && batch.Contains("-nographics")
            && UnityPrograms.ProjectIn(["Unity", .. batch]) == project, $"A batch build, which opens no window, is asked as {string.Join(' ', batch)}");
        Cases.Each<(string Line, UnityPlayerBuilt? Read)>(
        [
            ("""Passenger's player: {"output":"/p/Probe.app","program":"/p/Probe.app/Contents/MacOS/Probe","backend":"CoreCLR"}""", new UnityPlayerBuilt("/p/Probe.app/Contents/MacOS/Probe", "CoreCLR")),
            ("""UnityEngine.Debug:Log - Passenger's player: {"program":"/p/Probe.exe","backend":"IL2CPP"}""", new UnityPlayerBuilt("/p/Probe.exe", "IL2CPP")),
            ("""Passenger's player was not built: Scenes are missing""", null),
            ("""Passenger's player: {"program":""", null),
        ], row => Assert.True(UnityPlayers.ReadLine(row.Line) == row.Read, $"'{row.Line}' was read as {UnityPlayers.ReadLine(row.Line)?.ToString() ?? "no player"}"),
            row => row.Line);
        Assert.True(UnityPlayers.RefusalIn("UnityEngine.Debug:LogError - Passenger's player was not built: Scenes are missing")?.English == "Scenes are missing"
            && UnityPlayers.RefusalIn("""Passenger's player: {"program":"/p/Probe.exe","backend":"CoreCLR"}""") is null, "The package's refusal of a batch build was misread");
        Assert.True(new UnityPlayerBuilt("p", "CoreCLR").Debuggable && !new UnityPlayerBuilt("p", "IL2CPP").Debuggable, "A player's backend is misjudged for the debugger");
        string log = Path.Combine(root, "editor.log");
        Assert.True(UnityEditors.LogOf(["Unity", "-projectPath", project, "-logFile", log]) == log, "An editor's -logFile is not the log followed");
        Assert.True(UnityEditors.LogOf(["Unity", "-logfile", "-"]) is null, "An editor logging to its output was given a log file");
        Assert.True(UnityEditors.LogOf(["Unity"]) is { } own && Path.GetFileName(own) == "Editor.log", "An editor with no -logFile was not given Unity's own Editor.log");
        return Task.CompletedTask;
    }

    /// <summary>An install writes each carried file the project lacks or holds otherwise (line breaks aside), under
    /// Packages/net.passenger-ide.unity, and nothing over a copy of a newer version.</summary>
    private Task Passengers_package_is_written_where_it_differs_and_a_newer_copy_is_left_as_it_is()
    {
        string project = Path.Combine(root, "Probe");
        string folder = Path.Combine(project, "Packages", UnityPackage.Name);
        (string Name, string Text)[] carried = [(UnityPackage.Manifest, """{ "name": "net.passenger-ide.unity", "version": "1.2.0" }"""), ("Editor/Link.cs", "class Link {}\n")];
        Dictionary<string, string> there = [];
        string? Read(string path) => there.GetValueOrDefault(path);

        UnityPackageInstall first = UnityPackage.Plan(project, carried, Read);
        Assert.True(first is { Updated: false, Newer: null, Done: false } && PathNames.Same(first.Folder, folder)
            && first.Files.Select(f => (PathNames.Relative(f.Path, folder), f.Made)).SequenceEqual([(UnityPackage.Manifest, true), ("Editor/Link.cs", true)]),
            $"A first install was planned as {string.Join(", ", first.Files.Select(f => $"{f.Path} made {f.Made}"))} in {first.Folder}");

        there[Path.Combine(folder, UnityPackage.Manifest)] = """{ "name": "net.passenger-ide.unity", "version": "1.1.0" }""";
        there[Path.Combine(folder, "Editor", "Link.cs")] = "class Link {}\r\n";
        UnityPackageInstall update = UnityPackage.Plan(project, carried, Read);
        Assert.True(update is { Updated: true, Newer: null } && update.Files.Select(f => (PathNames.Relative(f.Path, folder), f.Made)).SequenceEqual([(UnityPackage.Manifest, false)]),
            $"An update of 1.1.0 was planned as {string.Join(", ", update.Files.Select(f => $"{f.Path} made {f.Made}"))}: only its package.json differs, its script but in line breaks");

        there[Path.Combine(folder, UnityPackage.Manifest)] = """{ "name": "net.passenger-ide.unity", "version": "1.10.0" }""";
        UnityPackageInstall newer = UnityPackage.Plan(project, carried, Read);
        Assert.True(newer is { Newer: "1.10.0", Files.Count: 0, Done: false }, $"A newer Passenger's 1.10.0 was not left as it is: {newer}");
        return Task.CompletedTask;
    }

    private Task A_program_is_told_as_Unitys_editor_on_its_project_or_a_player_by_its_executables_layout()
    {
        string project = Path.Combine(root, "Games", "Probe");
        string editor = Executable(OperatingSystem.IsMacOS() ? $"Hub/{SupportedVersions.Unity.Tested}/Unity.app/Contents/MacOS/Unity" : $"Hub/{SupportedVersions.Unity.Tested}/Editor/Unity");
        if (!OperatingSystem.IsMacOS())
        {
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(editor)!, "Data"));
        }
        string bundle = Executable("Builds/Probe.app/Contents/MacOS/Probe");
        Executable("Builds/Probe.app/Contents/Frameworks/UnityPlayer.dylib");
        string beside = Executable("Builds/Windows/Probe.exe");
        Executable("Builds/Windows/UnityPlayer.dll");
        string bare = Executable("Tools/Unity/Unity");
        Cases.Each<(string Path, string[] Words, UnityProgram? Told)>(
        [
            (editor, ["-batchmode", "-projectPath", project], new UnityProgram(UnityProgramKind.Editor, "Probe", project)),
            (editor, ["-projectpath", project + Path.DirectorySeparatorChar, "-useHub"], new UnityProgram(UnityProgramKind.Editor, "Probe", project + Path.DirectorySeparatorChar)),
            (editor, ["-batchmode"], new UnityProgram(UnityProgramKind.Editor, UnityPrograms.EditorExecutable, null)),
            (bundle, [], new UnityProgram(UnityProgramKind.Player, "Probe", null)),
            (beside, [], new UnityProgram(UnityProgramKind.Player, "Probe", null)),
            (bare, ["-projectPath", project], null),
        ], row =>
        {
            UnityProgram? told = UnityPrograms.Of(row.Path, [row.Path, .. row.Words]);
            Assert.True(told == row.Told, $"{row.Path} {string.Join(' ', row.Words)} was told as {told?.ToString() ?? "no Unity program"}, not "
                + $"{row.Told?.ToString() ?? "none"}, so Attach to Process names it wrongly and its user code is misjudged");
        }, row => $"{PathNames.Relative(root, row.Path)} {string.Join(' ', row.Words)}");
        return Task.CompletedTask;
    }

    /// <summary>The editors of a machine whose person had Unity Hub install them in a folder of their own and added others from
    /// elsewhere (by its executable, its folder and, on macOS, its app; in the list an earlier Hub kept too), one of them
    /// both ways: each found once by the version Unity Hub gives it, the one gone from the disk, the one named by no whole
    /// path and an item that is no editor passed over. A Hub whose files don't read, or that never wrote any, leaves the
    /// editors in the usual folder.</summary>
    private Task An_editor_is_found_wherever_Unity_Hub_says_one_is_and_once_however_many_ways_lead_to_it()
    {
        string usual = Path.Combine(root, "Usual"), chosen = Path.Combine(root, "Chosen"), hub = Path.Combine(root, "UnityHub");
        (string Chosen, string Usual, string Added, string Earlier, string Older, string Gone) unity = ("7000.0.0b2", "7000.0.0b1", "7000.0.0a23", "6000.3.1f1", "6000.0.9f1", "7000.1.0a1");
        string Installed(string folder)
        {
            string editor = Executable(UnityEditors.ExecutableIn(folder));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(editor, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            return editor;
        }
        Installed($"Usual/{unity.Usual}");
        string both = Installed($"Chosen/{unity.Chosen}");
        string byExecutable = Installed("Elsewhere/Unity 7");
        Installed("Elsewhere/Older");
        string app = OperatingSystem.IsMacOS() ? Path.Combine(root, "Elsewhere", "Older", "Unity.app") : Path.Combine(root, "Elsewhere", "Older");
        Installed($"Elsewhere/{unity.Earlier}");
        Directory.CreateDirectory(hub);
        File.WriteAllText(Path.Combine(hub, UnityHub.InstallFolderFile), System.Text.Json.JsonSerializer.Serialize(chosen));
        File.WriteAllText(Path.Combine(hub, UnityHub.ListFile), System.Text.Json.JsonSerializer.Serialize(new
        {
            schema_version = "v2",
            data = new object[]
            {
                new { version = unity.Chosen, location = new[] { both }, manual = false },
                new { version = unity.Added, location = new[] { Path.Combine(root, "Gone", "Unity"), byExecutable }, manual = true },
                new { version = unity.Older, location = new[] { app }, manual = true },
                new { version = unity.Gone, location = new[] { Path.Combine(root, "Gone", "Unity") }, manual = true },
                new { version = unity.Gone, location = new[] { "Elsewhere/Older" }, manual = true },
                unity.Gone,
            },
        }));
        File.WriteAllText(Path.Combine(hub, UnityHub.EarlierListFile), System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object>
        {
            [unity.Earlier] = new { version = unity.Earlier, location = new[] { Path.Combine(root, "Elsewhere", unity.Earlier) }, manual = true },
        }));
        string Found(params string[] hubs) => string.Join(", ", UnityEditors.Installed([usual], hubs).Select(e => e.Version));
        string found = Found(hub, Path.Combine(root, "NoHub"));
        Assert.True(found == $"{unity.Chosen}, {unity.Usual}, {unity.Added}, {unity.Earlier}, {unity.Older}",
            $"The editors Unity Hub installed and was given were read as {found}, so a project opened with one of the others is told its Unity is missing");
        Assert.True(UnityEditors.Installed([usual], [hub]).First(e => e.Version == unity.Added).Executable == byExecutable,
            "An editor added to Unity Hub is started by another program than the one the Hub names");
        File.WriteAllText(Path.Combine(hub, UnityHub.InstallFolderFile), "\"\"");
        File.WriteAllText(Path.Combine(hub, UnityHub.ListFile), "{ \"data\": [");
        File.WriteAllText(Path.Combine(hub, UnityHub.EarlierListFile), "[]");
        Assert.True(Found(hub) == unity.Usual, $"With a list of Unity Hub's that doesn't read, the editors were read as {Found(hub)}, not the one in its usual folder");
        return Task.CompletedTask;
    }

    /// <summary>The editors installed are listed newest first, so the newest of a major version is the first of it: by
    /// numbers, an alpha before a beta before a release before its patch, each by its number, never by name.</summary>
    private Task Unitys_versions_are_ordered_as_Unity_releases_them()
    {
        string[] newest = ["7000.0.0f1", "7000.0.0b1", "7000.0.0a23", "7000.0.0a9", "6000.0.23p2", "6000.0.23f1", "6000.0.9f1", "Hub"];
        string[] ordered = [.. newest.Reverse().OrderByDescending(v => v, UnityEditors.Newer)];
        Assert.True(ordered.SequenceEqual(newest), $"Unity's versions were ordered {string.Join(", ", ordered)}, so a test taking the newest Unity 7 takes another");
        return Task.CompletedTask;
    }

    /// <summary>Unity's MSBuild compilation writes a file for each compilation of the editor's code named for the
    /// configuration it compiled in: the newest says the configuration its projects' outputs stand in, none where it has
    /// compiled nothing (a project Unity compiles otherwise, or one never opened). Each read of the folder, the window's
    /// quick one of its solution and the walk begun ahead of it alike, carries it, so its first design-time builds take it.</summary>
    private Task The_configuration_Unity_last_compiled_the_editors_code_in_is_read_from_its_compilation_data_with_every_read_of_its_folder()
    {
        string project = Path.Combine(root, "Compiled");
        Assert.True(UnityProject.CompiledAs(project) is null, "A project Unity never compiled through MSBuild was read as compiled in a configuration");
        string data = Path.Combine(project, UnityProject.CompilationData);
        Directory.CreateDirectory(data);
        DateTime then = new(2026, 12, 6, 22, 0, 0, DateTimeKind.Utc);
        foreach ((string file, int minutes) in ((string, int)[])[("EditorDebug.json", 0), ("EditorRelease.json", 5), ("PlayerStandaloneOSXRelease.json", 9)])
        {
            File.WriteAllText(Path.Combine(data, file), "{}");
            File.SetLastWriteTimeUtc(Path.Combine(data, file), then.AddMinutes(minutes));
        }
        Assert.True(UnityProject.CompiledAs(project) == "Release", $"The editor's code compiled last in Release was read as compiled in {UnityProject.CompiledAs(project) ?? "none"}");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(project, "ProjectSettings")).FullName, "ProjectVersion.txt"), $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(project, UnityProject.Assets)).FullName, "Assembly-CSharp.gen.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        File.WriteAllText(Path.Combine(project, "Compiled.slnx"), "<Solution>\n  <Project Path=\"Assets/Assembly-CSharp.gen.csproj\" />\n</Solution>\n");
        foreach ((string read, WorkspaceModel? model) in ((string, WorkspaceModel?)[])[("the window's read of its solution", WorkspaceModel.ReadSolution(project)), ("the walk begun ahead of its window", WorkspaceModel.Read(project))])
        {
            Assert.True(model is { UnityCompilesAll: true, UnityCompiledAs: "Release" },
                $"A Unity project compiled in Release was read as compiled in {model?.UnityCompiledAs ?? "none"} by {read}, so its first design-time builds named outputs Unity never made");
        }
        File.SetLastWriteTimeUtc(Path.Combine(data, "EditorDebug.json"), then.AddMinutes(7));
        Assert.True(UnityProject.CompiledAs(project) == "Debug", $"The editor's code compiled last in Debug, as it is for debugging, was read as compiled in {UnityProject.CompiledAs(project) ?? "none"}");
        return Task.CompletedTask;
    }

    private Task A_project_is_found_by_its_version_file_from_any_folder_in_it_and_its_editor_version_read()
    {
        string project = Path.Combine(root, "Probe");
        Directory.CreateDirectory(Path.Combine(project, "Assets", "Scripts"));
        Directory.CreateDirectory(Path.Combine(project, "ProjectSettings"));
        File.WriteAllText(Path.Combine(project, UnityProject.VersionFile), $"m_EditorVersion: {SupportedVersions.Unity.Tested}\r\nm_EditorVersionWithRevision: {SupportedVersions.Unity.Tested} (dbac4d68c4de)\r\n");
        Directory.CreateDirectory(Path.Combine(root, "Elsewhere"));

        Assert.True(UnityProject.Of(Path.Combine(project, "Assets", "Scripts")) is { } found && PathNames.Same(found, project),
            $"A folder of {project}'s Assets was found in {UnityProject.Of(Path.Combine(project, "Assets", "Scripts")) ?? "no Unity project"}");
        Assert.True(UnityProject.Of(Path.Combine(root, "Elsewhere")) is null, "A folder of no Unity project was found in one");
        Assert.True(UnityProject.EditorVersion(project) == SupportedVersions.Unity.Tested,
            $"{project}'s editor version read as {UnityProject.EditorVersion(project) ?? "none"}, not {SupportedVersions.Unity.Tested}");
        Assert.True(UnityProject.OwnFolders(project).SequenceEqual([Path.Combine(project, "Assets"), Path.Combine(project, "Packages")]),
            $"{project}'s own folders are {string.Join(", ", UnityProject.OwnFolders(project))}, not its Assets and Packages, so Just My Code takes others' code");
        return Task.CompletedTask;
    }

    /// <summary>The projects Unity compiles itself are its own in both its ways of writing them, its Visual Studio Editor
    /// package's at the project's top and its MSBuild mode's beside each assembly's sources with its entry point at the top,
    /// so Passenger builds none; a project beside them is any project.</summary>
    private Task The_projects_Unity_compiles_are_told_in_both_its_ways_of_writing_them()
    {
        string project = Path.Combine(root, "Probe");
        static ProjectModel Library(string path) => new(path, Path.GetFileNameWithoutExtension(path), "Library", ["netstandard2.1"], [], [], Exists: true);
        string[] unitys = ["Assembly-CSharp.csproj", "Main.EntryPoint.csproj", "Assets/Assembly-CSharp.gen.csproj", "Assets/Tests/Probe.Tests.gen.csproj",
            "Packages/net.passenger-ide.unity/Editor/Passenger.Unity.Editor.gen.csproj", "Library/PackageCache/com.unity.ide.visualstudio@42af3a235209/Editor/Unity.VisualStudio.Editor.gen.csproj"];
        string[] others = [Path.Combine(project, "Tools", "Tool.csproj"), Path.Combine(root, "Server", "Server.csproj")];
        WorkspaceModel workspace = new(project, null, [.. unitys.Select(u => Library(Path.Combine(project, u))), .. others.Select(Library)]) { Unity = project };
        Cases.Each(workspace.Projects, model => Assert.True(workspace.IsUnitys(model) == !others.Contains(model.Path),
            $"{model.Path} was {(workspace.IsUnitys(model) ? string.Empty : "not ")}told as a project Unity compiles, so Passenger {(workspace.IsUnitys(model) ? "refuses to build it" : "builds it, failing on Unity's SDK")}"),
            model => PathNames.Relative(model.Path, root) ?? model.Path);
        return Task.CompletedTask;
    }

    private async Task Unitys_messages_are_kept_from_findings_of_unused_members_and_parameters_and_nothing_else_is()
    {
        const string Code = """
            namespace UnityEngine
            {
                public class Object { }
                public class Component : Object { }
                public class Behaviour : Component { }
                public class MonoBehaviour : Behaviour { }
                public class ScriptableObject : Object { }
                public class Collision { }
            }

            public class Mover : UnityEngine.MonoBehaviour
            {
                private void Update() { }
                private void OnCollisionEnter(UnityEngine.Collision collision) { }
                private void Helper(int unused) { }
                private static void Start() { }
            }

            public class Settings : UnityEngine.ScriptableObject
            {
                private void OnEnable() { }
                private void Update() { }
            }

            public class Plain
            {
                private void Update() { }
            }
            """;
        CSharpCompilation compilation = CSharpCompilation.Create("Messages", [CSharpSyntaxTree.ParseText(Code)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        ImmutableArray<Diagnostic> found = await compilation.WithAnalyzers([Unused.Value, new UnityMessages()],
            new CompilationWithAnalyzersOptions(new AnalyzerOptions([]), null, concurrentAnalysis: false, logAnalyzerExecutionTime: false, reportSuppressedDiagnostics: true))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        string[] kept = [.. found.Where(d => !d.IsSuppressed).Select(Said).Order(StringComparer.Ordinal)];
        string[] suppressed = [.. found.Where(d => d.IsSuppressed).Select(Said).Order(StringComparer.Ordinal)];

        Assert.True(suppressed.SequenceEqual(["IDE0051 Mover.OnCollisionEnter", "IDE0051 Mover.Update", "IDE0051 Settings.OnEnable", "IDE0060 Mover.OnCollisionEnter"], StringComparer.Ordinal),
            $"Unity's messages had [{string.Join(", ", suppressed)}] suppressed, so a message Unity calls is said unused");
        Assert.True(kept.SequenceEqual(["IDE0051 Mover.Helper", "IDE0051 Mover.Start", "IDE0051 Plain.Update", "IDE0051 Settings.Update", "IDE0060 Mover.Helper"], StringComparer.Ordinal),
            $"[{string.Join(", ", kept)}] were kept, so a method Unity never calls is no longer said unused");

        static string Said(Diagnostic diagnostic) => $"{diagnostic.Id} {diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)}";
    }

    private Task Unitys_messages_are_offered_where_a_scripts_member_begins_and_written_with_their_types_as_the_file_names_them()
    {
        const string Engine = """
            namespace UnityEngine
            {
                public class Object { }
                public class MonoBehaviour : Object { }
                public class ScriptableObject : Object { }
                public class Collision { }
                public class Collider { }
            }
            """;
        const string Scripts = """
            using UnityEngine;

            public class Mover : MonoBehaviour
            {
                public int Frames;

                private void Update()
                {
                    int doubled = Frames * 2;
                }

                protected OnColl
            }

            public class Settings : ScriptableObject
            {
                On
            }

            public class Plain
            {
                Sta
            }
            """;
        const string Unimported = """
            public class Bumper : UnityEngine.MonoBehaviour
            {
                void OnTrig
            }
            """;
        SyntaxTree scripts = CSharpSyntaxTree.ParseText(Scripts);
        SyntaxTree unimported = CSharpSyntaxTree.ParseText(Unimported);
        CSharpCompilation compilation = CSharpCompilation.Create("Scripts", [CSharpSyntaxTree.ParseText(Engine), scripts, unimported],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        SemanticModel model = compilation.GetSemanticModel(scripts);
        SyntaxNode root = scripts.GetRoot(TestContext.Current.CancellationToken);
        Passenger.Roslyn.Extension.UnityMessagePlace? At(string before) =>
            Passenger.Roslyn.Extension.UnityMessagePlaces.At(root, model, Scripts.IndexOf(before, StringComparison.Ordinal) + before.Length, TestContext.Current.CancellationToken);

        Passenger.Roslyn.Extension.UnityMessagePlace mover = At("protected OnColl") ?? throw new Xunit.Sdk.XunitException("A message's name typed after protected in a MonoBehaviour was offered nothing");
        Assert.True(mover.Start == Scripts.IndexOf("protected OnColl", StringComparison.Ordinal) && mover.Modifiers.SequenceEqual(["protected"]),
            $"A message's name typed after protected in a MonoBehaviour was offered from {mover.Start} with [{string.Join(", ", mover.Modifiers)}], not from protected on");
        string[] offered = [.. mover.Messages.Select(m => m.Name)];
        Assert.True(offered.Contains("OnCollisionEnter") && offered.Contains("Start") && !offered.Contains("Update") && !offered.Contains("OnCollisionEnter2D"),
            $"The Mover was offered [{string.Join(", ", offered)}]: its own Update offered again, or a message whose parameter's type the project lacks (2D physics)");
        Assert.Equal("protected void OnCollisionEnter(Collision collision)",
            Passenger.Roslyn.Extension.UnityMessagePlaces.Signature(mover.Messages.First(m => m.Name == "OnCollisionEnter"), mover, "private", model));
        Assert.True(At("ScriptableObject\n{\n    On") is { Modifiers.Count: 0 } settings && settings.Messages.Select(m => m.Name).Order(StringComparer.Ordinal).SequenceEqual(UnityScriptMessages.Scriptables.Select(m => m.Name).Order(StringComparer.Ordinal)),
            "A ScriptableObject was not offered its own messages alone");
        SemanticModel bare = compilation.GetSemanticModel(unimported);
        int typed = Unimported.IndexOf("void OnTrig", StringComparison.Ordinal);
        Passenger.Roslyn.Extension.UnityMessagePlace bumper = Passenger.Roslyn.Extension.UnityMessagePlaces.At(unimported.GetRoot(TestContext.Current.CancellationToken), bare,
            typed + "void OnTrig".Length, TestContext.Current.CancellationToken) ?? throw new Xunit.Sdk.XunitException("A message's name typed after void in a script was offered nothing");
        Assert.True(bumper.Start == typed, $"A message's name typed after void in a script was offered from {bumper.Start}, not from void on");
        Assert.Equal("private void OnTriggerEnter(UnityEngine.Collider other)",
            Passenger.Roslyn.Extension.UnityMessagePlaces.Signature(bumper.Messages.First(m => m.Name == "OnTriggerEnter"), bumper, "private", bare));
        Assert.True(At("Plain\n{\n    Sta") is null && At("int doubled") is null && At("void Upd") is null,
            "A message was offered in a class Unity never calls, inside a method's body, or at a declared method's name");
        return Task.CompletedTask;
    }

    private Task A_projects_compiler_options_are_the_ones_Unitys_editor_last_compiled_its_assembly_with()
    {
        string project = Path.Combine(root, "Probe");
        string artifacts = UnityArguments.ArtifactsOf(project);
        string release = Written(Path.Combine(artifacts, "200b0aE.dag", "Assembly-CSharp.rsp"), "-langversion:9.0", DateTime.UtcNow.AddMinutes(-3));
        string debug = Written(Path.Combine(artifacts, "200b0aEDbg.dag", "Assembly-CSharp.rsp"), "-langversion:latest", DateTime.UtcNow.AddMinutes(-2));
        Written(Path.Combine(artifacts, "200b0aPDbgChkIns.dag", "Assembly-CSharp.rsp"), "-langversion:preview", DateTime.UtcNow.AddMinutes(-1));

        string? found = UnityArguments.ResponseFileOf(project, "Assembly-CSharp");
        Assert.True(found is not null && PathNames.Same(found, debug), $"Assembly-CSharp's arguments were read from {found ?? "nothing"}, not the editor's last "
            + $"compilation's {debug} (a player's is newer, {release} older), so the C# shown is not what the editor compiles");
        Assert.True(UnityArguments.ResponseFileOf(project, "Assembly-CSharp-Editor") is null, "An assembly the editor never compiled was given another's arguments");

        IReadOnlyList<string> unitys = UnityArguments.Read(string.Join('\n',
            "-target:library", "-out:\"Library/Bee/artifacts/200b0aEDbg.dag/Assembly-CSharp.dll\"", "-langversion:latest", "-define:UNITY_EDITOR", "-define:DEBUG",
            "-nullable:enable", "-unsafe", "-r:\"/Unity/Managed/UnityEngine.dll\"", "-analyzer:\"/Unity/Analyzers/Unity.Analyzers.Common.dll\"", "-nowarn:0169",
            "\"Assets/Scripts/Mover.cs\"", string.Empty));
        string[] corrected = UnityArguments.Corrected(["/langversion:8.0", "/define:UNITY_EDITOR;TRACE", "/reference:/Unity/Managed/UnityEngine.dll",
            "/analyzer:/Unity/Analyzers/Unity.SourceGenerators.dll", "/nowarn:0169;USG0001", "/out:Temp/bin/Debug/Assembly-CSharp.dll", "/target:library"], unitys);
        string[] expected = ["/reference:/Unity/Managed/UnityEngine.dll", "/out:Temp/bin/Debug/Assembly-CSharp.dll", "/target:library", "-langversion:latest",
            "-define:UNITY_EDITOR", "-define:DEBUG", "-nullable:enable", "-unsafe", "-analyzer:\"/Unity/Analyzers/Unity.Analyzers.Common.dll\"", "-nowarn:0169"];
        Assert.True(corrected.SequenceEqual(expected, StringComparer.Ordinal), $"The project's arguments with Unity's became [{string.Join(", ", corrected)}], not "
            + $"[{string.Join(", ", expected)}]: the project file's own version, symbols, analyzers or warnings kept in place of the editor's, or its references, "
            + "output or sources taken from Unity's");
        return Task.CompletedTask;
    }

    private Task A_Unity_editors_messages_are_written_and_read_as_its_Visual_Studio_Editor_package_does()
    {
        Assert.True(UnityEditorMessages.Written(new UnityMessage(UnityMessageType.Play)).SequenceEqual(new byte[] { 3, 0, 0, 0, 0, 0, 0, 0 }),
            "Play was written otherwise than the package reads it (its kind, 3, then an empty value), so the editor never plays");
        byte[] path = UnityEditorMessages.Written(new UnityMessage(UnityMessageType.ProjectPath, "/Games/Prøbe"));
        Assert.True(path.Length == 8 + 13 && path[0] == 16 && path[4] == 13, $"A path's message was written as [{string.Join(", ", path)}], not its kind 16 and its 13 UTF-8 bytes' length");
        Assert.True(UnityEditorMessages.Read(path) == new UnityMessage(UnityMessageType.ProjectPath, "/Games/Prøbe"), "A path's message read back as another");
        Assert.True(UnityEditorMessages.Read(new byte[] { 2, 0, 0, 0, 9, 0, 0, 0, 1 }) is null, "A message whose value runs past its datagram was read as one");
        Assert.True(UnityEditorMessages.Read(new byte[] { 99, 0, 0, 0, 0, 0, 0, 0 }) is null, "A kind the package has none of was read as a message");
        Assert.True(UnityEditorMessages.PortOf(12345) == 56347, $"An editor of process 12345 is asked on port {UnityEditorMessages.PortOf(12345)}, not the package's 56347");
        return Task.CompletedTask;
    }

    /// <summary>A response file of Unity's at a path below the test's folder, its folders made, last written at <paramref name="at"/>.</summary>
    private static string Written(string path, string text, DateTime at)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, at);
        return path;
    }

    /// <summary>An empty file at a path below the test's folder, its folders made: a program's executable or library.</summary>
    private string Executable(string relative)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    /// <summary>The language server's findings as Roslyn's own analyzer words them, made for each private method (IDE0051) and
    /// each of its parameters (IDE0060), its message the method's type and name: compiled here in memory, as an analyzer is
    /// no part of a test project.</summary>
    private const string StandIn = """
        using System.Collections.Immutable;
        using Microsoft.CodeAnalysis;
        using Microsoft.CodeAnalysis.CSharp;
        using Microsoft.CodeAnalysis.CSharp.Syntax;
        using Microsoft.CodeAnalysis.Diagnostics;

        [DiagnosticAnalyzer(LanguageNames.CSharp)]
        public sealed class UnusedStandIn : DiagnosticAnalyzer
        {
            private static readonly DiagnosticDescriptor Member = new("IDE0051", "Unused", "{0}", "Style", DiagnosticSeverity.Warning, isEnabledByDefault: true);
            private static readonly DiagnosticDescriptor Parameter = new("IDE0060", "Unused", "{0}", "Style", DiagnosticSeverity.Warning, isEnabledByDefault: true);

            public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Member, Parameter);

            public override void Initialize(AnalysisContext context)
            {
                context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
                context.RegisterSyntaxNodeAction(method =>
                {
                    MethodDeclarationSyntax declared = (MethodDeclarationSyntax)method.Node;
                    string name = ((TypeDeclarationSyntax)declared.Parent).Identifier.Text + "." + declared.Identifier.Text;
                    method.ReportDiagnostic(Diagnostic.Create(Member, declared.Identifier.GetLocation(), name));
                    foreach (ParameterSyntax parameter in declared.ParameterList.Parameters)
                    {
                        method.ReportDiagnostic(Diagnostic.Create(Parameter, parameter.GetLocation(), name));
                    }
                }, SyntaxKind.MethodDeclaration);
            }
        }
        """;

    /// <summary>The stand-in, compiled against the Roslyn this run loads and loaded once.</summary>
    private static readonly Lazy<DiagnosticAnalyzer> Unused = new(() =>
    {
        ImmutableArray<MetadataReference> references = PlatformReferences.System
            .Add(PlatformReferences.FromAssembly(typeof(DiagnosticAnalyzer).Assembly))
            .Add(PlatformReferences.FromAssembly(typeof(CSharpSyntaxTree).Assembly));
        CSharpCompilation compilation = CSharpCompilation.Create("UnusedStandIn", [CSharpSyntaxTree.ParseText(StandIn)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using MemoryStream image = new();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(image);
        Assert.True(emitted.Success, $"The stand-in analyzer did not compile:\n{string.Join('\n', emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))}");
        return (DiagnosticAnalyzer)Activator.CreateInstance(System.Reflection.Assembly.Load(image.ToArray()).GetType("UnusedStandIn")!)!;
    });
}
