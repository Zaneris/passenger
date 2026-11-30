using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Vcs;

/// <summary>What a Git operation will do, said before it runs: a sentence a line, then the command lines git is given. A Git
/// dialog frames it under its title (<see cref="Framed"/>); the Stashes window shows it above its buttons.</summary>
public sealed class GitPreview : StackPanel
{
    private readonly StackPanel said = new() { Spacing = Gaps.Tight };
    private readonly TextBlock gitWords = new() { Classes = { StyleClasses.Code, StyleClasses.Muted }, TextWrapping = TextWrapping.Wrap };

    public GitPreview()
    {
        Spacing = Gaps.Normal;
        Children.Add(said);
        Children.Add(gitWords);
    }

    /// <summary>What it does, a sentence each, as shown.</summary>
    public IReadOnlyList<string> Sentences => [.. said.Children.OfType<TextBlock>().Select(t => t.Text ?? string.Empty)];

    /// <summary>What it does in git's words, as shown.</summary>
    public string GitWords => gitWords.Text ?? string.Empty;

    /// <summary>Says it again: the sentences, then git's command lines, hidden where there are none.</summary>
    public void Show(IEnumerable<Words> sentences, Words? git)
    {
        said.Children.Clear();
        foreach (Words sentence in sentences)
        {
            said.Children.Add(new TextBlock { [ShownWords.TextProperty] = sentence, TextWrapping = TextWrapping.Wrap });
        }
        ShownWords.Set(gitWords, TextBlock.TextProperty, git);
        gitWords.IsVisible = git is not null;
    }

    /// <summary>The preview framed under its title, What it does, as a Git dialog shows it below its fields.</summary>
    public Control Framed() => new StackPanel
    {
        Spacing = Gaps.Tight,
        Children =
        {
            new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = VcsWords.WhatItDoes },
            new Border { Classes = { StyleClasses.Framed }, Padding = new Thickness(Gaps.Normal), Child = this },
        },
    };
}
