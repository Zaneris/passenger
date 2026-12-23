using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Avalonia.Automation.Peers;
using Avalonia.Platform;
using Passenger.Core;

namespace Passenger.Editor.UiAutomation
{
    /// <summary>Avalonia's peer for a native window within its own, which its Windows bridge hands UI Automation as that
    /// window's element, saying it has no parent. The bridge's element names its peer's parent and nothing beside it, and UI
    /// Automation asks for what is beside an element whoever names its parent: named by <see cref="UiaTextElement"/> alone,
    /// what stands before and after the view is found too. Avalonia keeps the peer internal, so the class is derived from it
    /// as the first is made (held by UiaTextTests).</summary>
    internal static class UiaWindowPeer
    {
        private const string Avalonias = "Avalonia.Controls.Automation.Peers.InteropAutomationPeer";

        private static readonly ConstructorInfo? Derived = Derive();

        /// <summary>Whether Avalonia has such a peer.</summary>
        public static bool IsThere => Derived is not null;

        /// <summary>The peer for the window of Windows' own that holds the window <paramref name="inner"/>; null where Avalonia
        /// has no such peer.</summary>
        public static AutomationPeer? Over(nint inner) => (AutomationPeer?)Derived?.Invoke([new PlatformHandle(inner, "HWND")]);

        /// <summary>The constructor of a class deriving from Avalonia's peer whose GetParentCore answers null; null where
        /// Avalonia's has not the members it takes, which is logged.</summary>
        private static ConstructorInfo? Derive()
        {
            Type[] taken = [typeof(IPlatformHandle)];
            if (typeof(ControlAutomationPeer).Assembly.GetType(Avalonias) is not { } known || known.GetConstructor(taken) is not { } made
                || known.GetMethod("GetParentCore", BindingFlags.Instance | BindingFlags.NonPublic, []) is not { } parent)
            {
                PassengerLog.Write($"Avalonia has no {Avalonias} to derive from, so a screen reader is told only the line the caret is on");
                return null;
            }
            try
            {
                return Derive(known, made, parent, taken);
            }
            catch (TypeLoadException refused)
            {
                PassengerLog.Write($"Avalonia's {Avalonias} can't be derived from, so a screen reader is told only the line the caret is on: {refused.Message}");
                return null;
            }
        }

        private static ConstructorInfo? Derive(Type known, ConstructorInfo made, MethodInfo parent, Type[] taken)
        {
            AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Passenger.Editor.WindowPeer"), AssemblyBuilderAccess.Run);
            assembly.SetCustomAttribute(new CustomAttributeBuilder(typeof(IgnoresAccessChecksToAttribute).GetConstructor([typeof(string)])!, [known.Assembly.GetName().Name!]));
            TypeBuilder type = assembly.DefineDynamicModule("Passenger.Editor.WindowPeer").DefineType("WindowPeer", TypeAttributes.Sealed | TypeAttributes.NotPublic, known);
            ILGenerator making = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, taken).GetILGenerator();
            making.Emit(OpCodes.Ldarg_0);
            making.Emit(OpCodes.Ldarg_1);
            making.Emit(OpCodes.Call, made);
            making.Emit(OpCodes.Ret);
            ILGenerator answering = type.DefineMethod(parent.Name, MethodAttributes.Family | MethodAttributes.Virtual | MethodAttributes.HideBySig, parent.ReturnType, []).GetILGenerator();
            answering.Emit(OpCodes.Ldnull);
            answering.Emit(OpCodes.Ret);
            return type.CreateType().GetConstructor(taken);
        }
    }
}

namespace System.Runtime.CompilerServices
{
    /// <summary>What the runtime reads on an assembly to let it use the internal types of the one named; .NET declares no such
    /// attribute.</summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    internal sealed class IgnoresAccessChecksToAttribute(string assemblyName) : Attribute
    {
        public string AssemblyName { get; } = assemblyName;
    }
}
