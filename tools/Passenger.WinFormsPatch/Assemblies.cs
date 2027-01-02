using Mono.Cecil;
using Mono.Cecil.Cil;
using Passenger.WindowsForms.Build;

namespace Passenger.WinFormsPatch;

/// <summary>Writes Microsoft's Windows Forms assemblies (MIT), and the two of .NET's own that its Windows build alone has, again as
/// IL alone for any processor, changed in six places: GDI+'s calls, which refuse to be made off Windows, take the check for
/// Windows as passed; a call marked to keep the garbage collector from running meanwhile is no longer, as it reaches managed
/// code here; and a double buffer asks for no pointer to its pixels, which nothing reads, so it may be drawn at the screen's
/// own scale; what was given to who reads the screen is let go of once its control is, which is asked of Windows 8 and later; a menu's keys are written by Passenger.WindowsForms' Shortcuts, as a Mac writes them there; and the calls an app's own build has go through Passenger.WindowsForms (<see cref="AppEdit"/>) do so here, so a
/// path written for Windows is found by a picture, a dialog or My.Computer too. A change that finds nothing to change fails the build, as the assembly is then no longer what it was made for.</summary>
public static class Assemblies
{
    private const string GdiPlus = "System.Private.Windows.GdiPlus.dll", Drawing = "System.Drawing.Common.dll", Forms = "System.Windows.Forms.dll", Core = "System.Private.Windows.Core.dll";

    public static void Write(string into, string helpers, IReadOnlyList<string> files)
    {
        Directory.CreateDirectory(into);
        using DefaultAssemblyResolver resolver = new();
        foreach (string folder in files.Select(file => Path.GetDirectoryName(Path.GetFullPath(file))!).Distinct())
        {
            resolver.AddSearchDirectory(folder);
        }
        (int released, HashSet<string> through) = (0, []);
        foreach (string file in files)
        {
            if (!File.Exists(file))
            {
                throw new PatchException($"{file} is not there: the Windows Desktop runtime's package has changed its layout");
            }
            using ModuleDefinition module = ModuleDefinition.ReadModule(file, new ReaderParameters { ReadingMode = ReadingMode.Immediate, AssemblyResolver = resolver });
            switch (Path.GetFileName(file))
            {
                case GdiPlus:
                    PassCheck(module, file);
                    break;
                case Drawing:
                    AskNoPixels(module, file);
                    break;
                case Core:
                    LetGo(module, file);
                    break;
                case Forms:
                    ShowKeys(module, helpers, file);
                    break;
            }
            released += Release(module);
            module.Attributes = ModuleAttributes.ILOnly;
            module.Architecture = TargetArchitecture.I386;
            string path = Path.Combine(into, Path.GetFileName(file));
            string written = $"{path}.{Guid.NewGuid():N}.tmp";
            module.Write(written);
            if (AppEdit.Make(written, path, helpers, starts: false) is not null)
            {
                through.Add(Path.GetFileName(file));
                File.Delete(written);
                continue;
            }
            File.Move(written, path, overwrite: true);
        }
        if (!through.IsSupersetOf([Drawing, Forms]))
        {
            throw new PatchException($"no call of {Drawing}'s or {Forms}'s goes through {helpers}, which their paths are to");
        }
        if (released == 0)
        {
            throw new PatchException("no call is marked to keep the garbage collector from running: the change that lets them run is no longer needed");
        }
    }

    /// <summary>GDI+'s static constructor asks OperatingSystem.IsWindows once, and throws where it is not.</summary>
    private static void PassCheck(ModuleDefinition module, string file)
    {
        Instruction[] checks =
        [
            .. module.GetTypes().Where(type => type.Name == "PInvokeGdiPlus").SelectMany(type => type.Methods).Where(method => method.IsConstructor && method.IsStatic).SelectMany(method => method.Body.Instructions)
                .Where(instruction => instruction.Operand is MethodReference { Name: "IsWindows" }),
        ];
        if (checks.Length != 1)
        {
            throw new PatchException($"{file}'s PInvokeGdiPlus asks whether this is Windows {checks.Length} times as it starts, not once");
        }
        (checks[0].OpCode, checks[0].Operand) = (OpCodes.Ldc_I4_1, null);
    }

    /// <summary>OsVersion.IsWindows8OrGreater is asked in one matter alone: whether the objects that stand for a control's parts to a screen reader can be taken back (UiaDisconnectProvider), which is answered.</summary>
    private static void LetGo(ModuleDefinition module, string file)
    {
        const string Type = "OsVersion", Method = "IsWindows8OrGreater";
        MethodDefinition[] asked = [.. module.GetTypes().Where(type => type.Name == Type).SelectMany(type => type.Methods).Where(method => method.Name == Method)];
        if (asked is not [{ HasBody: true } one])
        {
            throw new PatchException($"{file} has {asked.Length} of {Type}.{Method}, not one");
        }
        one.Body = new MethodBody(one);
        ILProcessor written = one.Body.GetILProcessor();
        written.Emit(OpCodes.Ldc_I4_1);
        written.Emit(OpCodes.Ret);
    }

    /// <summary>ToolStripMenuItem.ShortcutToText, by which a menu's keys are measured, drawn and told a reader, asks the converter of Keys for them in two places: both ask Shortcuts.Shown instead,
    /// which takes the converter with what that was given.</summary>
    private static void ShowKeys(ModuleDefinition module, string helpers, string file)
    {
        const string Method = "ShortcutToText", Call = "ConvertToString";
        using ModuleDefinition others = ModuleDefinition.ReadModule(helpers);
        MethodReference shown = module.ImportReference(others.GetType("Passenger.WindowsForms.Shortcuts")?.Methods.FirstOrDefault(method => method.Name == "Shown") ?? throw new PatchException($"{helpers} has no Shortcuts.Shown"));
        Instruction[] calls = [.. module.GetTypes().Where(type => type.Name == "ToolStripMenuItem").SelectMany(type => type.Methods).Where(method => method.Name == Method).SelectMany(method => method.Body.Instructions)
            .Where(instruction => instruction.Operand is MethodReference { Name: Call, Parameters.Count: 3 })];
        if (calls.Length != 2)
        {
            throw new PatchException($"{file}'s ToolStripMenuItem.{Method} calls {Call} {calls.Length} times, not twice");
        }
        foreach (Instruction call in calls)
        {
            (call.OpCode, call.Operand) = (OpCodes.Call, shown);
        }
    }

    /// <summary>The calls marked to keep the garbage collector's hold, let go of; how many there were.</summary>
    private static int Release(ModuleDefinition module)
    {
        int released = 0;
        foreach (MethodDefinition call in module.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasPInvokeInfo))
        {
            foreach (CustomAttribute mark in call.CustomAttributes.Where(attribute => attribute.AttributeType.Name == "SuppressGCTransitionAttribute").ToArray())
            {
                call.CustomAttributes.Remove(mark);
                released++;
            }
        }
        return released;
    }

    /// <summary>BufferedGraphicsContext.CreateCompatibleDIB makes its bitmap with a place for the address of its pixels, which it
    /// never reads: null is given in its place.</summary>
    private static void AskNoPixels(ModuleDefinition module, string file)
    {
        const string Method = "CreateCompatibleDIB", Call = "CreateDIBSection";
        MethodDefinition? made = module.GetTypes().Where(type => type.Name == "BufferedGraphicsContext").SelectMany(type => type.Methods).FirstOrDefault(method => method.Name == Method);
        Instruction? call = made?.Body.Instructions.FirstOrDefault(instruction => instruction.Operand is MethodReference { Name: Call });
        Instruction? address = call;
        while (address is not null && !IsAddress(address, made!))
        {
            address = address.Previous;
        }
        if (address is null)
        {
            throw new PatchException($"{file}'s BufferedGraphicsContext.{Method} gives {Call} no address of a local for its pixels");
        }
        // Null as an address: what follows it converts it as it did the local's.
        (address.OpCode, address.Operand) = (OpCodes.Ldc_I4_0, null);

        static bool IsAddress(Instruction instruction, MethodDefinition method) =>
            instruction.OpCode.Code is Code.Ldloca or Code.Ldloca_S && instruction.Operand is VariableDefinition { VariableType.IsPointer: true } && method.Body.Variables.Contains((VariableDefinition)instruction.Operand);
    }
}
