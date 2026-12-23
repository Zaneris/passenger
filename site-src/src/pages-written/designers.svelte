<script module>
    export const title = "Passenger: Windows Forms designer and XAML previews, free";
    export const description = "A Windows Forms designer, XAML previews for Avalonia, WPF and .NET MAUI, WinUI apps and the running app's live tree, in a free and open-source C# IDE.";
    export const modified = "2026-12-23";
    export const nav = {
        label: "Pages",
        links: [
            ["/", "Home"],
            ["#winforms", "Windows Forms"],
            ["#xaml", "XAML"],
            ["#winui", "WinUI"],
            ["#running", "The running app"],
        ],
    };
    export const footer = "Passenger is free and open source under the MIT license. It is not affiliated with Microsoft.";
</script>

<script>
    import Card from "../components/Card.svelte";
    import Shot from "../components/Shot.svelte";
</script>

<main id="main">
    <div class="hero page-hero">
        <div class="wrap">
            <p class="kicker">Designers</p>
            <h1>Design your app's windows and pages, and see them run</h1>
            <p class="lede">A Windows Forms designer drawn by Windows Forms itself, XAML previewed as you type for Avalonia,
                WPF and .NET MAUI, WinUI's XAML checked against its code, and the running app's controls in a live tree, with
                Hot Reload taking each edit. Free and open source, on Windows, macOS and Linux.</p>
            <div class="actions">
                <a class="button primary" href="/#download">Download Passenger</a>
                <a class="button" href="https://github.com/Zaneris/passenger/releases/tag/v0.5.9">What's new in 0.5.9</a>
            </div>
        </div>
    </div>

    <div class="wrap page-body">
        <Shot name="xaml" first alt="An Avalonia .axaml file with XAML completion of a binding path, and XAML Preview drawing it beside the editor" />

        <section id="winforms">
            <h2>Windows Forms, designed as it draws</h2>
            <p class="intro">On Windows, a form's or user control's design shows beside its code, in place of it, or not at
                all, drawn by Windows Forms from the designer code as you type, so what you see is what runs.</p>
            <div class="grid">
                <Card title="Drag, place and dock">
                    <p>Controls come in from the Toolbox, Windows Forms' own, your project's and its packages'. Place, size,
                        anchor and dock them, moves snapping to Windows Forms' lines, and drop them into panels, split
                        containers and tab pages.</p>
                </Card>
                <Card title="Written as the SDK's designer writes it">
                    <p>Every change goes into the form's <code>.Designer.cs</code> as Windows Forms' own serializers write
                        it, touching nothing else, one step of Undo. A hand edit of the code draws back at once.</p>
                </Card>
                <Card title="Properties and events">
                    <p>A Properties grid with an editor fitting each value, from colors and flags to a menu's items and a
                        list's columns, what the code sets in bold. A double-click writes an event's handler and goes
                        there, and <code>(Name)</code> renames through C#.</p>
                </Card>
                <Card title="Resources and languages">
                    <p>Pictures and a form's localizable values are kept in its <code>.resx</code>, made where it had none,
                        and designing in another language writes that language's file alone.</p>
                </Card>
                <Card title="Into the running app">
                    <p>Run or debug the app and its forms show in the Live Visual Tree, each value's line in the designer
                        code beside it. Hot Reload takes a design's edits without remaking the form.</p>
                </Card>
                <Card title="From the keyboard">
                    <p>Everything the designer does can be done from the keyboard, Tab through the components, the arrows to
                        move and size, and is told to a screen reader.</p>
                </Card>
            </div>
            <Shot name="winforms" alt="A Windows Forms form in Passenger's designer on Windows, drawn by Windows Forms itself: its Water now button chosen with its handles, the Toolbox's controls beside the design and the button's properties in the Properties window" />
        </section>

        <section id="xaml">
            <h2>XAML, as you write it</h2>
            <p class="intro">Passenger is built with Avalonia, and gives XAML the help C# gets, from your project's own
                assemblies and each framework's own compiler and previewer.</p>
            <div class="grid two">
                <Card title="Previewed as you type">
                    <p>XAML Preview draws an Avalonia or .NET MAUI file beside it on Windows, macOS and Linux, and a WPF
                        file on Windows. A MAUI page shows as a phone, tablet or desktop, light or dark, and draws again as
                        you edit a view it includes. An Avalonia view in a shared library previews in the app that runs
                        it.</p>
                </Card>
                <Card title="Completed and checked">
                    <p>Controls, properties, resources, selectors and binding paths complete and are checked against
                        <code>x:DataType</code>, and types a source generator makes resolve as they change. A value its type
                        can't read is marked as you type, saying what to write, and a click on the swatch before a color
                        picks another. A rename reaches across XAML and C#, either way.</p>
                </Card>
                <Card title="C# in your XAML">
                    <p>.NET MAUI's C# expressions and the C# in an <code>x:Code</code> block get C#'s completion, checks and
                        Go to Declaration, mapped to their places in the XAML, and a rename from the code-behind reaches the
                        block.</p>
                </Card>
                <Card title="Moving around a file">
                    <p>File Structure outlines a XAML file as its element tree, Extend Selection grows by XAML's own steps,
                        and Enter between an attribute's empty quotes makes it a property element.</p>
                </Card>
            </div>
            <div class="feature">
                <div class="text">
                    <h3>.NET MAUI on a phone's screen</h3>
                    <p>A MAUI page previews as a phone, tablet or desktop. Run it on an Android device or emulator, an iOS
                        simulator or the Mac, and XAML Hot Reload puts each saved or typed edit in the running app, C#
                        expressions included, the page keeping its state where MAUI can patch it in place.</p>
                </div>
                <Shot name="maui" alt="A .NET MAUI page's XAML in Passenger, and XAML Preview beside it drawing the page on an iOS phone's screen: the greenhouse's plants as cards, each with how wet its pot is, the thirsty ones marked, the card at the caret outlined" />
            </div>
        </section>

        <section id="winui">
            <h2>WinUI apps</h2>
            <div class="grid">
                <Card title="WinUI's XAML">
                    <p>Completion and checks for WinUI's controls, properties, events and theme resources, and
                        <code>{"{x:Bind}"}</code> completed and checked against the page's code, as its compiler checks it.</p>
                </Card>
                <Card title="Packaged or not">
                    <p>Unpackaged and packaged apps run and debug with Hot Reload, a packaged app registered and started as
                        Windows starts it. New Project offers a WinUI App either way.</p>
                </Card>
                <Card title="The running app">
                    <p>Its elements in the Live Visual Tree with the XAML line each came from, and its failed bindings in
                        Problems, through WinUI's own XAML diagnostics.</p>
                </Card>
            </div>
        </section>

        <section id="running">
            <h2>The running app, from its XAML</h2>
            <div class="feature flip">
                <div class="text">
                    <p>Run or debug an Avalonia, WPF, WinUI, Windows Forms or .NET MAUI app and the Live Visual Tree shows
                        its controls as they are, and the Properties window the one you choose, as it shows a design's.</p>
                    <p>A breakpoint on a line or an attribute of a MAUI or WPF page's XAML stops where that element is made or
                        that property set, and an Avalonia, WPF or WinUI binding that fails is a row in Problems. Your coding agent sees
                        and uses the app as a person testing it would, through Passenger's <a href="/agents">MCP
                        server</a>.</p>
                </div>
                <Shot name="live-tree" alt="Debugging an Avalonia app: an element chosen in the Live Visual Tree, its details in the Properties window under it, and binding values after the XAML's lines" />
            </div>
        </section>

        <section id="limits">
            <h2>Good to know</h2>
            <ul class="limits">
                <li><strong>Windows only, where the framework is.</strong> The Windows Forms designer, WPF's preview and WinUI
                    run on Windows, where those frameworks draw; Avalonia's and MAUI's previews run on all three systems.</li>
                <li><strong>Trusted folders.</strong> A designer or a preview runs your project's code, so it waits until you
                    trust the folder, as a build does.</li>
                <li><strong>MAUI's <code>x:Code</code>.</strong> MAUI 11.0's own XAML source generator still refuses
                    <code>x:Code</code>, which Passenger shows, so on MAUI the block builds only once a later MAUI compiles
                    it.</li>
            </ul>
        </section>
    </div>
</main>
