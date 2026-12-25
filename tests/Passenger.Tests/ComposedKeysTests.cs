using System.Reflection;
using System.Runtime.CompilerServices;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>What stands before the desktop's input method on Linux (<see cref="ComposedKeys"/>), over a stand-in of Avalonia's own interfaces, so it
/// is held on every system: a move of Avalonia's version that renames one fails here and not at a person's dead key.</summary>
[SameOnEverySystem]
public class ComposedKeysTests
{
    [Fact]
    public void Avalonia_keeps_its_input_methods_where_we_look_for_them() => Assert.Null(ComposedKeys.Stand());

    [Fact]
    public async Task An_input_method_is_asked_about_every_key_but_a_letter_composed_already()
    {
        Type factories = Type.GetType("Avalonia.FreeDesktop.IX11InputMethodFactory, Avalonia.FreeDesktop", throwOnError: true)!;
        MethodInfo creates = factories.GetMethod("CreateClient")!;
        Type controls = creates.ReturnType.GetGenericArguments()[1];
        object control = DispatchProxy.Create(controls, typeof(Asked)), factory = DispatchProxy.Create(factories, typeof(Asked));
        Asked heard = (Asked)control;
        ((Asked)factory).Answers = (_, _) => Activator.CreateInstance(creates.ReturnType, null, control);
        heard.Answers = (method, _) => method.Name switch
        {
            "HandleEventAsync" => new ValueTask<bool>(true),
            "get_IsEnabled" => true,
            _ => null,
        };

        object kept = ((ITuple)creates.Invoke(ComposedKeys.Over(factories, factory), [(nint)7])!)[1]!;
        Task<bool> Handled(int keyCode) => ((ValueTask<bool>)controls.GetMethod("HandleEventAsync")!.Invoke(kept, [null, 0xE9, keyCode])!).AsTask();

        Assert.Equal([(nint)7], ((Asked)factory).Heard.Single().With);
        Assert.True(await Handled(26), "The input method is no longer asked about a key a person pressed, so nothing is composed in Chinese or Japanese");
        Assert.False(await Handled(0), "A letter a dead key made is given to the input method, which drops it");
        Assert.True((bool)controls.GetProperty("IsEnabled")!.GetValue(kept)!);
        controls.GetMethod("SetWindowActive")!.Invoke(kept, [true]);
        Assert.Equal(["HandleEventAsync", "get_IsEnabled", "SetWindowActive"], heard.Heard.Select(call => call.Name));
    }

    /// <summary>One of Avalonia's interfaces, answered as a test says, with what it was asked.</summary>
    public class Asked : DispatchProxy
    {
        internal List<(string Name, object?[] With)> Heard { get; } = [];
        internal Func<MethodInfo, object?[], object?> Answers { get; set; } = (_, _) => null;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Heard.Add((targetMethod!.Name, args ?? []));
            return Answers(targetMethod, args ?? []);
        }
    }
}
