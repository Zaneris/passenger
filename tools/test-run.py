#!/usr/bin/env python3
"""The suite, or one lane of it, as several test processes at once, then Alone classes in one (`just test`).

1. Every class outside Alone (Window, Beside, ProcessAlone, and Passenger.UnitTests) runs in a pool of up to N processes
   using direct xUnit v3 execution when no custom --filter is given, weighted by local measured times and TestTimes.json.
   Heavy non-Alone classes split to method units packed by class affinity; throttled host resources (Docker, emulators,
   desktop UI) keep separate concurrency-capped jobs. Wait limits scale with process count via PASSENGER_TEST_TIME_SCALE.
2. Alone classes run last in one process with nothing beside them. Both phases run an inactivity watchdog matching
   test-shards.py's HANG (10m; override with PASSENGER_TEST_HANG_SECONDS) with process-group cleanup, verify every
   selected test method produced a valid .trx result, and save results and logs under artifacts/test-results/local/.
"""
import argparse
import contextlib
import ctypes
import importlib.util
import json
import math
import os
import platform
import re
import shutil
import signal
import subprocess
import sys
import threading
import time
import xml.etree.ElementTree as ET
from collections import Counter

sys.dont_write_bytecode = True
# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
_spec = importlib.util.spec_from_file_location("test_shards", os.path.join(os.path.dirname(os.path.abspath(__file__)),
                                                                           "test-shards.py"))
shards = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = shards
_spec.loader.exec_module(shards)
trx = shards.trx

ROOT = shards.ROOT
PROJECT = shards.PROJECT
ASSEMBLY = os.path.join(ROOT, "artifacts", "bin", "Passenger.Tests", "debug", "Passenger.Tests.dll")
UNIT_ASSEMBLY = os.path.join(ROOT, "artifacts", "bin", "Passenger.UnitTests", "debug", "Passenger.UnitTests.dll")
ASSEMBLIES = {PROJECT: ASSEMBLY, shards.UNIT_PROJECT: UNIT_ASSEMBLY}
RESULTS = os.path.join(ROOT, "artifacts", "test-results", "local")
LOCAL_TIMES = os.path.join(ROOT, "artifacts", "test-results", "local-times.json")
SYSTEM = {"Darwin": "macOS", "Windows": "Windows", "Linux": "Linux"}.get(platform.system(), "Linux")
TIME_SCALE = "PASSENGER_TEST_TIME_SCALE"
# Base wait-limit scale for up to 8 parallel processes; scales up to 2.5 at 18+ processes (never lengthens passing tests).
SIDE_BY_SIDE_BASE_SCALE = 1.5
SIDE_BY_SIDE_MAX_SCALE = 2.5
SIDE_BY_SIDE_SCALE_START = 8
SIDE_BY_SIDE_SCALE_STEP = 0.1
# MSBuild's handshake salt, which every build the run starts carries as its start (RUN_SALT), each test process's IDE adding
# its own after it: what is left under it once the run ends is the run's (end_builds).
SALT = "MSBUILDNODEHANDSHAKESALT"
RUN_SALT = f"testrun{os.getpid()}-"
# What names a run's own temporary folder, as the test processes name theirs (TestRun.Temporary).
TEMPORARY_PREFIX = "prun-"
# The temporary folder the run started with, the person's: its own builds keep it (as_the_persons).
PERSONS_TEMPORARY = os.environ.get("TMPDIR")
# Scheduling constants for build_jobs: threshold for dynamic chunking, virtual unit-test offset, affinity slack, and chunk caps.
DYNAMIC_WORK_PER_SLOT = 120.0
UNIT_TEST_OFFSET_SECONDS = 20.0
CLASS_AFFINITY_SLACK_SECONDS = 6.0
DOCKER_MAX_LINUX_SLOTS = 6
GATE_SPLIT_THRESHOLD_SECONDS = 12.0
FULL_SPLIT_THRESHOLD_SECONDS = 70.0
MAX_DIRECT_METHOD_ARGS = 180
RESOURCE_CHUNK_MIN_SECONDS = 30.0
RESOURCE_CHUNK_MAX_SECONDS = 110.0
GENERAL_CHUNK_MIN_SECONDS = 80.0
GENERAL_CHUNK_MAX_SECONDS = 320.0
TAIL_CHUNK_MIN_SECONDS = 45.0
PROCESS_ALONE_SOLO_CAP_SECONDS = 180.0
# A test's start/result as the VSTest console logger or xUnit v3 verbose reporter writes it.
_TEST_PREFIX = "(?:" + re.escape(trx.PREFIX) + "|" + re.escape(shards.UNIT_PREFIX) + ")"
ANSI_ESCAPE = re.compile(r"\x1b\[[0-9;?]*[A-Za-z]")
# What a test process tells its machine lacks, before its first test (tests/Passenger.Tests/MachineNeeds.cs).
MACHINE_LACKS = re.compile(r"This machine: .+?(?=\s*$)")
XUNIT_V3_STARTING = re.compile(r"^\s+(?P<name>" + _TEST_PREFIX + r".+?)\s+\[STARTING\]\s*$")
XUNIT_V3_RESULT = re.compile(r"^\s+(?P<name>" + _TEST_PREFIX + r".+?)\s+\[(?P<outcome>FINISHED|FAIL|SKIP)\](?:\s|$)")
# What xUnit's console runner (xunit.v3.runner.inproc.console, ConsoleRunner.Run) writes as a test program ends with a thread
# still running, and what its VSTest adapter (TestProcessLauncherAdapter.GetAssemblyInfo) makes of that line behind the
# JSON the program describes itself by, on a loaded machine: a catastrophic failure, before any test is started.
UNREAD_DESCRIPTION = ("Test process did not return valid JSON", "foreground threads to exit")
# Local-only resource groups (kept out of test-shards.py so CI shard dealing is unchanged).
LOCAL_TOGETHER = {
    "the container engine": frozenset({
        "McpContainerDebuggingTests", "McpAspireTests", "ContainerPublishTests",
        "DockerScoutTests", "ProjectTelemetryStartsTests", "SolutionLaunchProfileTests",
    }),
    "android": frozenset({"AndroidDeviceTests", "McpAndroidDeviceTests", "AndroidTargetChoiceTests"}),
    "ios-simulator": frozenset({"MauiSimulatorTests", "AvaloniaSimulatorTests", "McpIosSimulatorTests"}),
    "windows-desktop": frozenset({"WpfLiveTreeTests", "X86ProgramTests", "WpfXamlHotReloadTests", "McpWpfAppTests"}),
}
# Classes matching test-shards.py's container regex only via StandInEngine or rule strings, touching no real engine.
NO_REAL_ENGINE = frozenset({
    "AspireStandInTests", "AspireConsoleBytesTests", "AspireContainerRecoveryTests", "SameOnEverySystemRulesTests",
})


def parse_hang_seconds(text=shards.HANG):
    """Inactivity timeout in seconds parsed from shards.HANG (e.g. '10m' -> 600), or PASSENGER_TEST_HANG_SECONDS."""
    override = os.environ.get("PASSENGER_TEST_HANG_SECONDS")
    if override is not None and override.strip() != "":
        try:
            value = float(override.strip())
        except ValueError:
            sys.exit(f'test-run: PASSENGER_TEST_HANG_SECONDS is "{override}": it must be a positive number of seconds')
        if not math.isfinite(value) or value <= 0:
            sys.exit(f'test-run: PASSENGER_TEST_HANG_SECONDS is "{override}": it must be a positive number of seconds')
        return value
    match = re.fullmatch(r"\s*(\d+(?:\.\d+)?)\s*([smh]?)\s*", str(text))
    if not match:
        return 600.0
    amount = float(match.group(1))
    unit = match.group(2) or "s"
    return amount * {"s": 1.0, "m": 60.0, "h": 3600.0}[unit]


TRX_PARSE_ERRORS = (ET.ParseError, OSError, ValueError, AttributeError, TypeError, LookupError, IndexError)


def read_trx_results(path):
    """Parses and validates test outcomes from one .trx file, returning (rows, True) or (None, False)."""
    try:
        root = ET.parse(path).getroot()
        if root.tag != f"{trx.TRX}TestRun":
            return None, False
        _, rows = trx.results(path)
        for cls, test_name, spent, outcome in rows:
            if not isinstance(cls, str) or not isinstance(test_name, str) or not test_name:
                return None, False
            if not isinstance(outcome, str) or not outcome or not math.isfinite(spent):
                return None, False
        return rows, True
    except TRX_PARSE_ERRORS:
        return None, False


def read_trx_failed(path):
    """Parses failed tests from one valid .trx file, returning (rows, True) or (None, False)."""
    _, ok = read_trx_results(path)
    if not ok:
        return None, False
    try:
        rows = trx.failed(path)
        for name, outcome, message in rows:
            if not isinstance(name, str) or not isinstance(outcome, str) or not isinstance(message, str):
                return None, False
        return rows, True
    except TRX_PARSE_ERRORS:
        return None, False


def side_by_side_scale(count):
    """Default wait-limit multiplier for Phase 1 processes: 1.5 up to 8 processes, scaling up to 2.5 at 18+."""
    scaled = min(SIDE_BY_SIDE_MAX_SCALE,
                 SIDE_BY_SIDE_BASE_SCALE + max(0, count - SIDE_BY_SIDE_SCALE_START) * SIDE_BY_SIDE_SCALE_STEP)
    return f"{scaled:.1f}"


def local_group(name, declared):
    """The single host-resource group a class belongs to locally, or None."""
    if name in NO_REAL_ENGINE:
        return None
    together = declared.get(name, {}).get("together", [])
    if together:
        return together[0]
    for group, members in LOCAL_TOGETHER.items():
        if name in members:
            return group
    return None


def resource_limit(group, count):
    """How many local processes may use a host resource at once (native Linux Docker scales up to 6; VMs/devices stay 1)."""
    if group == "the container engine" and SYSTEM == "Linux":
        return min(DOCKER_MAX_LINUX_SLOTS, max(1, count // 3))
    return 1


def build_jobs(units, unit_weights, side, proc_alone, count, unit_resource=None, has_units=False):
    """Pack integration units into Phase 1 jobs: ProcessAlone stays in clean jobs without Window/Beside classes,
    throttled host-resource units keep their own tagged jobs, and large runs split into dynamic chunks."""
    if not units:
        return [], [], []
    unit_resource = unit_resource or {}
    windowed = {u: s for u, s in unit_weights.items() if u not in side and u not in proc_alone}
    besides = {u: s for u, s in unit_weights.items() if u in side}
    p_alone = {u: s for u, s in unit_weights.items() if u in proc_alone}
    total_work = sum(windowed.values()) + sum(p_alone.values()) + max(0.0, sum(besides.values()) - sum(windowed.values()))
    if count == 1:
        hand = sorted(units, key=lambda u: (-unit_weights[u], u))
        return [hand], [max(sum(windowed.values()), sum(besides.values())) + sum(p_alone.values())], [None]

    def pack_bucket(bucket_w, bucket_b, bucket_p, resource, dynamic):
        b_jobs, b_totals, b_res = [], [], []
        if not dynamic:
            slots = min(count, resource_limit(resource, count)) if resource else count
            pa_weight = sum(bucket_p.values())
            wb_weight = max(sum(bucket_w.values()), sum(bucket_b.values()))
            pa_slots = 0
            if bucket_p and (bucket_w or bucket_b):
                pa_slots = max(1, min(slots - 1, len(bucket_p), round(slots * pa_weight / max(1.0, pa_weight + wb_weight))))
            elif bucket_p:
                pa_slots = min(slots, len(bucket_p))
            wb_slots = min(slots - pa_slots, max(len(bucket_w), len(bucket_b))) if (bucket_w or bucket_b) else 0
            if pa_slots:
                pa_hands = [[] for _ in range(pa_slots)]
                pa_totals = [0.0] * pa_slots
                for unit in sorted(bucket_p, key=lambda u: (-unit_weights[u], u)):
                    i = min(range(pa_slots), key=lambda k: (pa_totals[k], len(pa_hands[k]), k))
                    pa_hands[i].append(unit)
                    pa_totals[i] += unit_weights[unit]
                for hand, total in zip(pa_hands, pa_totals):
                    if hand:
                        b_jobs.append(hand)
                        b_totals.append(total)
                        b_res.append(resource)
            if wb_slots:
                wb_hands = [[] for _ in range(wb_slots)]
                w_totals = [0.0] * wb_slots
                b_totals_wb = [0.0] * wb_slots
                wb_owners = [set() for _ in range(wb_slots)]
                unit_offset = UNIT_TEST_OFFSET_SECONDS if (not resource and has_units and wb_slots >= 2 and pa_slots == 0) else 0.0
                if unit_offset:
                    w_totals[-1] = unit_offset
                    b_totals_wb[-1] = unit_offset
                for unit in sorted(bucket_w, key=lambda u: (-unit_weights[u], u)):
                    owner = units[unit][0]
                    lightest = min(w_totals)
                    i = min((k for k in range(wb_slots) if owner in wb_owners[k] and w_totals[k] <= lightest + CLASS_AFFINITY_SLACK_SECONDS),
                            key=lambda k: (w_totals[k], len(wb_hands[k]), k), default=None)
                    if i is None:
                        i = min(range(wb_slots), key=lambda k: (w_totals[k], len(wb_hands[k]), k))
                    wb_hands[i].append(unit)
                    w_totals[i] += unit_weights[unit]
                    wb_owners[i].add(owner)
                for unit in sorted(bucket_b, key=lambda u: (-unit_weights[u], u)):
                    owner = units[unit][0]
                    i = min(range(wb_slots), key=lambda k: (max(w_totals[k], b_totals_wb[k] + unit_weights[unit]),
                                                            0 if owner in wb_owners[k] else 1,
                                                            b_totals_wb[k], len(wb_hands[k]), k))
                    wb_hands[i].append(unit)
                    b_totals_wb[i] += unit_weights[unit]
                    wb_owners[i].add(owner)
                if unit_offset:
                    w_totals[-1] = max(0.0, w_totals[-1] - unit_offset)
                    b_totals_wb[-1] = max(0.0, b_totals_wb[-1] - unit_offset)
                for hand, wt, bt in zip(wb_hands, w_totals, b_totals_wb):
                    if hand:
                        b_jobs.append(hand)
                        b_totals.append(max(wt, bt))
                        b_res.append(resource)
            return b_jobs, b_totals, b_res

        # Keep heavy units individual and pack smaller ones into guided warm bins to minimize cold CLR startups.
        if resource:
            res_total = sum(bucket_w.values()) + sum(bucket_p.values()) + max(0.0, sum(bucket_b.values()) - sum(bucket_w.values()))
            chunk_limit = max(RESOURCE_CHUNK_MIN_SECONDS,
                              min(RESOURCE_CHUNK_MAX_SECONDS, res_total / max(1.0, resource_limit(resource, count) * 2.0)))
        else:
            chunk_limit = max(GENERAL_CHUNK_MIN_SECONDS, min(GENERAL_CHUNK_MAX_SECONDS, total_work / max(1.0, count * 2.2)))
        pa_bins, pa_t = [], []
        pa_solo = min(chunk_limit, PROCESS_ALONE_SOLO_CAP_SECONDS) if count >= 8 else chunk_limit
        for unit in sorted(bucket_p, key=lambda u: (-unit_weights[u], u)):
            w = unit_weights[unit]
            if w >= pa_solo or unit.startswith("["):
                b_jobs.append([unit])
                b_totals.append(w)
                b_res.append(resource)
                continue
            fit = next((i for i in range(len(pa_bins)) if pa_t[i] + w <= pa_solo), None)
            if fit is None:
                pa_bins.append([unit])
                pa_t.append(w)
            else:
                pa_bins[fit].append(unit)
                pa_t[fit] += w
        for hand, total in zip(pa_bins, pa_t):
            b_jobs.append(hand)
            b_totals.append(total)
            b_res.append(resource)

        w_bins, w_t, b_t, w_caps, w_owners = [], [], [], [], []
        rem_work = sum(bucket_w.values())
        for unit in sorted(bucket_w, key=lambda u: (-unit_weights[u], u)):
            w = unit_weights[unit]
            owner = units[unit][0]
            cap_new = chunk_limit if resource else max(TAIL_CHUNK_MIN_SECONDS, min(chunk_limit, rem_work / max(1.0, count * 1.0)))
            fit = next((i for i in range(len(w_bins))
                        if not w_bins[i][0].startswith("[") and owner in w_owners[i] and w_t[i] + w <= w_caps[i]), None)
            if fit is None:
                fit = next((i for i in range(len(w_bins))
                            if not w_bins[i][0].startswith("[") and w_t[i] + w <= w_caps[i]), None)
            if fit is not None:
                w_bins[fit].append(unit)
                w_t[fit] += w
                w_owners[fit].add(owner)
            elif w >= cap_new or unit.startswith("["):
                w_bins.append([unit])
                w_t.append(w)
                b_t.append(0.0)
                w_caps.append(w)
                w_owners.append({owner})
            else:
                w_bins.append([unit])
                w_t.append(w)
                b_t.append(0.0)
                w_caps.append(cap_new)
                w_owners.append({owner})
            rem_work -= w
        for unit in sorted(bucket_b, key=lambda u: (-unit_weights[u], u)):
            w = unit_weights[unit]
            owner = units[unit][0]
            best = min(range(len(w_bins)),
                       key=lambda i: (max(w_t[i], b_t[i] + w) - max(w_t[i], b_t[i]),
                                      0 if owner in w_owners[i] else 1,
                                      b_t[i] / max(1.0, w_t[i]), b_t[i], len(w_bins[i]), i),
                       default=None)
            if best is not None and (b_t[best] + w <= max(w_t[best], w_caps[best])):
                w_bins[best].append(unit)
                b_t[best] += w
                w_owners[best].add(owner)
            else:
                w_bins.append([unit])
                w_t.append(0.0)
                b_t.append(w)
                w_caps.append(max(w, chunk_limit))
                w_owners.append({owner})
        for hand, wt, bt in zip(w_bins, w_t, b_t):
            b_jobs.append(hand)
            b_totals.append(max(wt, bt))
            b_res.append(resource)
        return b_jobs, b_totals, b_res

    # Short non-resource runs use one balanced wave; larger runs use guided warm chunks for dynamic load balancing.
    dynamic = total_work > count * DYNAMIC_WORK_PER_SLOT
    jobs, totals, resources = [], [], []
    by_resource = sorted({unit_resource.get(u) for u in units}, key=lambda r: (r is not None, r or ""))
    for res in by_resource:
        bw = {u: s for u, s in windowed.items() if unit_resource.get(u) == res}
        bb = {u: s for u, s in besides.items() if unit_resource.get(u) == res}
        bp = {u: s for u, s in p_alone.items() if unit_resource.get(u) == res}
        bj, bt, br = pack_bucket(bw, bb, bp, res, dynamic)
        jobs.extend(bj)
        totals.extend(bt)
        resources.extend(br)
    # Launch resource-constrained jobs (e.g. container engine) first so they overlap fully with non-resource jobs.
    paired = sorted(zip(jobs, totals, resources), key=lambda item: (item[2] is None, -item[1], item[0][0]))
    return [h for h, _, _ in paired], [t for _, t, _ in paired], [r for _, _, r in paired]


def load_local_times():
    """Actual per-class seconds measured on this machine in previous local runs, stored under artifacts/."""
    try:
        with open(LOCAL_TIMES, encoding="utf-8") as file:
            loaded = json.load(file)
            return loaded if isinstance(loaded, dict) else {}
    except (OSError, ValueError):
        return {}


def save_local_times(lane, folder):
    """Records per-class and per-method measured seconds from completed .trx files so subsequent runs pack accurately."""
    observed = {}
    observed_methods = {}
    failed_classes = set()
    failed_methods = set()
    for file in trx.trx_files([folder]):
        rows, ok = read_trx_results(file)
        if not ok:
            continue
        for cls, test_name, seconds, outcome in rows:
            method = test_name.split("(", 1)[0]
            if outcome == "Failed":
                failed_classes.add(cls)
                failed_methods.add(method)
            else:
                observed[cls] = observed.get(cls, 0.0) + max(0.0, seconds)
                observed_methods[method] = observed_methods.get(method, 0.0) + max(0.0, seconds)
    if not observed:
        return
    stored = load_local_times()
    bucket = stored.setdefault(lane, {})
    for cls, seconds in observed.items():
        if cls not in failed_classes:
            bucket[cls] = round(seconds, 2)
    methods_bucket = stored.setdefault("methods", {})
    for method, seconds in observed_methods.items():
        if method not in failed_methods:
            methods_bucket[method] = round(seconds, 2)
    os.makedirs(os.path.dirname(LOCAL_TIMES), exist_ok=True)
    staged = f"{LOCAL_TIMES}.{os.getpid()}.tmp"
    try:
        with open(staged, "w", encoding="utf-8") as file:
            json.dump(stored, file, indent=2, sort_keys=True)
        os.replace(staged, LOCAL_TIMES)
    except OSError:
        try:
            os.remove(staged)
        except OSError:
            pass


def weight(name, times, share, lane, paces=None, local_times=None):
    """A class's seconds for dealing on this system: local measured seconds where present, else TestTimes.json on
    SYSTEM (paced from other systems where SYSTEM lacks it), else a guess, times its share of the class's tests."""
    if local_times:
        local_lane = local_times.get(lane, {})
        if name in local_lane:
            return local_lane[name] * share.get(name, 1.0)
        if lane == "all":
            gate_s = local_times.get("gate", {}).get(name)
            rep_s = local_times.get("report", {}).get(name)
            if gate_s is not None and rep_s is not None:
                return (gate_s + rep_s) * share.get(name, 1.0)

    def took(system):
        own = shards.lane_seconds(times, system, name, lane) if lane != "all" else None
        return own if own is not None else shards.class_seconds(times, system, name)

    here = took(SYSTEM)
    if here is not None:
        return here * share.get(name, 1.0)
    paces = paces if paces is not None else {other: shards.pace(times, SYSTEM, other) for other in shards.SYSTEMS if other != SYSTEM}
    elsewhere = [paces[other] * spent for other in paces if (spent := took(other)) is not None]
    return ((sum(elsewhere) / len(elsewhere)) if elsewhere else shards.guess(name)) * share.get(name, 1.0)


def default_processes():
    """How many processes the first phase runs at once: half the processors (up to 20), capped by 1 per 3 GB of total
    memory and 1 per 2 GB of available memory after a 2 GB reserve, between 1 and 20."""
    count = max(1, (os.cpu_count() or 1) // 2)
    mem = shards.free_memory()
    if mem:
        total, available = mem
        if total:
            count = min(count, max(1, int(total // (3 * (1 << 30)))))
        if available is not None:
            count = min(count, max(1, int(max(0, available - (2 << 30)) // (2 * (1 << 30)))))
    return min(20, count)


def assemblies(lane):
    """The test assemblies of a lane's projects."""
    return [ASSEMBLY] + ([UNIT_ASSEMBLY] if shards.UNIT_PROJECT in shards.projects(lane) else [])


def listing_direct(lane, built):
    """Fast direct xUnit v3 discovery via -list methods/json across assemblies in parallel (~0.35 s)."""
    if not built:
        return None
    procs = []
    try:
        for asm in built:
            cmd = ["dotnet", asm, "-list", "methods/json", "-noLogo", "-noColor"]
            if asm == ASSEMBLY:
                if lane == "gate":
                    cmd += ["-trait", "Gate=true"]
                elif lane == "report":
                    cmd += ["-trait-", "Gate=true"]
            procs.append((asm, subprocess.Popen(cmd, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.PIPE)))
        results = []
        for asm, proc in procs:
            out, err = proc.communicate()
            results.append((asm, proc.returncode, out, err))
    finally:
        for _, proc in procs:
            if proc.poll() is None:
                proc.kill()
                try:
                    proc.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    pass
    tests = []
    for _, returncode, out, err in results:
        if returncode != 0:
            return None
        out_text = out.decode("utf-8", errors="replace")
        err_text = err.decode("utf-8", errors="replace")
        if err_text.strip() or shards.DISCOVERY_FAILED in out_text:
            return None
        try:
            listed = json.loads(out_text)
        except ValueError:
            return None
        if not isinstance(listed, list) or not listed or not all(isinstance(t, str) and t.strip() for t in listed):
            return None
        tests.extend(listed)
    return tests


def listing(given, built, lane="all", raw_filter=None):
    """The tests from the assemblies, using fast direct xUnit v3 listing when no custom --filter is given, else
    dotnet test --list-tests."""
    custom = given if raw_filter is None else raw_filter
    if not custom:
        direct = listing_direct(lane, built)
        if direct is not None:
            return direct
    command = ["dotnet", "test"] + built + ["--list-tests"] + (["--filter", given] if given else [])
    why = None
    for attempt in range(1, 4):
        done = subprocess.run(command, stdout=subprocess.PIPE, check=False)
        text = done.stdout.decode("utf-8", errors="replace")
        tests = shards.tests_in(text)
        if given and tests == [] and shards.DISCOVERY_FAILED not in text:
            return []
        why = shards.unlisted(text)
        if why is None:
            return tests
        print(f"The listing of the tests (try {attempt} of 3) is no listing of the suite: {why}", flush=True)
    shards.echo(done.stdout)
    return None


class Process:
    """One test runner process, using xUnit v3 directly when no custom filter is given, else dotnet test."""

    def __init__(self, label, classes, chosen, folder, scale, shown, filter_classes=True, direct_lane=None,
                 methods=None, env_extra=None, hang_seconds=None, tried=False):
        self.given = {"label": label, "classes": classes, "chosen": chosen, "folder": folder, "scale": scale, "shown": shown,
                      "filter_classes": filter_classes, "direct_lane": direct_lane, "methods": methods, "env_extra": env_extra,
                      "hang_seconds": hang_seconds}
        self.tried = tried
        if not classes:
            raise ValueError(f"{label} has no test classes to run")
        self.label = label
        self.classes = classes
        self.folder = folder
        self.log_path = os.path.join(folder, "console.log")
        self.direct = direct_lane is not None
        self.shown = shown
        self.hung = False
        self.group_gone = False
        self.hang_seconds = hang_seconds if hang_seconds is not None else parse_hang_seconds()
        self._lock = threading.Lock()
        self.running = {}
        self.last_ended = None
        self.console_outcomes = {}
        os.makedirs(folder, exist_ok=True)
        environment = shards.hang_environment(folder)
        if scale is not None:
            environment[TIME_SCALE] = scale
        if env_extra:
            environment.update(env_extra)
        built = [UNIT_ASSEMBLY if project == shards.UNIT_PROJECT else ASSEMBLY for project in shards.hand_projects(classes)]
        if direct_lane is not None and len(built) == 1:
            command = ["dotnet", built[0]]
            if methods is not None:
                for method in methods:
                    command += ["-method", method]
            elif filter_classes:
                for cls in classes:
                    full = cls if cls.startswith(shards.UNIT_PREFIX) else trx.PREFIX + cls
                    command += ["-class", full]
            if built[0] == ASSEMBLY:
                if direct_lane == "gate":
                    command += ["-trait", "Gate=true"]
                elif direct_lane == "report":
                    command += ["-trait-", "Gate=true"]
            command += ["-trx", os.path.join(folder, "results.trx"), "-noLogo", "-noAutoReporters",
                        "-reporter", "verbose"]
        else:
            self.direct = False
            if filter_classes:
                settings_path = os.path.join(folder, "hand.runsettings")
                with open(settings_path, "w", encoding="utf-8") as file:
                    file.write(shards.run_settings(classes, chosen))
                select = ["--settings", settings_path]
            else:
                select = ["--filter", chosen] if chosen else []
            command = ["dotnet", "test"] + built + select + ["--results-directory", folder,
                       "--logger", "trx", "--logger", "console;verbosity=normal"] + shards.HANG_ARGUMENTS
        self.started = time.monotonic()
        self.last_activity = self.started
        self.log = open(self.log_path, "w", encoding="utf-8", errors="replace")
        popen_args = {"cwd": ROOT, "env": environment, "stdout": subprocess.PIPE, "stderr": subprocess.STDOUT,
                      "bufsize": 1, "encoding": "utf-8", "errors": "replace"}
        if sys.platform == "win32":
            popen_args["creationflags"] = subprocess.CREATE_NEW_PROCESS_GROUP
        else:
            popen_args["start_new_session"] = True
        self.process = None
        try:
            self.process = subprocess.Popen(command, **popen_args)
            self._reader = threading.Thread(target=self._pump_output, daemon=True)
            self._reader.start()
        except BaseException:
            if self.process is not None:
                terminate_tree(self.process, wait_seconds=5, reraise=False)
            if not self.log.closed:
                self.log.close()
            raise

    def _pump_output(self):
        """Copies stdout line by line to console.log (and stdout when shown) while tracking live test progress."""
        try:
            for line in self.process.stdout:
                if self.shown:
                    sys.stdout.write(line)
                    sys.stdout.flush()
                clean = ANSI_ESCAPE.sub("", line)
                self.log.write(clean)
                if not self.shown and (lack := MACHINE_LACKS.search(clean)):
                    say_once(lack[0])
                now = time.monotonic()
                if started := XUNIT_V3_STARTING.match(clean):
                    self.log.flush()
                    with self._lock:
                        self.last_activity = now
                        self.running[started["name"]] = now
                elif x3 := XUNIT_V3_RESULT.match(clean):
                    self.log.flush()
                    name, kind = x3["name"], x3["outcome"]
                    with self._lock:
                        self.last_activity = now
                        if kind == "FAIL":
                            self.console_outcomes[name] = "Failed"
                        elif kind == "SKIP":
                            if self.console_outcomes.get(name) != "Failed":
                                self.console_outcomes[name] = "Skipped"
                        else:
                            self.running.pop(name, None)
                            self.last_ended = name
                            self.console_outcomes.setdefault(name, "Passed")
                elif result := shards.RESULT_LINE.match(clean):
                    self.log.flush()
                    with self._lock:
                        self.last_activity = now
                        self.last_ended = result["name"]
                        self.console_outcomes[result["name"]] = result["outcome"]
        except ValueError:
            pass

    def check_hang(self):
        """Stops a direct process whose tests have neither started nor ended for hang_seconds, recording diagnostics."""
        if not self.direct or self.hung or self.process.poll() is not None:
            return False
        now = time.monotonic()
        with self._lock:
            quiet = now - self.last_activity
            if quiet < self.hang_seconds:
                return False
            running = sorted(self.running.items(), key=lambda item: item[1])
            ended = self.last_ended
        self.hung = True
        hangs = os.path.join(self.folder, shards.HANGS)
        os.makedirs(hangs, exist_ok=True)
        report = os.path.join(hangs, f"watchdog-{self.process.pid}.txt")
        lines = [f"{self.label} (process {self.process.pid}) made no test progress for {quiet:.0f}s (limit {self.hang_seconds:.0f}s).\n"]
        if running:
            lines.append("Running:\n")
            for name, began in running:
                lines.append(f"  {name}, for {now - began:.0f}s\n")
        else:
            lines.append(f"No test was running: hung in discovery, fixture, or teardown (last ended: {ended or 'none'}).\n")
        try:
            with open(report, "w", encoding="utf-8") as file:
                file.writelines(lines)
        except OSError:
            pass
        who = ", ".join(name for name, _ in running) if running else f"between tests (after {ended or 'none'})"
        print(f"  {self.label} hung (no test started or ended for {quiet / 60:.1f} minutes; {who}); terminating process tree", flush=True)
        terminate_tree(self.process, wait_seconds=10)
        return True

    def wait_with_watchdog(self):
        """Waits for a shown process while enforcing the inactivity watchdog."""
        while self.process.poll() is None:
            self.check_hang()
            time.sleep(0.25)

    def counts(self):
        """How many of its tests have passed, failed and been skipped so far."""
        if self.process.poll() is not None:
            trx_list = trx.trx_files([self.folder])
            if trx_list:
                found = {"Passed": 0, "Failed": 0, "Skipped": 0}
                all_ok = True
                for file in trx_list:
                    rows, ok = read_trx_results(file)
                    if not ok:
                        all_ok = False
                        break
                    for _, _, _, outcome in rows:
                        if outcome == "Passed":
                            found["Passed"] += 1
                        elif outcome == "Failed":
                            found["Failed"] += 1
                        elif outcome == "NotExecuted":
                            found["Skipped"] += 1
                if all_ok:
                    return found
        with self._lock:
            outcomes = list(self.console_outcomes.values())
        return {
            "Passed": sum(1 for o in outcomes if o == "Passed"),
            "Failed": sum(1 for o in outcomes if o == "Failed"),
            "Skipped": sum(1 for o in outcomes if o == "Skipped"),
        }

    def end(self):
        code = self.process.poll()
        if code is None:
            code = self.process.wait()
        self._reader.join(timeout=2)
        if sys.platform != "win32" and group_alive(self.process.pid):
            terminate_tree(self.process, wait_seconds=2)
        if self._reader.is_alive():
            self._reader.join(timeout=8)
        if not self.log.closed:
            self.log.close()
        if sys.platform == "win32" or not group_alive(self.process.pid):
            self.group_gone = True
        return code

    def minutes(self):
        return (time.monotonic() - self.started) / 60

    def never_began(self):
        """Whether it has ended with no test begun for the one reason a second start mends: xUnit's adapter refused what the
        test program said of itself (UNREAD_DESCRIPTION). Once alone, and never any other end with no test run."""
        if self.tried or self.hung or self.process.poll() in (None, 0) or any(self.counts().values()):
            return False
        with self._lock:
            if self.running or self.last_ended:
                return False
        with open(self.log_path, encoding="utf-8", errors="replace") as file:
            said = file.read()
        return all(words in said for words in UNREAD_DESCRIPTION)

    def again(self):
        """The process started a second time, what the first left kept beside its folder."""
        os.replace(self.folder, self.folder + "-unbegun")
        return Process(**self.given, tried=True)


class _StopSignal(BaseException):
    """Raised by SIGTERM/SIGHUP handlers so main() runs finally cleanup and exits cleanly."""

    def __init__(self, signum):
        super().__init__(signum)
        self.signum = signum


def group_alive(pgid):
    """Whether any process still exists in POSIX process group pgid."""
    try:
        os.killpg(pgid, 0)
        return True
    except PermissionError:
        return True
    except OSError:
        return False


def signal_group(proc, sig):
    """Sends a POSIX signal to a child's process group, falling back to the direct process if needed."""
    try:
        os.killpg(proc.pid, sig)
    except (ProcessLookupError, PermissionError, OSError):
        try:
            proc.send_signal(sig)
        except OSError:
            pass


def terminate_trees(procs, wait_seconds=15, reraise=True):
    """Terminates child processes and their entire process groups in parallel, escalating to SIGKILL on survivors."""
    interrupted = None
    if sys.platform == "win32":
        live = [proc for proc in procs if proc.poll() is None]
        for proc in live:
            subprocess.run(["taskkill", "/F", "/T", "/PID", str(proc.pid)], capture_output=True, check=False)
        deadline = time.monotonic() + wait_seconds
        for proc in live:
            if proc.poll() is not None:
                continue
            try:
                proc.wait(timeout=max(0.1, deadline - time.monotonic()))
            except subprocess.TimeoutExpired:
                proc.kill()
            except (KeyboardInterrupt, _StopSignal) as again:
                if interrupted is None:
                    interrupted = again
                proc.kill()
        if interrupted is not None and reraise:
            raise interrupted
        return
    tracked = [(proc, proc.pid) for proc in procs if proc.poll() is None or group_alive(proc.pid)]
    if not tracked:
        return
    for proc, _ in tracked:
        signal_group(proc, signal.SIGTERM)
    deadline = time.monotonic() + wait_seconds
    leader_exited = {}
    killed = set()
    try:
        while True:
            now = time.monotonic()
            remaining = []
            for proc, pgid in tracked:
                if proc.poll() is None or group_alive(pgid):
                    if proc.poll() is not None and pgid not in leader_exited:
                        leader_exited[pgid] = now
                    if pgid not in killed and pgid in leader_exited and now - leader_exited[pgid] >= 1.5:
                        signal_group(proc, signal.SIGKILL)
                        killed.add(pgid)
                    remaining.append((proc, pgid))
            if not remaining or now >= deadline:
                break
            time.sleep(0.05)
    except (KeyboardInterrupt, _StopSignal) as again:
        interrupted = again
    if any(proc.poll() is None or group_alive(pgid) for proc, pgid in tracked):
        reap_deadline = time.monotonic() + 5.0
        while True:
            try:
                for proc, pgid in tracked:
                    if proc.poll() is None or group_alive(pgid):
                        signal_group(proc, signal.SIGKILL)
                for proc, _ in tracked:
                    if proc.poll() is None:
                        try:
                            proc.wait(timeout=0.05)
                        except subprocess.TimeoutExpired:
                            pass
                if all(proc.poll() is not None and not group_alive(pgid) for proc, pgid in tracked) or time.monotonic() >= reap_deadline:
                    break
                time.sleep(0.02)
            except (KeyboardInterrupt, _StopSignal) as again:
                if interrupted is None:
                    interrupted = again
    if interrupted is not None and reraise:
        raise interrupted


def terminate_tree(proc, wait_seconds=10, reraise=True):
    """Terminates one child process and its entire process group cleanly."""
    terminate_trees([proc], wait_seconds=wait_seconds, reraise=reraise)


def stop(processes, wait_seconds=15, reraise=True):
    """Ends every live process in the run and all surviving process-group members in parallel."""
    terminate_trees([process.process for process in processes if not process.group_gone],
                    wait_seconds=wait_seconds, reraise=reraise)
    for process in processes:
        if process.process.poll() is not None:
            if not process.log.closed:
                process.log.close()
            if sys.platform == "win32" or not group_alive(process.process.pid):
                process.group_gone = True


def failures(folder):
    """Every test that ran and did not pass, with the first lines of what it said, from readable .trx results."""
    found = []
    for file in trx.trx_files([folder]):
        rows, ok = read_trx_failed(file)
        if not ok:
            continue
        for name, outcome, message in rows:
            found.append((name, outcome, "\n      ".join(message.splitlines()[:6])))
    return found


def build_processes():
    """The MSBuild nodes and servers, and the compiler and Razor servers they started, still running under the run's
    salt, by id: each takes its environment from what started it, which ps shows its user on macOS, /proc on Linux, and
    the process's own parameters on Windows."""
    found = {}
    for pid, command, environment in listed_processes():
        if any(kind in command for kind in ("/nodemode:", "VBCSCompiler", "rzc.dll")) and RUN_SALT in salt_of(environment):
            found[pid] = command
    return found


def salt_of(environment):
    match = re.search(SALT + r"=(\S*)", environment)
    return match[1] if match else ""


def listed_processes():
    """Each process as (id, command line, environment), its environment as space-separated variables."""
    if sys.platform == "win32":
        return windows_processes()
    if sys.platform == "darwin":
        listed = subprocess.run(["ps", "-A", "-E", "-o", "pid=,command="], capture_output=True, text=True,
                                errors="replace").stdout
        return [(int(line.split(None, 1)[0]), line, line) for line in listed.splitlines() if line.strip()[:1].isdigit()]
    found = []
    for entry in os.listdir("/proc"):
        if entry.isdigit():
            try:
                with open(f"/proc/{entry}/cmdline", "rb") as read:
                    command = read.read().replace(b"\0", b" ").decode(errors="replace")
                with open(f"/proc/{entry}/environ", "rb") as read:
                    environment = read.read().replace(b"\0", b" ").decode(errors="replace")
            except OSError:
                continue
            found.append((int(entry), command, environment))
    return found


class ProcessEntry(ctypes.Structure):
    """Windows' PROCESSENTRY32W."""
    _fields_ = [("size", ctypes.c_uint32), ("usage", ctypes.c_uint32), ("pid", ctypes.c_uint32),
                ("heap", ctypes.c_void_p), ("module", ctypes.c_uint32), ("threads", ctypes.c_uint32),
                ("parent", ctypes.c_uint32), ("priority", ctypes.c_long), ("flags", ctypes.c_uint32),
                ("name", ctypes.c_wchar * 260)]


def windows_processes():
    """Windows' dotnet, MSBuild and VBCSCompiler processes with their command lines and environments, read from each
    one's RTL_USER_PROCESS_PARAMETERS (CommandLine at 0x70, Environment at 0x80, EnvironmentSize at 0x3F0)."""
    kernel, ntdll = ctypes.WinDLL("kernel32"), ctypes.WinDLL("ntdll")
    kernel.CreateToolhelp32Snapshot.restype = ctypes.c_void_p
    kernel.OpenProcess.restype = ctypes.c_void_p
    kernel.ReadProcessMemory.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_size_t,
                                         ctypes.POINTER(ctypes.c_size_t)]
    ntdll.NtQueryInformationProcess.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_void_p, ctypes.c_ulong,
                                                ctypes.c_void_p]

    def read(handle, address, length):
        buffer, got = ctypes.create_string_buffer(length), ctypes.c_size_t()
        done = length and kernel.ReadProcessMemory(handle, address, buffer, length, ctypes.byref(got))
        return buffer.raw if done and got.value == length else None

    def number(handle, address):
        raw = read(handle, address, 8)
        return int.from_bytes(raw, "little") if raw else 0

    def parameters_of(pid):
        # PROCESS_QUERY_INFORMATION and PROCESS_VM_READ; the PEB's ProcessParameters at 0x20.
        handle = kernel.OpenProcess(0x0410, False, pid)
        if not handle:
            return None
        try:
            basic = (ctypes.c_uint64 * 6)()
            if ntdll.NtQueryInformationProcess(handle, 0, basic, ctypes.sizeof(basic), None) != 0:
                return None
            parameters = number(handle, basic[1] + 0x20)
            line = read(handle, parameters + 0x70, 16) if parameters else None
            if not line:
                return None
            command = read(handle, int.from_bytes(line[8:16], "little"), int.from_bytes(line[0:2], "little"))
            size = min(number(handle, parameters + 0x3F0), 1 << 20)
            block = read(handle, number(handle, parameters + 0x80), size)
            return (command.decode("utf-16-le", "replace"), block.decode("utf-16-le", "replace").replace("\0", " ")
                    ) if command and block else None
        finally:
            kernel.CloseHandle(ctypes.c_void_p(handle))

    found = []
    snapshot = ctypes.c_void_p(kernel.CreateToolhelp32Snapshot(2, 0))
    entry = ProcessEntry(size=ctypes.sizeof(ProcessEntry))
    more = kernel.Process32FirstW(snapshot, ctypes.byref(entry))
    while more:
        if entry.name.lower() in ("dotnet.exe", "msbuild.exe", "vbcscompiler.exe") and (given := parameters_of(entry.pid)):
            found.append((entry.pid, given[0], given[1]))
        more = kernel.Process32NextW(snapshot, ctypes.byref(entry))
    kernel.CloseHandle(snapshot)
    return found


def end_builds():
    """Ends what the run's builds left under its salt: its MSBuild nodes and servers at once, and a compiler or Razor
    server one started through dotnet's own shutdown, which lets another build's compilation finish first."""
    left = build_processes()
    if any("/nodemode:" not in command for command in left.values()):
        subprocess.run(["dotnet", "build-server", "shutdown", "--vbcscompiler", "--razor"], cwd=ROOT, capture_output=True,
                       env=as_the_persons())
    for pid, command in left.items():
        if "/nodemode:" in command:
            try:
                os.kill(pid, signal.SIGTERM)
            except OSError:
                pass
    if left:
        print(f"test-run: ended {plural(len(left), 'build process')} the run left", flush=True)


def as_the_persons():
    """The environment of the run's own builds, and of the shutdown of a compiler server they left: the person's TMPDIR,
    not the run's (run_temporary). On macOS that server locks its name in TMPDIR and listens in /tmp, so one started at a
    lock of the run's own takes over the socket of every other build's on the machine, and leaves them none as it ends."""
    given = {name: value for name, value in os.environ.items() if name != "TMPDIR"}
    return given if PERSONS_TEMPORARY is None else {**given, "TMPDIR": PERSONS_TEMPORARY}


def run_temporary():
    """The run's own temporary folder (TMPDIR) on macOS and Linux, which everything it starts inherits: each .NET program's
    runtime makes its diagnostic socket and its debugger's pipes there, which one killed leaves, so the run's go with the
    run and never stay in the person's. In the system's temporary folder, as its real path names it, short enough for a
    socket's path; those of earlier runs whose process has gone are removed. None on Windows."""
    if platform.system() == "Windows":
        return None
    base = "/private/tmp" if platform.system() == "Darwin" else "/tmp"
    for name in os.listdir(base):
        if name.startswith(TEMPORARY_PREFIX) and name[len(TEMPORARY_PREFIX):].isdigit() and not running(int(name[len(TEMPORARY_PREFIX):])):
            shutil.rmtree(os.path.join(base, name), ignore_errors=True)
    folder = os.path.join(base, f"{TEMPORARY_PREFIX}{os.getpid()}")
    os.makedirs(folder, mode=0o700, exist_ok=True)
    return folder


def running(pid):
    """Whether a process with this id runs (another user's too)."""
    try:
        os.kill(pid, 0)
        return True
    except PermissionError:
        return True
    except OSError:
        return False


def plural(count, word):
    return f"{count} {word}" if count == 1 else f"{count} {word}es" if word.endswith("s") else f"{count} {word}s"


def tally(folder, processes=None):
    """Counts test outcomes across readable .trx files, falling back to console outcomes on missing or malformed .trx."""
    counts = {}
    if processes:
        for process in processes:
            trx_list = trx.trx_files([process.folder])
            parsed = []
            all_ok = bool(trx_list)
            for file in trx_list:
                rows, ok = read_trx_results(file)
                if not ok:
                    all_ok = False
                    break
                parsed.extend(rows)
            if all_ok:
                for _, _, _, outcome in parsed:
                    said = {"NotExecuted": "skipped"}.get(outcome, outcome.lower())
                    counts[said] = counts.get(said, 0) + 1
            else:
                for outcome, n in process.counts().items():
                    if n:
                        said = outcome.lower()
                        counts[said] = counts.get(said, 0) + n
        return counts
    for file in trx.trx_files([folder]):
        rows, ok = read_trx_results(file)
        if not ok:
            continue
        for _, _, _, outcome in rows:
            said = {"NotExecuted": "skipped"}.get(outcome, outcome.lower())
            counts[said] = counts.get(said, 0) + 1
    return counts


def observed_trx_methods(folder):
    """Test method identities recorded in readable .trx files under folder, plus any malformed .trx paths."""
    seen = set()
    malformed = []
    for file in trx.trx_files([folder]):
        rows, ok = read_trx_results(file)
        if not ok:
            malformed.append(file)
            continue
        for _, name, _, _ in rows:
            seen.add(name.split("(", 1)[0])
    return seen, malformed


def one_process(lane, chosen, no_build=False):
    """The lane as one dotnet test of each of its projects the filter chooses a test in, xunit keeping its order: with a
    filter, each project is built and its tests listed first, one it chooses none in passed over (dotnet test fails on a
    project it runs nothing in), and a filter choosing none anywhere is said and fails."""
    running = shards.projects(lane)
    if not no_build:
        for project in running:
            built = subprocess.run(["dotnet", "build", project], cwd=ROOT, env=as_the_persons())
            if built.returncode != 0:
                return built.returncode
    if chosen:
        matched = []
        for project in running:
            # A listing that failed chooses nothing for sure, so its project runs and says what failed.
            if listing(chosen, [ASSEMBLIES[project]]) != []:
                matched.append(project)
        running = matched
        if not running:
            print(f"No test matches the filter {chosen}")
            return 1
    codes = [subprocess.run(["dotnet", "test", ASSEMBLIES[project]] + (["--filter", chosen] if chosen else []), cwd=ROOT).returncode
             for project in running]
    return next((code for code in codes if code != 0), 0)


def keep_awake():
    """On macOS, the machine held awake for the run's length, as caffeinate -is holds it, ending with this process however
    it ends: a sleep pauses a test's waits, but what it runs (a server, a game, a debugged program) may not outlast one."""
    if sys.platform == "darwin" and shutil.which("caffeinate"):
        subprocess.Popen(["caffeinate", "-is", "-w", str(os.getpid())], stdin=subprocess.DEVNULL)


_said = set()
_saying = threading.Lock()


def say_once(line):
    """Prints a line every process tells alike, the first time one does."""
    with _saying:
        if line not in _said:
            _said.add(line)
            print(f"  {line}", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("filter", nargs="?", default="", help="dotnet test's --filter, as `just test Editing` gives it")
    parser.add_argument("count", nargs="?", default="", help="how many processes, as `just test Editing 2` gives it")
    parser.add_argument("--processes", type=int, help="how many processes the first phase runs at once (default: "
                        "PASSENGER_TEST_PROCESSES, else half the processors up to 20, 1 per 3 GB total and 1 per 2 GB available after 2 GB)")
    parser.add_argument("--no-build", action="store_true", help="skip building the test projects before running")
    parser.add_argument("--plan", action="store_true", help="say how the classes would be dealt, and run none")
    lanes = parser.add_mutually_exclusive_group()
    lanes.add_argument("--lane", choices=shards.LANES, default="all", help="the part of the suite to run: the gate's "
                       "[Gate] tests and the unit tests, the report lane's every other test, or all (the default)")
    lanes.add_argument("--gate", dest="lane", action="store_const", const="gate", help="--lane gate")
    lanes.add_argument("--report", dest="lane", action="store_const", const="report", help="--lane report")
    arguments = parser.parse_args()
    if not arguments.plan:
        keep_awake()
    # As CI runs: the SDK's telemetry holds each dotnet the tests start up to 2 s at its exit to send.
    os.environ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "true"
    # Direct xUnit v3 runs without dotnet test/testhost, so mirror vstest's arch-specific DOTNET_ROOT fallback.
    if os.environ.get("DOTNET_ROOT"):
        arch = platform.machine().lower()
        arch_var = "DOTNET_ROOT_ARM64" if arch in ("arm64", "aarch64") else "DOTNET_ROOT_X64"
        os.environ.setdefault(arch_var, os.environ["DOTNET_ROOT"])
    # As just's recipes run, with no MSBuild server; every build under the run's salt, ended with it (end_builds).
    os.environ["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0"
    os.environ["MSBUILDUSESERVER"] = "0"
    os.environ[SALT] = os.environ.get(SALT, "") + RUN_SALT
    if not shutil.which("dotnet"):
        sys.exit("test-run: no dotnet is on the PATH: put the folder of a .NET with the SDK global.json asks for first on it")
    given = arguments.filter.strip()
    lane = arguments.lane
    chosen = shards.both(given, shards.lane_filter(lane))
    count = arguments.processes
    if count is None and arguments.count.strip():
        try:
            count = int(arguments.count)
        except ValueError:
            sys.exit(f"test-run: \"{arguments.count}\" is no number of processes: give a whole number, 1 or more")
    if count is None and os.environ.get("PASSENGER_TEST_PROCESSES"):
        try:
            count = int(os.environ["PASSENGER_TEST_PROCESSES"])
        except ValueError:
            sys.exit(f"test-run: PASSENGER_TEST_PROCESSES is \"{os.environ['PASSENGER_TEST_PROCESSES']}\": it must be a "
                     "whole number of processes, 1 or more")
    if count is None:
        count = default_processes()
    if count < 1:
        sys.exit(f"test-run: {count} processes cannot run the tests: give 1 or more")
    hang_seconds = parse_hang_seconds()
    if count == 1 and not arguments.plan:
        return one_process(lane, chosen, no_build=arguments.no_build)
    if TIME_SCALE in os.environ:
        # Passed on unchecked: a malformed one fails every test, saying why.
        side_by_side = os.environ[TIME_SCALE]
    else:
        side_by_side = side_by_side_scale(count)

    began = time.monotonic()
    if not arguments.no_build:
        for project in shards.projects(lane):
            built = subprocess.run(["dotnet", "build", project], cwd=ROOT, env=as_the_persons())
            if built.returncode != 0:
                return built.returncode
    tests = listing(chosen, assemblies(lane), lane=lane, raw_filter=given)
    if tests is None:
        print("test-run: dotnet test listed no tests, so none ran", file=sys.stderr)
        return 1
    if not tests:
        print(f"No test matches the filter {chosen}")
        return 1
    counts = Counter(shards.owner(test) for test in tests)
    # A class with tests the filter left out weighs its share of its seconds, by its tests in a listing of the lane.
    whole = (Counter(shards.owner(test) for test in (listing(shards.lane_filter(lane), assemblies(lane), lane=lane, raw_filter="") or []))
             if given and len(counts) > 1 else None)
    share = shards.shares(counts, whole) if whole else {}
    classes = sorted(counts)
    declared = shards.sources()
    times = shards.load(shards.TIMES, {})
    local_times = load_local_times()
    paces = {other: shards.pace(times, SYSTEM, other) for other in shards.SYSTEMS if other != SYSTEM}
    unit_classes = [name for name in classes if name.startswith(shards.UNIT_PREFIX)]
    last = [name for name in classes if not name.startswith(shards.UNIT_PREFIX) and shards.alone(name, declared)]
    rest = [name for name in classes if name not in last and not name.startswith(shards.UNIT_PREFIX)]

    direct_lane = None if given else lane
    class_methods = {}
    for test in tests:
        owner = shards.owner(test)
        method = test.split("(", 1)[0]
        class_methods.setdefault(owner, set()).add(method)
    class_methods = {owner: sorted(methods) for owner, methods in class_methods.items()}
    local_methods = local_times.get("methods", {}) if local_times else {}
    split_threshold = GATE_SPLIT_THRESHOLD_SECONDS if lane == "gate" else FULL_SPLIT_THRESHOLD_SECONDS

    units = {}
    unit_methods = {}
    unit_resource = {}
    unit_weights = {}
    side = set()
    proc_alone = set()
    for name in rest:
        group = local_group(name, declared)
        cls_weight = weight(name, times, share, lane, paces, local_times)
        methods = class_methods.get(name, [])
        can_split = (direct_lane is not None and count > 1 and len(methods) > 1
                     and not (group and resource_limit(group, count) == 1) and cls_weight > split_threshold)
        if can_split:
            fallback = cls_weight / len(methods)
            for method in methods:
                short = method[len(trx.PREFIX):] if method.startswith(trx.PREFIX) else method
                unit = f"@{short}"
                units[unit] = [name]
                unit_methods[unit] = [method]
                unit_weights[unit] = local_methods.get(method, fallback)
                if group:
                    unit_resource[unit] = group
                if shards.process_alone(name, declared):
                    proc_alone.add(unit)
                elif not group and shards.beside(name, declared):
                    side.add(unit)
            continue
        if group and resource_limit(group, count) == 1:
            unit = f"[{group}]"
        else:
            unit = name
        units.setdefault(unit, []).append(name)
        unit_methods.setdefault(unit, []).extend(methods)
        unit_weights[unit] = unit_weights.get(unit, 0.0) + cls_weight
        if group:
            unit_resource[unit] = group
        if shards.process_alone(name, declared):
            proc_alone.add(unit)
        elif not group and shards.beside(name, declared):
            side.add(unit)
    side -= proc_alone
    hands, totals, job_resources = build_jobs(units, unit_weights, side, proc_alone, count, unit_resource, has_units=bool(unit_classes))
    if arguments.plan:
        has_local = bool(local_times and (local_times.get(lane) or local_times.get("methods")
                                          or (lane == "all" and local_times.get("gate") and local_times.get("report"))))
        times_source = f"local and CI's {SYSTEM} times" if has_local else f"CI's {SYSTEM} times"
        print(f"{plural(len(tests), 'test')} of {'the suite' if lane == 'all' else f'the {lane} lane'}"
              f"{f' matching {given}' if given else ''} in {plural(len(classes), 'class')}, from "
              f"{', '.join(shards.shown(p) for p in shards.projects(lane))}")

        def partly(name):
            return f"  ({counts[name]} of its {whole[name]} tests)" if whole and name in counts and counts[name] < whole[name] else ""
        if count == 1:
            for number, (hand, total) in enumerate(zip(hands, totals), 1):
                print(f"\nProcess {number} (sequential, 1 process; xUnit runs Window/Beside/ProcessAlone then Alone), "
                      f"about {total / 60:.1f} minutes by {times_source}:")
                for unit in hand:
                    grouped = unit.startswith("[")
                    tag = "  (beside)" if unit in side else "  (process_alone)" if unit in proc_alone else ""
                    print(f"  {unit:<44} {unit_weights[unit]:>7.1f}" + (f"  ({', '.join(units[unit])})" if grouped else "")
                          + ("" if grouped else partly(unit)) + tag)
            if hands or last:
                alone_total = sum(weight(n, times, share, lane, paces, local_times) for n in last)
                print(f"\nAlone, after them in the same process, about {alone_total / 60:.1f} minutes by {times_source}:")
                for name in last:
                    print(f"  {name:<44} {weight(name, times, share, lane, paces, local_times):>7.1f}" + partly(name)
                          + ("" if name in declared else "  (not in the sources)"))
            if unit_classes:
                after = ", after Passenger.Tests" if (hands or last) else ""
                print(f"\nUnit tests (sequential, 1 process{after}): {plural(len(unit_classes), 'class')}")
            return 0
        print(f"Phase 1 pool: up to {plural(count, 'process')} at once across {plural(len(hands) + (1 if unit_classes else 0), 'job')}")
        if unit_classes:
            print(f"\nUnit tests (pool job, parallel in Passenger.UnitTests): {plural(len(unit_classes), 'class')}")
        for number, (hand, total, res) in enumerate(zip(hands, totals, job_resources), 1):
            res_note = f" [{res}, max {resource_limit(res, count)}]" if res else ""
            print(f"\nJob {number}{res_note}, about {total / 60:.1f} minutes by {times_source}:")
            for unit in hand:
                grouped = unit.startswith("[")
                tag = "  (beside)" if unit in side else "  (process_alone)" if unit in proc_alone else ""
                print(f"  {unit:<44} {unit_weights[unit]:>7.1f}" + (f"  ({', '.join(units[unit])})" if grouped else "")
                      + ("" if grouped else partly(unit)) + tag)
        alone_total = sum(weight(n, times, share, lane, paces, local_times) for n in last)
        print(f"\nAlone, after them, about {alone_total / 60:.1f} minutes by {times_source}:")
        for name in last:
            print(f"  {name:<44} {weight(name, times, share, lane, paces, local_times):>7.1f}" + partly(name)
                  + ("" if name in declared else "  (not in the sources)"))
        return 0

    shutil.rmtree(RESULTS, ignore_errors=True)
    os.makedirs(RESULTS)
    cpu = os.cpu_count() or 1
    worker_env = None
    unit_env = None
    if count >= 4 and cpu >= 8:
        worker_env = {
            "DOTNET_PROCESSOR_COUNT": str(max(4, min(6, cpu // max(1, count // 2)))),
            "DOTNET_GCHeapCount": "2",
        }
        unit_env = {
            "DOTNET_PROCESSOR_COUNT": str(min(12, cpu)),
            "DOTNET_GCHeapCount": "4",
        }

    queue = []
    if unit_classes:
        queue.append(("Unit tests", unit_classes, os.path.join(RESULTS, "unit-tests"), False, None,
                      f"Unit tests: {plural(len(unit_classes), 'class')}, parallel in Passenger.UnitTests",
                      None, unit_env))
    for number, (hand, total, res) in enumerate(zip(hands, totals, job_resources), 1):
        members = sorted({name for unit in hand for name in units[unit]})
        has_split = any(unit.startswith("@") for unit in hand)
        job_methods = [m for unit in hand for m in unit_methods.get(unit, [])]
        use_methods = job_methods if (direct_lane is not None and (has_split or len(job_methods) <= MAX_DIRECT_METHOD_ARGS)) else None
        grouped = [unit for unit in hand if unit.startswith("[")]
        label = f"Process {number}" if len(hands) <= count else f"Job {number}"
        res_note = f", using {res}" if res and not grouped else ""
        items = f"{plural(len(job_methods), 'method')} in {plural(len(members), 'class')}" if has_split else plural(len(members), "class")
        desc = (f"{label}: {items}, about {total / 60:.1f} minutes"
                + (f", with {', '.join(grouped)}" if grouped else "") + res_note)
        queue.append((label, members, os.path.join(RESULTS, f"process-{number}"), True, res, desc, use_methods, worker_env))
    max_at_once = min(count, len(queue))
    print(f"\n{plural(len(tests), 'test')} in {plural(len(classes), 'class')}: {plural(len(rest) + len(unit_classes), 'class')} in "
          f"{plural(len(queue), 'job')} (up to {plural(max_at_once, 'process')} at once), then {plural(len(last), 'class')} alone. "
          f"Results and each process's log: {os.path.relpath(RESULTS, ROOT)}", flush=True)
    failed_any = False
    processes = []
    active = []
    active_res = Counter()
    proc_res = {}
    pending = list(queue)

    defer_depth = 0
    pending_signal = None
    prev_handlers = {}

    def on_signal(signum, _frame):
        nonlocal pending_signal
        if defer_depth > 0:
            if pending_signal is None:
                pending_signal = signum
            return
        if signum == signal.SIGINT:
            raise KeyboardInterrupt
        raise _StopSignal(signum)

    @contextlib.contextmanager
    def defer_signals():
        nonlocal defer_depth, pending_signal
        defer_depth += 1
        try:
            yield
        finally:
            defer_depth -= 1
        if defer_depth == 0 and pending_signal is not None:
            sig = pending_signal
            pending_signal = None
            if sig == signal.SIGINT:
                raise KeyboardInterrupt
            raise _StopSignal(sig)

    sig_names = ("SIGINT",) if sys.platform == "win32" else ("SIGINT", "SIGTERM", "SIGHUP")
    for sig_name in sig_names:
        if hasattr(signal, sig_name):
            sig = getattr(signal, sig_name)
            prev = signal.getsignal(sig)
            if prev != signal.SIG_IGN:
                prev_handlers[sig] = prev
                signal.signal(sig, on_signal)

    def launch_ready():
        while len(active) < count and pending:
            pick = next((i for i, item in enumerate(pending)
                         if item[4] is None or active_res[item[4]] < resource_limit(item[4], count)), None)
            if pick is None:
                break
            label, members, folder, filter_classes, res, desc, job_methods, env_extra = pending.pop(pick)
            print(f"  {desc}", flush=True)
            with defer_signals():
                proc = Process(label, members, chosen, folder, side_by_side, shown=False, filter_classes=filter_classes,
                               direct_lane=direct_lane, methods=job_methods, env_extra=env_extra, hang_seconds=hang_seconds)
                processes.append(proc)
            active.append(proc)
            if res:
                active_res[res] += 1
                proc_res[proc] = res

    try:
        launch_ready()
        report = time.monotonic()
        while active:
            time.sleep(0.25)
            finished = []
            for process in list(active):
                process.check_hang()
                if process.process.poll() is not None:
                    code = process.end()
                    if process.never_began():
                        print(f"  {process.label} ended with no test begun, xUnit's adapter having refused the test program's "
                              "description of itself: started again", flush=True)
                        with defer_signals():
                            second = process.again()
                            processes[processes.index(process)] = second
                            active[active.index(process)] = second
                            if process in proc_res:
                                proc_res[second] = proc_res.pop(process)
                        continue
                    counts = process.counts()
                    failed_any |= code != 0 or process.hung
                    print(f"  {process.label} ended after {process.minutes():.1f} minutes: {counts['Passed']} passed, "
                          f"{counts['Failed']} failed, {counts['Skipped']} skipped"
                          + (f" (exit code {code}; its log: {os.path.relpath(process.log_path, ROOT)})" if code or process.hung else ""),
                          flush=True)
                    for name, outcome, message in failures(process.folder):
                        print(f"    {name} ({outcome})" + (f"\n      {message}" if message else ""), flush=True)
                    finished.append(process)
            if finished:
                for process in finished:
                    if (res := proc_res.pop(process, None)):
                        active_res[res] -= 1
                active = [p for p in active if p not in finished]
                launch_ready()
            if active and time.monotonic() - report >= 60:
                report = time.monotonic()
                tail = f" ({len(pending)} queued)" if pending else ""
                print("  " + "; ".join(f"{p.label}: {c['Passed']} passed, {c['Failed']} failed" for p in active
                                       for c in [p.counts()]) + tail, flush=True)
        for process in processes:
            if not process.log.closed:
                failed_any |= process.end() != 0 or process.hung
        stop(processes, reraise=True)
        first = time.monotonic()

        if last:
            print(f"\n{plural(len(last), 'class')} alone, in one process with nothing beside it:", flush=True)
            with defer_signals():
                alone_process = Process("Alone", last, chosen, os.path.join(RESULTS, "alone"), None, shown=True,
                                        direct_lane=direct_lane, hang_seconds=hang_seconds)
                processes.append(alone_process)
            alone_process.wait_with_watchdog()
            code = alone_process.end()
            if alone_process.never_began():
                with defer_signals():
                    alone_process = processes[-1] = alone_process.again()
                alone_process.wait_with_watchdog()
                code = alone_process.end()
            failed_any |= code != 0 or alone_process.hung
    except KeyboardInterrupt:
        print("\ntest-run: stopped", file=sys.stderr)
        return 130
    except _StopSignal as stopped:
        print(f"\ntest-run: stopped by signal {stopped.signum}", file=sys.stderr)
        return 128 + stopped.signum
    finally:
        stop(processes, reraise=False)
        for sig, prev in prev_handlers.items():
            signal.signal(sig, prev)

    shards.drop_whole_dumps()
    if not given:
        save_local_times(lane, RESULTS)
    counts = tally(RESULTS, processes)
    failed = failures(RESULTS)
    expected_methods = {test.split("(", 1)[0] for test in tests}
    observed_methods, malformed_trx = observed_trx_methods(RESULTS)
    missing_methods = sorted(expected_methods - observed_methods)
    missing_trx = [p.label for p in processes if not p.hung and p.process.returncode == 0 and not trx.trx_files([p.folder])]
    if missing_trx or missing_methods or malformed_trx:
        failed_any = True
    print(f"\n{plural(sum(counts.values()), 'test')}: " + ", ".join(f"{n} {said}" for said, n in sorted(counts.items()))
          + f". The build and the processes side by side {(first - began) / 60:.1f} minutes, those alone "
          f"{(time.monotonic() - first) / 60:.1f}, {(time.monotonic() - began) / 60:.1f} in all.")
    for name, outcome, message in failed:
        print(f"  {name} ({outcome})" + (f"\n      {message}" if message else ""))
    for process in processes:
        hangs = os.path.join(process.folder, shards.HANGS)
        if os.path.isdir(hangs) and os.listdir(hangs):
            print(f"{process.label} hung: what it left (the hung tests' report, and blame's dumps but on macOS) is in "
                  f"{os.path.relpath(hangs, ROOT)}")
    if twice := [process for process in processes if process.tried]:
        print(f"test-run: {plural(len(twice), 'process')} had to be started twice, as no test had begun in the first (xUnit's adapter "
              "read its console runner's waiting line as JSON): "
              + ", ".join(f"{process.label} ({os.path.relpath(process.folder, ROOT)}-unbegun)" for process in twice))
    if malformed_trx:
        shown_bad = ", ".join(os.path.relpath(f, ROOT) for f in malformed_trx)
        print(f"test-run: {plural(len(malformed_trx), 'malformed .trx file')} could not be read: {shown_bad}")
    if missing_trx:
        print(f"test-run: {plural(len(missing_trx), 'process')} exited 0 without writing a .trx file: {', '.join(missing_trx)}")
    if missing_methods:
        shown_missing = ", ".join(missing_methods[:20])
        more = f" (+{len(missing_methods) - 20} more)" if len(missing_methods) > 20 else ""
        print(f"test-run: {plural(len(missing_methods), 'selected test method')} produced no .trx result: {shown_missing}{more}")
    if failed_any and not failed and not missing_methods and not missing_trx and not malformed_trx:
        print("A process ended with a failure and no failed test in its results: its log says what crashed or hung")
    return 1 if failed_any or failed else 0


if __name__ == "__main__":
    temporary = run_temporary()
    restore_cache = None
    if temporary:
        os.environ["TMPDIR"] = temporary
        restore_cache = os.path.join(temporary, "restore-cache")
    else:
        restore_cache = os.path.join(ROOT, "artifacts", "test-results", f"restore-cache-{os.getpid()}")
    os.makedirs(restore_cache, exist_ok=True)
    os.environ["PASSENGER_TEST_RESTORE_CACHE"] = restore_cache
    try:
        code = main()
    finally:
        end_builds()
        if temporary:
            shutil.rmtree(temporary, ignore_errors=True)
        elif restore_cache:
            shutil.rmtree(restore_cache, ignore_errors=True)
    sys.exit(code)
