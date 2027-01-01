<script module>
    export const title = "Passenger previews: try the next release of a free C# IDE early";
    export const description = "What a preview of Passenger, a free C# and .NET IDE, is, the newest one for Windows, macOS and Linux, what isn't finished in it, and how to go back.";
    export const modified = "2027-01-01";
    // Its own share card's words (tools/social-card-previews.html).
    export const cardAlt = "A Windows Forms app in Passenger's designer, next to the words: Try the next Passenger before it's finished.";
    export const nav = {
        label: "Pages",
        links: [
            ["/", "Home"],
            ["#windows-forms", "Windows Forms"],
            ["#what", "What a preview is"],
            ["#back", "Going back"],
        ],
    };
    const releases = "https://github.com/Zaneris/passenger/releases";
</script>

<!-- A download of the preview: to GitHub's releases until the site's script has found the newest preview's own file. -->
{#snippet build(asset, name, kind)}<li><a data-preview-asset={asset} href={releases}>{name} <span class="kind">{kind}</span></a></li>{/snippet}

<main id="main">
    <div class="hero page-hero">
        <div class="wrap">
            <p class="kicker">Previews</p>
            <h1>Try the next Passenger before it's finished</h1>
            <p class="lede">A preview has what the next release brings, while we are still working on it. Install one to see what
                comes and to tell us what is wrong with it. If unfinished things would get in your way, stay on the
                <a href="/#download">stable release</a>, which won't offer you previews.</p>
        </div>
    </div>

    <div class="wrap page-body">
        <section id="newest">
            <h2>The newest preview</h2>
            <p class="status" id="preview-status">Each download here leads to Passenger's releases on GitHub, where a preview is
                marked Pre-release.</p>
            <div class="downloads" data-with-preview>
                <div class="platform">
                    <h3>macOS</h3>
                    <ul>
                        {@render build("Passenger-macos-arm64.dmg", "Apple Silicon", ".dmg")}
                        {@render build("Passenger-macos-x64.dmg", "Intel", ".dmg")}
                    </ul>
                    <p class="note">Drag Passenger onto Applications, in place of the one there.</p>
                </div>
                <div class="platform">
                    <h3>Windows</h3>
                    <ul>
                        {@render build("Passenger-windows-x64.exe", "x64", "installer")}
                        {@render build("Passenger-windows-arm64.exe", "Arm64", "installer")}
                    </ul>
                    <p class="note">Run it over the Passenger you have. If the install breaks off, run it again and choose
                        Repair.</p>
                </div>
                <div class="platform">
                    <h3>Linux</h3>
                    <ul>
                        {@render build("Passenger-linux-x64.tar.gz", "x64", ".tar.gz")}
                        {@render build("Passenger-linux-arm64.tar.gz", "Arm64", ".tar.gz")}
                    </ul>
                    <p class="note">Unpack it and run its <code>install.sh</code>.</p>
                    <a class="more" href="/linux">How to install on Linux</a>
                </div>
                <div class="platform portable">
                    <h3>Portable</h3>
                    <ul>
                        {@render build("Passenger-windows-x64-portable.zip", "Windows x64", ".zip")}
                        {@render build("Passenger-windows-arm64-portable.zip", "Windows Arm64", ".zip")}
                        {@render build("Passenger-macos-arm64.zip", "macOS, Apple Silicon", ".zip")}
                        {@render build("Passenger-macos-x64.zip", "macOS, Intel", ".zip")}
                    </ul>
                    <p class="note">To keep the Passenger you have and try the preview beside it, unpack this one anywhere and
                        make a folder named <code>data</code> in the Passenger folder it gives, which then holds its settings
                        and history. Linux's archive is portable the same way.</p>
                </div>
            </div>
        </section>

        <section id="windows-forms" data-with-preview>
            <h2>Have a Windows Forms app? Try it on a Mac or Linux</h2>
            <p class="intro">We'd like to hear how yours does, whether it runs or not.</p>
            <dl class="facts">
                <div>
                    <dt>Open its solution</dt>
                    <dd>Once you trust the folder, Passenger asks whether the app should run on macOS and Linux too. Choose Show What
                        Changes… to see every change before anything is written. Undo takes it back.</dd>
                </div>
                <div>
                    <dt>Press Run</dt>
                    <dd>The app starts on the system you are on, with Microsoft's own Windows Forms. An app for .NET Framework or an
                        older .NET moves to a newer .NET first, and Passenger shows you that too.</dd>
                </div>
                <div>
                    <dt>Tell us what you see</dt>
                    <dd>Help | Report a Problem… is the quickest way. What looks or works differently than on Windows helps us, and so
                        does a picture of it.</dd>
                </div>
            </dl>
            <p>More about it is in the <a href="https://github.com/Zaneris/passenger/blob/main/docs/windows-forms.md">guide to
                Windows Forms apps on macOS and Linux</a>, in English.</p>
        </section>

        <section id="what">
            <h2>What a preview is</h2>
            <p class="intro">A version of Passenger published before it's finished, for people who want to try what comes next.</p>
            <dl class="facts">
                <div>
                    <dt>It takes your Passenger's place</dt>
                    <dd>Installed, it replaces the Passenger you have and keeps your settings, your layout and the folders you
                        trust. Windows' own list of apps shows a preview as 1.0.0.</dd>
                </div>
                <div>
                    <dt>It updates itself</dt>
                    <dd>First to each newer preview, then to the finished release. After that you get stable releases again,
                        unless you turn on Settings | General | Get preview releases. Homebrew, WinGet and the AUR don't carry
                        previews.</dd>
                </div>
                <div>
                    <dt>Tell us what goes wrong</dt>
                    <dd>Help | Report a Problem… opens an issue with your version filled in, which you read before you send it. A
                        small project that shows the problem helps most.</dd>
                </div>
            </dl>
        </section>

        <section id="unfinished" data-with-preview>
            <h2>What isn't finished in 1.0.0 yet</h2>
            <div class="needs">
                <ul>
                    <li><strong>Windows Forms apps with a screen reader:</strong> VoiceOver and Orca read an app's windows, message
                        boxes and controls. On a Mac, a message from an app's icon in the menu bar is read only while the app is
                        in front.</li>
                    <li><strong>.NET Framework:</strong> each kind of project was tried on a Windows that never had Visual Studio.
                        Not tried: installing what ClickOnce publishes, and IIS Express with HTTPS or a Windows sign-in. Stepping
                        back needs .NET.</li>
                    <li><strong>Unity 7</strong> has been tried on a Mac only.</li>
                    <li><strong>Coding agents and WPF or MAUI pages:</strong> seeing one without running the app is there, but not
                        tried yet.</li>
                    <li><strong>Screen readers on Linux</strong> read the code as you move through it, but not yet menus and
                        completion.</li>
                </ul>
                <p>The preview's release notes say what it brings and what looks different, in English. The
                    <a href="https://github.com/Zaneris/passenger/milestone/18">1.0.0 milestone</a> has everything still open.</p>
            </div>
        </section>

        <section id="back">
            <h2>Going back to the stable release</h2>
            <div class="needs">
                <p>Install the <a href="/#download">stable release</a> over the preview, as you installed the preview. Windows' installer
                    warns that a newer version is there: choose Downgrade. Your settings,
                    layout and trusted folders stay. Going back from a preview of 1.0.0, two things to know:</p>
                <ul>
                    <li><strong>Run configurations and DB Deck's connections</strong> are as they were when the preview first opened the
                        folder. What you changed in the preview stays with it.</li>
                    <li><strong>Hot Reload's Apply changes when a file is saved</strong> is on once you changed any setting in the
                        preview. Turn it off in Settings | Build, Run and Debug if you had it off.</li>
                </ul>
            </div>
        </section>
    </div>
</main>
