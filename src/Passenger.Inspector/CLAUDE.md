# Inspectors, previewers and hooks

What Passenger puts into other programs.

- `Passenger.UpdateHandlers`; `Passenger.Inspector` (+`.Wpf`, `.Maui`; `Protocol.cs` in every end; a MAUI app read
  only through `IVisualTreeElement`, `AndroidViews`, `AppleViews`); `Passenger.WpfPreview`, `Passenger.MauiPreview`
  (their wire Core's `PreviewWire`; a previewer's or designer's process spoken to only through `PreviewerProcess`,
  DesignRulesTests; a MAUI page's preview draws the views it includes from their text only where edited since the
  build, `MauiPreviewView.Edited`, redrawn as one is edited, `XamlService.Edited`; what a page shows one at a time, a
  tab or an expander, chosen only through `PreviewSwitches`, which controls those are being each `Switches`' own); a rule of `Passenger.Analyzers`
  goes on only where nothing it flags is left.
- How an element looks to one who can't see it (`ElementLook`: its words, what cuts it off) is each drawing's own `Looks`,
  Avalonia's shared with MAUI's previewer; told only where asked, as it walks every element.
- **The inspector** never touches `Dispatcher.UIThread` before the app makes it, never waits on Passenger, and readies
  its wire's types before the app's Main; MAUI's reads a head's own member by name (else `MissingMethodException`) and
  guards every MAUI callback. An app the previewer loads needs `BuildAvaloniaApp()`; nothing is sent HostApp before
  its `StartDesignerSessionMessage`. MAUI's runtime loader makes an element by its constructor (the build's
  InitializeComponent), and 11.0.20's Debug build writes no `ResourceProvider2` fallback into it.
