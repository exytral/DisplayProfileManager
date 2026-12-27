import contextlib
import importlib.util
import io
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest import mock
import urllib.error

SPEC = importlib.util.spec_from_file_location("check_dependencies", Path(__file__).with_name("check-dependencies.py"))
check = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(check)

FILES = {
    "App.csproj": '<Project><ItemGroup><PackageReference Include="Attribute" Version="1.0.0" />'
                  '<PackageReference Include="Child"><Version>2.0</Version></PackageReference></ItemGroup></Project>',
    "DPMBuilder/requirements-build.txt": "# note\nplain==1.0\nspaced == 2.0  # why\n",
    ".github/workflows/build.yml": "steps:\n  - uses: owner/first@v1\n  - name: Second\n    uses: owner/second/path@v2.1\n"
                                   '    with:\n      python-version: "3.15.2"\n  - uses: ./local\n',
    "DisplayProfileManager.AmdVrr/Fetch-Sdk.ps1": f"$commit = '{'a' * 40}'\n",
}


class FakeSources(check.Sources):
    def __init__(self, answers):
        super().__init__()
        self.answers = answers

    def fetch(self, url):
        for part, answer in self.answers.items():
            if url.endswith(part):
                if callable(answer):
                    raise answer()
                return answer
        raise AssertionError(f"Unexpected request: {url}")


class Current:
    """Every dependency is already at its latest version."""

    def __getattr__(self, name):
        return lambda _, pin: f"v{pin[1:].split('.')[0]}" if name == "action" else pin


def run(arguments, sources=None):
    output = io.StringIO()
    with contextlib.redirect_stdout(output):
        code = check.main(arguments, sources)
    return code, output.getvalue()


class CheckDependenciesTests(unittest.TestCase):
    def setUp(self):
        self.enterContext(mock.patch.dict(os.environ, {"GITHUB_ACTIONS": ""}))
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.repo = Path(folder.name)
        subprocess.run(["git", "init", "-q", folder.name], check=True)
        for name, text in FILES.items():
            self.write(name, text)

    def write(self, name, text):
        path = self.repo / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
        subprocess.run(["git", "-C", str(self.repo), "-c", "core.autocrlf=false", "add", name], check=True)

    def test_collect_reads_every_supported_format(self):
        self.assertEqual([
            ("AMD SDK", "GPUOpen-LibrariesAndSDKs/ADLX", "a" * 40),
            ("GitHub Action", "owner/first", "v1"),
            ("GitHub Action", "owner/second", "v2.1"),
            ("NuGet", "Attribute", "1.0.0"),
            ("NuGet", "Child", "2.0"),
            ("Python", "Python", "3.15.2"),
            ("Python package", "plain", "1.0"),
            ("Python package", "spaced", "2.0"),
        ], check.collect(self.repo)[0])
        self.assertEqual([], check.collect(self.repo)[1])

    def test_unsupported_pins_are_reported(self):
        self.write("App.csproj", '<Project><PackageReference Include="Range" Version="[1.0,2.0)" /></Project>')
        self.write("DPMBuilder/requirements-build.txt", "loose>=1.0\n")
        self.write(".github/workflows/build.yml", "  - uses: owner/first@main\n  - python-version: 3.x\n")
        self.write(".github/workflows/flow.yml", "steps: [{uses: owner/second@v1}]  # uses: ignored@v1\n")
        self.assertEqual([("AMD SDK", "a" * 40), ("GitHub Action", None), ("GitHub Action", None), ("NuGet", None), ("Python", None), ("Python package", None)],
                         [(kind, pin) for kind, _, pin in check.collect(self.repo)[0]])
        code, output = run([str(self.repo)], Current())
        self.assertEqual(2, code)
        self.assertEqual(5, output.count("NOT CHECKED (unsupported pin format)"))

    def test_each_missing_source_is_reported(self):
        for name, source in (("DisplayProfileManager.AmdVrr/Fetch-Sdk.ps1", "AMD SDK script"), ("DPMBuilder/requirements-build.txt", "Builder requirements")):
            subprocess.run(["git", "-C", str(self.repo), "rm", "-qf", name], check=True)
            code, output = run([str(self.repo)], Current())
            self.assertEqual(2, code)
            self.assertIn(f"{source}: NOT CHECKED (no pinned versions found)", output)

    def test_reads_files_with_accented_names(self):
        self.write("Été.csproj", '<Project><PackageReference Include="Accented" Version="1.0" /></Project>')
        self.assertIn(("NuGet", "Accented", "1.0"), check.collect(self.repo)[0])

    def test_python_version_order(self):
        def key(version): return check.key(version, check.PYTHON)
        self.assertEqual(key("1.0"), key("1.0.0"))
        for spelling in ("1.0-1", "1.0.post1", "1.0post1", "1.0-r1", "v1.0.POST-1"):
            self.assertEqual(key("1.0.post1"), key(spelling), spelling)
        self.assertEqual(["1!0.1", "1.10", "1.9.post1", "1.9"], check.stable(["1.9", "1.10", "1.9.post1", "2.0rc1", "2.0.dev1", "1!0.1", "3.0-beta"], check.PYTHON))

    def test_nuget_version_order(self):
        self.assertEqual(check.key("1.0.0+build", check.NUGET), check.key("1.0", check.NUGET))
        self.assertEqual(["1.10", "1.9"], check.stable(["1.9", "1.10", "2.0-1", "2.0-beta", "1!3.0"], check.NUGET))

    def test_nuget_skips_unlisted_and_other_majors(self):
        def page(*versions): return [{"catalogEntry": {"version": v, "listed": listed}} for v, listed in versions]
        sources = FakeSources({"/v3/index.json": {"resources": [{"@type": "RegistrationsBaseUrl", "@id": "https://nuget.test/r/"}]},
                               "https://nuget.test/r/system.management/index.json": {"items": [{"items": page(("10.0.15", True), ("10.0.16", True))}, {"@id": "https://nuget.test/page2"}]},
                               "https://nuget.test/page2": {"items": page(("10.0.17", False), ("11.0.1", True))}})
        self.assertEqual("10.0.16", sources.nuget("System.Management", "10.0.15"))

    def test_pypi_skips_yanked(self):
        sources = FakeSources({"/json": {"releases": {"1.0": [{"yanked": False}], "1.1": [{"yanked": True}], "1.2": []}}})
        self.assertEqual("1.0", sources.pypi("name", "1.0"))

    def test_action_needs_a_major_tag_at_a_stable_release(self):
        errors = []

        def missing():
            errors.append(urllib.error.HTTPError("https://example.test", 404, "", {}, io.BytesIO()))
            return errors[-1]

        def latest(tags, releases, pin="v1"):
            answers = {"/tags/v": [{"ref": f"refs/tags/{t}", "object": {"type": "tag" if sha.startswith("note") else "commit", "sha": sha}} for t, sha in tags.items()],
                       "/git/tags/note2": {"object": {"type": "commit", "sha": "two"}}}
            for tag in tags:
                state = releases.get(tag)
                answers[f"/releases/tags/{tag}"] = missing if state is None else {"prerelease": state == "prerelease", "draft": state == "draft"}
            return FakeSources(answers).action("owner/name", pin)

        one = {"v1": "one", "v1.0.0": "one"}
        two = {**one, "v2": "two", "v2.0.0": "note2"}
        self.assertEqual("v2", latest(two, {"v1.0.0": "stable", "v2.0.0": "stable"}))
        for state in ("prerelease", "draft", None):
            self.assertEqual("v1", latest(two, {"v1.0.0": "stable", "v2.0.0": state}))
        self.assertEqual("v1", latest({**two, "v2": "later"}, {"v1.0.0": "stable", "v2.0.0": "stable"}))
        self.assertEqual("v1", latest({**one, "v2.0.0": "two"}, {"v1.0.0": "stable", "v2.0.0": "stable"}))
        with self.assertRaisesRegex(check.CheckError, "no stable release confirmed"):
            latest(two, {"v1.0.0": "stable"}, pin="v2")
        self.assertTrue(errors and all(error.fp.closed for error in errors))

    def test_reads_the_sdk_commit_and_escapes_annotations(self):
        self.assertEqual("b" * 40, FakeSources({"/repos/owner/sdk/commits/HEAD": {"sha": "b" * 40}}).adlx("owner/sdk", "a" * 40))
        newer = Current()
        newer.python = mock.Mock(side_effect=check.CheckError("100%\r\nSecond"))
        with mock.patch.dict(os.environ, {"GITHUB_ACTIONS": "true"}):
            output = run(["--warn", str(self.repo)], newer)[1]
        annotations = [line for line in output.splitlines() if line.startswith("::warning")]
        self.assertTrue(any("100%25  Second" in line for line in annotations), output)

    def test_reads_the_latest_stable_python(self):
        sources = FakeSources({})
        sources.tags = lambda name, prefix: ["v3.9.1", "v3.15.3", "v3.16.0rc1", "v3.15.10"]
        self.assertEqual("3.15.10", sources.python("Python", "3.15.2"))

    def test_exit_codes(self):
        self.assertEqual(0, run([str(self.repo)], Current())[0])
        newer = Current()
        newer.python = lambda _, pin: "3.15.3"
        self.assertEqual(1, run([str(self.repo)], newer)[0])
        self.assertEqual(0, run(["--warn", str(self.repo)], newer)[0])

    def test_failures_never_fail_with_warn(self):
        for arguments in ([str(self.repo / "missing")], [str(self.repo)]):
            if arguments == [str(self.repo)]:
                self.write("App.csproj", "not xml")
            self.assertEqual(2, run(arguments, Current())[0])
            with mock.patch.dict(os.environ, {"GITHUB_ACTIONS": "true"}):
                code, output = run(["--warn", *arguments], Current())
            self.assertEqual(0, code)
            self.assertIn("::warning title=Dependencies::NOT CHECKED", output)

    def test_errors_never_show_request_details(self):
        broken = Current()
        broken.python = mock.Mock(side_effect=ValueError("Invalid header value b'Bearer secret'"))
        refused = urllib.error.HTTPError("https://example.test/secret", 403, "secret", {}, io.BytesIO())
        self.addCleanup(refused.close)
        broken.pypi = mock.Mock(side_effect=refused)
        output = run([str(self.repo)], broken)[1]
        self.assertNotIn("secret", output)
        self.assertIn("NOT CHECKED (ValueError)", output)
        self.assertIn("NOT CHECKED (HTTP 403)", output)

    def test_token_goes_only_to_github_and_is_not_redirected(self):
        requests = []

        def urlopen(request, timeout):
            requests.append(request)
            return io.BytesIO(b"{}")

        with mock.patch.object(check.urllib.request, "urlopen", urlopen):
            sources = check.Sources("token")
            sources.fetch("https://api.github.com/x")
            sources.fetch("https://pypi.org/x")
        self.assertEqual({"Authorization": "Bearer token"}, requests[0].unredirected_hdrs)
        self.assertNotIn("Authorization", requests[0].headers)
        self.assertFalse(requests[1].has_header("Authorization"))

    def test_path_errors_never_fail_with_warn(self):
        with mock.patch.object(check.Path, "resolve", side_effect=OSError("secret")):
            self.assertEqual(2, run(["."], Current())[0])
            self.assertEqual((0, "NOT CHECKED (OSError)\n"), run(["--warn", "."], Current()))

    def test_time_limit_ends_a_waiting_request(self):
        script = ("import importlib.util, sys, time\n"
                  "spec = importlib.util.spec_from_file_location('check', sys.argv[1])\n"
                  "check = importlib.util.module_from_spec(spec); spec.loader.exec_module(check)\n"
                  "check.TIME_LIMIT = 0.2; check.report = lambda *_: time.sleep(60)\n"
                  "sys.exit(check.main(sys.argv[2:]))\n")
        for arguments, code in ((["--warn"], 0), ([], 2)):
            result = subprocess.run([sys.executable, "-c", script, SPEC.origin, *arguments], capture_output=True, text=True, timeout=30)
            self.assertEqual((code, "NOT CHECKED (time limit reached)"), (result.returncode, result.stdout.strip()))


if __name__ == "__main__":
    unittest.main()
