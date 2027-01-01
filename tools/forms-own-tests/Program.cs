using System.Reflection;

namespace Passenger.FormsOwnTests
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args is [Microsoft.DotNet.RemoteExecutor.RemoteExecutor.Remote, string type, string method, .. string[] given])
            {
                Type declares = typeof(Program).Assembly.GetType(type, throwOnError: true)!;
                MethodInfo runs = declares.GetMethod(method, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
                object? answer = runs.Invoke(runs.IsStatic ? null : Activator.CreateInstance(declares, nonPublic: true), [.. given]);
                answer = answer is Task<int> counted ? counted.GetAwaiter().GetResult() : answer is Task task ? Done(task) : answer;
                return answer is int code ? code : Microsoft.DotNet.RemoteExecutor.RemoteExecutor.SuccessExitCode;
            }
            if (args is [Apart.Asked, .. string[] rest])
            {
                Apart.Begin();
                args = rest;
            }
            // As their runtimeconfig.template.json has it: the host that runs this off Windows has one of its own.
            AppContext.SetSwitch("TestSwitch.LocalAppContext.DisableCaching", isEnabled: true);
            return Xunit.Runner.InProc.SystemConsole.ConsoleRunner.Run(args).GetAwaiter().GetResult();

            static object? Done(Task task)
            {
                task.GetAwaiter().GetResult();
                return null;
            }
        }
    }
}
