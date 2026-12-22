using Passenger.Core;

namespace Passenger.App.CSharp;

/// <summary>What a screen reader hears of a list open at the code, the one rule for completion's and every list of choices:
/// its choice as it opens and as it moves, once, never again for rows that keep it; and where rows came or went by
/// themselves under that choice (a server's later part), how many there are now, once they have stood a moment, unless the
/// person heard that by moving. <paramref name="count"/> says how many rows the list shows, 0 once it has closed. UI thread
/// only.</summary>
internal sealed class ListHearing(PopupPlacement popups, object list, Func<int> count)
{
    /// <summary>The choice as it was last told, asked again where its rows change before it is heard.</summary>
    private (Func<Words> Words, Urgency Urgency)? told;

    /// <summary>How many rows the person knows of.</summary>
    private int known;

    /// <summary>Tells the list's choice.</summary>
    public void Tell(Func<Words> choice, Urgency urgency)
    {
        told = (choice, urgency);
        known = count();
        popups.Tell(choice(), urgency, list);
    }

    /// <summary>The person's own key changed the rows: as many as there are now, nothing is told of it.</summary>
    public void Typed() => known = count();

    /// <summary>Rows came or went by themselves under the choice told: told with it where it is yet to be heard, else by how
    /// many there are now, once they have stood.</summary>
    public void Changed()
    {
        if (told is { } choice && popups.Telling(list))
        {
            Tell(choice.Words, choice.Urgency);
        }
        else if (count() != known)
        {
            popups.TellOnceStood(Counted, list);
        }
    }

    private Words? Counted()
    {
        int now = count();
        if (now == 0 || now == known)
        {
            return null;
        }
        known = now;
        return AssistWords.ListCounted(now);
    }
}
