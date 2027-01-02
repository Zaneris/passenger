using System.Text;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.AotReader;

/// <summary>One look's reading (<see cref="AotReading"/>): asked on standard input, answered on standard output, over once it has
/// answered or its asker lets go.</summary>
public static class Program
{
    public static async Task<int> Main()
    {
        HelperTemporary.Take();
        UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);
        Console.InputEncoding = utf8;
        PassengerLog.Install(Console.Error.WriteLine, static error => Console.Error.WriteLine(error), static said => said);
        await using StreamWriter answers = new(StandardOutput.Take(StandardOutput.Unnamed), utf8) { AutoFlush = true };
        return await AotReading.AnswerAsync(Console.In, answers);
    }
}
