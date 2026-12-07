using Passenger.Core;

namespace Passenger.App;

/// <summary>An exception that ends Passenger, from its start on (in <c>App.Initialize</c>, a font or a theme failing before
/// the log's handlers are in, or later), kept in the log folder's <c>crash.log</c> beside <c>passenger.log</c>: standard
/// error, where the runtime says it, is nowhere a start from the Dock, the Start menu or an application menu shows. The
/// log has it once, from the run it ended; the next start with a window lists it once among the IDE's errors, said in the
/// status bar, and removes the file.</summary>
public static class CrashFile
{
    public const string Name = "crash.log";

    public static string PathOf => Path.Combine(IdeLog.Folder, Name);

    private static int watching;

    /// <summary>Keeps every exception that would end the process from here on, on whichever thread it comes, by one handler
    /// however often asked.</summary>
    public static void Watch()
    {
        if (Interlocked.Exchange(ref watching, 1) == 0)
        {
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Keep(e.ExceptionObject);
        }
    }

    /// <summary>An exception ending the process, in crash.log for the next start to say and in the log, masked, written
    /// now: the process ends as the handler returns.</summary>
    private static void Keep(object thrown)
    {
        string path = PathOf;
        try
        {
            Containers.OwnFiles.Made(IdeLog.Folder);
            Containers.OwnFiles.Write(path, CrashText.Of(thrown, DateTime.Now, Environment.ProcessId, Product.Named));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"passenger: what ended Passenger could not be kept in {path}: {error.Message}");
        }
        IdeErrors.Write($"Fatal: {IdeErrors.Masked(thrown.ToString() ?? string.Empty)}");
        IdeErrors.Flush();
    }

    /// <summary>The crash kept since the last start, said once (<see cref="IdeErrors.Recall"/>), masked as every IDE error is,
    /// and its file removed, the log keeping its text from the run it ended.</summary>
    public static Task SayLastAsync() => BackgroundWork.Run(() =>
    {
        string path = PathOf;
        if (!File.Exists(path))
        {
            return;
        }
        try
        {
            DateTime written = File.GetLastWriteTime(path);
            string text = IdeErrors.Masked(File.ReadAllText(path));
            File.Delete(path);
            if (CrashText.Read(text, written) is { } crash)
            {
                IdeErrors.Recall(new IdeError(crash.At, crash.Kind, crash.Message.English, crash.Details) { Worded = crash.Message, EndedRun = true });
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"The crash kept in {path} could not be read: {error.Message}");
        }
    });
}
