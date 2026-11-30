using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>About: the version, the commit it was built from and the runtime it runs on beside Passenger's icon; the
/// open-source software it carries (its notices) and its own licence a click away; Copy and Close for a bug report. A
/// link closes it and hands its file to <c>open</c>.</summary>
public sealed class AboutDialog : IdeWindow
{
    /// <summary>The notices' link as English words it.</summary>
    public const string NoticesLink = "open-source software";

    /// <summary>The licence's link: its name, said as written in every language.</summary>
    public const string LicenseLink = "MIT License";

    public AboutDialog(Action<string> open)
    {
        this[ShownWords.TitleProperty] = ActionTitles.AboutPassenger;
        Width = DialogWidths.Question;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Words commit = Product.Commit is { } hash ? WindowWords.AboutCommit(hash[..Math.Min(12, hash.Length)]) : WindowWords.AboutOutsideGit;
        // In English, as a bug report reads it.
        Text = $"{WindowWords.AboutVersion(Product.Version).English}\n{(Product.Commit is { } full ? WindowWords.AboutCommit(full) : commit).English}\n"
            + $"{WindowWords.AboutRuntime(Product.Runtime).English}\n{RuntimeInformation.OSDescription}";

        StackPanel facts = new()
        {
            Spacing = Gaps.Tight,
            Children =
            {
                new TextBlock { Classes = { StyleClasses.HeroTitle }, [ShownWords.TextProperty] = WindowWords.AboutVersion(Product.Version), Margin = new Thickness(0, 0, 0, Gaps.Small) },
                new TextBlock { [ShownWords.TextProperty] = commit },
                new TextBlock { [ShownWords.TextProperty] = WindowWords.AboutRuntime(Product.Runtime) },
                Sentence(WindowWords.PoweredBy, Link(WindowWords.OpenSourceSoftware, Product.Notices), new Thickness(0, Gaps.Wide, 0, 0)),
                Sentence(WindowWords.LicensedUnder, Link(Words.Verbatim(LicenseLink), Product.License), default),
            },
        };
        if (Copyright() is { } copyright)
        {
            facts.Children.Add(new TextBlock { Classes = { StyleClasses.Muted }, Text = copyright, Margin = new Thickness(0, Gaps.Wide, 0, 0) });
        }

        Button copy = new() { [ShownWords.ContentProperty] = WindowWords.CopyAndClose };
        Button close = new() { [ShownWords.ContentProperty] = SharedWords.Close, IsDefault = true, IsCancel = true, Classes = { StyleClasses.Primary } };
        copy.Click += (_, _) => IdeErrors.Observe(CopyAndCloseAsync());
        close.Click += (_, _) => Close();

        Content = DialogFooter.Page(new StackPanel
        {
            [DialogFooter.InsetProperty] = true,
            Orientation = Orientation.Horizontal,
            Spacing = Gaps.Page,
            Children =
            {
                new Image
                {
                    Source = new Bitmap(AssetLoader.Open(new Uri("avares://Passenger/Assets/passenger.png"))),
                    Width = 64,
                    Height = 64,
                    VerticalAlignment = VerticalAlignment.Top,
                },
                facts,
            },
        }, DialogFooter.Bar(DialogFooter.Of(close, null, copy)));

        Button Link(Words words, string path)
        {
            Button link = new() { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = words, IsEnabled = File.Exists(path) };
            link.Click += (_, _) =>
            {
                Close();
                open(path);
            };
            return link;
        }
    }

    private async Task CopyAndCloseAsync()
    {
        if (Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(Text);
        }
        Close();
    }

    /// <summary>What Copy and Close copies for a bug report: the version, the full commit, the runtime and the
    /// system.</summary>
    public string Text { get; }

    /// <summary>Running text with a link in it, where <paramref name="around"/> puts the link's words, as the language in
    /// force words the sentence.</summary>
    private static StackPanel Sentence(Func<Words, Words> around, Button link, Thickness margin)
    {
        string[] parts = around(Words.Verbatim(LinkMark)).Shown.Split(LinkMark);
        StackPanel sentence = new() { Orientation = Orientation.Horizontal, Margin = margin };
        sentence.Children.Add(Said(parts[0]));
        sentence.Children.Add(link);
        if (parts.Length > 1 && parts[1].Length > 0)
        {
            sentence.Children.Add(Said(parts[1]));
        }
        return sentence;

        static TextBlock Said(string said) => new() { Text = said, VerticalAlignment = VerticalAlignment.Center };
    }

    /// <summary>What stands for a link in its sentence's words, which no language writes.</summary>
    private const string LinkMark = "\uE000";

    /// <summary>Passenger's copyright as its licence states it, with the sign for "(c)".</summary>
    private static string? Copyright()
    {
        try
        {
            return File.ReadLines(Product.License).FirstOrDefault(l => l.StartsWith("Copyright", StringComparison.Ordinal))?.Replace("(c)", "©", StringComparison.Ordinal).Trim();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
