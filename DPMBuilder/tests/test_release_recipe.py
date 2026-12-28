"""Build-only contract tests: static checks plus script checks in a temporary folder; never invokes PyInstaller or installed applications."""
from datetime import datetime, timedelta, timezone
import itertools
import json
import os
from pathlib import Path
import re
import runpy
import shutil
import subprocess
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[2]
RECIPE = (ROOT / "DPMBuilder" / "build-release.ps1").read_text(encoding="utf-8")
WORKFLOW = (ROOT / ".github" / "workflows" / "release.yml").read_text(encoding="utf-8")
SETUP = (ROOT / "DisplayProfileManager" / "DisplayProfileManager.Setup.iss").read_text(encoding="utf-8")
PR_WORKFLOW = (ROOT / ".github" / "workflows" / "pr-validation.yml").read_text(encoding="utf-8")
REQUIREMENTS = (ROOT / "DPMBuilder" / "requirements-build.txt").read_text(encoding="utf-8")
ASSEMBLY_INFO = (ROOT / "DisplayProfileManager" / "Properties" / "AssemblyInfo.cs").read_text(encoding="utf-8")
VERSION_MATCH = re.search(r'\[assembly:\s*AssemblyInformationalVersion\("([^"]+)"\)\]', ASSEMBLY_INFO)
if VERSION_MATCH is None:
    raise RuntimeError("AssemblyInformationalVersion not found")
CURRENT_VERSION = VERSION_MATCH.group(1)

FINISH_SCRIPT = ROOT / ".github" / "scripts" / "finish-release.ps1"
LOCK_SCRIPT = ROOT / ".github" / "scripts" / "lock-release.ps1"


class ReleaseRecipeTests(unittest.TestCase):
    def test_freesync_module_is_built_from_source_for_x64_and_x86(self):
        step = WORKFLOW.index("msbuild DisplayProfileManager.AmdVrr/AmdVrr.vcxproj")
        self.assertLess(WORKFLOW.index("dotnet test"), step)
        self.assertLess(step, WORKFLOW.index("Package portable zips"))
        self.assertIn("msbuild DisplayProfileManager.AmdVrr/AmdVrr.vcxproj", PR_WORKFLOW)
        self.assertIn("x64/Release/AmdVrr.dll", WORKFLOW)
        self.assertIn("x86/Release/AmdVrr.dll", WORKFLOW)
        self.assertNotRegex(WORKFLOW, r"(?i)arm64/Release/AmdVrr[.]dll")
        fetch = (ROOT / "DisplayProfileManager.AmdVrr/Fetch-Sdk.ps1").read_text(encoding="utf-8")
        commit = re.search(r"\$commit = '([0-9a-f]{40})'", fetch).group(1)
        self.assertRegex(fetch, r"\$sha256 = '[0-9A-F]{64}'")
        self.assertIn("ADLX/zip/$commit", fetch)
        self.assertLess(fetch.index("-ne $sha256"), fetch.index("Expand-Archive"))
        project = (ROOT / "DisplayProfileManager.AmdVrr/AmdVrr.vcxproj").read_text(encoding="utf-8")
        self.assertIn(f"ADLX-{commit}", project)
        self.assertIn("Fetch-Sdk.ps1", project)

    def test_freesync_sdk_with_wrong_hash_is_not_extracted(self):
        host = shutil.which("pwsh") or shutil.which("powershell")
        if host is None:
            self.skipTest("No PowerShell host available")
        with tempfile.TemporaryDirectory() as folder:
            script = Path(folder) / "Fetch-Sdk.ps1"
            shutil.copy(ROOT / "DisplayProfileManager.AmdVrr/Fetch-Sdk.ps1", script)
            sdk = Path(folder) / ".sdk"
            sdk.mkdir()
            with zipfile.ZipFile(sdk / "sdk.zip", "w") as archive:
                archive.writestr("ADLX-tampered/file.txt", "tampered")
            result = subprocess.run([host, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(script)], capture_output=True, text=True, timeout=60)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("hash mismatch", result.stdout + result.stderr)
            self.assertEqual([path.name for path in sdk.iterdir()], ["sdk.zip"])

    def test_installer_keeps_the_ids_that_upgrades_look_for(self):
        product = "{CFD9DD98-5D17-43AB-88DD-549D154A64D2}"
        legacy = re.findall(r'#define MyLegacyAppId +"([^"]+)"', SETUP)
        scoped = re.findall(r'#define MyScopedAppIdPrefix +"([^"]+)"', SETUP)
        self.assertEqual(legacy, [f"{product}-{arch}}}" for arch in ("x64", "x86", "arm64")])
        self.assertEqual(scoped, [f"{product}-{arch}" for arch in ("x64", "x86", "arm64")])
        self.assertIn("AppId={code:GetScopeAppId}", SETUP)
        for scope in ("allusers", "currentuser"):
            self.assertIn(f"Result := ScopedAppIdPrefix + '-{scope}}}'", SETUP)

    def test_projects_and_installer_do_not_need_the_windows_app_runtime(self):
        for name in ("DisplayProfileManager", "DisplayProfileManager.Tests"):
            project = (ROOT / name / f"{name}.csproj").read_text(encoding="utf-8")
            self.assertIn("<TargetFramework>net10.0-windows</TargetFramework>", project)
            self.assertNotIn("windowsappsdk", project.lower())
        self.assertNotIn("windowsappruntime", SETUP.lower().replace(" ", ""))

    def test_dev_build_requires_a_fresh_freesync_module_for_x64_and_x86(self):
        script = (ROOT / "dev-build.ps1").read_text(encoding="utf-8")
        steps = ["Remove-Item $freeSyncModule", "AmdVrr.vcxproj", "/t:DisplayProfileManager /p:", '(Test-Path $freeSyncModule) -ne $hasFreeSync', "--shell-dev"]
        positions = [script.index(step) for step in steps]
        self.assertEqual(positions, sorted(positions))

    def test_dev_build_module_check_rejects_missing_stale_and_misplaced_files(self):
        host = shutil.which("pwsh") or shutil.which("powershell")
        if host is None:
            self.skipTest("No PowerShell host available")
        script = (ROOT / "dev-build.ps1").read_text(encoding="utf-8")
        remove = re.search(r"(?m)^    if \(Test-Path \$freeSyncModule\) \{ Remove-Item .*$", script).group(0)
        check = re.search(r"(?ms)^if \(\(Test-Path \$freeSyncModule\) -ne .*?^\}", script).group(0)
        paths = [re.search(rf"(?m)^\${name}\s+=.*$", script).group(0) for name in ("exe", "freeSyncModule", "hasFreeSync")]
        cases = [
            ("x64", True, "", 0),
            ("x64", False, "", 1),
            ("x64", True, remove, 1),
            ("x86", True, "", 0),
            ("x86", False, "", 1),
            ("x86", True, remove, 1),
            ("ARM64", False, "", 0),
            ("ARM64", True, "", 1),
        ]
        for platform, present, before, expected in cases:
            with self.subTest(platform=platform, present=present, stale=bool(before)), tempfile.TemporaryDirectory() as folder:
                output = Path(folder) / "DisplayProfileManager/bin" / platform / "Release"
                output.mkdir(parents=True)
                if present:
                    (output / "AmdVrr.dll").write_bytes(b"synthetic")
                else:
                    # A copy anywhere else must not count
                    (Path(folder) / "AmdVrr.dll").write_bytes(b"decoy")
                    (output.parent / "AmdVrr.dll").write_bytes(b"decoy")
                harness = Path(folder) / "check.ps1"
                harness.write_text("\n".join([
                    "function Start-Sleep { }",
                    f'$Platform = "{platform}"',
                    '$Configuration = "Release"',
                    *paths,
                    before,
                    check,
                    "exit 0",
                ]), encoding="utf-8")
                result = subprocess.run([host, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(harness)], capture_output=True, text=True, timeout=60)
                self.assertEqual(result.returncode, expected, result.stdout + result.stderr)
                self.assertEqual("FreeSync module check failed" in result.stdout, expected == 1)

    def test_freesync_module_is_rejected_outside_x64_and_x86_packages(self):
        module = r'FileExists\(AddBackslash\(SourcePath\) \+ MyBuildFolder \+ "\\AmdVrr[.]dll"\)'
        guard = rf'#if TargetArch == "x64" \|\| TargetArch == "x86"\s+#if !{module}\s+#error "Required [^"]+"\s+#endif\s+#elif {module}\s+#error "AmdVrr[.]dll is x64 and x86 only[^"]*"\s+#endif'
        self.assertRegex(SETUP, guard)
        self.assertLess(re.search(guard, SETUP).start(), SETUP.index("[Files]"))
        self.assertRegex(SETUP, r'\[InstallDelete\]\s+#if TargetArch != "x64" && TargetArch != "x86"\s+Type: files; Name: "\{app\}\\AmdVrr[.]dll"\s+#endif')

    def test_release_calls_one_shared_clean_builder_recipe(self):
        for name in ("DPMShortcutBuilder", "DPMThemeBuilder"):
            self.assertIn(f"./DPMBuilder/build-release.ps1 -Builder {name}", WORKFLOW)
        for arg in ('"--clean"', '"--noconfirm"', '"--onefile"', '"--windowed"'):
            self.assertIn(arg, RECIPE)
        self.assertIn("Join-Path $PSScriptRoot 'icon.ico'", RECIPE)

    def test_release_checks_the_folder_that_the_recipe_reports(self):
        host = shutil.which("pwsh") or shutil.which("powershell")
        if host is None:
            self.skipTest("No PowerShell host available")
        report = re.search(r"(?m)^    if \(\$env:GITHUB_OUTPUT\) .*$", RECIPE).group(0)
        for name, step in (("DPMShortcutBuilder", "build-shortcut"), ("DPMThemeBuilder", "build-theme")):
            with self.subTest(name=name), tempfile.TemporaryDirectory() as folder:
                output = Path(folder) / "output.txt"
                script = f"$work = '{folder}'; $Builder = '{name}'\n{report}"
                subprocess.run([host, "-NoProfile", "-Command", script], check=True, timeout=60, env={**os.environ, "GITHUB_OUTPUT": str(output)})
                key, value = output.read_text(encoding="utf-8-sig").strip().split("=", 1)
                self.assertEqual(Path(folder) / name, Path(value))
                self.assertRegex(WORKFLOW, rf"id: {step}\s+shell: pwsh\s+run: ./DPMBuilder/build-release.ps1 -Builder {name}")
                check = WORKFLOW[WORKFLOW.index(f"Validate {name} bundle dependencies"):]
                self.assertIn(f"ANALYSIS: ${{{{ steps.{step}.outputs.{key} }}}}", check[:400])

    def test_python_and_process_path_boundary(self):
        self.assertIn('if ($env:pythonLocation', RECIPE)
        self.assertIn('(Get-Command python.exe -ErrorAction Stop).Source', RECIPE)
        self.assertIn('$version -ne "3.15"', RECIPE)
        self.assertIn('$env:PATH = $buildPath -join', RECIPE)
        self.assertIn('Join-Path $basePython "DLLs"', RECIPE)
        self.assertNotIn('$env:PATH +=', RECIPE)
        self.assertRegex(RECIPE, r'finally \{\s*\$env:PATH = \$previousPath')

    def test_builder_dependency_verifiers_match_frozen_requirements(self):
        for package in ("PyInstaller", "pywin32", "pyinstaller-hooks-contrib"):
            match = re.search(rf"(?m)^{re.escape(package)}==([^\s]+)$", REQUIREMENTS)
            self.assertIsNotNone(match, package)
        for workflow in (WORKFLOW, PR_WORKFLOW):
            self.assertIn("python DPMBuilder/verify-build-dependencies.py", workflow)

    def test_builder_dependency_verifier_reports_only_mismatched_pins(self):
        verifier = runpy.run_path(str(ROOT / "DPMBuilder" / "verify-build-dependencies.py"))
        pins = verifier["read_pins"]("# old==0.9\nfirst==1.0\n\nsecond==2.0\nloose>=3.0\n")
        self.assertEqual({"first": "1.0", "second": "2.0"}, pins)
        self.assertEqual([], verifier["find_mismatches"](pins, pins.get))
        self.assertEqual(["second: expected 2.0, got 2.1"], verifier["find_mismatches"](pins, {"first": "1.0", "second": "2.1"}.get))

    def test_shortcut_only_module_exclusion_and_dependency_gates(self):
        self.assertIn('if ($Builder -eq "DPMShortcutBuilder")', RECIPE)
        for module in ("win32ui", "pythonwin", "pywin", "pywin.dialogs", "pywin.mfc"):
            self.assertIn(f'--exclude-module={module}"', RECIPE)
        for marker in ("win32ui.pyd", "mfc140u.dll", "ImageMagick", "Java_Temurin"):
            self.assertIn(marker, WORKFLOW)

    def test_generated_work_and_spec_separate_from_source_tree(self):
        for arg in ('"--workpath=$work"', '"--specpath=$spec"', '"--distpath=$dist"'):
            self.assertIn(arg, RECIPE)
        self.assertIn('$packagingDist = Join-Path $PSScriptRoot "dist"', RECIPE)
        for name in ("Analysis-00.toc", "PKG-00.toc"):
            self.assertEqual(2, WORKFLOW.count(f'(Join-Path $env:ANALYSIS "{name}")'))

    def test_release_dispatch_is_generic_and_single_route(self):
        self.assertIn("  workflow_dispatch:", WORKFLOW)
        self.assertIn("      prerelease:", WORKFLOW)
        self.assertNotIn("  push:", WORKFLOW)
        self.assertNotIn("  workflow_call:", WORKFLOW)
        self.assertNotIn("prerelease_231", WORKFLOW)
        self.assertNotIn(CURRENT_VERSION, WORKFLOW)
        self.assertFalse((ROOT / ".github" / "workflows" / "prerelease.yml").exists())
        self.assertEqual(1, WORKFLOW.count("uses: softprops/action-gh-release@v3"))

    def test_release_dispatch_validates_selected_signed_tag_and_absence(self):
        self.assertIn("github.ref_type", WORKFLOW)
        self.assertIn("/git/ref/tags/$tag", WORKFLOW)
        self.assertIn("/git/tags/$($tagRef.object.sha)", WORKFLOW)
        self.assertIn("$tagObject.verification.verified", WORKFLOW)
        self.assertIn("releases/tags/$tag", WORKFLOW)
        self.assertIn("AssemblyInformationalVersion", WORKFLOW)
        self.assertIn("$global:LASTEXITCODE = 0", WORKFLOW)

    def test_prerelease_metadata_never_runs_stable_downgrade(self):
        self.assertIn("prerelease: ${{ inputs.prerelease == true }}", WORKFLOW)
        self.assertIn("make_latest: ${{ inputs.prerelease == true && 'false' || 'true' }}", WORKFLOW)
        self.assertIn("if: ${{ inputs.prerelease != true }}", WORKFLOW)

    def test_every_release_starts_a_timer_for_its_own_release_page(self):
        build, timer = WORKFLOW.split("  promote-later:")
        self.assertIn("release-id: ${{ steps.publish.outputs.id }}", build)
        self.assertRegex(build, r"id: publish\s+uses: softprops/action-gh-release@v3")
        self.assertNotIn("if:", timer)
        for line in ("needs: build", "name: promote-after-72-hours",
                     "actions: write",
                     "RELEASE_ID: ${{ needs.build.outputs.release-id }}",
                     'gh workflow run promote-release.yml -R "$GITHUB_REPOSITORY" --ref main '
                     '-f version="$GITHUB_REF_NAME" -f release-id="$RELEASE_ID"'):
            self.assertIn(line, timer)
        # A waiting job that held the shared release queue would block every other release for three days
        self.assertNotIn("concurrency:", timer)
        self.assertNotRegex(WORKFLOW, r"(?m)^concurrency:")
        promote = (ROOT / ".github" / "workflows" / "promote-release.yml").read_text(encoding="utf-8")
        # Without a longer queue, a third waiting run would cancel the timed promotion
        for workflow in (WORKFLOW, promote):
            self.assertIn("queue: max", workflow)
        self.assertIn("RELEASE_ID: ${{ inputs.release-id }}", promote)
        self.assertIn('-ReleaseId "$env:RELEASE_ID"', promote)

    def test_lock_runs_after_the_promotion_and_keeps_its_token_in_one_environment(self):
        folder = ROOT / ".github" / "workflows"
        promote = (folder / "promote-release.yml").read_text(encoding="utf-8")
        lock = (folder / "lock-release.yml").read_text(encoding="utf-8")
        self.assertRegex(promote, r"id: finish\s")
        self.assertIn("lock: ${{ steps.finish.outputs.lock }}", promote)
        self.assertIn("name: release-lock", lock)
        self.assertNotIn("uses:", lock)
        self.assertIn("group: release-${{ github.repository }}", lock)
        self.assertIn("queue: max", lock)
        self.assertRegex(lock, r"if: \$\{\{ !success\(\) \}\}[\s\S]+-TurnOff")
        for path in folder.glob("*.yml"):
            if path.name != "lock-release.yml":
                self.assertNotIn("RELEASE_LOCK_TOKEN", path.read_text(encoding="utf-8"))


# Stands in for the GitHub command line and keeps the releases in a file
FAKE_GH = r"""
function global:gh {
    $releases = @(Get-Content -Raw $env:FAKE_RELEASES | ConvertFrom-Json)
    $global:LASTEXITCODE = 0
    if ($args -contains 'PATCH') {
        $id = ($args | Where-Object { $_ -like 'repos/*' }).Split('/')[-1]
        $values = Get-Content -Raw $args[[array]::IndexOf($args, '--input') + 1] | ConvertFrom-Json
        $release = $releases | Where-Object { "$($_.id)" -eq $id }
        foreach ($value in $values.PSObject.Properties) {
            if ($value.Name -eq 'make_latest') {
                if ($value.Value -eq 'false') { $release.latest = $false }
                elseif (-not $env:FAKE_KEEPS_LATEST) { $releases | ForEach-Object { $_.latest = $_.id -eq $release.id } }
            } else {
                $release.($value.Name) = $value.Value
            }
        }
        if ($env:FAKE_CHANGES_BODY -eq $id) { $release.body += ' changed' }
        if ($env:FAKE_CHANGES_FILE -eq $id) { $release.assets[0].digest = 'sha256:changed' }
        ConvertTo-Json $releases -Depth 5 | Set-Content $env:FAKE_RELEASES
    } elseif ($args[1] -like '*/latest') {
        ($releases | Where-Object latest).id
    } else {
        $releases | ForEach-Object { $_ | ConvertTo-Json -Compress -Depth 5 }
    }
}
& $env:FINISH_SCRIPT @args
"""


def release(number, version, body, prerelease=False, latest=False, draft=False, published="2026-01-01T00:00:00Z"):
    files = [{"id": number * 10, "name": f"DPM-{version}.zip", "digest": f"sha256:{number}"}]
    return {"id": number, "tag_name": version, "name": f"{version}: Series", "body": body, "prerelease": prerelease,
            "latest": latest, "draft": draft, "published_at": published, "assets": files}


@unittest.skipUnless(shutil.which("pwsh"), "PowerShell 7 is not installed")
class FinishReleaseTests(unittest.TestCase):
    def finish(self, releases, version, *options, **environment):
        with tempfile.TemporaryDirectory() as folder:
            state, wrapper = Path(folder, "releases.json"), Path(folder, "run.ps1")
            state.write_text(json.dumps(releases), encoding="utf-8")
            wrapper.write_text(FAKE_GH.replace("@args\n", f"-Repository a/b -Version '{version}' {' '.join(options)}\n"), encoding="utf-8")
            result = subprocess.run(
                ["pwsh", "-NoProfile", "-File", str(wrapper)],
                env=os.environ | {"FAKE_RELEASES": str(state), "FINISH_SCRIPT": str(FINISH_SCRIPT)} | environment,
                capture_output=True, text=True, encoding="utf-8")
            return result, {r["tag_name"]: r for r in json.loads(state.read_text(encoding="utf-8-sig"))}

    def sample(self):
        return [
            release(3, "1.2.0", "## Series\n\nAll\n\n## 1.2.0 — New\n\nText", prerelease=True),
            release(2, "1.1.1", "## Series\n\nAll\n\n## 1.1.1 — Fix\n\nText — é", latest=True),
            release(1, "1.1.0", "## 1.1.0 — Old\n\nText"),
        ]

    def test_promotes_and_shortens_the_previous_notes(self):
        before = self.sample()
        result, after = self.finish(before, "1.2.0")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual(before[0] | {"prerelease": False, "latest": True}, after["1.2.0"])
        self.assertEqual(before[1] | {"latest": False, "name": "1.1.1: Fix", "body": "## 1.1.1 — Fix\n\nText — é"}, after["1.1.1"])
        self.assertEqual(before[2], after["1.1.0"])

    def test_accepts_each_heading_separator(self):
        for separator in (" — ", " - ", ": "):
            with self.subTest(separator=separator):
                releases = self.sample()
                releases[1]["body"] = f"## Series\n\nAll\n\n## 1.1.1{separator}Fix\n\nText"
                _, after = self.finish(releases, "1.2.0")
                self.assertEqual("1.1.1: Fix", after["1.1.1"]["name"])

    def test_accepts_a_tag_name_and_a_heading_without_title(self):
        releases = self.sample()
        releases[1]["body"] = "## Series\n\nAll\n\n## 1.1.1\n\nText"
        result, after = self.finish(releases, "v1.2.0")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual(("1.1.1", "## 1.1.1\n\nText"), (after["1.1.1"]["name"], after["1.1.1"]["body"]))

    def test_first_full_release_has_nothing_to_shorten(self):
        result, after = self.finish(self.sample()[:1], "1.2.0")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertTrue(after["1.2.0"]["latest"])
        self.assertIn("no earlier full release", result.stdout)

    def test_second_run_changes_nothing(self):
        _, first = self.finish(self.sample(), "1.2.0")
        result, second = self.finish(list(first.values()), "1.2.0")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual(first, second)

    def test_shorten_only_leaves_the_current_release_alone(self):
        before = self.sample()
        result, after = self.finish(before, "1.2.0", "-ShortenOnly")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual(before[0], after["1.2.0"])
        self.assertEqual("1.1.1: Fix", after["1.1.1"]["name"])

    def staged(self, *versions):
        """Two full releases, then the given versions as prereleases, newest first"""
        releases = self.sample()[1:]
        for number, version in enumerate(versions, 3):
            releases.insert(0, release(number, version, f"## Series\n\nAll\n\n## {version} — Title {version}\n\nText", prerelease=True))
        return releases

    def finish_with_output(self, releases, version, *options, **environment):
        with tempfile.TemporaryDirectory() as folder:
            output = Path(folder, "output")
            output.touch()
            result, after = self.finish(releases, version, *options, GITHUB_OUTPUT=str(output), **environment)
            lines = output.read_text(encoding="utf-8").splitlines()
            last = lines[-1].removeprefix("lock=") if lines else ""
            return result, after, [item["version"] for item in json.loads(last)] if last else []

    def assert_settled(self, after, latest):
        for version, item in after.items():
            self.assertFalse(item["prerelease"], version)
            self.assertEqual(version == latest, item["latest"], version)
            self.assertEqual(version == latest, item["body"].startswith("## Series"), version)

    def test_promotion_finishes_every_release_before_it(self):
        result, after, lock = self.finish_with_output(self.staged("1.2.0", "1.2.1", "1.2.2"), "1.2.2")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assert_settled(after, "1.2.2")
        self.assertEqual("1.2.1: Title 1.2.1", after["1.2.1"]["name"])
        self.assertEqual({"1.2.2", "1.2.1", "1.2.0"}, set(lock))

    def test_every_promotion_order_ends_the_same(self):
        for order in itertools.permutations(("1.2.0", "1.2.1", "1.3.0")):
            with self.subTest(order=order):
                releases = self.staged("1.2.0", "1.2.1", "1.3.0")
                for version in order:
                    if {r["tag_name"]: r for r in releases}[version]["prerelease"]:
                        result, after = self.finish(releases, version)
                        self.assertEqual(0, result.returncode, result.stderr)
                        releases = list(after.values())
                self.assert_settled({r["tag_name"]: r for r in releases}, "1.3.0")

    def test_timer_waits_for_a_newer_fix_release_only(self):
        cases = [(("1.2.0", "1.2.1"), "1.2.0", False), (("1.2.0", "1.2.1"), "1.2.1", True), (("1.2.0", "1.3.0"), "1.2.0", True), (("1.2.0", "2.2.1"), "1.2.0", True)]
        for versions, version, promoted in cases:
            with self.subTest(versions=versions, version=version):
                before = self.staged(*versions)
                number = str(3 + versions.index(version))
                result, after, lock = self.finish_with_output(before, version, "-ReleaseId", number)
                self.assertEqual(0, result.returncode, result.stderr)
                if promoted:
                    self.assertTrue(after[version]["latest"])
                    self.assertIn(version, lock)
                else:
                    self.assertEqual(before, list(after.values()))
                    self.assertEqual([], lock)

    def test_manual_choice_overrides_the_version_number(self):
        for versions, choice, promoted in ((("1.2.0", "1.2.1"), "independent", True), (("1.2.0", "1.3.0"), "hold", False)):
            with self.subTest(versions=versions, choice=choice):
                releases = self.staged(*versions)
                releases[0]["body"] = f"<!-- earlier-prereleases: {choice} -->\n{releases[0]['body']}"
                result, after = self.finish(releases, "1.2.0", "-ReleaseId", "3")
                self.assertEqual(0, result.returncode, result.stderr)
                self.assertEqual(promoted, after["1.2.0"]["latest"])
                self.assertEqual(promoted, not after["1.2.0"]["prerelease"])

                result, after, lock = self.finish_with_output(list(after.values()), versions[1])
                self.assertEqual(0, result.returncode, result.stderr)
                self.assertEqual({"1.2.0", versions[1]}, set(lock))
                self.assertTrue(after[versions[1]]["latest"])
                self.assertFalse(after["1.2.0"]["prerelease"])
                self.assertTrue(after["1.2.0"]["body"].startswith("## 1.2.0"))

    def test_a_release_passed_by_a_newer_one_becomes_an_older_full_release(self):
        for options in ((), ("-ReleaseId", "3")):
            with self.subTest(options=options):
                releases = self.staged("1.2.0", "1.2.1")
                releases[0] |= {"prerelease": False, "latest": True}
                releases[2]["latest"] = False
                result, after, lock = self.finish_with_output(releases, "1.2.0", *options)
                self.assertEqual(0, result.returncode, result.stderr)
                self.assert_settled({v: r for v, r in after.items() if v.startswith("1.2.")}, "1.2.1")
                self.assertEqual({"1.2.1", "1.2.0"}, set(lock))

    def test_timer_locks_a_held_release_after_a_feature_release_passed_both(self):
        result, after = self.finish(self.staged("1.2.0", "1.2.1", "1.3.0"), "1.3.0")
        self.assertEqual(0, result.returncode, result.stderr)
        result, _, lock = self.finish_with_output(list(after.values()), "1.2.1", "-ReleaseId", "4")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual({"1.2.1", "1.2.0"}, set(lock))

    def test_immutable_releases_and_other_series_are_not_locked_again(self):
        releases = self.staged("1.2.0", "1.2.1")
        releases[1] |= {"prerelease": False, "immutable": True}
        _, _, lock = self.finish_with_output(releases, "1.2.1")
        self.assertEqual(["1.2.1"], lock)

    def test_refuses_without_changing_anything(self):
        for version in ("1.3.0", "1.1.0", "latest"):
            with self.subTest(version=version):
                before = self.sample()
                result, after = self.finish(before, version)
                self.assertNotEqual(0, result.returncode)
                self.assertEqual(before, list(after.values()))

    def test_keeps_the_previous_notes_when_promotion_is_not_confirmed(self):
        before = self.sample()
        result, after = self.finish(before, "1.2.0", FAKE_KEEPS_LATEST="1")
        self.assertNotEqual(0, result.returncode)
        self.assertEqual(before[1], after["1.1.1"])

    def test_reports_notes_or_files_that_change_during_the_update(self):
        for number in ("3", "2"):
            for change in ("FAKE_CHANGES_BODY", "FAKE_CHANGES_FILE"):
                with self.subTest(number=number, change=change):
                    before = self.sample()
                    result, after = self.finish(before, "1.2.0", **{change: number})
                    self.assertNotEqual(0, result.returncode)
                    if number == "3":
                        self.assertEqual(before[1]["body"], after["1.1.1"]["body"])

    def test_refuses_a_draft_and_two_tags_for_one_version(self):
        draft = self.sample()
        draft[0]["draft"] = True
        double = [release(4, "v1.2.0", "## 1.2.0 — New"), *self.sample()]
        for releases in (draft, double):
            with self.subTest(tag=releases[0]["tag_name"]):
                result, after = self.finish(releases, "1.2.0")
                self.assertNotEqual(0, result.returncode)
                self.assertEqual(releases, list(after.values()))

    def test_timer_promotes_only_the_release_it_was_started_for(self):
        promoted = [r | {"prerelease": False} for r in self.sample()]
        cases = [
            ("same release", self.sample(), "3", True),
            ("deleted", self.sample()[1:], "3", False),
            ("deleted and published again", self.sample(), "9", False),
            ("already promoted", promoted, "3", False),
            ("tag deleted, so GitHub made it a draft", [self.sample()[0] | {"draft": True}, *self.sample()[1:]], "3", False),
        ]
        for name, before, number, expected in cases:
            with self.subTest(name=name):
                result, after = self.finish(before, "1.2.0", "-ReleaseId", number)
                self.assertEqual(0, result.returncode, result.stderr)
                if expected:
                    self.assertTrue(after["1.2.0"]["latest"])
                else:
                    self.assertEqual(before, list(after.values()))

    def test_timer_refuses_before_three_days_and_an_empty_id_means_on_command(self):
        for hours, options, code in ((71, ("-ReleaseId", "3"), 1), (73, ("-ReleaseId", "3"), 0), (1, ("-ReleaseId", '""'), 0)):
            with self.subTest(hours=hours, options=options):
                before = self.sample()
                before[0]["published_at"] = (datetime.now(timezone.utc) - timedelta(hours=hours)).strftime("%Y-%m-%dT%H:%M:%SZ")
                result, after = self.finish(before, "1.2.0", *options)
                self.assertEqual(code, result.returncode, result.stderr)
                self.assertEqual(code == 1, after["1.2.0"]["prerelease"])

    def test_tells_the_lock_whether_the_promoted_release_is_unchanged(self):
        no_heading = self.sample()
        no_heading[1]["body"] = "Text only"
        cases = [
            ("all done", self.sample(), {}, ["1.2.0"]),
            ("only the older notes failed", no_heading, {}, ["1.2.0"]),
            ("files changed", self.sample(), {"FAKE_CHANGES_FILE": "3"}, []),
            ("not the latest", self.sample(), {"FAKE_KEEPS_LATEST": "1"}, []),
        ]
        for name, releases, problem, expected in cases:
            with self.subTest(name=name):
                self.assertEqual(expected, self.finish_with_output(releases, "1.2.0", **problem)[2])

    def test_stops_when_the_previous_notes_have_no_heading(self):
        releases = self.sample()
        releases[1]["body"] = "Text only"
        result, after = self.finish(releases, "1.2.0")
        self.assertNotEqual(0, result.returncode)
        self.assertEqual("Text only", after["1.1.1"]["body"])


# Stands in for the GitHub command line: a save while the setting is on makes the release immutable, as on GitHub
FAKE_LOCK_GH = r"""
function global:Start-Sleep {}
function global:gh {
    $state = Get-Content -Raw $env:FAKE_STATE | ConvertFrom-Json
    $global:LASTEXITCODE = 0
    $method = $args -contains '--method' ? $args[[array]::IndexOf($args, '--method') + 1] : 'GET'
    if ($args -like '*/immutable-releases') {
        if ($env:GH_TOKEN -ne 'admin' -or ($method -eq 'DELETE' -and $env:FAKE_STAYS_ON)) {
            $global:LASTEXITCODE = 1
            return
        }

        if ($method -eq 'GET') { return "$($state.enabled)".ToLower() }
        $state.enabled = $method -eq 'PUT'
        $state.switched += 1
    } elseif ($env:GH_TOKEN -ne 'workflow') {
        throw 'Only the setting may use the administration token.'
    } elseif ($method -eq 'PATCH') {
        if ($env:FAKE_SAVE_FAILS) {
            $global:LASTEXITCODE = 1
            return
        }

        $id = ($args -like 'repos/*')[0].Split('/')[-1]
        $release = $state.releases | Where-Object { "$($_.id)" -eq $id }
        $release.immutable = $state.enabled -and -not $env:FAKE_DOES_NOT_LOCK
        if ($args -notcontains 'make_latest=false') { $state.releases | ForEach-Object { $_.latest = $_.id -eq $release.id } }
        if ($env:FAKE_CHANGES_BODY) { $release.body += ' changed' }
        if ($env:FAKE_LOCKS_ANOTHER) { $state.releases | ForEach-Object { $_.immutable = $true } }
        if ($env:FAKE_PUBLISHES) {
            $new = $release.PSObject.Copy()
            $new.id, $new.tag_name, $new.latest = 7, '1.3.0', $false
            $state.releases += $new
        }
    } elseif ($args -like '*/releases/latest') {
        return ($state.releases | Where-Object latest).id
    } else {
        return $state.releases | ForEach-Object { $_ | ConvertTo-Json -Compress -Depth 5 }
    }
    ConvertTo-Json $state -Depth 6 | Set-Content $env:FAKE_STATE
}
& $env:LOCK_SCRIPT @args
"""


@unittest.skipUnless(shutil.which("pwsh"), "PowerShell 7 is not installed")
class LockReleaseTests(unittest.TestCase):
    def lock(self, releases, *options, enabled=False, token="admin", **environment):
        with tempfile.TemporaryDirectory() as folder:
            state, wrapper = Path(folder, "state.json"), Path(folder, "run.ps1")
            state.write_text(json.dumps({"enabled": enabled, "switched": 0, "releases": releases}), encoding="utf-8")
            wrapper.write_text(FAKE_LOCK_GH.replace("@args\n", f"-Repository a/b {' '.join(options)}\n"), encoding="utf-8")
            result = subprocess.run(
                ["pwsh", "-NoProfile", "-File", str(wrapper)],
                env=os.environ | {"FAKE_STATE": str(state), "LOCK_SCRIPT": str(LOCK_SCRIPT), "GH_TOKEN": "workflow", "RELEASE_LOCK_TOKEN": token} | environment,
                capture_output=True, text=True, encoding="utf-8")
            return result, json.loads(state.read_text(encoding="utf-8-sig"))

    def sample(self):
        return [r | {"immutable": False} for r in (release(2, "1.2.0", "New", latest=True), release(1, "1.1.0", "Old"))]

    def test_locks_one_release_and_turns_the_setting_off(self):
        for version, number in (("1.2.0", 0), ("v1.1.0", 1)):
            for enabled in (False, True):
                with self.subTest(version=version, enabled=enabled):
                    expected = self.sample()
                    expected[number]["immutable"] = True
                    result, state = self.lock(self.sample(), "-Version", version, enabled=enabled)
                    self.assertEqual(0, result.returncode, result.stderr)
                    self.assertEqual((False, expected), (state["enabled"], state["releases"]))

    def test_accepts_releases_that_were_immutable_before(self):
        for count in (1, 2):
            with self.subTest(count=count):
                earlier = [release(number, f"1.0.{number}", "Older") | {"immutable": True} for number in range(3, 3 + count)]
                result, state = self.lock(self.sample() + earlier, "-Version", "1.2.0")
                self.assertEqual(0, result.returncode, result.stderr)
                self.assertTrue(state["releases"][0]["immutable"])

    def test_leaves_everything_alone_when_nothing_is_due(self):
        young = (datetime.now(timezone.utc) - timedelta(hours=71)).strftime("%Y-%m-%dT%H:%M:%SZ")
        cases = {
            "too young": ({"published_at": young}, "2"),
            "still a prerelease": ({"prerelease": True}, "2"),
            "already immutable": ({"immutable": True}, "2"),
            "deleted, so GitHub made it a draft": ({"draft": True}, "2"),
            "published again": ({}, "9"),
        }
        for name, (change, number) in cases.items():
            with self.subTest(name=name):
                before = self.sample()
                before[0] |= change
                result, state = self.lock(before, "-Version", "1.2.0", "-ReleaseId", number)
                self.assertEqual(0, result.returncode, result.stderr)
                self.assertIn("Nothing to lock", result.stdout)
                self.assertEqual((0, before), (state["switched"], state["releases"]))

    def test_an_empty_id_means_on_command(self):
        result, state = self.lock(self.sample(), "-Version", "1.2.0", "-ReleaseId", '""')
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertTrue(state["releases"][0]["immutable"])

    def test_fails_before_any_change_without_a_working_token(self):
        for token in ("", "wrong"):
            with self.subTest(token=token):
                result, state = self.lock(self.sample(), "-Version", "1.2.0", token=token)
                self.assertNotEqual(0, result.returncode)
                self.assertEqual((0, self.sample()), (state["switched"], state["releases"]))

    def test_reports_a_failed_or_wrong_lock_with_the_setting_off(self):
        for problem in ("FAKE_SAVE_FAILS", "FAKE_DOES_NOT_LOCK", "FAKE_CHANGES_BODY", "FAKE_LOCKS_ANOTHER", "FAKE_PUBLISHES"):
            with self.subTest(problem=problem):
                result, state = self.lock(self.sample(), "-Version", "1.2.0", **{problem: "1"})
                self.assertNotEqual(0, result.returncode)
                self.assertFalse(state["enabled"])

    def test_reports_a_setting_that_stays_on(self):
        result, _ = self.lock(self.sample(), "-Version", "1.2.0", FAKE_STAYS_ON="1")
        self.assertNotEqual(0, result.returncode)
        self.assertIn("Turn the setting off", " ".join(result.stderr.split()))

    def test_turns_the_setting_off_on_its_own(self):
        result, state = self.lock(self.sample(), "-TurnOff", enabled=True)
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual((False, self.sample()), (state["enabled"], state["releases"]))


if __name__ == "__main__":
    unittest.main()
