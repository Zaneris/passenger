using System.Reflection;
using Microsoft.VisualBasic;
using Passenger.WindowsForms;

namespace Passenger.UnitTests.Forms;

/// <summary>What Passenger.WindowsForms takes of .NET's own Visual Basic that .NET promises no one, the file behind a number: without
/// it InputString is refused on macOS, and what an app writes by a number ends its lines as the system does, where its own Input takes no such end.</summary>
public sealed class VisualBasicNumbersTests
{
    [Fact]
    public void NETs_Visual_Basic_still_has_the_file_behind_a_number_its_reading_and_its_writer()
    {
        const BindingFlags Own = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        MethodInfo? found = typeof(FileSystem).GetMethod("GetChannelObj", Own | BindingFlags.Static, [typeof(Assembly), typeof(int)]);
        Assert.True(found is not null, $"FileSystem.GetChannelObj is gone from {typeof(FileSystem).Assembly.FullName}, so VisualBasicNumbers reaches no file");
        Assert.Equal("Microsoft.VisualBasic.CompilerServices.VB6File", found.ReturnType.FullName);
        Assert.True(found.ReturnType.GetMethod("InputString", Own | BindingFlags.Instance, [typeof(int)])?.ReturnType == typeof(string),
            $"VB6File.InputString is gone from {typeof(FileSystem).Assembly.FullName}, so VisualBasicNumbers.InputString is refused on macOS");
        Assert.True(found.ReturnType.GetField("m_sw", Own | BindingFlags.Instance)?.FieldType == typeof(StreamWriter),
            $"VB6File.m_sw is gone from {typeof(FileSystem).Assembly.FullName}, so lines written by a file's number end as the system's");
    }

    /// <summary>As Visual Basic refuses it, before any file is asked for.</summary>
    [Fact]
    public void A_count_of_letters_that_cannot_be_is_refused() => Cases.Each<int>([-1, int.MaxValue], count => Assert.Throws<ArgumentException>(() => VisualBasicNumbers.InputString(1, count)));
}
