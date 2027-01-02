using System.ComponentModel;
using System.Windows.Forms;
using Xunit.Sdk;
using Xunit.v3;

namespace Passenger.FormsOwnTests;

/// <summary>A test that runs on a thread of its own, as a window's: an STA one with Windows Forms' way back to it, whose messages are taken until the test is done. In the place of Xunit.StaFact's.</summary>
internal static class UiThread
{
    public static ValueTask<RunSummary> Run<TCase>(TCase test, ExplicitOption explicitOption, IMessageBus bus, object?[] constructorArguments, ExceptionAggregator aggregator, CancellationTokenSource cancel) where TCase : XunitTestCase
    {
        TaskCompletionSource<RunSummary> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread thread = new(() =>
        {
            try
            {
                Apart.Enter();
                WindowsFormsSynchronizationContext.AutoInstall = false;
                using WindowsFormsSynchronizationContext context = new();
                SynchronizationContext.SetSynchronizationContext(context);
                Task<RunSummary> runs = CaseAsync();
                while (!runs.IsCompleted)
                {
                    Application.DoEvents();
                    Thread.Sleep(1);
                }
                SynchronizationContext.SetSynchronizationContext(null);
                done.SetResult(runs.GetAwaiter().GetResult());
            }
            catch (Exception failed)
            {
                done.TrySetException(failed);
            }
        }, maxStackSize: 16 * 1024 * 1024)
        { IsBackground = true };
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }
        thread.Start();
        return new ValueTask<RunSummary>(done.Task);

        async Task<RunSummary> CaseAsync()
        {
            IReadOnlyCollection<IXunitTest> tests = await aggregator.RunAsync(test.CreateTests, []);
            if (aggregator.ToException() is { } unmade)
            {
                // The values it is given can't be made, which is a failure of its own: with no test to run it would be told of by nobody.
                return XunitRunnerHelper.FailTestCases(bus, cancel, [test], unmade);
            }
            return await XunitTestCaseRunner.Instance.Run(test, tests, bus, aggregator, cancel, test.TestCaseDisplayName, test.SkipReason, explicitOption, constructorArguments);
        }
    }
}

internal sealed class UiCase : XunitTestCase, ISelfExecutingXunitTestCase
{
    [Obsolete("For reading one back alone.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public UiCase()
    {
    }

    public UiCase(IXunitTestMethod method, string name, string id, bool isExplicit, Type[]? skips, string? skipReason, Type? skipType, string? skipUnless, string? skipWhen, Dictionary<string, HashSet<string>> traits, object?[]? arguments, string? file, int? line, int? timeout)
        : base(method, name, id, isExplicit, skips, skipReason, skipType, skipUnless, skipWhen, traits, arguments, file, line, timeout)
    {
    }

    public ValueTask<RunSummary> Run(ExplicitOption explicitOption, IMessageBus messageBus, object?[] constructorArguments, ExceptionAggregator aggregator, CancellationTokenSource cancellationTokenSource) =>
        UiThread.Run(this, explicitOption, messageBus, constructorArguments, aggregator, cancellationTokenSource);
}

/// <summary>A theory whose rows are read as it runs.</summary>
internal sealed class UiTheoryCase : XunitDelayEnumeratedTheoryTestCase, ISelfExecutingXunitTestCase
{
    [Obsolete("For reading one back alone.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public UiTheoryCase()
    {
    }

    public UiTheoryCase(IXunitTestMethod method, string name, string id, bool isExplicit, bool skipsWithoutData, Type[]? skips, string? skipReason, Type? skipType, string? skipUnless, string? skipWhen, Dictionary<string, HashSet<string>> traits, string? file, int? line, int? timeout)
        : base(method, name, id, isExplicit, skipsWithoutData, skips, skipReason, skipType, skipUnless, skipWhen, traits, file, line, timeout)
    {
    }

    public ValueTask<RunSummary> Run(ExplicitOption explicitOption, IMessageBus messageBus, object?[] constructorArguments, ExceptionAggregator aggregator, CancellationTokenSource cancellationTokenSource) =>
        UiThread.Run(this, explicitOption, messageBus, constructorArguments, aggregator, cancellationTokenSource);
}

public sealed class UiFactDiscoverer : FactDiscoverer
{
    protected override IXunitTestCase CreateTestCase(ITestFrameworkDiscoveryOptions discoveryOptions, IXunitTestMethod testMethod, IFactAttribute factAttribute)
    {
        var (name, isExplicit, skips, skipReason, skipType, skipUnless, skipWhen, file, line, timeout, id, method) = TestIntrospectionHelper.GetTestCaseDetails(discoveryOptions, testMethod, factAttribute);
        return new UiCase(method, name, id, isExplicit, skips, skipReason, skipType, skipUnless, skipWhen, TestIntrospectionHelper.GetTraits(testMethod, dataRow: null), null, file, line, timeout);
    }
}

public sealed class UiTheoryDiscoverer : TheoryDiscoverer
{
    protected override ValueTask<IReadOnlyCollection<IXunitTestCase>> CreateTestCasesForDataRow(ITestFrameworkDiscoveryOptions discoveryOptions, IXunitTestMethod testMethod, ITheoryAttribute theoryAttribute, ITheoryDataRow dataRow, object?[] testMethodArguments)
    {
        var (name, isExplicit, skips, skipReason, skipType, skipUnless, skipWhen, file, line, timeout, id, method) = TestIntrospectionHelper.GetTestCaseDetailsForTheoryDataRow(discoveryOptions, testMethod, theoryAttribute, dataRow, testMethodArguments);
        return new([new UiCase(method, name, id, isExplicit, skips, skipReason, skipType, skipUnless, skipWhen, TestIntrospectionHelper.GetTraits(testMethod, dataRow), testMethodArguments, file, line, timeout)]);
    }

    protected override ValueTask<IReadOnlyCollection<IXunitTestCase>> CreateTestCasesForTheory(ITestFrameworkDiscoveryOptions discoveryOptions, IXunitTestMethod testMethod, ITheoryAttribute theoryAttribute)
    {
        var (name, isExplicit, skips, skipReason, skipType, skipUnless, skipWhen, file, line, timeout, id, method) = TestIntrospectionHelper.GetTestCaseDetails(discoveryOptions, testMethod, theoryAttribute);
        return new([new UiTheoryCase(method, name, id, isExplicit, theoryAttribute.SkipTestWithoutData, skips, skipReason, skipType, skipUnless, skipWhen, TestIntrospectionHelper.GetTraits(testMethod, dataRow: null), file, line, timeout)]);
    }
}
