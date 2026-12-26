using System.Security.Claims;
using System.Security.Principal;
using Microsoft.VisualBasic.ApplicationServices;
using Microsoft.Win32.SafeHandles;

if (args is ["wellknown"])
{
    // Windows' own table: each kind's number, its SID, one of a machine's, and the name of its account.
    foreach (WellKnownSidType kind in Enum.GetValues<WellKnownSidType>().Distinct())
    {
        Console.WriteLine($"{(int)kind}|{kind}|{Told(() => new SecurityIdentifier(kind, null).Value)}|{Told(() => new SecurityIdentifier(kind, new SecurityIdentifier("S-1-5-21-1-2-3")).Value)}|{Told(() => new SecurityIdentifier(kind, null).Translate(typeof(NTAccount)).Value)}");
    }
    foreach (WindowsIdentity each in new[] { WindowsIdentity.GetCurrent(), WindowsIdentity.GetAnonymous() })
    {
        Console.WriteLine($"{each.Name}|{each.AuthenticationType}|{each.NameClaimType}|{each.RoleClaimType}|{each.Label}|{each.User}|{each.Owner}|{each.ImpersonationLevel}");
        Console.WriteLine(string.Join("\n", each.Claims.Select(claim => $"  {claim.Type}|{claim.Value}|{claim.ValueType}|{claim.Issuer}|{claim.OriginalIssuer}|{string.Join(',', claim.Properties.Select(p => p.Key + "=" + p.Value))}")));
        Console.WriteLine(string.Join("\n", (each.Groups ?? []).Select(group => $"  {group.Value}|{Told(() => group.Translate(typeof(NTAccount)).Value)}")));
    }
    return;
}

string name = $"{Environment.UserDomainName}\\{Environment.UserName}";
AppDomain.CurrentDomain.SetPrincipalPolicy(PrincipalPolicy.WindowsPrincipal);
Say("the thread's from the start", $"{Thread.CurrentPrincipal is WindowsPrincipal} {Thread.CurrentPrincipal?.Identity?.Name == name}");

// Who is signed in, by each way an app asks.
using WindowsIdentity person = WindowsIdentity.GetCurrent();
Say("its name", person.Name == name);
Say("signed in", $"{person.IsAuthenticated} {person.AuthenticationType!.Length > 0} {person.IsAnonymous} {person.IsGuest} {person.IsSystem} {person.ImpersonationLevel}");
Say("its SID", $"{person.User!.Value.StartsWith("S-1-5-21-", StringComparison.Ordinal)} {person.User.IsAccountSid()} {person.User.Value.Split('-').Length} {person.User == WindowsIdentity.GetCurrent().User} {person.User.AccountDomainSid!.Value == person.User.Value[..person.User.Value.LastIndexOf('-')]}");
Say("an account by its SID", person.User.Translate(typeof(NTAccount)).Value == name);
Say("a SID by its account", new NTAccount(name).Translate(typeof(SecurityIdentifier)) == person.User);
Say("by the person's name alone", new NTAccount(Environment.UserName).Translate(typeof(SecurityIdentifier)) == person.User);
Say("in another letter case", new NTAccount(name.ToUpperInvariant()).Translate(typeof(SecurityIdentifier)) == person.User);
Say("its claims", $"{person.FindFirst(ClaimTypes.Name)?.Value == name} {person.FindFirst(ClaimTypes.PrimarySid)?.Value == person.User.Value} {person.HasClaim(ClaimTypes.GroupSid, "S-1-1-0")} {person.NameClaimType == ClaimTypes.Name} {person.RoleClaimType == ClaimTypes.GroupSid} {person.UserClaims.Count() == person.Claims.Count()} {person.DeviceClaims.Count()}");
Say("its groups", $"{person.Groups!.Contains(new SecurityIdentifier(WellKnownSidType.WorldSid, null))} {person.Groups.Contains(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null))} {person.Groups.Contains(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null))} {person.Groups.Contains(person.User)}");
using (WindowsIdentity copy = (WindowsIdentity)person.Clone())
{
    Say("a copy", $"{copy.Name == name} {copy.User == person.User} {copy.IsAuthenticated}");
}
using (WindowsIdentity nobody = WindowsIdentity.GetAnonymous())
{
    Say("nobody", $"[{nobody.Name}] {nobody.IsAuthenticated} {nobody.IsAnonymous} [{nobody.AuthenticationType}] {nobody.User?.Value} {nobody.Groups?.Count}");
}

// What the person may do.
WindowsPrincipal principal = new(person);
Say("a user", $"{principal.IsInRole(WindowsBuiltInRole.User)} {principal.IsInRole((int)WindowsBuiltInRole.User)} {principal.IsInRole(@"BUILTIN\Users")} {principal.IsInRole("Users")} {principal.IsInRole(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null))}");
Say("a guest", $"{principal.IsInRole(WindowsBuiltInRole.Guest)} {principal.IsInRole("no such group")} {principal.IsInRole("Everyone")}");
Say("an administrator, asked alike", new[] { principal.IsInRole(WindowsBuiltInRole.Administrator), principal.IsInRole(@"BUILTIN\Administrators"), principal.IsInRole(new SecurityIdentifier("S-1-5-32-544")) }.Distinct().Count());
Say("by a SID as a name", principal.IsInRole("S-1-1-0"));
Say("the principal", $"{principal.Identity.Name == name} {principal.Identity is WindowsIdentity} {principal.UserClaims.Any()} {principal.HasClaim(ClaimTypes.Name, name)}");
Say("refused", $"{Told(() => new WindowsPrincipal(null!))} {Told(() => principal.IsInRole((SecurityIdentifier)null!))} {Told(() => principal.IsInRole((WindowsBuiltInRole)1))} {Told(() => principal.IsInRole(1))} {Told(() => principal.IsInRole((string)null!))} {Told(() => principal.IsInRole(""))}");
Say("as Windows Forms has it", System.Windows.Forms.SystemInformation.UserDomainName == Environment.UserDomainName && System.Windows.Forms.SystemInformation.UserName == Environment.UserName);
Say("Visual Basic's", $"{new User().Name == name} {new User().IsAuthenticated} {new User().IsInRole(@"BUILTIN\Users")}");

// SIDs themselves.
SecurityIdentifier world = new("S-1-1-0"), admins = new("s-1-5-32-544"), account = new("S-1-5-21-1004336348-1177238915-682003330-512");
byte[] bytes = new byte[account.BinaryLength + 1];
account.GetBinaryForm(bytes, 1);
Say("its bytes", $"{account.BinaryLength} {Convert.ToHexString(bytes)} {new SecurityIdentifier(bytes, 1) == account} {SecurityIdentifier.MinBinaryLength} {SecurityIdentifier.MaxBinaryLength}");
Say("written", $"{admins} {admins.Value} {Told(() => new SecurityIdentifier("S-1-0x5-32").Value)} {Told(() => new SecurityIdentifier("BA").Value)} {Told(() => new SecurityIdentifier("WD"))} {Told(() => new SecurityIdentifier("S-1-0x100000000-1"))} {Told(() => new SecurityIdentifier("S-1-4294967296-1"))}");
Say("compared", $"{Math.Sign(world.CompareTo(admins))} {Math.Sign(admins.CompareTo(account))} {Math.Sign(account.CompareTo(account))} {world.Equals(new SecurityIdentifier("S-1-1-0"))} {world.Equals((object)"S-1-1-0")} {world != admins} {(SecurityIdentifier)null! == null!} {world.GetHashCode() == new SecurityIdentifier("S-1-1-0").GetHashCode()} {Told(() => world.CompareTo(null))}");
Say("an account's", $"{account.IsAccountSid()} {world.IsAccountSid()} {account.AccountDomainSid} {world.AccountDomainSid is null} {account.IsEqualDomainSid(new SecurityIdentifier("S-1-5-21-1004336348-1177238915-682003330-1001"))} {account.IsEqualDomainSid(world)}");
Say("known", $"{admins.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)} {account.IsWellKnown(WellKnownSidType.AccountDomainAdminsSid)} {world.IsWellKnown(WellKnownSidType.LocalSid)}");
Say("into", $"{world.IsValidTargetType(typeof(NTAccount))} {world.IsValidTargetType(typeof(SecurityIdentifier))} {world.IsValidTargetType(typeof(IdentityReference))} {world.IsValidTargetType(typeof(string))}");
Say("not SIDs", string.Join(' ', new Func<object>[] { () => new SecurityIdentifier("S-1"), () => new SecurityIdentifier("person"), () => new SecurityIdentifier(""), () => new SecurityIdentifier((string)null!), () => new SecurityIdentifier(new byte[4], 0), () => new SecurityIdentifier(new byte[12], 0),
    () => new SecurityIdentifier(null!, 0), () => new SecurityIdentifier(bytes, -1), () => new SecurityIdentifier(WellKnownSidType.AccountDomainAdminsSid, null), () => new SecurityIdentifier(WellKnownSidType.LogonIdsSid, null), () => new SecurityIdentifier((WellKnownSidType)999, null) }.Select(Told)));
Say("nobody's", $"{Told(() => account.Translate(typeof(NTAccount)))} {Told(() => world.Translate(typeof(string)))} {Told(() => world.Translate(null!))} {Told(() => new NTAccount("no such person at all").Translate(typeof(SecurityIdentifier)))}");

// Accounts.
Say("accounts", $"{new NTAccount("BUILTIN", "Users").Value} {new NTAccount("a", "b") == new NTAccount("A\\B")} {new NTAccount("a").GetHashCode() == new NTAccount("A").GetHashCode()} {new NTAccount("a").Equals("a")} {Told(() => new NTAccount("", "b").Value)} {new NTAccount("x\\y").IsValidTargetType(typeof(SecurityIdentifier))}");
Say("not accounts", string.Join(' ', new Func<object>[] { () => new NTAccount(""), () => new NTAccount(null!), () => new NTAccount("a", ""), () => new NTAccount("a", null!), () => new NTAccount(new string('a', 513)).Value.Length, () => new NTAccount(new string('a', 256), "b").Value.Length }.Select(Told)));
IdentityReferenceCollection all = [world, admins, new NTAccount("Everyone")];
Say("several", $"{all.Count} {string.Join(',', all.Translate(typeof(SecurityIdentifier)).Select(each => each.Value))} {all.Contains(new SecurityIdentifier("S-1-1-0"))} {all.Remove(world)} {all.Count} {all[0]} {Told(() => { all.Add(null!); return "added"; })} {((ICollection<IdentityReference>)all).IsReadOnly}");
all.Add(account);
Say("several, one nobody's", $"{all.Translate(typeof(NTAccount)).Count} {Told(() => all.Translate(typeof(NTAccount), true))} {Unmapped(all)}");

// Only the process's own is acted as.
Say("acting as oneself", $"{WindowsIdentity.RunImpersonated(SafeAccessTokenHandle.InvalidHandle, () => WindowsIdentity.GetCurrent().Name) == name} {SafeAccessTokenHandle.InvalidHandle.IsInvalid}");
Say("none acted as", $"{WindowsIdentity.GetCurrent(ifImpersonating: true) is null} {WindowsIdentity.GetCurrent(TokenAccessLevels.Query).Name == name}");
Say("a token", $"{Told(() => person.Token == 0 ? "none" : "given")} {Told(() => person.AccessToken.IsInvalid ? "none" : "given")} {Told(() => new WindowsIdentity(0))} {Told(() => new WindowsIdentity("no such person at all"))}");
Say("a file's owner", Told(() => new FileInfo(Environment.ProcessPath!).GetAccessControl().GetOwner(typeof(SecurityIdentifier)) is null));
person.Dispose();
Say("let go of", $"{Told(() => person.Name.Length > 0)} {Told(() => person.User is null)}");

static string Unmapped(IdentityReferenceCollection all)
{
    try
    {
        all.Translate(typeof(NTAccount), true);
        return "none";
    }
    catch (IdentityNotMappedException missing)
    {
        return string.Join(',', missing.UnmappedIdentities.Select(each => each.Value));
    }
}

// What is answered, or by what it is refused.
static string Told(Func<object> asked)
{
    try
    {
        return asked().ToString()!;
    }
    catch (Exception refused) when (refused is SystemException)
    {
        return refused.GetType().Name;
    }
}

static void Say(string what, object said) => Console.WriteLine($"{what}: {said}");
