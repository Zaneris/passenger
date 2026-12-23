<script module>
    export const title = "Passenger in your language: a free C# IDE in eleven languages";
    export const description = "Passenger, the free C# and .NET IDE, in English, German, French, Spanish, Italian, Brazilian Portuguese, Turkish, Simplified Chinese, Japanese, Hindi and Punjabi.";
    export const modified = "2026-12-23";
    export const nav = {
        label: "Pages",
        links: [
            ["/", "Home"],
            ["#carried", "The languages"],
            ["#choosing", "Choosing one"],
            ["#translating", "Translating"],
        ],
    };
</script>

<script>
    import Card from "../components/Card.svelte";
    import Shot from "../components/Shot.svelte";
</script>

<main id="main">
    <div class="hero page-hero">
        <div class="wrap">
            <p class="kicker">Languages</p>
            <h1>Passenger, in your language</h1>
            <p class="lede">Every word of Passenger's window, from its menus and dialogs to its refusals and Settings, in eleven
                languages. It follows your system's language, falls back to the nearest one it carries, and switches at once,
                with no restart. Free and open source, on Windows, macOS and Linux.</p>
            <div class="actions">
                <a class="button primary" href="/#download">Download Passenger</a>
                <a class="button" href="https://github.com/Zaneris/passenger/releases/tag/v0.5.4">What's new in 0.5.4</a>
            </div>
        </div>
    </div>

    <div class="wrap page-body">
        <Shot name="languages" first alt="Passenger's window in German, stopped at a breakpoint in C#: the Explorer's Abhängigkeiten, the Debug window's tabs Konsole, Arbeitsspeicher and Momentaufnahmen and its Timeline's Diese Methode, the time since debugging began said in German at the stop's line, and the status bar's angehalten" />

        <section id="carried">
            <h2>Eleven languages, whole</h2>
            <p class="intro">Each carries all of Passenger's words, nearly 13,000 of them, and a release never ships with one
                left untranslated.</p>
            <dl class="facts">
                <div>
                    <dt lang="en">English</dt>
                    <dd>American English, the language Passenger is written in.</dd>
                </div>
                <div>
                    <dt lang="de">Deutsch</dt>
                    <dd>German.</dd>
                </div>
                <div>
                    <dt lang="fr">Français</dt>
                    <dd>French.</dd>
                </div>
                <div>
                    <dt lang="es">Español</dt>
                    <dd>Spanish.</dd>
                </div>
                <div>
                    <dt lang="it">Italiano</dt>
                    <dd>Italian.</dd>
                </div>
                <div>
                    <dt lang="pt-BR">Português</dt>
                    <dd>Brazilian Portuguese.</dd>
                </div>
                <div>
                    <dt lang="tr">Türkçe</dt>
                    <dd>Turkish.</dd>
                </div>
                <div>
                    <dt lang="zh-Hans">简体中文</dt>
                    <dd>Simplified Chinese.</dd>
                </div>
                <div>
                    <dt lang="ja">日本語</dt>
                    <dd>Japanese.</dd>
                </div>
                <div>
                    <dt lang="hi">हिन्दी</dt>
                    <dd>Hindi, in Devanagari.</dd>
                </div>
                <div>
                    <dt lang="pa">ਪੰਜਾਬੀ</dt>
                    <dd>Punjabi, in Gurmukhi.</dd>
                </div>
            </dl>
        </section>

        <section id="choosing">
            <h2>The language you read in, chosen for you</h2>
            <div class="grid">
                <Card title="Your system's, by default">
                    <p>Passenger follows your system's preferred languages to the first one it carries, so a Mac set to
                        French opens in French. A regional language falls back to its own, Canadian French to French, then
                        to English.</p>
                </Card>
                <Card title="Or the one you choose">
                    <p>Settings | General | Language lists each language by its own name, and a change shows at once
                        in every window, with no restart.</p>
                </Card>
                <Card title="Words that read whole">
                    <p>Every list, tree, button and Settings page cuts a long word with "…" and shows it whole in a tip,
                        and wrapping text breaks only between words, whatever the language.</p>
                </Card>
                <Card title="Scripts that draw">
                    <p>Chinese, Japanese, Hindi and Punjabi are drawn in your system's own fonts, and on a Linux with no font for their
                        script, Passenger says so and names the package to install.</p>
                </Card>
                <Card title="Agents keep English">
                    <p>Your coding agent reads Passenger's answers in English, and logs stay in English, so a log you share
                        reads the same to everyone. What an agent asks of you, and Passenger's own lines in the consoles, are
                        in your language.</p>
                </Card>
                <Card title="Your code is yours">
                    <p>Only Passenger's own words change: your code and your programs' output stay as they are written, and
                        on a Windows in Chinese, Japanese or Korean, output and files in the system's code page show
                        correctly.</p>
                </Card>
            </div>
        </section>

        <section id="beyond">
            <h2>More than the words</h2>
            <p class="intro">A language reaches all Passenger shows you, not only its sentences.</p>
            <div class="grid two">
                <Card title="Numbers and dates, its way">
                    <p>Counts, sizes, times and percentages are written as your language writes them, and dates and times
                        by its own patterns, today's and yesterday's by name.</p>
                </Card>
                <Card title="Sorted and found its way">
                    <p>Lists such as Find Action's and the keymap's sort in your language's order, Chinese by pinyin, and
                        searches match without accents or case, so a word typed without its accents still finds it.</p>
                </Card>
                <Card title="Failures in your language">
                    <p>.NET's common failures, a file not found, access denied, a file in use or a full disk, read in your
                        language with the path they name, as do the profiler's, Aspire's and Vim mode's.</p>
                </Card>
                <Card title="The system's own words">
                    <p>On macOS the Open and Save panels and the items macOS adds to menus take your language, Finder and
                        Windows name Passenger's files in it, and Linux's desktop entry describes Passenger in it.</p>
                </Card>
            </div>
        </section>
        <section id="translating">
            <h2>Better with your help</h2>
            <div class="feature">
                <div class="text">
                    <p>The translations were made by machine, and each stays marked so until someone who speaks its
                        language reads it, as is happening for German now, an area at a time. Each is an XLIFF file beside
                        its English, which any translation tool opens, and
                        the translators' guide gives the choices every language shares and a glossary for each. A pull
                        request that improves one is welcome.</p>
                    <a class="more" href="https://github.com/Zaneris/passenger/blob/main/CONTRIBUTING.md#translating-passenger">How to translate Passenger</a>
                </div>
            </div>
        </section>
    </div>
</main>
