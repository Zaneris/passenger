namespace Win32Asks;

/// <summary>What the rich text box takes back where its program changes the text or its looks as it hears of each change: the words colored as they are typed, a line trimmed, all of it cleared.</summary>
internal static unsafe partial class Rich
{
    public static void AskHeard() => Asked(_ =>
    {
        bool isOwn = false;
        (string What, Action Does)[] handlers =
        [
            ("its line is colored", () => Colored(box.GetFirstCharIndexOfCurrentLine(), (box.Lines.ElementAtOrDefault(box.GetLineFromCharIndex(box.SelectionStart)) ?? string.Empty).Length)),
            ("all of it is colored", () => Colored(0, box.TextLength)),
            ("a letter is put behind it", () =>
            {
                int at = box.SelectionStart;
                box.AppendText("!");
                box.Select(at, 0);
            }),
            ("its first line is trimmed", () =>
            {
                if (box.Lines.Length > 2)
                {
                    int at = box.SelectionStart, first = box.Lines[0].Length + 1;
                    box.Select(0, first);
                    box.SelectedText = string.Empty;
                    box.Select(Math.Max(0, at - first), 0);
                }
            }),
            ("it is cleared at a line's end", () =>
            {
                if (box.Lines.Length > 2)
                {
                    box.Clear();
                }
            }),
            ("it is set anew", () =>
            {
                int at = box.SelectionStart;
                box.Text = box.Text.ToUpperInvariant();
                box.Select(at, 0);
            }),
        ];
        foreach ((string what, Action does) in handlers)
        {
            foreach ((string typed, string how) in new[] { ("X", "a letter"), ("XYZ", "three"), ("X\r", "a letter and a line") })
            {
                EventHandler hears = (_, _) =>
                {
                    if (!isOwn)
                    {
                        isOwn = true;
                        does();
                        isOwn = false;
                    }
                };
                box.Clear();
                box.Text = "ab\ndef";
                box.Select(1, 0);
                box.ClearUndo();
                box.Focus();
                Typing.Pump();
                box.TextChanged += hears;
                string asked = $"{how} typed while {what}";
                Step(asked, () =>
                {
                    foreach (char letter in typed)
                    {
                        if (letter == '\r')
                        {
                            Typing.Key(Enter);
                        }
                        else
                        {
                            Typing.Type($"{letter}");
                        }
                    }
                });
                for (int times = 1; times <= 5; times++)
                {
                    Program.Tell($"{asked}, before {times}", $"{(box.CanUndo ? box.UndoActionName : "nothing")} back, {(box.CanRedo ? box.RedoActionName : "nothing")} again");
                    Step($"{asked}, Control+Z {times}", () => Typing.Key('Z', Control));
                }
                Step($"{asked}, Control+Y", () => Typing.Key('Y', Control));
                Step($"{asked}, typed on", () => Typing.Type("Q"));
                Step($"{asked}, and Control+Z", () => Typing.Key('Z', Control));
                box.TextChanged -= hears;
                Runs($"{asked}, its looks at last");
            }
        }

        static void Colored(int from, int length)
        {
            int at = box.SelectionStart;
            box.Select(from, length);
            box.SelectionColor = Color.Blue;
            box.Select(at, 0);
            box.SelectionColor = Color.Black;
        }
    });
}
