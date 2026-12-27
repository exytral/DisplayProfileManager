"""Check that the Builder dependencies import and match requirements-build.txt."""
from importlib import import_module
from importlib.metadata import version
from pathlib import Path
import subprocess
import sys

REQUIREMENTS = Path(__file__).with_name("requirements-build.txt")


def read_pins(text):
    lines = (line.strip() for line in text.splitlines())
    return dict(line.split("==", 1) for line in lines if "==" in line and not line.startswith("#"))


def find_mismatches(pins, get_version=version):
    installed = {name: get_version(name) for name in pins}
    return [f"{name}: expected {pins[name]}, got {installed[name]}" for name in pins if installed[name] != pins[name]]


def main():
    for module in ("PyInstaller", "pythoncom", "win32com.client"):
        import_module(module)

    mismatches = find_mismatches(read_pins(REQUIREMENTS.read_text(encoding="utf-8")))
    if mismatches:
        print("; ".join(mismatches), file=sys.stderr)
        return 1

    print("Builder dependency imports and pinned versions PASS", flush=True)
    return subprocess.run([sys.executable, "-m", "pip", "check"]).returncode


if __name__ == "__main__":
    sys.exit(main())
