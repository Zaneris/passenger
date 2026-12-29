#!/usr/bin/env python3
"""Builds the package's linker, LLVM's lld-link, from the sources of LLVM's own release: for the processor of the Windows machine it
runs on, by Microsoft's compiler, with its C++ runtime inside. Two files are ours (main.cpp and WithoutLto.cpp, which say what for),
each in the place of one of lld's, and the build files that name those are changed to match; all else is as LLVM released it.

    build.py SOURCES.tar.xz WORK OUT
    build.py --address

WORK is made, and may be left for a next run; OUT gets lld-link.exe and the licences of what is in it.
"""
import argparse
import glob
import hashlib
import os
import platform
import shutil
import subprocess
import sys
import tarfile

sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")

VERSION = "23.1.8"
SHA256 = "3c29e3e3f31b01df916fabbbf3590bb1901e6e88f96daa1891f9722a33916433"
HERE = os.path.dirname(os.path.abspath(__file__))

# What of LLVM's lld needs to be built, of a release that holds much else.
PARTS = ("lld/", "llvm/", "cmake/", "third-party/", "libc/")

EDITED = "# Changed for the package Passenger.AotLinker (build.py): built without LLVM's optimizer.\n"


def unpacked(archive, work):
    with open(archive, "rb") as read:
        found = hashlib.file_digest(read, "sha256").hexdigest() if hasattr(hashlib, "file_digest") else hashlib.sha256(read.read()).hexdigest()
    if found != SHA256:
        sys.exit(f"{archive} is not LLVM {VERSION}'s: its SHA-256 is {found}")
    folder = os.path.join(work, "source")
    if os.path.exists(os.path.join(folder, "whole")):
        return folder
    top = f"llvm-project-{VERSION}.src/"
    with tarfile.open(archive) as held:
        for member in held:
            name = member.name[len(top):]
            # Its tests hold names and links Windows refuses, and nothing the build reads.
            if member.name.startswith(top) and name.startswith(PARTS) and "/test/" not in name and member.isfile():
                to = os.path.join(folder, *name.split("/"))
                os.makedirs(os.path.dirname(to), exist_ok=True)
                with held.extractfile(member) as read, open(to, "wb") as write:
                    shutil.copyfileobj(read, write)
    open(os.path.join(folder, "whole"), "w").close()
    return folder


def removed(path):
    if os.path.exists(path):
        os.remove(path)


def changed(source):
    tool = os.path.join(source, "lld", "tools", "lld")
    for name in ("CMakeLists.txt", "main.cpp"):
        shutil.copy(os.path.join(HERE, name), tool)
    # LLVM's build refuses a folder with a source file that nothing of it is made from.
    removed(os.path.join(tool, "lld.cpp"))
    shutil.copy(os.path.join(HERE, "WithoutLto.cpp"), os.path.join(source, "lld", "COFF"))
    removed(os.path.join(source, "lld", "COFF", "LTO.cpp"))
    # The optimizer's libraries go with it, which are most of what would be compiled.
    edited(os.path.join(source, "lld", "COFF", "CMakeLists.txt"), {"LTO.cpp": "WithoutLto.cpp", "DTLTO": None, "LTO": None, "Passes": None})
    edited(os.path.join(source, "lld", "Common", "CMakeLists.txt"), {"Codegen": None, "Target": None})


def edited(path, lines):
    """A build file with each of these lines another, or none; one edited before is left."""
    with open(path, encoding="utf-8") as read:
        text = read.read()
    if EDITED in text:
        return
    for was, now in lines.items():
        if text.count(f"  {was}\n") != 1:
            sys.exit(f"{path} no longer names {was} once: look at what took its place")
        text = text.replace(f"  {was}\n", f"  {now}\n" if now else "")
    with open(path, "w", encoding="utf-8", newline="\n") as write:
        write.write(EDITED + text)


def environment():
    """Microsoft's compiler for this machine's own processor, as its vcvarsall sets it up."""
    found = sorted(glob.glob(r"C:\Program Files*\Microsoft Visual Studio\*\*\VC\Auxiliary\Build\vcvarsall.bat"))
    if not found:
        sys.exit("Microsoft's C++ compiler is needed to build LLVM, and is not here")
    processor = "arm64" if platform.machine().lower() == "arm64" else "amd64"
    said = subprocess.run(f'call "{found[-1]}" {processor} >nul && set', shell=True, capture_output=True, text=True, encoding="utf-8", errors="replace", check=True)
    variables = dict(line.split("=", 1) for line in said.stdout.splitlines() if "=" in line and not line.startswith("="))
    beside = glob.glob(os.path.join(os.path.dirname(found[-1]), r"..\..\..\Common7\IDE\CommonExtensions\Microsoft\CMake\Ninja"))
    path = next(name for name in variables if name.upper() == "PATH")
    variables[path] = os.pathsep.join([variables[path], *beside])
    return variables


def licences(source):
    """LLVM's licence, and those of the parts of others' in it that the linker has."""
    support = os.path.join(source, "llvm", "lib", "Support")
    said = [("LLVM and lld", read_text(os.path.join(source, "lld", "LICENSE.TXT")))]
    for name, file in (("The regular expressions of LLVM", "COPYRIGHT.regex"), ("BLAKE3", os.path.join("BLAKE3", "LICENSE"))):
        said.append((name, read_text(os.path.join(support, file))))
    # These stand at the head of the files themselves.
    for name, file in (("xxHash", "xxhash.cpp"), ("Unicode's conversions", "ConvertUTF.cpp")):
        text = read_text(os.path.join(support, file))
        start = text.index("/*", text.index("Copyright") - 600 if text.index("Copyright") > 600 else 0)
        said.append((name, text[start:text.index("*/", text.index("Copyright")) + 2]))
    return "\n\n".join(f"{'=' * 78}\n{name}\n{'=' * 78}\n\n{text.strip()}" for name, text in said) + "\n"


def read_text(path):
    with open(path, encoding="utf-8") as read:
        return read.read()


class Address(argparse.Action):
    def __call__(self, parser, *_):
        print(f"https://github.com/llvm/llvm-project/releases/download/llvmorg-{VERSION}/llvm-project-{VERSION}.src.tar.xz")
        parser.exit()


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--address", action=Address, nargs=0, help="where LLVM's release has the sources, and nothing else")
    parser.add_argument("sources")
    parser.add_argument("work")
    parser.add_argument("out")
    asked = parser.parse_args()
    if sys.platform != "win32":
        sys.exit("Built on Windows alone, for the machine's own processor")
    work = os.path.abspath(asked.work)
    source = unpacked(asked.sources, work)
    changed(source)
    build, variables = os.path.join(work, "build"), environment()
    cmake = shutil.which("cmake", path=next(v for k, v in variables.items() if k.upper() == "PATH")) or sys.exit("No cmake found")
    # Optimized for its size, each function apart so that the linker leaves out what nothing calls.
    options = {
        "CMAKE_BUILD_TYPE": "MinSizeRel", "CMAKE_CXX_FLAGS_MINSIZEREL": "/O1 /Ob2 /Gy /Gw /DNDEBUG", "CMAKE_C_FLAGS_MINSIZEREL": "/O1 /Ob2 /Gy /Gw /DNDEBUG",
        "CMAKE_EXE_LINKER_FLAGS_MINSIZEREL": "/OPT:REF /OPT:ICF /INCREMENTAL:NO", "CMAKE_MSVC_RUNTIME_LIBRARY": "MultiThreaded",
        "CMAKE_C_COMPILER": "cl", "CMAKE_CXX_COMPILER": "cl",
        "LLVM_ENABLE_PROJECTS": "lld", "LLVM_TARGETS_TO_BUILD": "", "LLVM_ENABLE_ASSERTIONS": "OFF",
        "LLVM_ENABLE_ZLIB": "OFF", "LLVM_ENABLE_ZSTD": "OFF", "LLVM_ENABLE_LIBXML2": "OFF", "LLVM_ENABLE_LIBEDIT": "OFF", "LLVM_ENABLE_DIA_SDK": "OFF",
        "LLVM_INCLUDE_TESTS": "OFF", "LLVM_INCLUDE_BENCHMARKS": "OFF", "LLVM_INCLUDE_EXAMPLES": "OFF", "LLVM_INCLUDE_DOCS": "OFF", "LLVM_ENABLE_PLUGINS": "OFF",
        "LLVM_APPEND_VC_REV": "OFF", "LLD_BUILD_TOOLS": "ON",
    }
    subprocess.run([cmake, "-G", "Ninja", "-S", os.path.join(source, "llvm"), "-B", build, *(f"-D{k}={v}" for k, v in options.items())], env=variables, check=True)
    subprocess.run([cmake, "--build", build, "--target", "lld-link"], env=variables, check=True)
    os.makedirs(asked.out, exist_ok=True)
    shutil.copy(os.path.join(build, "bin", "lld-link.exe"), asked.out)
    with open(os.path.join(asked.out, "LLVM-LICENSE.txt"), "w", encoding="utf-8", newline="\n") as write:
        write.write(licences(source))


if __name__ == "__main__":
    main()
