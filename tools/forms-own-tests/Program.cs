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
            if (args is ["--declared"])
            {
                foreach (string test in Declared())
                {
                    Console.WriteLine(test);
                }
                return 0;
            }
            // As their runtimeconfig.template.json has it: the host that runs this off Windows has one of its own.
            AppContext.SetSwitch("TestSwitch.LocalAppContext.DisableCaching", isEnabled: true);
            return Xunit.Runner.InProc.SystemConsole.ConsoleRunner.Run(args).GetAwaiter().GetResult();

            // Every test there is, by the code and not by what xunit finds: one whose values can't be made on a system may never come up there.
            static IEnumerable<string> Declared() =>
                from type in typeof(Program).Assembly.GetTypes()
                where type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false } && (type.IsPublic || type.IsNestedPublic) && !IsLeftOut(type)
                from method in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy)
                where method.GetCustomAttributes().Any(each => each is Xunit.v3.IFactAttribute) && !IsLeftOut(method)
                select $"{type.FullName}.{method.Name}";

            static bool IsLeftOut(MemberInfo of) => of.GetCustomAttributes().OfType<Xunit.v3.ITraitAttribute>().SelectMany(each => each.GetTraits())
                .Contains(new(Microsoft.DotNet.XUnitExtensions.XunitConstants.Category, Microsoft.DotNet.XUnitExtensions.XunitConstants.Failing));

            static object? Done(Task task)
            {
                task.GetAwaiter().GetResult();
                return null;
            }
        }
    }
}
