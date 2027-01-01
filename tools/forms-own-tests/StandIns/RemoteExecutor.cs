using System.Diagnostics;
using System.Text.Json;

namespace Microsoft.DotNet.RemoteExecutor
{
    public sealed class RemoteInvokeOptions
    {
        public bool CheckExitCode { get; set; } = true;

        public int ExpectedExitCode { get; set; } = RemoteExecutor.SuccessExitCode;

        public int TimeOut { get; set; } = 60_000;

        public Dictionary<string, object> RuntimeConfigurationOptions { get; } = [];

        public ProcessStartInfo StartInfo { get; set; } = new();
    }

    public sealed class RemoteInvokeHandle(Process process, RemoteInvokeOptions options) : IDisposable
    {
        private bool isEnded;

        public int ExitCode
        {
            get
            {
                End();
                return process.ExitCode;
            }
        }

        public Process Process => process;

        public void Dispose()
        {
            End();
            process.Dispose();
        }

        private void End()
        {
            if (isEnded)
            {
                return;
            }
            isEnded = true;
            Task<string> said = process.StandardOutput.ReadToEndAsync(), failed = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(options.TimeOut))
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException($"A test's process of its own took more than {options.TimeOut} ms");
            }
            if (options.CheckExitCode && process.ExitCode != options.ExpectedExitCode)
            {
                throw new InvalidOperationException($"A test's process of its own ended with {process.ExitCode}: {said.Result}{failed.Result}");
            }
        }
    }

    /// <summary>A test in a process of its own, in the place of Microsoft.DotNet.RemoteExecutor's: this program started again as it was itself, which run.py says.</summary>
    public static class RemoteExecutor
    {
        public const int SuccessExitCode = 42;

        /// <summary>What begins a start that is for one method alone.</summary>
        public const string Remote = "--remote";

        private const string Command = "FORMS_OWN_TESTS_COMMAND";

        public static bool IsSupported => true;

        public static RemoteInvokeHandle Invoke(Action method, RemoteInvokeOptions? options = null) => Start(method, [], options);
        public static RemoteInvokeHandle Invoke(Action<string> method, string one, RemoteInvokeOptions? options = null) => Start(method, [one], options);
        public static RemoteInvokeHandle Invoke(Action<string, string> method, string one, string two, RemoteInvokeOptions? options = null) => Start(method, [one, two], options);
        public static RemoteInvokeHandle Invoke(Action<string, string, string> method, string one, string two, string three, RemoteInvokeOptions? options = null) => Start(method, [one, two, three], options);
        public static RemoteInvokeHandle Invoke(Action<string, string, string, string> method, string one, string two, string three, string four, RemoteInvokeOptions? options = null) => Start(method, [one, two, three, four], options);
        public static RemoteInvokeHandle Invoke(Func<int> method, RemoteInvokeOptions? options = null) => Start(method, [], options);
        public static RemoteInvokeHandle Invoke(Func<string, int> method, string one, RemoteInvokeOptions? options = null) => Start(method, [one], options);
        public static RemoteInvokeHandle Invoke(Func<Task> method, RemoteInvokeOptions? options = null) => Start(method, [], options);
        public static RemoteInvokeHandle Invoke(Func<Task<int>> method, RemoteInvokeOptions? options = null) => Start(method, [], options);

        private static RemoteInvokeHandle Start(Delegate method, string[] given, RemoteInvokeOptions? options)
        {
            string[] command = Environment.GetEnvironmentVariable(Command) is { } told ? JsonSerializer.Deserialize<string[]>(told)! : [Environment.ProcessPath!];
            ProcessStartInfo start = new(command[0]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string word in (string[])[.. command[1..], Remote, method.Method.DeclaringType!.FullName!, method.Method.Name, .. given])
            {
                start.ArgumentList.Add(word);
            }
            return new RemoteInvokeHandle(Process.Start(start)!, options ?? new RemoteInvokeOptions());
        }
    }
}
