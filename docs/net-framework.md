# .NET Framework solutions

Passenger opens a solution of .NET Framework 4.7 or later as it is, in C#, Visual Basic and F#: project files of the old format and of the SDK's, `packages.config`,
web projects and web sites with no project file. No Visual Studio is needed, nor its build tools, and nothing is converted. Older versions of 4.x open too; they
aren't officially supported, and Passenger says so in Problems.

It needs the .NET SDK. What Visual Studio's own build files would give a project, Passenger gives, and it brings .NET Framework's reference assemblies from
nuget.org as it does any package. So a project builds the same way on every machine, with Visual Studio on it or without. Your project files stay as they are, and Visual
Studio opens them as before.

## On which system

A .NET Framework program runs on Windows alone. Most of the rest works everywhere, once a restore has brought the reference assemblies: without nuget.org in reach, a feed of your
own or NuGet's cache has to have `Microsoft.NETFramework.ReferenceAssemblies`.

| | Windows | macOS and Linux |
| --- | --- | --- |
| Editing: completion, errors, fixes, renames, usages | yes | yes |
| Building programs, libraries, services, Windows Forms, WPF, web and WCF projects and tests | yes | yes |
| Windows Forms designed, with the project's own controls and its libraries' once it was built, licensed ones too | yes | yes |
| `packages.config`: restored, and changed in the NuGet window | yes | yes |
| Entity Framework models (`.edmx`) and SQL Server database projects built | yes | yes |
| Code made again as you save: settings, resources, T4 templates (`.tt`), and an Entity Framework 6 model's classes, once its project was built | yes | yes |
| Publishing to a folder, web projects with their `Web.config` transforms | yes | yes |
| Running, debugging and testing, with coverage | yes | no |
| Profiling and memory snapshots | yes | no |
| Web projects and web sites served, by IIS Express or by Passenger's own host | yes | no |
| The code of typed DataSets (`.xsd`) made again as you save | yes | no |
| COM components, ActiveX controls, `licenses.licx` and Workflow 4 (`.xaml`) built | yes | no |
| WPF pages drawn in XAML Preview, and the Live Visual Tree | yes | no |
| Entity Framework 6 migrations, from version 6.3 | yes | no |
| Publishing for ClickOnce, signed by a certificate file of your own | yes | no |

Where IIS Express isn't installed, Passenger's own host serves a web app, and the console says so. HTTPS, Windows sign-in, the modules and handlers that `system.webServer` names,
OWIN and SignalR need IIS Express.

A project whose assembly gets its strong name from a `.pfx` builds on every system. Passenger asks for the file's password at the first build and
remembers it while the folder is open, or in your system's credential store if you say so. A build of an agent's never asks: it works once you kept the
password.

## Web Forms, MVC 5 and web sites

- **Web Forms pages** know their directives, the server controls of .NET Framework, of your libraries and of your own `.ascx` files, and their events. The C# in a page
  is C#, and as a page is saved its designer file follows, written as Visual Studio writes it.
- **MVC 5 views** (`.cshtml`) know their model and their helpers. The names of actions, controllers and views in strings are completed and lead there, and an action's rename
  takes along its links and its views. Go to Related File goes from a view to its action and back.
- **Web sites with no project file** open as a folder or in a solution. Each is read as ASP.NET compiles it: `App_Code`, then each folder's pages, in the C# that its
  `Web.config` names, which is C# 5 where it names none. `Bin`, its `.refresh` files and the projects that the solution has it reference count too.
- **Breakpoints** stop in code-behind, and in the code that stands in a page or a view.

Some things aren't there:

- A view in Visual Basic (`.vbhtml`), and the Visual Basic within a page, have no help. A page's Visual Basic code-behind has it.
- A page or a view is checked while it is open.
- A partial view that isn't found is not marked, as your app may find it in a way of its own.
- Where ASP.NET writes code of its own for a web site (`App_GlobalResources`, `.xsd` and `.wsdl` in `App_Code`, web references, a profile's properties), a name that isn't found is not marked,
  as it may be in that code.
- Renaming a controller leaves its folder of views, and the strings that name it, as they are.

## Debugging

Breakpoints, stepping, Watch and Attach to Process work as in a .NET program, for 32-bit programs too. Two things differ:

- **Hot Reload** reaches a program that Debug started. One that Run started takes no changes.
- **Going back through what a program did** (the Timeline) isn't there: .NET Framework gives no way to record it.

## What isn't supported, and why

The rest of a solution works with any of these in it.

| | Why |
| --- | --- |
| C++ and C++/CLI projects | They need Microsoft's C++ compiler. A library that is already built is referenced as any other |
| The T4 templates of Entity Framework 4 and 5 | They need .NET Framework's own `System.Data.Entity`. Those of Entity Framework 6 run |
| Workflow 3 (`.xoml`) | .NET Framework builds it only with its own compiler of 2012, and all of the project's code with it |
| Registering a library for COM as it is built | Windows lets only an administrator do that. The library is built, and the build says so |
| Office add-ins (VSTO) | The manifests Office loads an add-in by, and libraries its code is built on, come only with Visual Studio. The code has its help, but for what those libraries hold |
| The `.vsix` of an extension for Visual Studio | The licence of the tools that make one allows them only with Microsoft's own editors. The extension's code has its help, and is built as a library once what it refers to comes from NuGet or lies with the project |
| The `.wsp` of a SharePoint project | Visual Studio's own tools make it. The project's code has its help, and is built as a library where SharePoint's own libraries are found |
| Setup projects (`.vdproj`) | An extension of Visual Studio's builds them, and MSBuild can't. A build passes over them and says so |

## Moving to .NET

Nothing makes you. When you want to, **Upgrade Projects to a Newer .NET…** shows what would change in each project before it writes anything. For Windows Forms apps on macOS
and Linux, see [Windows Forms apps on macOS and Linux](windows-forms.md).

A project of .NET for Windows (`net10.0-windows`) that refers to COM components by `COMReference` builds in Passenger on Windows as well. `dotnet build` by itself can't make their types
and stops with MSB4803, so a CI server needs Visual Studio's MSBuild for such a project, or the `Interop` assembly that a build leaves in `obj`, referenced in place of the `COMReference`.
