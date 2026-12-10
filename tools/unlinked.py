"""What the tools reading or writing a folder a person names share: a file's place below it reached through no symbolic
link (nor a Windows junction), each part of its path asked in turn, and a walk of it that meets none, so no tool reads
or writes outside the folder by a link a checkout or a download carries; a tool meeting one stops, naming it. A recipe
runs python3 -I, which leaves its own folder off the path, so each loads this file by its path, as it loads fetched.py."""
import os
import sys

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")


def linked(path):
    """Whether path is itself a symbolic link or a junction, whatever it leads to."""
    return os.path.islink(path) or getattr(os.path, "isjunction", lambda _: False)(path)


def refuse(tool, link, folder):
    """The tool stopped, naming the link it met in the folder it was given."""
    sys.exit(f"{tool}: {link} is a symbolic link, which {tool} does not follow: it reads and writes only the files of "
             f"{folder}")


def place(tool, folder, *names):
    """The path of names below folder, each a name in the one before, none of them a link; else the tool stops, naming
    the first that is."""
    path = folder
    for name in names:
        if name in ("", os.curdir, os.pardir) or "/" in name or os.sep in name:
            raise ValueError(f"{name!r} is no name of a file or folder in {path}")
        path = os.path.join(path, name)
        if linked(path):
            refuse(tool, path, folder)
    return path


def files(tool, folder, skips=lambda name: False):
    """Every file under folder, folder by folder in order, but those in a folder whose name skips; the tool stops at the
    first link it meets, naming it."""
    for at, folders, names in os.walk(folder):
        folders[:] = sorted(name for name in folders if not skips(name))
        for name in sorted(folders + names):
            if linked(os.path.join(at, name)):
                refuse(tool, os.path.join(at, name), folder)
        for name in sorted(names):
            yield os.path.join(at, name)
