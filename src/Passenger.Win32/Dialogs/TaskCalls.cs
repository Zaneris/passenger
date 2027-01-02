namespace Passenger.Win32;

/// <summary>comctl32's functions that ask with a dialog of tasks.</summary>
[Answers(Failed = Results.InvalidArgument)]
internal static unsafe class TaskCalls
{
    [HandsOn]
    public static int TaskDialogIndirect(byte* asked, int* button, int* choice, int* ticked)
    {
        if (TaskPage.Of(asked) is not { } page)
        {
            return Results.InvalidArgument;
        }
        (int pressed, int chosen, bool isTicked) = Win32.TaskDialog.Ask(page);
        Give(button, pressed);
        Give(choice, chosen);
        Give(ticked, isTicked ? 1 : 0);
        return Results.Ok;

        static void Give(int* into, int value)
        {
            if (into != null)
            {
                *into = value;
            }
        }
    }

    /// <summary>The short way to ask, with the system's own buttons and no more.</summary>
    [HandsOn]
    public static int TaskDialog(nint owner, nint instance, char* title, char* heading, char* text, uint buttons, nint icon, int* button)
    {
        const int Size = 160, OwnerAt = 4, FlagsAt = 20, ButtonsAt = 24, TitleAt = 28, IconAt = 36, HeadingAt = 44, TextAt = 52;
        byte* asked = stackalloc byte[Size];
        new Span<byte>(asked, Size).Clear();
        *(uint*)asked = Size;
        *(nint*)(asked + OwnerAt) = owner;
        *(uint*)(asked + FlagsAt) = owner != 0 ? TaskPage.OverItsOwner : 0;
        *(uint*)(asked + ButtonsAt) = buttons;
        *(char**)(asked + TitleAt) = title;
        *(nint*)(asked + IconAt) = icon;
        *(char**)(asked + HeadingAt) = heading;
        *(char**)(asked + TextAt) = text;
        return TaskDialogIndirect(asked, button, null, null);
    }
}
