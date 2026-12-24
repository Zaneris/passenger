#!/usr/bin/env python3
"""Writes src/Passenger.Workspace/Conversion/NetFrameworkTypes.<release>.txt, one a .NET release a project may move to: where that
release has each public type of .NET Framework 4.8's that isn't in every project there (tools/Passenger.FrameworkTypes reads
the reference assemblies' metadata). Each file's first line says what it was made from.

The packages are Microsoft's own, MIT licensed, fetched once from nuget.org into artifacts/framework-types/ at the versions
pinned here and only read, never restored nor run. A new .NET is a line of RELEASES; without its file it is not offered.
"""
import importlib.util
import os
import subprocess
import sys
import zipfile

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
_spec = importlib.util.spec_from_file_location("fetched", os.path.join(os.path.dirname(os.path.abspath(__file__)), "fetched.py"))
fetched = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = fetched
_spec.loader.exec_module(fetched)

# Each release by the version its reference assemblies and packages are read at.
RELEASES = {"10": "10.0.16", "11": "11.0.1"}
WCF = "10.1.0"
FRAMEWORK = ("Microsoft.NETFramework.ReferenceAssemblies.net48", "1.0.3")
MODERN = ["Microsoft.NETCore.App.Ref", "Microsoft.WindowsDesktop.App.Ref"]
# The packages with a version of their own, whatever the release.
APART = [
    ("Microsoft.Win32.Registry", "5.0.0"), ("System.Data.DataSetExtensions", "4.5.0"), ("System.Data.SqlClient", "4.9.1"),
    ("System.ServiceModel.Http", WCF), ("System.ServiceModel.NetTcp", WCF), ("System.ServiceModel.Primitives", WCF),
    ("System.ServiceModel.Security", "6.0.0"), ("System.Web.Services.Description", WCF),
]
WITH_RELEASE = [
    "Microsoft.Win32.Registry.AccessControl", "Microsoft.Win32.SystemEvents", "System.CodeDom", "System.ComponentModel.Composition",
    "System.ComponentModel.Composition.Registration", "System.Configuration.ConfigurationManager", "System.Data.Odbc", "System.Data.OleDb",
    "System.Diagnostics.EventLog", "System.Diagnostics.PerformanceCounter", "System.DirectoryServices", "System.DirectoryServices.AccountManagement",
    "System.DirectoryServices.Protocols", "System.Drawing.Common", "System.IO.Ports", "System.Management", "System.Reflection.Context",
    "System.Resources.Extensions", "System.Runtime.Caching", "System.Runtime.Serialization.Formatters", "System.Security.Cryptography.Pkcs",
    "System.Security.Cryptography.ProtectedData", "System.Security.Cryptography.Xml", "System.Security.Permissions",
    "System.ServiceModel.Syndication", "System.ServiceProcess.ServiceController", "System.Speech", "System.Windows.Extensions",
]
WORK = os.path.join(fetched.ROOT, "artifacts", "framework-types")


def unpacked(package, version):
    """The folder a package is unpacked in."""
    name = package.lower()
    folder = os.path.join(WORK, version, name)
    if not os.path.isdir(folder):
        path = fetched.cached(f"https://api.nuget.org/v3-flatcontainer/{name}/{version}/{name}.{version}.nupkg", os.path.join(WORK, f"{name}.{version}.nupkg"))
        with zipfile.ZipFile(path) as whole:
            whole.extractall(folder + ".part")
        os.replace(folder + ".part", folder)
    return folder


def main():
    project = os.path.join(fetched.ROOT, "tools", "Passenger.FrameworkTypes")
    for release, version in RELEASES.items():
        out = os.path.join(fetched.ROOT, "src", "Passenger.Workspace", "Conversion", f"NetFrameworkTypes.{release}.txt")
        packages = [FRAMEWORK, *((name, version) for name in MODERN), *sorted([*APART, *((name, version) for name in WITH_RELEASE)])]
        made = f"Written by tools/framework-types.py (just framework-types) for .NET {release} from " + ", ".join(f"{name} {at}" for name, at in packages)
        folders = [unpacked(*package) for package in packages]
        ended = subprocess.run(["dotnet", "run", "--project", project, "--", out, release, made, *folders], check=False).returncode
        if ended != 0:
            sys.exit(ended)


if __name__ == "__main__":
    main()
