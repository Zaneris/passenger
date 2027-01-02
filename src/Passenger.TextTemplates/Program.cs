using System.Text;
using System.Text.Json;
using Passenger.Core;
using Passenger.Workspace.CustomTools;

namespace Passenger.TextTemplates;

/// <summary>One template's run: asked on standard input, answered on standard output, over once it has answered. What the template itself
/// writes to its console is no answer, so it goes to the errors.</summary>
public static class Program
{
    public static async Task<int> Main()
    {
        HelperTemporary.Take();
        UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);
        Console.InputEncoding = utf8;
        PassengerLog.Install(Console.Error.WriteLine, static error => Console.Error.WriteLine(error), static said => said);
        await using StreamWriter answers = new(StandardOutput.Take(StandardOutput.Unnamed), utf8);
        if (JsonSerializer.Deserialize<TemplateAsk>(await Console.In.ReadToEndAsync()) is not { } ask)
        {
            return 1;
        }
        Compiler.TakeFrom(ask.Compiler);
        await answers.WriteAsync(JsonSerializer.Serialize(TemplateRun.Of(ask)));
        return 0;
    }
}
