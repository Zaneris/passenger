namespace Win32Asks;

/// <summary>How a page's markup and its text are read back: in Internet Explorer's older ways, which a program gets unless it or its page asks for later ones, and in those.</summary>
internal static partial class Pages
{
    private static readonly string[] Fragments =
    [
        "plain", "a <b>bold</b> <i>word</i>", "<p>one</p><p>two</p>", "<p>one</p>after", "before<p>one</p>", "<div>a<div>b</div>c</div>", "<div><p>a</p></div>", "<div><span>a</span></div><span>b</span>", "<h1>a</h1><h2>b</h2>",
        "one<br>two<br/>three", "<hr>", "<ul><li>a</li><li>b</li></ul>", "<ol><li>a<ul><li>b</ul></ol>", "<dl><dt>a<dd>b</dl>", "<table><tr><td>a</td><td>b</td></tr></table>", "<table border=1><thead><tr><th>a</th></tr></thead><tbody><tr><td>b</td></tr></tbody></table>",
        "<pre>a\n  b</pre>", "<blockquote>a</blockquote>", "<center>a</center>", "<form action='go'><input type=text name=n value=v><textarea rows=2>a\nb</textarea><select><option value=1 selected>x</option><option>y</option></select><button>c</button></form>",
        "<a href='other.html'>a</a>", "<a href='http://example.org/x?a=1&amp;b=2'>a</a>", "<a href='#here' name=there>a</a>", "<img src='pic.png' width=10 height=20 alt='a b'>", "<span class=one>a</span>", "<span class='one two'>a</span>",
        "<span id='a-b'>a</span>", "<span id='a_b'>a</span>", "<span id='a.b'>a</span>", "<span id='1'>a</span>", "<span title='it&quot;s'>a</span>", "<span title=\"it's\">a</span>", "<span title=''>a</span>", "<span own='x'>a</span>", "<span OWN=X>a</span>",
        "<span data-it='x y'>a</span>", "<span style='color:red;font-size:12px'>a</span>", "<span style='background:#ff0000'>a</span>", "<div onclick='go()'>a</div>", "<div onclick=\"go('a b')\">a</div>", "<input type=checkbox checked>", "<input disabled readonly value='a b'>",
        "<td nowrap>a</td>", "<font color=red size=2>a</font>", "&lt;b&gt; &amp; &quot; ' &nbsp; &copy; &eacute; &#8364;", "a  b   c", " a ", "<p> a </p>\n<p> b </p>", "<!-- said -->a", "<b></b>", "<p></p>", "<div></div>", "<unknown>a</unknown>",
        "<section>a</section>", "<b>a<p>b</p></b>", "<p align=center>a", "<div>\n  <p>a</p>\n  <p>b</p>\n</div>", "<address>a</address>", "<fieldset><legend>a</legend>b</fieldset>", "<iframe></iframe>", "<object></object>", "<map name=m><area href='x'></map>", "<label for=x>a</label>",
        "<nobr>a</nobr>", "<div align=right id=i class=c title=t lang=en dir=rtl>a</div>", "<p class=MsoNormal style='margin:0'>a</p>",
    ];

    /// <summary>What is asked in each of the other modes, by which they are told apart.</summary>
    private static readonly string[] Few = ["<p>one</p><p>two</p>", "<div id=x></div>", "<div>a<div>b</div>c</div>", "<b>a<p>b</p></b>", "<span class='one two'>a</span>", "<hr>", "<input disabled value='a b'>"];

    /// <summary>The one nobody asks for last, with all the fragments: after those the next page comes up empty in Internet Explorer.</summary>
    private static readonly string[] Modes = ["IE=7", "IE=8", "IE=9", "IE=10", "IE=edge", ""];

    /// <summary>An element in a page of that mode, which may take longer to come than the page before it took to rest.</summary>
    private static HtmlElement InMode(string asks)
    {
        string id = $"all{asks.Replace("IE=", string.Empty, StringComparison.Ordinal)}";
        HtmlDocument page = Given($"<html><head>{(asks.Length == 0 ? string.Empty : $"<meta http-equiv='X-UA-Compatible' content='{asks}'>")}<title>t</title></head><body><div id='{id}'></div></body></html>");
        for (int i = 0; i < 20 && page.GetElementById(id) is null; i++)
        {
            Settle();
            page = browser.Document!;
        }
        return page.GetElementById(id)!;
    }

    public static void AskMarkup()
    {
        folder = Directory.CreateTempSubdirectory("markup-").FullName;
        using Form form = new() { ClientSize = new Size(400, 300) };
        Begin(form);
        form.Show();
        Settle();
        foreach (string ends in new[] { "test</body></html>", "test</body></html>\n", "test\n</body>\n</html>\n", "<p>test</p>\n</body>\n</html>\n", "<b>test</b>\n</body>", " test <b> </b> </body>", "test\n<script>var a;</script>\n</body>" })
        {
            HtmlElement body = Given($"<html><body>{ends}").Body!;
            Tell($"a page ends in {ends.Replace("\n", "\\n", StringComparison.Ordinal)}", () => $"'{body.InnerText}' '{body.InnerHtml}' '{body.OuterHtml}'");
        }
        foreach (string mode in Modes)
        {
            HtmlElement all = InMode(mode);
            string called = mode.Length == 0 ? "as it is" : mode;
            foreach (string fragment in mode.Length == 0 ? [.. Fragments, .. Few.Except(Fragments)] : Few)
            {
                string asked = fragment.Replace("\n", "\\n", StringComparison.Ordinal);
                Tell($"{called}: {asked} within", () =>
                {
                    all.InnerHtml = fragment;
                    return all.InnerHtml;
                });
                Tell($"{called}: {asked} whole", () => all.FirstChild?.OuterHtml);
                Tell($"{called}: {asked} text", () => all.InnerText);
            }
        }
        form.Close();
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>Which mode a page comes up in, as its markup is written: by what its program is set to in the registry, which is set beforehand.</summary>
    public static void AskMode()
    {
        folder = Directory.CreateTempSubdirectory("mode-").FullName;
        using Form form = new() { ClientSize = new Size(400, 300) };
        Begin(form);
        form.Show();
        Settle();
        foreach (string asks in new[] { string.Empty, "IE=5", "IE=7", "IE=8", "IE=9", "IE=10", "IE=11", "IE=edge", "IE=EmulateIE7", "IE=EmulateIE8", "IE=EmulateIE9", "IE=7,IE=9", "IE=9; IE=8", "IE=99", "chrome=1", "IE=edge,chrome=1" })
        {
            foreach (string doctype in new[] { string.Empty, "<!DOCTYPE html>", "<!DOCTYPE HTML PUBLIC \"-//W3C//DTD HTML 4.01 Transitional//EN\">" })
            {
                HtmlDocument page = Given($"{doctype}<html><head>{(asks.Length == 0 ? string.Empty : $"<meta http-equiv='X-UA-Compatible' content='{asks}'>")}</head><body><div id='all'></div></body></html>");
                Tell($"'{asks}' {(doctype.Length == 0 ? "with no doctype" : doctype.Length < 20 ? "with a doctype" : "with an older one")}", () =>
                {
                    HtmlElement all = page.GetElementById("all")!;
                    all.InnerHtml = "<p id=x>a</p>";
                    return all.InnerHtml;
                });
            }
        }
        form.Close();
        Directory.Delete(folder, recursive: true);
    }
}
