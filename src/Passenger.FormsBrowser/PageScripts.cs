using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Variant;

namespace Passenger.FormsBrowser;

/// <summary>What is asked of a page and changed in it, by scripts. The page keeps the elements the program has, each by a number, in a property of a name nobody can guess:
/// references to what is its own alone, so there is nothing in it by which a page's script reaches the program.</summary>
internal sealed class PageScripts(Browser browser)
{
    private readonly string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private readonly Dictionary<int, Element> known = [];

    /// <summary>Whether its pages are read back in Internet Explorer's older ways, as a script asks it.</summary>
    public string AreOld { get; } = PageWays.AreOld(PageWays.OfProgram());

    /// <summary>Which of the browser's pages it is about, counted.</summary>
    public int Page { get; private set; }

    /// <summary>Another page is there: the elements of the one before are gone.</summary>
    public void Landed()
    {
        Page++;
        known.Clear();
    }

    /// <summary>What the page keeps for the program, as a script writes it.</summary>
    public string Registry => $"(function(k){{if(!window[k])Object.defineProperty(window,k,{{value:{{n:0,e:{{}},m:new Map()}}}});return window[k];}})('{key}')";

    /// <summary>A function that gives an element's number.</summary>
    public string Number => $"(function(r){{return function(e){{if(!e||e.nodeType!==1)return null;var i=r.m.get(e);if(!i){{i=++r.n;r.m.set(e,i);r.e[i]=e;}}return i;}};}})({Registry})";

    /// <summary>An element by its number, as a script writes it.</summary>
    public string Of(int number) => $"{Registry}.e[{number.ToString(CultureInfo.InvariantCulture)}]";

    /// <summary>What an expression gives, as JSON; null for nothing, and where it fails.</summary>
    public string? Ask(string expression) => browser.Ask($"(function(){{try{{return {expression};}}catch(e){{}}}})()");

    /// <summary>The page's events, for its elements to be listened to.</summary>
    public PageEvents Heard { get; set; } = null!;

    /// <summary>Runs something that changes the page.</summary>
    public void Do(string statement)
    {
        browser.Changed();
        Run(statement);
    }

    public void Run(string statement) =>
        browser.Ask($"(function(){{try{{{statement};}}catch(e){{}}}})()");

    public string TextOf(string expression) => Win32.PageText.Of(Ask(expression)) ?? string.Empty;

    public int WholeOf(string expression) => Ask($"Math.round({expression})") is { } told && int.TryParse(told, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) ? number : 0;

    public bool Is(string expression) => Ask($"!!({expression})") == "true";

    /// <summary>The element an expression gives, the same object for the same element; null for none.</summary>
    public Element? ElementOf(string expression) => Ask($"{Number}({expression})") is { } told && int.TryParse(told, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? Known(number) : null;

    /// <summary>What the page was as a list of it was asked for: the same for as long as one piece of the program runs by itself and changes nothing in it, as Internet Explorer's stands still then.</summary>
    public (long, int) Moment => (Win32.Desk.Mine.Turns, browser.Changes);

    private (string Expression, ElementList List)? listed;

    /// <summary>The elements an expression gives: the list given for it last, as a program that goes through them by number asks for the whole list with each.</summary>
    public ElementList ListOf(string expression)
    {
        if (listed is not var (last, list) || last != expression)
        {
            list = new ElementList(this, expression);
            listed = (expression, list);
        }
        return list;
    }

    /// <summary>So many elements of a list of the page's, from one on, in one question.</summary>
    public IReadOnlyList<Element> ElementsOf(string expression, int from, int count)
    {
        if (Ask($"Array.prototype.slice.call({expression},{Written(from)},{Written(from + count)}).map({Number}).filter(Boolean)") is not { } told)
        {
            return [];
        }
        using JsonDocument read = JsonDocument.Parse(told);
        return read.RootElement.ValueKind != JsonValueKind.Array ? [] : [.. read.RootElement.EnumerateArray().Where(each => each.ValueKind == JsonValueKind.Number).Select(each => Known(each.GetInt32()))];
    }

    public Element Known(int number)
    {
        if (!known.TryGetValue(number, out Element? element))
        {
            known[number] = element = new Element(browser, this, Heard, number);
        }
        return element;
    }

    /// <summary>A text of the program's, which is an empty one where it gives none.</summary>
    public static string Text(BSTR given) => given.ToString() ?? string.Empty;

    /// <summary>A text of the page's as Internet Explorer hands it on, which is none where it is empty: a program asks whether an element has an id by that.</summary>
    public static BSTR Told(string text) => text.Length == 0 ? default : new BSTR(text);

    /// <summary>A value of the program's as a script writes it.</summary>
    public static string Written(object? value) => value switch
    {
        null or DBNull => "undefined",
        string text => JsonSerializer.Serialize(text),
        bool yes => yes ? "true" : "false",
        double or float when !double.IsFinite(Convert.ToDouble(value, CultureInfo.InvariantCulture)) => "NaN",
        IFormattable number and (int or uint or short or ushort or byte or sbyte or long or ulong or double or float or decimal) => number.ToString(null, CultureInfo.InvariantCulture),
        _ => JsonSerializer.Serialize(Convert.ToString(value, CultureInfo.InvariantCulture)),
    };

    /// <summary>What a script gave as COM hands it on: a whole number as one where it fits, and nothing where there is none or it is a thing of the page's own.</summary>
    public static unsafe void Give(string? told, VARIANT* into)
    {
        *into = default;
        if (told is null)
        {
            return;
        }
        using JsonDocument read = JsonDocument.Parse(told);
        JsonElement value = read.RootElement;
        switch (value.ValueKind)
        {
            case JsonValueKind.Null:
                into->vt = VARENUM.VT_NULL;
                break;
            case JsonValueKind.String:
                into->vt = VARENUM.VT_BSTR;
                into->data.bstrVal = new BSTR(value.GetString()!);
                break;
            case JsonValueKind.True or JsonValueKind.False:
                into->vt = VARENUM.VT_BOOL;
                into->data.boolVal = value.GetBoolean();
                break;
            case JsonValueKind.Number when value.TryGetInt32(out int whole):
                into->vt = VARENUM.VT_I4;
                into->data.lVal = whole;
                break;
            case JsonValueKind.Number:
                into->vt = VARENUM.VT_R8;
                into->data.dblVal = value.GetDouble();
                break;
            default:
                Win32.Failures.Tell("a list or an object a page's script gives is not handed to the program");
                break;
        }
    }

    /// <summary>What a program hands a script, in the script's order: COM has the last first.</summary>
    public static unsafe string Arguments(DISPPARAMS* given) =>
        string.Join(',', Enumerable.Range(0, (int)given->cArgs).Select(at => Written(given->rgvarg[given->cArgs - 1 - at].ToObject())));
}

/// <summary>Names as COM has them of an object: each a number, known again when it is called.</summary>
internal sealed unsafe class Names
{
    private readonly List<string> all = [];

    public string? this[int number] => number > 0 && number <= all.Count ? all[number - 1] : null;

    /// <summary>The number of the first name asked for, where the object has it.</summary>
    public HRESULT Of(PWSTR* names, uint count, int* numbers, Func<string, bool> isThere)
    {
        const int Unknown = -1;
        for (int i = 0; i < count; i++)
        {
            numbers[i] = Unknown;
        }
        string name = names[0].ToString()!;
        if (count != 1 || !isThere(name))
        {
            return HRESULT.DISP_E_UNKNOWNNAME;
        }
        if (!all.Contains(name))
        {
            all.Add(name);
        }
        numbers[0] = all.IndexOf(name) + 1;
        return HRESULT.S_OK;
    }
}
