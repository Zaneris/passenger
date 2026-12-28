using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Explorer;

/// <summary>A shape of Passenger's file icons (<c>FileIcon.*</c>, Theme/FileIconSet.axaml) in one of their colours
/// (<c>Passenger.FileIcon.*</c>), or null for the colour plain files take.</summary>
public readonly record struct FileIconLook(string Shape, string? Colour);

/// <summary>Passenger's file icons: which shape and colour a file or folder takes by its name, as the file-icons package
/// (https://github.com/file-icons, MIT) matches them, in its colours' families, kept to the files a .NET developer
/// meets. A whole name wins over a name's start (up to a word's end), which wins over its extensions, the longest first
/// (".test.ts" before ".ts").</summary>
public static class FileIconSet
{
    private const string Red = "Red", Orange = "Orange", Yellow = "Yellow", Green = "Green", Cyan = "Cyan", Blue = "Blue",
        Purple = "Purple", Pink = "Pink", Maroon = "Maroon", Grey = "Grey";

    /// <summary>A file the set has nothing for.</summary>
    public static readonly FileIconLook Plain = new("File", null);

    /// <summary>A project's dependencies and its packages, NuGet's.</summary>
    public static readonly FileIconLook Packages = new("NuGet", Blue);

    /// <summary>A compose file (<see cref="Containers.ComposeFiles.IsCompose"/>), and a Docker Compose project.</summary>
    public static readonly FileIconLook Compose = new("Docker", Blue);

    /// <summary>A Godot project's own files (its project.godot, its scripts, scenes and resources), and a Godot game's C#
    /// project.</summary>
    public static readonly FileIconLook Godot = new("Godot", Blue);

    private static readonly Dictionary<string, FileIconLook> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        [GodotProject.FileName] = Godot,
        ["package.json"] = new("Npm", Red),
        ["package-lock.json"] = new("Npm", Red),
        [".npmrc"] = new("Npm", Red),
        [".npmignore"] = new("Npm", Red),
        ["yarn.lock"] = new("Yarn", Blue),
        [".yarnrc"] = new("Yarn", Blue),
        [".yarnrc.yml"] = new("Yarn", Blue),
        ["pnpm-lock.yaml"] = new("Pnpm", Yellow),
        ["pnpm-workspace.yaml"] = new("Pnpm", Yellow),
        ["deno.json"] = new("Deno", Grey),
        ["deno.jsonc"] = new("Deno", Grey),
        [".gitignore"] = new("Git", Red),
        [".gitattributes"] = new("Git", Red),
        [".gitmodules"] = new("Git", Red),
        [".gitkeep"] = new("Git", Red),
        [".keep"] = new("Git", Red),
        [".mailmap"] = new("Git", Red),
        [".git-blame-ignore-revs"] = new("Git", Red),
        [".editorconfig"] = new("EditorConfig", Orange),
        [".prettierignore"] = new("Prettier", Yellow),
        [".eslintignore"] = new("ESLint", Purple),
        [".eslintcache"] = new("ESLint", Purple),
        [".dockerignore"] = new("Docker", Blue),
        ["nuget.config"] = new("NuGet", Blue),
        ["packages.config"] = new("NuGet", Purple),
        ["dotnet-tools.json"] = new("Gears", Blue),
        ["vagrantfile"] = new("Vagrant", Cyan),
        ["devcontainer.json"] = new("DevContainer", Blue),
        [".devcontainer.json"] = new("DevContainer", Blue),
        ["robots.txt"] = new("Robots", Grey),
        ["cmakelists.txt"] = new("CMake", Red),
        [".pre-commit-config.yaml"] = new("PreCommit", Yellow),
        [".pre-commit-hooks.yaml"] = new("PreCommit", Yellow),
        ["renovate.json"] = new("Renovate", Blue),
        [".renovaterc"] = new("Renovate", Blue),
        [".browserslistrc"] = new("Browserslist", Yellow),
        ["browserslist"] = new("Browserslist", Yellow),
        [".gitlab-ci.yml"] = new("GitLab", Orange),
        ["codecov.yml"] = new("Codecov", Pink),
        [".codecov.yml"] = new("Codecov", Pink),
        ["dependabot.yml"] = new("Dependabot", Blue),
        ["makefile"] = new("Checklist", Yellow),
        ["gnumakefile"] = new("Checklist", Yellow),
        ["justfile"] = new("Checklist", Yellow),
        ["netlify.toml"] = new("Netlify", Cyan),
        ["firebase.json"] = new("Firebase", Yellow),
        [".firebaserc"] = new("Firebase", Yellow),
        ["build.gradle"] = new("Gradle", Blue),
        ["settings.gradle"] = new("Gradle", Blue),
        ["gradlew"] = new("Gradle", Blue),
        ["build.bazel"] = new("Bazel", Green),
        ["workspace.bazel"] = new("Bazel", Green),
        ["gemfile"] = new("Ruby", Red),
        ["gemfile.lock"] = new("Ruby", Red),
        ["rakefile"] = new("Ruby", Red),
        ["cargo.toml"] = new("Rust", Orange),
        ["cargo.lock"] = new("Rust", Orange),
        ["go.mod"] = new("Go", Blue),
        ["go.sum"] = new("Go", Blue),
        ["requirements.txt"] = new("Python", Blue),
        ["pyproject.toml"] = new("Python", Blue),
        ["pipfile"] = new("Python", Blue),
        [".gitpod.yml"] = new("Config", Orange),
        ["procfile"] = new("Config", Purple),
        ["angular.json"] = new("Angular", Red),
        ["ansible.cfg"] = new("Ansible", Grey),
    };

    /// <summary>Names by how they start, for the families of names a tool reads (Dockerfile.dev, .env.local,
    /// jest.config.ts).</summary>
    private static readonly (string Start, FileIconLook Look)[] Starts =
    [
        ("dockerfile", new("Docker", Blue)),
        ("containerfile", new("Docker", Blue)),
        (".env", new("DotEnv", Yellow)),
        (".eslintrc", new("ESLint", Purple)),
        ("eslint.config.", new("ESLint", Purple)),
        (".prettierrc", new("Prettier", Cyan)),
        ("prettier.config.", new("Prettier", Cyan)),
        ("readme", new("Book", Blue)),
        ("license", new("Law", Blue)),
        ("licence", new("Law", Blue)),
        ("copying", new("Law", Blue)),
        ("third_party_notices", new("Law", Blue)),
        ("third-party-notices", new("Law", Blue)),
        ("changelog", new("History", Blue)),
        ("jest.config.", new("Jest", Red)),
        ("vite.config.", new("Vite", Purple)),
        ("vitest.config.", new("Vite", Yellow)),
        ("webpack.", new("Webpack", Blue)),
        ("tailwind.config.", new("Tailwind", Cyan)),
        ("rollup.config.", new("Rollup", Red)),
        ("postcss.config.", new("PostCss", Red)),
        (".postcssrc", new("PostCss", Red)),
        (".stylelintrc", new("Stylelint", Grey)),
        ("stylelint.config.", new("Stylelint", Grey)),
        ("next.config.", new("NextJs", Grey)),
        ("nuxt.config.", new("Nuxt", Green)),
        ("babel.config.", new("Babel", Yellow)),
        (".babelrc", new("Babel", Yellow)),
        (".graphqlrc", new("GraphQL", Pink)),
        ("graphql.config.", new("GraphQL", Pink)),
        ("svelte.config.", new("Svelte", Red)),
        ("tsconfig", new("Config", Blue)),
        ("jsconfig", new("ConfigJs", Yellow)),
        ("kubernetes", new("Kubernetes", Blue)),
        ("openapi.", new("OpenApi", Green)),
        ("swagger.", new("Swagger", Green)),
        (".husky", new("Husky", Grey)),
        ("electron-builder.", new("Electron", Cyan)),
    ];

    private static readonly Dictionary<string, FileIconLook> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        // .NET
        [".cs"] = new("CSharp", Blue),
        [".csx"] = new("CSharpScript", Green),
        [".fs"] = new("FSharp", Blue),
        [".fsi"] = new("FSharp", Purple),
        [".fsx"] = new("FSharp", Cyan),
        [".vb"] = new("VisualBasic", Purple),
        [".sln"] = new("Stack", Orange),
        [".slnx"] = new("Stack", Orange),
        [".slnf"] = new("Stack", Yellow),
        [".csproj"] = new("Stack", Blue),
        [".fsproj"] = new("Stack", Cyan),
        [".vbproj"] = new("Stack", Purple),
        [".proj"] = new("Stack", Grey),
        [".sqlproj"] = new("Stack", Orange),
        [".shproj"] = new("Stack", Green),
        [".dcproj"] = Compose,
        [".projitems"] = new("Config", Green),
        [".props"] = new("Config", Cyan),
        [".targets"] = new("Config", Red),
        [".nuspec"] = new("NuGet", Blue),
        [".nupkg"] = new("NuGet", Purple),
        [".snupkg"] = new("NuGet", Green),
        [".runsettings"] = new("Config", Purple),
        [".runconfig"] = new("Config", Yellow),
        [".ruleset"] = new("Checklist", Blue),
        [".globalconfig"] = new("Config", Orange),
        [".dotsettings"] = new("Config", Grey),
        [".resx"] = new("Code", Cyan),
        [".xaml"] = new("Code", Blue),
        [".axaml"] = new("Code", Purple),
        [".paml"] = new("Code", Purple),
        [RazorFiles.Component] = new("Html", Purple),
        [RazorFiles.Page] = new("Html", Red),
        [".linq"] = new("LinqPad", Blue),
        [".kql"] = new("Kusto", Blue),
        [".csl"] = new("Kusto", Blue),
        [".wxs"] = new("WiX", Blue),
        [".wxi"] = new("WiX", Purple),
        [".dll"] = new("Gears", Blue),
        [".exe"] = new("Binary", Red),
        [".pdb"] = new("Binary", Purple),
        [".so"] = new("Binary", Red),
        [".dylib"] = new("Binary", Red),
        [".o"] = new("Binary", Red),
        [".a"] = new("Binary", Orange),
        [".lib"] = new("Binary", Orange),
        [".bin"] = new("Binary", Grey),
        [".snk"] = new("Key", Yellow),
        [".pfx"] = new("Key", Orange),
        [".pem"] = new("Key", Yellow),
        [".key"] = new("Key", Yellow),
        [".crt"] = new("Key", Blue),
        [".cer"] = new("Key", Blue),
        [".lock"] = new("Lock", Grey),
        // Markup and data
        [".xml"] = new("Code", Blue),
        [".xsd"] = new("Code", Orange),
        [".xsl"] = new("Code", Green),
        [".xslt"] = new("Code", Green),
        [".config"] = new("Config", Grey),
        [".manifest"] = new("Code", Grey),
        [".plist"] = new("Code", Grey),
        [".json"] = new("Json", Cyan),
        [".jsonc"] = new("Json", Blue),
        [".json5"] = new("Json", Yellow),
        [".yaml"] = new("Yaml", Red),
        [".yml"] = new("Yaml", Red),
        [".toml"] = new("Toml", Grey),
        [".ini"] = new("Config", Yellow),
        [".cfg"] = new("Config", Yellow),
        [".conf"] = new("Config", Yellow),
        [".properties"] = new("Config", Purple),
        [".csv"] = new("Database", Red),
        [".tsv"] = new("Database", Red),
        [".sql"] = new("Database", Orange),
        [".sqlite"] = new("SQLite", Blue),
        [".sqlite3"] = new("SQLite", Blue),
        [".db"] = new("SQLite", Blue),
        [".graphql"] = new("GraphQL", Pink),
        [".gql"] = new("GraphQL", Pink),
        [".graphqls"] = new("GraphQL", Red),
        [".proto"] = new("Protobuf", Purple),
        [".prisma"] = new("Prisma", Blue),
        [".http"] = new("Code", Red),
        [".rest"] = new("Code", Red),
        // Documents
        [".md"] = new("Markdown", Blue),
        [".markdown"] = new("Markdown", Blue),
        [".mdx"] = new("Mdx", Yellow),
        [".rst"] = new("ReStructuredText", Blue),
        [".adoc"] = new("AsciiDoc", Blue),
        [".asciidoc"] = new("AsciiDoc", Blue),
        [".tex"] = new("LaTeX", Blue),
        [".mmd"] = new("Mermaid", Pink),
        [".mermaid"] = new("Mermaid", Pink),
        [".pdf"] = new("Book", Red),
        [".diff"] = new("Diff", Orange),
        [".patch"] = new("Patch", Green),
        [".feature"] = new("Cucumber", Green),
        // Web
        [".html"] = new("Html", Orange),
        [".htm"] = new("Html", Orange),
        [".xhtml"] = new("Html", Orange),
        [".css"] = new("Css", Blue),
        [".scss"] = new("Css", Pink),
        [".sass"] = new("Css", Pink),
        [".less"] = new("Css", Blue),
        [".styl"] = new("Stylus", Green),
        [".js"] = new("JavaScript", Yellow),
        [".mjs"] = new("JavaScript", Yellow),
        [".cjs"] = new("JavaScript", Orange),
        [".ts"] = new("TypeScript", Blue),
        [".mts"] = new("TypeScript", Blue),
        [".cts"] = new("TypeScript", Orange),
        [".d.ts"] = new("TypeScript", Cyan),
        [".tsx"] = new("Tsx", Blue),
        [".jsx"] = new("Jsx", Blue),
        [".test.js"] = new("TestJs", Yellow),
        [".spec.js"] = new("TestJs", Yellow),
        [".test.ts"] = new("TestTypeScript", Blue),
        [".spec.ts"] = new("TestTypeScript", Blue),
        [".test.tsx"] = new("TestTypeScript", Cyan),
        [".spec.tsx"] = new("TestTypeScript", Cyan),
        [".snap"] = new("Jest", Red),
        [".vue"] = new("Vue", Green),
        [".svelte"] = new("Svelte", Red),
        [".pug"] = new("Pug", Red),
        [".ejs"] = new("Ejs", Yellow),
        [".twig"] = new("Twig", Green),
        [".jinja"] = new("Jinja", Red),
        [".j2"] = new("Jinja", Red),
        [".mustache"] = new("Moustache", Orange),
        [".hbs"] = new("Moustache", Orange),
        [".handlebars"] = new("Moustache", Orange),
        [".wasm"] = new("WebAssembly", Purple),
        [".wat"] = new("WebAssembly", Blue),
        // Images, sound, video, fonts, archives
        [".svg"] = new("Image", Yellow),
        [".png"] = new("Image", Orange),
        [".gif"] = new("Image", Yellow),
        [".jpg"] = new("Image", Green),
        [".jpeg"] = new("Image", Green),
        [".ico"] = new("Image", Blue),
        [".icns"] = new("Image", Grey),
        [".webp"] = new("Image", Blue),
        [".bmp"] = new("Image", Red),
        [".tif"] = new("Image", Purple),
        [".tiff"] = new("Image", Purple),
        [".avif"] = new("Image", Orange),
        [".mp3"] = new("Audio", Red),
        [".wav"] = new("Audio", Yellow),
        [".ogg"] = new("Audio", Purple),
        [".flac"] = new("Audio", Red),
        [".aac"] = new("Audio", Cyan),
        [".m4a"] = new("Audio", Cyan),
        [".mp4"] = new("Video", Blue),
        [".m4v"] = new("Video", Blue),
        [".mov"] = new("Video", Blue),
        [".webm"] = new("Video", Purple),
        [".mkv"] = new("Video", Red),
        [".avi"] = new("Video", Orange),
        [".ttf"] = new("Font", Green),
        [".otf"] = new("Font", Yellow),
        [".woff"] = new("Font", Blue),
        [".woff2"] = new("Font", Blue),
        [".eot"] = new("Font", Green),
        [".zip"] = new("Archive", Blue),
        [".7z"] = new("Archive", Blue),
        [".rar"] = new("Archive", Blue),
        [".tar"] = new("Archive", Blue),
        [".gz"] = new("Archive", Blue),
        [".tgz"] = new("Archive", Blue),
        [".bz2"] = new("Archive", Blue),
        [".xz"] = new("Archive", Blue),
        [".dmg"] = new("Archive", Grey),
        // Shells and other languages
        [".sh"] = new("Terminal", Purple),
        [".bash"] = new("Terminal", Purple),
        [".zsh"] = new("Terminal", Purple),
        [".fish"] = new("Terminal", Purple),
        [".bat"] = new("Terminal", Purple),
        [".cmd"] = new("Terminal", Purple),
        [".ps1"] = new("PowerShell", Blue),
        [".psm1"] = new("PowerShell", Purple),
        [".psd1"] = new("PowerShell", Blue),
        [".ps1xml"] = new("PowerShell", Purple),
        [".py"] = new("Python", Blue),
        [".pyi"] = new("Python", Blue),
        [".pyw"] = new("Python", Blue),
        [".ipynb"] = new("Jupyter", Orange),
        [".rb"] = new("Ruby", Red),
        [".erb"] = new("Ruby", Red),
        [".go"] = new("Go", Blue),
        [".rs"] = new("Rust", Maroon),
        [".java"] = new("Java", Purple),
        [".class"] = new("Java", Maroon),
        [".jar"] = new("Java", Maroon),
        [".kt"] = new("Kotlin", Blue),
        [".kts"] = new("Kotlin", Orange),
        [".gradle"] = new("Gradle", Blue),
        [".scala"] = new("Scala", Red),
        [".swift"] = new("Swift", Orange),
        [".dart"] = new("Dart", Cyan),
        [".c"] = new("C", Blue),
        [".h"] = new("C", Purple),
        [".cpp"] = new("Cpp", Blue),
        [".cc"] = new("Cpp", Blue),
        [".cxx"] = new("Cpp", Blue),
        [".hpp"] = new("Cpp", Purple),
        [".hh"] = new("Cpp", Purple),
        [".hxx"] = new("Cpp", Purple),
        [".m"] = new("ObjectiveC", Blue),
        [".mm"] = new("ObjectiveC", Purple),
        [".php"] = new("Php", Blue),
        [".lua"] = new("Lua", Blue),
        [".r"] = new("R", Blue),
        [".pl"] = new("Perl", Blue),
        [".pm"] = new("Perl", Blue),
        [".ex"] = new("Elixir", Purple),
        [".exs"] = new("Elixir", Purple),
        [".erl"] = new("Erlang", Red),
        [".clj"] = new("Clojure", Blue),
        [".cljs"] = new("Clojure", Green),
        [".ml"] = new("OCaml", Orange),
        [".mli"] = new("OCaml", Orange),
        [".lisp"] = new("Lisp", Red),
        [".el"] = new("Lisp", Purple),
        [".rkt"] = new("Racket", Red),
        [".elm"] = new("Elm", Blue),
        [".jl"] = new("Julia", Purple),
        [".zig"] = new("Zig", Orange),
        [".nix"] = new("Nix", Cyan),
        [".cr"] = new("Crystal", Grey),
        [".asm"] = new("Assembly", Red),
        [".s"] = new("Assembly", Red),
        [".f"] = new("Fortran", Maroon),
        [".f90"] = new("Fortran", Maroon),
        [".ino"] = new("Arduino", Cyan),
        [GodotFileKinds.Script] = Godot,
        [GodotFileKinds.TextScene] = Godot,
        [GodotFileKinds.BinaryScene] = Godot,
        [GodotFileKinds.ExportedScene] = Godot,
        [GodotFileKinds.TextResource] = Godot,
        [".hx"] = new("Haxe", Orange),
        [".g4"] = new("Antlr", Red),
        [".sol"] = new("Solidity", Grey),
        [".tf"] = new("Terraform", Purple),
        [".tfvars"] = new("Terraform", Purple),
        [".mat"] = new("Matlab", Orange),
        [".cmake"] = new("CMake", Green),
        [".mk"] = new("Checklist", Yellow),
        [".log"] = new("History", Grey),
    };

    private static readonly Dictionary<string, FileIconLook> Folders = new(StringComparer.OrdinalIgnoreCase)
    {
        [".git"] = new("Git", Red),
        [".github"] = new("GitHub", null),
        [".gitlab"] = new("GitLab", Orange),
        [".vscode"] = new("VSCode", Blue),
        [".devcontainer"] = new("DevContainer", Blue),
        [".husky"] = new("Husky", Grey),
        [".storybook"] = new("Storybook", Pink),
        ["node_modules"] = new("Npm", Green),
    };

    /// <summary>A file's look by its name.</summary>
    public static FileIconLook ForFile(string name)
    {
        if (Names.TryGetValue(name, out FileIconLook named))
        {
            return named;
        }
        if (Containers.ComposeFiles.IsCompose(name))
        {
            return Compose;
        }
        foreach ((string start, FileIconLook look) in Starts)
        {
            if (name.StartsWith(start, StringComparison.OrdinalIgnoreCase) && EndsWord(name, start.Length))
            {
                return look;
            }
        }
        // Every extension the name ends in, the longest first; a leading dot is the name's own, never an extension.
        for (int dot = name.Length > 1 ? name.IndexOf('.', 1) : -1; dot > 0; dot = name.IndexOf('.', dot + 1))
        {
            if (Extensions.TryGetValue(name[dot..], out FileIconLook extended))
            {
                return extended;
            }
        }
        return Plain;
    }

    /// <summary>Whether a name's start ends a word there, so README.md and LICENSE-MIT take their look and the code in
    /// ReadmeView.cs or LicenseChecker.cs keeps its language's.</summary>
    private static bool EndsWord(string name, int at) =>
        at == name.Length || !char.IsLetterOrDigit(name[at]) || !char.IsLetterOrDigit(name[at - 1]);

    /// <summary>The look of a folder the set draws apart (.git, .github, node_modules), or null for a plain folder.</summary>
    public static FileIconLook? ForFolder(string name) => Folders.TryGetValue(name, out FileIconLook look) ? look : null;
}
