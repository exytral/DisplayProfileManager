"""List pinned dependencies beside the latest available versions. Reads only; changes nothing.

Usage: python tools/check-dependencies.py [--warn] [repo-path]
Exit codes: 0 all current, 1 updates available, 2 something could not be checked.
--warn exits 0 in every case and adds a warning to GitHub Actions runs for each result that needs attention.
Packages, actions and Python are compared with stable releases. The AMD SDK has a pinned commit, compared with AMD's newest commit.
Set GITHUB_TOKEN to raise GitHub's request limit. Read the release notes before updating.
"""
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import threading
import urllib.error
import urllib.request
import xml.etree.ElementTree as ElementTree

# System.Management follows the .NET major version that the app targets
SAME_MAJOR = {"System.Management"}
TIME_LIMIT = 120
REQUEST_TIMEOUT = 10
# Stable versions only; "1.0-1" is a post-release in Python but a prerelease in NuGet
NUGET = re.compile(r"(?P<release>\d+(?:\.\d+){0,3})(?:\+[\w.-]+)?", re.A)
PYTHON = re.compile(r"v?(?:(?P<epoch>\d+)!)?(?P<release>\d+(?:\.\d+)*)(?P<post>-\d+|[-_.]?(?:post|rev|r)[-_.]?\d*)?", re.A | re.I)


class CheckError(Exception):
    """A failure whose message is safe to print."""


def describe(error):
    # Other exceptions can quote request headers, so only their type is shown
    if isinstance(error, CheckError):
        return str(error)
    if isinstance(error, urllib.error.HTTPError):
        return f"HTTP {error.code}"
    return type(error).__name__


def key(version, style):
    match = style.fullmatch(version)
    if not match:
        raise CheckError("unsupported version format")
    release = [int(part) for part in match["release"].split(".")]
    while len(release) > 1 and release[-1] == 0:
        release.pop()
    parts = match.groupdict()
    post = parts.get("post")
    return int(parts.get("epoch") or 0), tuple(release), int(re.sub(r"\D", "", post) or 0) if post else -1


def stable(versions, style, major=None):
    """Return stable versions, newest first."""
    found = [v for v in versions if style.fullmatch(v)]
    if major is not None:
        found = [v for v in found if key(v, style)[1][0] == major]
    return sorted(found, key=lambda v: key(v, style), reverse=True)


def first(versions):
    for version in versions:
        return version
    raise CheckError("no stable release found")


class Sources:
    """Looks up the latest versions."""

    def __init__(self, token=None):
        self._token = token
        self._nuget = None

    def fetch(self, url):
        request = urllib.request.Request(url, headers={"User-Agent": "dependency-check"})
        if self._token and url.startswith("https://api.github.com/"):
            # Never follows a redirect to another site
            request.add_unredirected_header("Authorization", f"Bearer {self._token}")
        with urllib.request.urlopen(request, timeout=REQUEST_TIMEOUT) as response:
            return json.load(response)

    def tags(self, repo, prefix):
        """Return each tag name with the Git object it points to."""
        refs = self.fetch(f"https://api.github.com/repos/{repo}/git/matching-refs/tags/{prefix}")
        return {ref["ref"].removeprefix("refs/tags/"): ref["object"] for ref in refs}

    def nuget(self, name, pin):
        if not self._nuget:
            services = self.fetch("https://api.nuget.org/v3/index.json")["resources"]
            self._nuget = first(r["@id"] for r in services if r["@type"] == "RegistrationsBaseUrl")
        pages = self.fetch(f"{self._nuget.rstrip('/')}/{name.lower()}/index.json")["items"]
        entries = [leaf["catalogEntry"] for page in pages for leaf in (page.get("items") or self.fetch(page["@id"])["items"])]
        listed = [entry["version"] for entry in entries if entry.get("listed", True)]
        return first(stable(listed, NUGET, key(pin, NUGET)[1][0] if name in SAME_MAJOR else None))

    def pypi(self, name, pin):
        releases = self.fetch(f"https://pypi.org/pypi/{name}/json")["releases"]
        return first(stable((v for v, files in releases.items() if any(not f["yanked"] for f in files)), PYTHON))

    def action(self, name, pin):
        """Return the newest major tag that points to the same commit as a published stable release."""
        tags = self.tags(name, "v")

        def commit(tag):
            target = tags[tag]
            while target["type"] == "tag":
                target = self.fetch(f"https://api.github.com/repos/{name}/git/tags/{target['sha']}")["object"]
            return target["sha"]

        def released(tag):
            try:
                release = self.fetch(f"https://api.github.com/repos/{name}/releases/tags/{tag}")
            except urllib.error.HTTPError as error:
                if error.code == 404:
                    error.close()
                    return False
                raise
            return not release["prerelease"] and not release["draft"]

        majors = sorted((int(t[1:]) for t in tags if re.fullmatch(r"v\d+", t)), reverse=True)
        for major in majors:
            if major < int(pin[1:].split(".")[0]):
                break
            alias = commit(f"v{major}")
            versions = stable((t for t in tags if re.fullmatch(rf"v{major}(\.\d+)*", t)), PYTHON)
            if any(commit(t) == alias and released(t) for t in versions):
                return f"v{major}"
        raise CheckError("no stable release confirmed")

    def python(self, name, pin):
        return first(stable((t.removeprefix("v") for t in self.tags("python/cpython", "v3.")), PYTHON))

    def adlx(self, name, pin):
        return self.fetch(f"https://api.github.com/repos/{name}/commits/HEAD")["sha"]


def lookup(sources, kind, name, pin):
    """Return the latest version and whether the pin is current."""
    if pin is None:
        raise CheckError("unsupported pin format")
    if kind == "GitHub Action":
        latest = sources.action(name, pin)
        return latest, int(pin[1:].split(".")[0]) >= int(latest[1:])
    if kind == "AMD SDK":
        latest = sources.adlx(name, pin)
        return latest, pin == latest
    latest = {"NuGet": sources.nuget, "Python package": sources.pypi, "Python": sources.python}[kind](name, pin)
    style = NUGET if kind == "NuGet" else PYTHON
    return latest, key(pin, style) >= key(latest, style)


def nuget_pins(text):
    for item in ElementTree.fromstring(text).iter():
        if item.tag.rpartition("}")[2] == "PackageReference":
            child = next((c.text for c in item if c.tag.rpartition("}")[2] == "Version"), None)
            pin = (item.get("Version") or child or "").strip()
            yield "NuGet", item.get("Include") or item.get("Update"), pin if NUGET.fullmatch(pin) else None


def package_pins(text):
    for line in text.splitlines():
        line = line.split("#")[0].strip()
        if line:
            match = re.fullmatch(r"([\w.-]+)\s*==\s*([^\s;]+)", line)
            yield "Python package", match[1] if match else line, match[2] if match and PYTHON.fullmatch(match[2]) else None


def workflow_values(text, name):
    """Return the values written one per line, and None for each one written any other way."""
    text = re.sub(r"(^|\s)#.*", "", text)
    values = re.findall(rf"^[ \t]*(?:-[ \t]+)?{name}:[ \t]*[\"']?([^\s\"',{{}}\[\]]+)[\"']?[ \t]*$", text, re.M)
    return values + [None] * (len(re.findall(rf"(?<![\w-])[\"']?{name}[\"']?\s*:", text)) - len(values))


def action_pins(text):
    for value in workflow_values(text, "uses"):
        if not (value or "").startswith("./"):
            match = re.fullmatch(r"([\w.-]+/[\w.-]+)(?:/[^@]+)?@(v\d+(?:\.\d+)*)", value or "")
            yield "GitHub Action", match[1] if match else (value or "unreadable step").split("@")[0], match[2] if match else None


def workflow_python_pins(text):
    for value in workflow_values(text, "python-version"):
        yield "Python", "Python", value if value and PYTHON.fullmatch(value) else None


def sdk_pins(text):
    for pin in re.findall(r"\$commit\s*=\s*[\"']([0-9a-f]{40})[\"']", text):
        yield "AMD SDK", "GPUOpen-LibrariesAndSDKs/ADLX", pin


# Every source must contain at least one pin
SOURCES = (
    ("project files", ("*.csproj", "*.props"), nuget_pins),
    ("Builder requirements", ("DPMBuilder/requirements*.txt",), package_pins),
    ("workflow actions", (".github/workflows/*.yml", ".github/workflows/*.yaml"), action_pins),
    ("workflow Python", (".github/workflows/*.yml", ".github/workflows/*.yaml"), workflow_python_pins),
    ("AMD SDK script", ("DisplayProfileManager.AmdVrr/Fetch-Sdk.ps1",), sdk_pins),
)


def collect(repo):
    """Return every pin as (kind, name, version), and the sources without one. The version is None when its format is not supported."""
    found, missing = set(), []
    for source, patterns, read in SOURCES:
        run = subprocess.run(["git", "-C", str(repo), "ls-files", "-z", "--", *patterns], capture_output=True, encoding="utf-8")
        if run.returncode:
            raise CheckError("not a Git checkout")
        pins = {pin for path in run.stdout.split("\0") if path for pin in read((repo / path).read_text(encoding="utf-8-sig"))}
        found |= pins
        if not pins:
            missing.append(source)
    return sorted(found, key=lambda pin: (pin[0], pin[1].lower(), pin[2] or "")), missing


def report(repo, sources, warn):
    pins, missing = collect(repo)
    updates = failures = 0
    for kind, name, pin in pins:
        try:
            latest, current = lookup(sources, kind, name, pin)
            status = "current" if current else "UPDATE"
            updates += not current
        except Exception as error:
            latest, status = "?", f"NOT CHECKED ({describe(error)})"
            failures += 1
        shown = (pin or "?")[:12]
        print(f"{kind:15} {name:34} {shown:13} {latest[:12]:13} {status}")
        if status != "current":
            warn(f"{name} {shown}: " + (f"{latest[:12]} is available" if status == "UPDATE" else status))
    for source in missing:
        failures += 1
        print(f"{source}: NOT CHECKED (no pinned versions found)")
        warn(f"{source}: NOT CHECKED (no pinned versions found)")
    print(f"\n{len(pins)} pins, {updates} with updates, {failures} not checked. Not covered: .NET SDK, Inno Setup and Visual Studio.")
    return 2 if failures else 1 if updates else 0


def main(arguments, sources=None):
    advisory = "--warn" in arguments
    def warn(message):
        if advisory and os.environ.get("GITHUB_ACTIONS") == "true":
            message = message.replace("%", "%25").replace("\r", " ").replace("\n", " ")
            print(f"::warning title=Dependencies::{message}")

    def stop():
        print("NOT CHECKED (time limit reached)")
        warn("NOT CHECKED (time limit reached)")
        sys.stdout.flush()
        os._exit(0 if advisory else 2)

    # Ends the process even while a request or Git is still waiting
    limit = threading.Timer(TIME_LIMIT, stop)
    limit.daemon = True
    limit.start()
    try:
        repo = Path(next((a for a in arguments if a != "--warn"), ".")).resolve()
        result = report(repo, sources or Sources(os.environ.get("GITHUB_TOKEN")), warn)
    except Exception as error:
        print(f"NOT CHECKED ({describe(error)})")
        warn(f"NOT CHECKED ({describe(error)})")
        result = 2
    finally:
        limit.cancel()
    return 0 if advisory else result


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
