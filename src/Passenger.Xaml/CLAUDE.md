# XAML

- `Passenger.Xaml`: Passenger's own XAML core (no Avalonia; WPF shares it; not Avalonia.Ide.CompletionEngine): a
  file's URI `XamlProject.UriOf`/`PathIn`, what a `Source` names `SourceName.Of`, followed as files move by `XamlSources`, a library's file an include names `XamlAssist.LibraryFileAsync`, never a
  fetch of its own, Reformat's one layout `XmlFormatter`, a value written as text read as its framework reads it only
  through `XamlValues` (its type through `XamlValues.ReadAs`: a nullable's held type, a source-named type's full
  name); one after the `{}` escape through `MarkupExtension.Unescaped`. MAUI's XAML is a dialect (`MauiDialect`,
  `XamlDialect`): a C# expression is the compiler's to check, mapped only through `MauiExpressionCode` and answered
  through the extension's `MauiExpressionDocument`, never its `.xsg.cs`; a reference pack
  `FrameworkDependencies.TargetingPacks`, never `<framework>.Ref`; a page's design-time data is found,
  written and left out only through `DesignData`; an element's property is set or taken out only through
  `XamlValueEdits`, over what `XamlProperties` lists.
- `Pages`: Web Forms pages, over the same types (`XamlService.SiteAsync`; `PagesDialect` holds no XAML): a page is read only
  through `PageFile` (its code found by `PageCode` alone), what a tag names only through `PageControls`, whose prefixes come
  of `PageConfig` and the page's Register directives. Nothing is marked whose type isn't known (`PageControl.Missing`,
  `IsWhole`), nor what a project of another language than C# may have since its last build (`XamlProject.Unread`). A web
  site of no project file is read by its Web.config (`ProjectInputs.OfSite`), its code given to the C# service alone, a
  project for each assembly ASP.NET makes (`SiteParts`, `SitePages`; the App's `SiteCode`), named by a path no file has
  (`MadeProjects`), never among the window's projects; what ASP.NET writes of a page lies in the cache and is shown
  nowhere (`IProjectFeed.Shown`, `Kept`); a designer file is written only by
  `PageDesigner`, in the file's own style, as Visual Studio writes it; where a page names its code `PageNavigation` and
  `PageUses`; its C# `PageScript`, answered through the extension's `XamlCodeDocument`. An MVC 5 view (`FrameworkViews.Holds`
  tells one from ASP.NET Core's, whose Razor never reads it) is found by `ViewCode` as it is typed, its class made in the
  server by `RazorView` with what `ViewConfig` says, its folders `ViewPlace`; actions and controllers are marked only
  where all are known (`RazorViewNames`). The App asks for either's C# only through `ServedCode`.
