"""Linux-only, single-threaded controller. Never signal a process found by name."""
import ctypes
from datetime import datetime, timezone
import fcntl
import os
from pathlib import Path
import re
import resource
import signal
import stat
import subprocess
import time


LOCK = Path("/var/tmp/rimworld-ufhi-qa.lock")
GAME = re.compile(r"rimworld(?:linux|win|win64|osx)?(?:\.x86(?:_64)?|\.exe|\.bin)?", re.I)
TEST = re.compile(r"(?:^|/)(?:tools/(?:compare\.sh|smoke\.sh|check_lasers\.py)|qa/run\.py)$", re.I)
MIB = 1024 ** 2
MAX_RSS = 5120 * MIB
MAX_FILE = 64 * MIB
# RLIMIT_FSIZE covers the CLR's anonymous executable backing file too.
GAME_FILE = 512 * MIB
cancelled = None


class Busy(RuntimeError):
    pass


def lock():
    # A single persistent inode across checkouts, users and TMPDIR values.
    # No writes, truncation, unlink or explicit LOCK_UN (children inherit it).
    flags = os.O_RDONLY | os.O_NOFOLLOW | os.O_CLOEXEC | os.O_NONBLOCK
    try:
        fd = os.open(LOCK, flags | os.O_CREAT | os.O_EXCL, 0o444)
        os.fchmod(fd, 0o444)
    except FileExistsError:
        fd = os.open(LOCK, flags)
    try:
        info = os.fstat(fd)
        if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1:
            raise RuntimeError("unsafe lock file")
        fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        verify_lock(fd)
        return fd
    except BlockingIOError as exc:
        os.close(fd)
        raise Busy(f"lock held: {LOCK}") from exc
    except BaseException:
        os.close(fd)
        raise


def verify_lock(fd):
    if not os.path.samestat(os.fstat(fd), LOCK.lstat()):
        raise Busy("lock inode changed")


def identify(comm, argv, exe=""):
    if GAME.fullmatch(comm) or comm.lower().startswith("rimworldlinux"):
        return "game"
    if comm.lower() in ("compare.sh", "smoke.sh"):
        return "test"
    for index, word in enumerate([exe, *argv]):
        name = word.replace("\\", "/").removesuffix(" (deleted)")
        if "\n" in name:
            continue
        if GAME.fullmatch(name.rsplit("/", 1)[-1]):
            return "game"
        if name.endswith("qa/run.py") and index > 0:
            args = argv[index:]
            if args == ["status"] or (args[:1] == ["matrix"] and args[1:2] in
                                      (["list"], ["plan"], ["analyze"], ["merge"])):
                continue
        if TEST.search(name) or name.removeprefix("./") in ("compare.sh", "smoke.sh", "check_lasers.py"):
            return "test"
    return None


def conflicts():
    found = []
    for entry in Path("/proc").iterdir():
        if not entry.name.isdecimal() or int(entry.name) == os.getpid():
            continue
        try:
            comm = (entry / "comm").read_bytes().decode(errors="replace").strip()
            argv = os.fsdecode((entry / "cmdline").read_bytes()).rstrip("\0").split("\0")
            try:
                exe = os.readlink(entry / "exe")
            except (PermissionError, FileNotFoundError):
                exe = ""
        except (FileNotFoundError, ProcessLookupError):
            continue
        kind = identify(comm, argv, exe)
        if kind:
            found.append({"pid": int(entry.name), "kind": kind, "comm": comm})
    return found


def check_cancel():
    if cancelled:
        raise InterruptedError(f"received {cancelled.name}")


def idle(fd):
    verify_lock(fd)
    check_cancel()
    busy = conflicts()
    if busy:
        raise Busy(f"existing process: {busy}")


def serial(fd, launch):
    for name in ("baseline", "patched"):
        idle(fd)
        launch(name)
        if children(os.getpid()):
            raise RuntimeError(f"{name}: children left after cleanup")
        idle(fd)


def setup():
    def stop(signum, frame):
        global cancelled
        cancelled = signal.Signals(signum)

    for sig in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP, signal.SIGQUIT):
        signal.signal(sig, stop)
    # Adopt orphans, including descendants that called setsid inside bwrap.
    libc = ctypes.CDLL(None, use_errno=True)
    if libc.prctl(36, 1, 0, 0, 0):  # PR_SET_CHILD_SUBREAPER
        raise OSError(ctypes.get_errno(), "prctl")
    os.nice(10)
    os.sched_setaffinity(0, sorted(os.sched_getaffinity(0))[:4])
    resource.setrlimit(resource.RLIMIT_CORE, (0, 0))
    resource.setrlimit(resource.RLIMIT_FSIZE, (MAX_FILE, GAME_FILE))


def children(pid):
    return (Path("/proc") / str(pid) / "task" / str(pid) / "children").read_text().split()


def check_external(fd):
    """While our own sandbox is visible, reject any other game or test tree."""
    verify_lock(fd)
    for hit in conflicts():
        pid = hit["pid"]
        try:
            while pid > 1 and pid != os.getpid():
                status = Path(f"/proc/{pid}/status").read_text(errors="replace")
                pid = int(re.search(r"(?m)^PPid:\s*(\d+)", status)[1])
        except (FileNotFoundError, ProcessLookupError):
            continue
        if pid != os.getpid():
            raise Busy(f"external process during matrix: {hit}")


def track_clr(pid, record):
    try:
        for path in Path(f"/proc/{pid}/fd").iterdir():
            try:
                if os.readlink(path).startswith("/memfd:doublemapper"):
                    record["peak_doublemapper_bytes"] = max(
                        record.get("peak_doublemapper_bytes", 0), path.stat().st_size)
                    return
            except FileNotFoundError:
                continue
    except PermissionError:
        record["doublemapper_unreadable"] = True


def track_game(pid, record):
    # Only record descendants. Process-table matches outside this tree are never signalled.
    try:
        if (Path("/proc") / str(pid) / "comm").read_text().strip() == "RimWorld":
            observed = record.setdefault("game_pid", int(pid))
            if observed != int(pid):
                raise RuntimeError("multiple game processes in sandbox")
            record.setdefault("game_seen", datetime.now(timezone.utc).isoformat())
            track_clr(pid, record)
        for child in children(pid):
            track_game(child, record)
    except (ProcessLookupError, FileNotFoundError):
        pass


def tree_rss(pid):
    try:
        pages = int((Path("/proc") / str(pid) / "statm").read_text().split()[1])
        return pages * os.sysconf("SC_PAGE_SIZE") + sum(tree_rss(p) for p in children(pid))
    except (FileNotFoundError, ProcessLookupError):
        return 0


def drain():
    # Only direct, unreaped children of this single-threaded runner can be
    # signalled. Their PIDs cannot be recycled until we wait for them here.
    deadline = time.monotonic() + 3
    reaped = []
    while True:
        try:
            pid, status = os.waitpid(-1, os.WNOHANG)
        except ChildProcessError:
            return reaped
        if pid:
            reaped.append([pid, os.waitstatus_to_exitcode(status)])
            continue
        sig = signal.SIGTERM if time.monotonic() < deadline else signal.SIGKILL
        for child in children(os.getpid()):
            try:
                os.kill(int(child), sig)
            except ProcessLookupError:
                pass
        time.sleep(0.05)


def supervise(fd, command, output, seconds, record, *, env=None, ready=None):
    """One launch, including all cleanup. An expired deadline always fails."""
    idle(fd)
    start = time.monotonic()
    record["started"] = datetime.now(timezone.utc).isoformat()
    record.update(timeout_s=seconds, peak_rss_bytes=0, drained=False)
    with output.open("xb") as stream:
        proc = subprocess.Popen(command, stdin=subprocess.DEVNULL, stdout=stream,
                                stderr=subprocess.STDOUT, env=env, pass_fds=(fd,),
                                start_new_session=True)
        record["pid"] = proc.pid
        try:
            while proc.poll() is None:
                check_cancel()
                now = time.monotonic()
                if now - start >= seconds:
                    raise TimeoutError(f"deadline {seconds}s")
                rss = tree_rss(proc.pid)
                record["peak_rss_bytes"] = max(rss, record["peak_rss_bytes"])
                if rss > MAX_RSS:
                    raise RuntimeError("RSS limit")
                if "game_command" in record:
                    track_game(proc.pid, record)
                    if "matrix_batch" in record:
                        check_external(fd)
                    if os.fstat(stream.fileno()).st_size >= MAX_FILE:
                        raise RuntimeError("console limit")
                if ready and ready():
                    record["stop"] = "markers"
                    break
                time.sleep(0.15)
        finally:
            if proc.poll() is None:
                proc.terminate()
                try:
                    proc.wait(timeout=3)
                except subprocess.TimeoutExpired:
                    proc.kill()
                    proc.wait()
                    record["escalated"] = True
            record["returncode"] = proc.returncode
            record["adopted"] = drain()
            record["drained"] = True
            record["elapsed_s"] = round(time.monotonic() - start, 3)
            record["reaped"] = datetime.now(timezone.utc).isoformat()
            if "game_pid" in record:
                record["game_gone"] = not Path(f"/proc/{record['game_pid']}").exists()
    idle(fd)
    record["postcheck"] = "idle"
    if record.get("escalated") or (proc.returncode and not (
            record.get("stop") and proc.returncode == -signal.SIGTERM)):
        raise RuntimeError(f"child exit {proc.returncode}, see {output.name}")
    # bwrap's namespace init may already be a successful, waitable zombie.
    if any(code for _, code in record["adopted"]) and not record.get("stop"):
        raise RuntimeError("unexpected descendant exit")
