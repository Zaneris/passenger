# XAML

- `Passenger.Xaml`: Passenger's own XAML core (no Avalonia; WPF shares it; not Avalonia.Ide.CompletionEngine): a
  file's URI `XamlProject.UriOf`/`PathIn`, a library's file an include names `XamlAssist.LibraryFileAsync`, never a
  fetch of its own, Reformat's one layout `XmlFormatter`, a value written as text read as its framework reads it only
  through `XamlValues` (its type through `XamlValues.ReadAs`: a nullable's held type, a source-named type's full
  name); one after the `{}` escape through `MarkupExtension.Unescaped`. MAUI's XAML is a dialect (`MauiDialect`,
  `XamlDialect`): a C# expression is the compiler's to check, mapped only through `MauiExpressionCode` and answered
  through the extension's `MauiExpressionDocument`, never its `.xsg.cs`; a reference pack
  `FrameworkDependencies.TargetingPacks`, never `<framework>.Ref`; a page's design-time data is found,
  written and left out only through `DesignData`; an element's property is set or taken out only through
  `XamlValueEdits`, over what `XamlProperties` lists.
