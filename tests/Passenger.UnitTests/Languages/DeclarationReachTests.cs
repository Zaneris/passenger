using Microsoft.CodeAnalysis.CSharp;
using Passenger.Languages.CSharp;

namespace Passenger.UnitTests.Languages;

/// <summary>Where a name declared in C# may be used, read from its file's syntax: in its body, its project, or any that references it.</summary>
public sealed class DeclarationReachTests
{
    [Fact]
    public void A_declared_name_reaches_as_far_as_its_access_and_what_it_stands_in_let_it() => Cases.Each(new (string Holds, string Code, NameReach Reach)[]
    {
        ("a public method", "public class C { public void @M() { } }", NameReach.Everywhere),
        ("a type with no access", "class @C { }", NameReach.Everywhere),
        ("a file's own type", "file class @C { }", NameReach.Project),
        ("a method with no access", "public class C { void @M() { } }", NameReach.Project),
        ("a private field", "public class C { private int a, @b; }", NameReach.Project),
        ("a public member of a private type", "public class C { class D { public void @M() { } } }", NameReach.Project),
        ("a protected member", "public class C { protected void @M() { } }", NameReach.Everywhere),
        ("an interface's member", "public interface I { void @M(); }", NameReach.Everywhere),
        ("a member that implements an interface's by its name", "class C : I { void I.@M() { } }", NameReach.Everywhere),
        ("a property that does", "class C : I { int I.@P => 1; }", NameReach.Everywhere),
        ("a partial type whose access another part may say", "public partial class C { partial class @D { } }", NameReach.Everywhere),
        ("an enum's member", "public enum E { @A }", NameReach.Everywhere),
        ("a public method's parameter, which a call may name", "public class C { public void M(int @a) { } }", NameReach.Everywhere),
        ("a local", "public class C { public void M() { int @a = 1; } }", NameReach.Body),
        ("a lambda's parameter", "public class C { public System.Func<int, int> F = @a => a; }", NameReach.Body),
    }, row =>
    {
        int at = row.Code.IndexOf('@', StringComparison.Ordinal);
        Assert.Equal(row.Reach, DeclarationReach.Of(SafeDeletion.Parse(row.Code.Remove(at, 1), CSharpParseOptions.Default), at));
    }, row => row.Holds);
}
