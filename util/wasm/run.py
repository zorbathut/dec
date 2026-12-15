#!/usr/bin/env python3
"""Build and run Dec's test suites on WebAssembly: one cell per runtime variant and suite.

Usage: util/wasm/run.py [VARIANT ...] [--suite unit|recorder_enumerator|all] [--list]

VARIANT is mono-interp, mono-aot, mono-aot-threads or coreclr-interp; none, or "all", runs every one. Each cell is published by test/wasm/host (its settings derive from test/wasm/Variant.props) and run in-process: the single-threaded cells under Node, the threaded one in headless Chrome, since .NET's threaded wasm runtime refuses Node. --list prints every discovered case, for diffing against `dotnet test --list-tests`.

Needs the wasm-tools workload in the dotnet on PATH, Node 24 or later, and for the threaded cell Chrome: --chrome, $DEC_CHROME, a chrome on PATH, or else a pinned chrome-for-testing downloaded into .tools/. See test/wasm/README.md.
"""

import argparse
import functools
import http.server
import os
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import time
import urllib.request
import zipfile

REPO = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
HOST_PROJECT = os.path.join(REPO, "test", "wasm", "host", "dec-test-wasm.csproj")
VARIANTS = ["mono-interp", "mono-aot", "mono-aot-threads", "coreclr-interp"]
SUITES = ["unit", "recorder_enumerator"]
THREADED = {"mono-aot-threads"}
SENTINEL = re.compile(r"DEC-TEST-EXIT:(\d+)")

# Bump by hand: a Stable version at least two weeks old from https://googlechromelabs.github.io/chrome-for-testing/, then rerun the threaded cell.
CHROME_VERSION = "157.0.8103.78"
CHROME_URL = f"https://storage.googleapis.com/chrome-for-testing-public/{CHROME_VERSION}/linux64/chrome-linux64.zip"

# A whole suite on the slowest cell (CoreCLR's interpreter) takes several minutes; this only catches a hang.
RUN_TIMEOUT_SECONDS = 45 * 60

# Every case prints a START line, and none takes this long, so silence this long is a hang or a crash the page didn't report.
SILENCE_TIMEOUT_SECONDS = 5 * 60


def fail(message):
    print(f"run.py: {message}", file=sys.stderr)
    sys.exit(2)


def publish_dir(variant, suite):
    return os.path.join(REPO, "test", "wasm", "host", "bin", f"{variant}-{suite}", "Release", "net11.0", "publish", "wwwroot")


def publish(variant, suite):
    out = publish_dir(variant, suite)
    # A stale publish keeps earlier fingerprinted files beside the new ones, and the entry scripts would have to guess between them.
    shutil.rmtree(os.path.dirname(out), ignore_errors=True)
    command = ["dotnet", "publish", HOST_PROJECT, "-c", "Release", f"-p:DecWasmVariant={variant}", f"-p:DecWasmSuite={suite}", "-nologo", "-v:quiet"]
    print(f"== publish {variant} {suite}", flush=True)
    started = time.monotonic()
    result = subprocess.run(command, cwd=REPO)
    if result.returncode != 0:
        return None
    print(f"== published in {time.monotonic() - started:.0f}s", flush=True)
    return out


def check_node():
    node = shutil.which("node")
    if node is None:
        fail("node not found on PATH; the single-threaded cells need Node 24 or later")
    version = subprocess.run([node, "--version"], capture_output=True, text=True).stdout.strip()
    match = re.match(r"v(\d+)\.", version)
    # .NET 11 links its wasm with exnref exception handling, which older V8s lack.
    if not match or int(match.group(1)) < 24:
        fail(f"node {version} is too old; the wasm cells need Node 24 or later")
    return node


def run_node(wwwroot, args):
    node = check_node()
    process = subprocess.Popen([node, "main.mjs", *args], cwd=wwwroot, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace")
    return stream_until_sentinel(process, lambda line: line)


def find_chrome(explicit):
    if explicit:
        return explicit
    if os.environ.get("DEC_CHROME"):
        return os.environ["DEC_CHROME"]
    for name in ["google-chrome", "google-chrome-stable", "chromium", "chromium-browser", "chrome"]:
        found = shutil.which(name)
        if found:
            return found

    target = os.path.join(REPO, ".tools", "chrome-for-testing", CHROME_VERSION)
    chrome = os.path.join(target, "chrome-linux64", "chrome")
    if not os.path.exists(chrome):
        if not sys.platform.startswith("linux"):
            fail("no Chrome found; pass --chrome or set DEC_CHROME")
        print(f"== downloading chrome-for-testing {CHROME_VERSION}", flush=True)
        os.makedirs(target, exist_ok=True)
        archive = os.path.join(target, "chrome.zip")
        urllib.request.urlretrieve(CHROME_URL, archive)
        with zipfile.ZipFile(archive) as zipped:
            for member in zipped.infolist():
                extracted = zipped.extract(member, target)
                # zipfile drops the permission bits Chrome's helpers need.
                mode = (member.external_attr >> 16) & 0o777
                if mode:
                    os.chmod(extracted, mode)
        os.remove(archive)
    return chrome


class IsolatedHandler(http.server.SimpleHTTPRequestHandler):
    # A threaded wasm build needs SharedArrayBuffer, which browsers give only to cross-origin-isolated pages.
    def end_headers(self):
        self.send_header("Cross-Origin-Opener-Policy", "same-origin")
        self.send_header("Cross-Origin-Embedder-Policy", "require-corp")
        self.send_header("Cache-Control", "no-store")
        super().end_headers()

    def log_message(self, format, *args):
        pass


# Chrome's --enable-logging=stderr writes each console message as `...:INFO:CONSOLE...] "<message>", source: <url> (<line>)`.
CONSOLE_LINE = re.compile(r':INFO:CONSOLE[^\]]*\] "(.*)", source: ')


def run_chrome(wwwroot, args, chrome_path):
    chrome = find_chrome(chrome_path)
    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(IsolatedHandler, directory=wwwroot))
    threading.Thread(target=server.serve_forever, daemon=True).start()
    # Beside the cell's build output rather than in /tmp, which may be a small shared RAM disk.
    profile = tempfile.mkdtemp(prefix="chrome-profile-", dir=os.path.dirname(os.path.dirname(wwwroot)))
    try:
        query = "&".join(f"arg={arg}" for arg in args)
        url = f"http://127.0.0.1:{server.server_address[1]}/index.html" + (f"?{query}" if query else "")
        command = [chrome, "--headless=new", "--no-sandbox", "--disable-gpu", "--no-first-run", "--no-default-browser-check", f"--user-data-dir={profile}", "--enable-logging=stderr", "--v=0", url]
        process = subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True, errors="replace")

        def console_message(line):
            match = CONSOLE_LINE.search(line)
            return match.group(1) if match else None

        return stream_until_sentinel(process, console_message)
    finally:
        server.shutdown()
        shutil.rmtree(profile, ignore_errors=True)


def stream_until_sentinel(process, extract):
    """Echoes the run's output and returns its failure count from the sentinel, or None if the run ended or hung without one."""
    started = time.monotonic()
    last_output = [started]
    stop = threading.Event()

    def watchdog():
        while not stop.wait(5):
            now = time.monotonic()
            if now - started > RUN_TIMEOUT_SECONDS or now - last_output[0] > SILENCE_TIMEOUT_SECONDS:
                print(f"run.py: no result after {now - started:.0f}s, {now - last_output[0]:.0f}s since the last output; killing the run", flush=True)
                process.kill()
                return

    threading.Thread(target=watchdog, daemon=True).start()
    code = None
    try:
        stream = process.stdout if process.stdout is not None else process.stderr
        for raw in stream:
            line = extract(raw.rstrip("\n"))
            if line is None:
                continue
            last_output[0] = time.monotonic()
            print(line, flush=True)
            match = SENTINEL.search(line)
            if match:
                code = int(match.group(1))
                break
    finally:
        stop.set()
        if process.poll() is None:
            process.kill()
        process.wait()
    return code


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("variants", nargs="*", default=["all"])
    parser.add_argument("--suite", default="all", choices=SUITES + ["all"])
    parser.add_argument("--list", action="store_true", help="print every discovered case")
    parser.add_argument("--chrome", help="the Chrome binary for the threaded cell")
    options = parser.parse_args()

    variants = VARIANTS if options.variants == ["all"] else options.variants
    for variant in variants:
        if variant not in VARIANTS:
            fail(f"unknown variant {variant}; expected one of {', '.join(VARIANTS)} or all")
    suites = SUITES if options.suite == "all" else [options.suite]
    args = ["--list"] if options.list else []

    outcomes = []
    for variant in variants:
        for suite in suites:
            wwwroot = publish(variant, suite)
            if wwwroot is None:
                outcomes.append((variant, suite, "publish failed"))
                continue
            print(f"== run {variant} {suite}", flush=True)
            started = time.monotonic()
            if variant in THREADED:
                code = run_chrome(wwwroot, args, options.chrome)
            else:
                code = run_node(wwwroot, args)
            elapsed = time.monotonic() - started
            if code is None:
                outcomes.append((variant, suite, f"no result (crashed or hung) after {elapsed:.0f}s"))
            elif code != 0:
                outcomes.append((variant, suite, f"{code} failures in {elapsed:.0f}s"))
            else:
                outcomes.append((variant, suite, f"passed in {elapsed:.0f}s"))

    print("== summary")
    for variant, suite, outcome in outcomes:
        print(f"{variant:18} {suite:20} {outcome}")
    sys.exit(0 if all(outcome.startswith("passed") for _, _, outcome in outcomes) else 1)


if __name__ == "__main__":
    main()
