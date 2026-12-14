import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]


class SmokeBuildTests(unittest.TestCase):
    def test_all_smoke_builds_are_isolated_and_preserve_build_failure(self):
        for compatibility in ("0", "1"):
            with self.subTest(compatibility=compatibility), tempfile.TemporaryDirectory() as directory:
                root = Path(directory)
                (root / "scripts").mkdir()
                shutil.copy2(ROOT / "scripts/smoke.sh", root / "scripts/smoke.sh")
                # The dependency installer has its own tests; here it only has to run before the build.
                fetch = root / "scripts/fetch-deps.sh"
                fetch.write_text("#!/usr/bin/env bash\ntouch fetched\n")
                fetch.chmod(0o755)
                for asset in ("demo/audio/wind.wav", "demo/audio/click.wav",
                              "demo/sandbox/audio/calm_pad.wav", "demo/sandbox/audio/line_de.wav"):
                    path = root / asset
                    path.parent.mkdir(parents=True, exist_ok=True)
                    path.touch()
                tools = root / "tools"
                tools.mkdir()
                dotnet = tools / "dotnet"
                dotnet.write_text("#!/usr/bin/env python3\nimport json, os, sys\n"
                                  "from pathlib import Path\n"
                                  "Path(os.environ['BUILD_ARGUMENTS']).write_text(json.dumps(sys.argv[1:]))\n"
                                  "sys.exit(23)\n")
                dotnet.chmod(0o755)
                arguments = root / "arguments.json"
                logs = root / "logs"
                environment = dict(os.environ, PATH=str(tools) + os.pathsep + os.environ["PATH"],
                                   GODOT=shutil.which("true"), BUILD_ARGUMENTS=str(arguments),
                                   DIRGE_SMOKE_LOG_DIR=str(logs),
                                   DIRGE_SMOKE_ISOLATED_BUILD=compatibility)
                result = subprocess.run(["bash", "scripts/smoke.sh"], cwd=root,
                                        env=environment, capture_output=True, text=True)
                self.assertEqual(result.returncode, 23, result.stdout + result.stderr)
                self.assertTrue((root / "fetched").is_file(), "Smoke must verify the locked dependency before building.")
                args = json.loads(arguments.read_text())
                for flag in ("--disable-build-servers", "-m:1", "-nr:false", "-p:UseSharedCompilation=false"):
                    self.assertIn(flag, args)
                self.assertIn("-bl:" + str(logs / "managed-build.binlog"), args)
                self.assertTrue((logs / "managed-build.log").is_file())
                self.assertFalse((logs / "import.log").exists(), "A failed managed build must not run Godot.")

    def test_native_pending_pause_probe_result_is_required_and_summarized(self):
        cases = {
            "lacks": ("DIRGE_NATIVE_PENDING_PAUSE engine lacks pending-pause persistence: 5 native-pause assertions skipped\n", 0, "::warning"),
            "persists": ("DIRGE_NATIVE_PENDING_PAUSE engine persists pending pause: 5 native-pause assertions enforced\n", 0, "::notice"),
            "missing": ("", 1, None),
        }
        for name, (probe, code, annotation) in cases.items():
            with self.subTest(name), tempfile.TemporaryDirectory() as directory:
                root = Path(directory)
                (root / "scripts").mkdir()
                shutil.copy2(ROOT / "scripts/smoke.sh", root / "scripts/smoke.sh")
                fetch = root / "scripts/fetch-deps.sh"
                fetch.write_text("#!/usr/bin/env bash\n")
                fetch.chmod(0o755)
                for asset in ("demo/audio/wind.wav", "demo/audio/click.wav",
                              "demo/sandbox/audio/calm_pad.wav", "demo/sandbox/audio/line_de.wav"):
                    path = root / asset
                    path.parent.mkdir(parents=True, exist_ok=True)
                    path.touch()
                tools = root / "tools"
                tools.mkdir()
                (tools / "dotnet").write_text("#!/usr/bin/env bash\nexit 0\n")
                (tools / "dotnet").chmod(0o755)
                godot = tools / "godot"
                godot.write_text("#!/usr/bin/env python3\nimport os, sys\n"
                                 "if 'res://demo/demo.tscn' in sys.argv: print(os.environ['DEMO_PROBE'] + 'DIRGE_SMOKE PASS')\n"
                                 "if 'res://demo/sandbox/sandbox.tscn' in sys.argv: print('SANDBOX_SMOKE PASS')\n"
                                 "if 'res://tests/godot/audio_clock_proof.tscn' in sys.argv: print('DIRGE_AUDIO_CLOCK native PASS')\n")
                godot.chmod(0o755)
                summary = root / "summary.md"
                environment = dict(os.environ, PATH=str(tools) + os.pathsep + os.environ["PATH"],
                                   GODOT=str(godot), DEMO_PROBE=probe, DIRGE_SMOKE_LOG_DIR=str(root / "logs"),
                                   GITHUB_STEP_SUMMARY=str(summary), GITHUB_ACTIONS="true")
                environment.pop("GODOT_ARCH", None)
                environment.pop("DIRGE_WINDOWS_GODOT", None)
                result = subprocess.run(["bash", "scripts/smoke.sh"], cwd=root,
                                        env=environment, capture_output=True, text=True)
                self.assertEqual(result.returncode, code, result.stdout + result.stderr)
                if annotation is None:
                    self.assertIn("did not report its native pending-pause probe result", result.stdout)
                    self.assertFalse(summary.exists())
                    continue
                reported = probe.removeprefix("DIRGE_NATIVE_PENDING_PAUSE ").strip()
                self.assertIn(f"{annotation} title=Native pending pause::{reported}", result.stdout)
                self.assertIn(reported, summary.read_text())
                self.assertIn("DIRGE_AUDIO_CLOCK native PASS", (root / "logs/audio-clock-native.log").read_text())


if __name__ == "__main__":
    unittest.main()
