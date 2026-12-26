using System.Collections.Frozen;

namespace System.Security.Principal;

/// <summary>What a Windows 11 told of the SIDs that are the same everywhere (tests/Debuggees/IdentityConsoleApp, asked wellknown): each kind's own, and the name of
/// its account, null for one that has none there.</summary>
internal static class WellKnown
{
    /// <summary>NT AUTHORITY, and the first number below it of what is of one machine or domain.</summary>
    public const uint Authority = 5, Machines = 21;

    private const uint Builtin = 32;

    private static readonly FrozenDictionary<WellKnownSidType, (SecurityIdentifier Sid, string? Name)> Fixed = new Dictionary<WellKnownSidType, (SecurityIdentifier, string?)>
    {
        [WellKnownSidType.NullSid] = (Sid(0, 0), "NULL SID"),
        [WellKnownSidType.WorldSid] = (Sid(1, 0), "Everyone"),
        [WellKnownSidType.LocalSid] = (Sid(2, 0), "LOCAL"),
        [WellKnownSidType.CreatorOwnerSid] = (Sid(3, 0), "CREATOR OWNER"),
        [WellKnownSidType.CreatorGroupSid] = (Sid(3, 1), "CREATOR GROUP"),
        [WellKnownSidType.CreatorOwnerServerSid] = (Sid(3, 2), "CREATOR OWNER SERVER"),
        [WellKnownSidType.CreatorGroupServerSid] = (Sid(3, 3), "CREATOR GROUP SERVER"),
        [WellKnownSidType.NTAuthoritySid] = (Sid(5), null),
        [WellKnownSidType.DialupSid] = (Sid(5, 1), "NT AUTHORITY\\DIALUP"),
        [WellKnownSidType.NetworkSid] = (Sid(5, 2), "NT AUTHORITY\\NETWORK"),
        [WellKnownSidType.BatchSid] = (Sid(5, 3), "NT AUTHORITY\\BATCH"),
        [WellKnownSidType.InteractiveSid] = (Sid(5, 4), "NT AUTHORITY\\INTERACTIVE"),
        [WellKnownSidType.ServiceSid] = (Sid(5, 6), "NT AUTHORITY\\SERVICE"),
        [WellKnownSidType.AnonymousSid] = (Sid(5, 7), "NT AUTHORITY\\ANONYMOUS LOGON"),
        [WellKnownSidType.ProxySid] = (Sid(5, 8), "NT AUTHORITY\\PROXY"),
        [WellKnownSidType.EnterpriseControllersSid] = (Sid(5, 9), "NT AUTHORITY\\ENTERPRISE DOMAIN CONTROLLERS"),
        [WellKnownSidType.SelfSid] = (Sid(5, 10), "NT AUTHORITY\\SELF"),
        [WellKnownSidType.AuthenticatedUserSid] = (Sid(5, 11), "NT AUTHORITY\\Authenticated Users"),
        [WellKnownSidType.RestrictedCodeSid] = (Sid(5, 12), "NT AUTHORITY\\RESTRICTED"),
        [WellKnownSidType.TerminalServerSid] = (Sid(5, 13), "NT AUTHORITY\\TERMINAL SERVER USER"),
        [WellKnownSidType.RemoteLogonIdSid] = (Sid(5, 14), "NT AUTHORITY\\REMOTE INTERACTIVE LOGON"),
        [WellKnownSidType.LocalSystemSid] = (Sid(5, 18), "NT AUTHORITY\\SYSTEM"),
        [WellKnownSidType.LocalServiceSid] = (Sid(5, 19), "NT AUTHORITY\\LOCAL SERVICE"),
        [WellKnownSidType.NetworkServiceSid] = (Sid(5, 20), "NT AUTHORITY\\NETWORK SERVICE"),
        [WellKnownSidType.BuiltinDomainSid] = (Sid(5, 32), null),
        [WellKnownSidType.BuiltinAdministratorsSid] = (Sid(5, 32, 544), "BUILTIN\\Administrators"),
        [WellKnownSidType.BuiltinUsersSid] = (Sid(5, 32, 545), "BUILTIN\\Users"),
        [WellKnownSidType.BuiltinGuestsSid] = (Sid(5, 32, 546), "BUILTIN\\Guests"),
        [WellKnownSidType.BuiltinPowerUsersSid] = (Sid(5, 32, 547), "BUILTIN\\Power Users"),
        [WellKnownSidType.BuiltinAccountOperatorsSid] = (Sid(5, 32, 548), null),
        [WellKnownSidType.BuiltinSystemOperatorsSid] = (Sid(5, 32, 549), null),
        [WellKnownSidType.BuiltinPrintOperatorsSid] = (Sid(5, 32, 550), null),
        [WellKnownSidType.BuiltinBackupOperatorsSid] = (Sid(5, 32, 551), "BUILTIN\\Backup Operators"),
        [WellKnownSidType.BuiltinReplicatorSid] = (Sid(5, 32, 552), "BUILTIN\\Replicator"),
        [WellKnownSidType.BuiltinPreWindows2000CompatibleAccessSid] = (Sid(5, 32, 554), null),
        [WellKnownSidType.BuiltinRemoteDesktopUsersSid] = (Sid(5, 32, 555), "BUILTIN\\Remote Desktop Users"),
        [WellKnownSidType.BuiltinNetworkConfigurationOperatorsSid] = (Sid(5, 32, 556), "BUILTIN\\Network Configuration Operators"),
        [WellKnownSidType.NtlmAuthenticationSid] = (Sid(5, 64, 10), "NT AUTHORITY\\NTLM Authentication"),
        [WellKnownSidType.DigestAuthenticationSid] = (Sid(5, 64, 21), "NT AUTHORITY\\Digest Authentication"),
        [WellKnownSidType.SChannelAuthenticationSid] = (Sid(5, 64, 14), "NT AUTHORITY\\SChannel Authentication"),
        [WellKnownSidType.ThisOrganizationSid] = (Sid(5, 15), "NT AUTHORITY\\This Organization"),
        [WellKnownSidType.OtherOrganizationSid] = (Sid(5, 1000), "NT AUTHORITY\\Other Organization"),
        [WellKnownSidType.BuiltinIncomingForestTrustBuildersSid] = (Sid(5, 32, 557), null),
        [WellKnownSidType.BuiltinPerformanceMonitoringUsersSid] = (Sid(5, 32, 558), "BUILTIN\\Performance Monitor Users"),
        [WellKnownSidType.BuiltinPerformanceLoggingUsersSid] = (Sid(5, 32, 559), "BUILTIN\\Performance Log Users"),
        [WellKnownSidType.BuiltinAuthorizationAccessSid] = (Sid(5, 32, 560), null),
        [WellKnownSidType.WinBuiltinTerminalServerLicenseServersSid] = (Sid(5, 32, 561), null),
        [WellKnownSidType.WinBuiltinDCOMUsersSid] = (Sid(5, 32, 562), "BUILTIN\\Distributed COM Users"),
        [WellKnownSidType.WinBuiltinIUsersSid] = (Sid(5, 32, 568), "BUILTIN\\IIS_IUSRS"),
        [WellKnownSidType.WinIUserSid] = (Sid(5, 17), "NT AUTHORITY\\IUSR"),
        [WellKnownSidType.WinBuiltinCryptoOperatorsSid] = (Sid(5, 32, 569), "BUILTIN\\Cryptographic Operators"),
        [WellKnownSidType.WinUntrustedLabelSid] = (Sid(16, 0), null),
        [WellKnownSidType.WinLowLabelSid] = (Sid(16, 4096), null),
        [WellKnownSidType.WinMediumLabelSid] = (Sid(16, 8192), null),
        [WellKnownSidType.WinHighLabelSid] = (Sid(16, 12288), null),
        [WellKnownSidType.WinSystemLabelSid] = (Sid(16, 16384), null),
        [WellKnownSidType.WinWriteRestrictedCodeSid] = (Sid(5, 33), "NT AUTHORITY\\WRITE RESTRICTED"),
        [WellKnownSidType.WinCreatorOwnerRightsSid] = (Sid(3, 4), "OWNER RIGHTS"),
        [WellKnownSidType.WinEnterpriseReadonlyControllersSid] = (Sid(5, 22), "NT AUTHORITY\\ENTERPRISE READ-ONLY DOMAIN CONTROLLERS BETA"),
        [WellKnownSidType.WinBuiltinEventLogReadersGroup] = (Sid(5, 32, 573), "BUILTIN\\Event Log Readers"),
        [WellKnownSidType.WinBuiltinCertSvcDComAccessGroup] = (Sid(5, 32, 574), null),
        [WellKnownSidType.WinMediumPlusLabelSid] = (Sid(16, 8448), null),
        [WellKnownSidType.WinConsoleLogonSid] = (Sid(2, 1), "CONSOLE LOGON"),
        [WellKnownSidType.WinThisOrganizationCertificateSid] = (Sid(5, 65, 1), "NT AUTHORITY\\This Organization Certificate"),
        [WellKnownSidType.WinBuiltinAnyPackageSid] = (Sid(15, 2, 1), "APPLICATION PACKAGE AUTHORITY\\ALL APPLICATION PACKAGES"),
        [WellKnownSidType.WinCapabilityInternetClientSid] = (Sid(15, 3, 1), "APPLICATION PACKAGE AUTHORITY\\Your Internet connection"),
        [WellKnownSidType.WinCapabilityInternetClientServerSid] = (Sid(15, 3, 2), "APPLICATION PACKAGE AUTHORITY\\Your Internet connection, including incoming connections from the Internet"),
        [WellKnownSidType.WinCapabilityPrivateNetworkClientServerSid] = (Sid(15, 3, 3), "APPLICATION PACKAGE AUTHORITY\\Your home or work networks"),
        [WellKnownSidType.WinCapabilityPicturesLibrarySid] = (Sid(15, 3, 4), "APPLICATION PACKAGE AUTHORITY\\Your pictures library"),
        [WellKnownSidType.WinCapabilityVideosLibrarySid] = (Sid(15, 3, 5), "APPLICATION PACKAGE AUTHORITY\\Your videos library"),
        [WellKnownSidType.WinCapabilityMusicLibrarySid] = (Sid(15, 3, 6), "APPLICATION PACKAGE AUTHORITY\\Your music library"),
        [WellKnownSidType.WinCapabilityDocumentsLibrarySid] = (Sid(15, 3, 7), "APPLICATION PACKAGE AUTHORITY\\Your documents library"),
        [WellKnownSidType.WinCapabilitySharedUserCertificatesSid] = (Sid(15, 3, 9), "APPLICATION PACKAGE AUTHORITY\\Software and hardware certificates or a smart card"),
        [WellKnownSidType.WinCapabilityEnterpriseAuthenticationSid] = (Sid(15, 3, 8), "APPLICATION PACKAGE AUTHORITY\\Your Windows credentials"),
        [WellKnownSidType.WinCapabilityRemovableStorageSid] = (Sid(15, 3, 10), "APPLICATION PACKAGE AUTHORITY\\Removable storage"),
    }.ToFrozenDictionary();

    /// <summary>Those that are below a machine's or a domain's own.</summary>
    private static readonly FrozenDictionary<WellKnownSidType, uint> Accounts = new Dictionary<WellKnownSidType, uint>
    {
        [WellKnownSidType.AccountAdministratorSid] = 500,
        [WellKnownSidType.AccountGuestSid] = 501,
        [WellKnownSidType.AccountKrbtgtSid] = 502,
        [WellKnownSidType.AccountDomainAdminsSid] = 512,
        [WellKnownSidType.AccountDomainUsersSid] = 513,
        [WellKnownSidType.AccountDomainGuestsSid] = 514,
        [WellKnownSidType.AccountComputersSid] = 515,
        [WellKnownSidType.AccountControllersSid] = 516,
        [WellKnownSidType.AccountCertAdminsSid] = 517,
        [WellKnownSidType.AccountSchemaAdminsSid] = 518,
        [WellKnownSidType.AccountEnterpriseAdminsSid] = 519,
        [WellKnownSidType.AccountPolicyAdminsSid] = 520,
        [WellKnownSidType.AccountRasAndIasServersSid] = 553,
        [WellKnownSidType.WinCacheablePrincipalsGroupSid] = 571,
        [WellKnownSidType.WinNonCacheablePrincipalsGroupSid] = 572,
        [WellKnownSidType.WinAccountReadonlyControllersSid] = 521,
        [WellKnownSidType.WinNewEnterpriseReadonlyControllersSid] = 498,
    }.ToFrozenDictionary();

    /// <summary>The names no kind has a number for, which the person's groups have.</summary>
    private static readonly (SecurityIdentifier Sid, string Name) LocalAccount = (Sid(Authority, 113), "NT AUTHORITY\\Local account");

    /// <summary>Two letters a SID may be written by, for those of one meaning on every machine (Microsoft's "SID strings").</summary>
    private static readonly FrozenDictionary<string, SecurityIdentifier> Letters = new Dictionary<string, SecurityIdentifier>(StringComparer.OrdinalIgnoreCase)
    {
        ["AC"] = Sid(15, 2, 1), ["AN"] = Sid(Authority, 7), ["AO"] = Sid(Authority, Builtin, 548), ["AU"] = Sid(Authority, 11), ["BA"] = Sid(Authority, Builtin, 544), ["BG"] = Sid(Authority, Builtin, 546),
        ["BO"] = Sid(Authority, Builtin, 551), ["BU"] = Sid(Authority, Builtin, 545), ["CG"] = Sid(3, 1), ["CO"] = Sid(3, 0), ["CY"] = Sid(Authority, Builtin, 569), ["ED"] = Sid(Authority, 9), ["HI"] = Sid(16, 12288),
        ["IS"] = Sid(Authority, Builtin, 568), ["IU"] = Sid(Authority, 4), ["LS"] = Sid(Authority, 19), ["LU"] = Sid(Authority, Builtin, 559), ["LW"] = Sid(16, 4096), ["ME"] = Sid(16, 8192), ["MU"] = Sid(Authority, Builtin, 558),
        ["NO"] = Sid(Authority, Builtin, 556), ["NS"] = Sid(Authority, 20), ["NU"] = Sid(Authority, 2), ["OW"] = Sid(3, 4), ["PO"] = Sid(Authority, Builtin, 550), ["PS"] = Sid(Authority, 10), ["PU"] = Sid(Authority, Builtin, 547),
        ["RC"] = Sid(Authority, 12), ["RD"] = Sid(Authority, Builtin, 555), ["RE"] = Sid(Authority, Builtin, 552), ["RU"] = Sid(Authority, Builtin, 554), ["SI"] = Sid(16, 16384), ["SO"] = Sid(Authority, Builtin, 549),
        ["SU"] = Sid(Authority, 6), ["SY"] = Sid(Authority, 18), ["WD"] = Sid(1, 0),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static SecurityIdentifier? OfLetters(string letters) => Letters.GetValueOrDefault(letters);

    /// <summary>A kind's own SID, or the one it has below a machine's.</summary>
    public static SecurityIdentifier Of(WellKnownSidType kind, SecurityIdentifier? domain)
    {
        if (Fixed.TryGetValue(kind, out (SecurityIdentifier Sid, string? Name) known))
        {
            return known.Sid;
        }
        if (!Accounts.TryGetValue(kind, out uint account))
        {
            throw new ArgumentException($"{kind} has no SID of its own.", "sidType");
        }
        // The later kinds are refused as Windows itself refuses them.
        return domain?.AccountDomainSid?.Below(account) ?? throw (domain is null && kind <= WellKnownSidType.MaxDefined ? new ArgumentNullException("domainSid", $"{kind} is of a machine or a domain, whose SID it takes.") : new ArgumentException($"{kind} is of a machine or a domain, whose SID it takes.", "domainSid"));
    }

    public static bool Is(SecurityIdentifier sid, WellKnownSidType kind) => Fixed.TryGetValue(kind, out (SecurityIdentifier Sid, string? Name) known) ? known.Sid == sid : Accounts.TryGetValue(kind, out uint account) && sid.Account == account;

    public static string? NameOf(SecurityIdentifier sid) => sid == LocalAccount.Sid ? LocalAccount.Name : Fixed.Values.FirstOrDefault(each => each.Sid == sid).Name;

    /// <summary>One by its name, whole or without what is before the backslash, in any letter case.</summary>
    public static SecurityIdentifier? SidOf(string name) => Fixed.Values.Append(LocalAccount).FirstOrDefault(each => each.Name is { } whole && (whole.Equals(name, StringComparison.OrdinalIgnoreCase) || whole[(whole.LastIndexOf('\\') + 1)..].Equals(name, StringComparison.OrdinalIgnoreCase))).Sid;

    /// <summary>One of the groups every machine has.</summary>
    public static SecurityIdentifier Group(int number) => Sid(Authority, Builtin, (uint)number);

    private static SecurityIdentifier Sid(uint authority, params uint[] parts) => new(authority, parts);
}
