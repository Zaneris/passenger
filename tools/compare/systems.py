# What compare.py asks of the system it runs on, one class a system: its processes, what they hold, and the end of what was started. Linux reads /proc,
# Windows asks kernel32 and psapi. The memory is not the same measure on both, so numbers are said per system and never mixed.
import ctypes, glob, json, os, platform, re, signal, subprocess, time


class Linux:
    MEMORY = "Pss and SwapPss"
    SERVER = "/tmp/compared"

    def __init__(self):
        self.tick = os.sysconf("SC_CLK_TCK")
        cpu = re.search(r"model name\s*:\s*(.*)", open("/proc/cpuinfo").read())
        self.machine = f"{cpu.group(1).strip() if cpu else platform.machine()}, {os.cpu_count()} processors, {round(os.sysconf('SC_PAGE_SIZE') * os.sysconf('SC_PHYS_PAGES') / 2**30)} GB"
        self.system = next((l.split("=", 1)[1].strip().strip('"') for l in open("/etc/os-release") if l.startswith("PRETTY_NAME=")), platform.platform())
        self.boot = float(re.search(r"^btime (\d+)", open("/proc/stat").read(), re.M).group(1))

    def load(self):
        return f"{os.getloadavg()[0]:.2f}"

    def processes(self):
        """Every process: id to (parent, processor seconds, when it started)."""
        found = {}
        for path in glob.glob("/proc/[0-9]*/stat"):
            try:
                text = open(path).read()
                parts = text.rsplit(")", 1)[1].split()
                found[int(text.split(" ", 1)[0])] = (int(parts[1]), (int(parts[11]) + int(parts[12])) / self.tick, self.boot + int(parts[19]) / self.tick)
            except (OSError, IndexError):
                pass
        return found

    def lines(self, pids):
        """The command lines of some processes."""
        found = {}
        for pid in pids:
            try:
                found[pid] = open(f"/proc/{pid}/cmdline", "rb").read().replace(b"\0", b" ").decode(errors="replace")
            except OSError:
                pass
        return found

    def held(self, pid):
        """What a process holds now and the most it held at once, in MB."""
        try:
            text = open(f"/proc/{pid}/smaps_rollup").read()
            most = int(re.search(r"VmHWM:\s+(\d+)", open(f"/proc/{pid}/status").read()).group(1))
            return sum(int(v) for v in re.findall(r"^(?:Pss|SwapPss):\s+(\d+) kB", text, re.M)) / 1024, most / 1024
        except (OSError, AttributeError):
            return 0, 0

    def kill(self, pid):
        try:
            os.kill(pid, signal.SIGKILL)
        except OSError:
            pass

    def end_left(self, work, since):
        """Ends what outlived its starter, MSBuild's nodes and the compiler's server: those whose own environment names a state folder only compare.py gives."""
        for path in glob.glob("/proc/[0-9]*/environ"):
            try:
                if f"PASSENGER_SETTINGS={work}/".encode() in open(path, "rb").read():
                    self.kill(int(path.split("/")[2]))
            except OSError:
                pass


class Windows:
    MEMORY = "private bytes"
    # What a build or Passenger leaves running, looked for by name only among what started in the turn now ending, on a runner nobody shares.
    LEAVES = {"dotnet.exe", "msbuild.exe", "vbcscompiler.exe", "passenger.exe", "passenger-helper.exe"}

    def __init__(self):
        from ctypes import wintypes as w
        self.w, self.k = w, ctypes.WinDLL("kernel32", use_last_error=True)

        class Entry(ctypes.Structure):
            _fields_ = [("size", w.DWORD), ("usage", w.DWORD), ("pid", w.DWORD), ("heap", ctypes.c_size_t), ("module", w.DWORD), ("threads", w.DWORD),
                        ("parent", w.DWORD), ("priority", ctypes.c_long), ("flags", w.DWORD), ("name", ctypes.c_wchar * 260)]

        class Counters(ctypes.Structure):
            _fields_ = [("size", w.DWORD), ("faults", w.DWORD)] + [(n, ctypes.c_size_t) for n in
                        ("peak_working", "working", "peak_paged", "paged", "peak_nonpaged", "nonpaged", "pagefile", "peak_pagefile", "private")]

        class Memory(ctypes.Structure):
            _fields_ = [("size", w.DWORD), ("used", w.DWORD)] + [(n, ctypes.c_ulonglong) for n in ("total", "free", "page", "page_free", "virtual", "virtual_free", "extended")]

        self.Entry, self.Counters = Entry, Counters
        k = self.k
        k.CreateToolhelp32Snapshot.restype = w.HANDLE
        k.CreateToolhelp32Snapshot.argtypes = [w.DWORD, w.DWORD]
        k.Process32FirstW.argtypes = k.Process32NextW.argtypes = [w.HANDLE, ctypes.POINTER(Entry)]
        k.OpenProcess.restype = w.HANDLE
        k.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
        k.CloseHandle.argtypes = [w.HANDLE]
        k.GetProcessTimes.argtypes = [w.HANDLE] + [ctypes.POINTER(w.FILETIME)] * 4
        k.K32GetProcessMemoryInfo.argtypes = [w.HANDLE, ctypes.POINTER(Counters), w.DWORD]
        k.TerminateProcess.argtypes = [w.HANDLE, ctypes.c_uint]
        whole = Memory(size=ctypes.sizeof(Memory))
        k.GlobalMemoryStatusEx(ctypes.byref(whole))
        import winreg
        with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r"HARDWARE\DESCRIPTION\System\CentralProcessor\0") as key:
            cpu = winreg.QueryValueEx(key, "ProcessorNameString")[0].strip()
        with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\Microsoft\Windows NT\CurrentVersion") as key:
            self.system = f"{winreg.QueryValueEx(key, 'ProductName')[0]} {winreg.QueryValueEx(key, 'CurrentBuild')[0]}"
        self.machine = f"{cpu}, {os.cpu_count()} processors, {round(whole.total / 2**30)} GB"

    def load(self):
        return ""

    def entries(self):
        handle = self.k.CreateToolhelp32Snapshot(2, 0)
        entry, found = self.Entry(size=ctypes.sizeof(self.Entry)), []
        more = self.k.Process32FirstW(handle, ctypes.byref(entry))
        while more:
            found.append((entry.pid, entry.parent, entry.name.lower()))
            more = self.k.Process32NextW(handle, ctypes.byref(entry))
        self.k.CloseHandle(handle)
        return found

    def processes(self):
        found = {}
        for pid, parent, _ in self.entries():
            handle = self.k.OpenProcess(0x1000, False, pid)
            if not handle:
                continue
            times = [self.w.FILETIME() for _ in range(4)]
            if self.k.GetProcessTimes(handle, *(ctypes.byref(t) for t in times)):
                made, _, kernel, user = ((t.dwHighDateTime << 32 | t.dwLowDateTime) / 1e7 for t in times)
                found[pid] = (parent, kernel + user, made - 11644473600)
            self.k.CloseHandle(handle)
        # A parent's id may have gone to another process since: a child is never older than its parent.
        return {p: (parent if parent in found and found[parent][2] <= start + 0.001 else 0, used, start) for p, (parent, used, start) in found.items()}

    def lines(self, pids):
        asked = subprocess.run(["powershell", "-NoProfile", "-Command", "Get-CimInstance Win32_Process | Select-Object ProcessId,CommandLine | ConvertTo-Json -Compress"],
                               capture_output=True, text=True, errors="replace")
        return {p["ProcessId"]: p["CommandLine"] or "" for p in json.loads(asked.stdout or "[]") if p["ProcessId"] in pids}

    def held(self, pid):
        handle = self.k.OpenProcess(0x1000, False, pid)
        if not handle:
            return 0, 0
        counters = self.Counters(size=ctypes.sizeof(self.Counters))
        read = self.k.K32GetProcessMemoryInfo(handle, ctypes.byref(counters), counters.size)
        self.k.CloseHandle(handle)
        return (counters.private / 2**20, counters.peak_pagefile / 2**20) if read else (0, 0)

    def kill(self, pid):
        handle = self.k.OpenProcess(1, False, pid)
        if handle:
            self.k.TerminateProcess(handle, 1)
            self.k.CloseHandle(handle)

    def end_left(self, work, since):
        started, names = self.processes(), {pid: name for pid, _, name in self.entries()}
        for pid, (_, _, start) in started.items():
            if start >= since and names.get(pid) in self.LEAVES:
                self.kill(pid)
        time.sleep(1)


def here():
    known = {"Linux": Linux, "Windows": Windows}.get(platform.system())
    if known is None:
        raise SystemExit(f"compare.py does not know how to read {platform.system()}'s processes")
    return known()
