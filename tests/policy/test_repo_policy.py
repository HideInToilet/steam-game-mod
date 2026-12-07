"""Unit tests for steam-game-mod repo policy and Antigravity Stop hook."""

from __future__ import annotations

import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
if str(REPO_ROOT) not in sys.path:
    sys.path.insert(0, str(REPO_ROOT))

from tools.repo_policy.lint import (  # noqa: E402
    check_agents_md,
    check_json_python_urls_and_secrets,
    check_markdown_links,
    run_all_checks,
)


def _load_stop_hook():
    path = REPO_ROOT / ".agents/hooks/verify_on_stop.py"
    spec = importlib.util.spec_from_file_location("steam_mod_verify_on_stop", path)
    assert spec is not None and spec.loader is not None
    mod = importlib.util.module_from_spec(spec)
    sys.modules["steam_mod_verify_on_stop"] = mod
    spec.loader.exec_module(mod)
    return mod


STOP_HOOK = _load_stop_hook()


class SteamModRepoPolicyTests(unittest.TestCase):
    def test_repo_passes_strict_policy_checks(self) -> None:
        violations = run_all_checks(REPO_ROOT, strict_docs=True)
        self.assertEqual(violations, [], "\n".join(v.format() for v in violations))

    def test_detects_broken_markdown_link(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "README.md").write_text("[broken](no_such_file.md)\n", encoding="utf-8")
            violations = check_markdown_links(root, ["README.md"])
            self.assertEqual(len(violations), 1)
            self.assertEqual(violations[0].rule, "LINT-05")

    def test_detects_deprecated_github_owner(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            old_owner = "lylei" + "5"
            (root / "README.md").write_text(f"https://github.com/{old_owner}/steam-game-mod\n", encoding="utf-8")
            violations = check_json_python_urls_and_secrets(root, ["README.md"])
            self.assertTrue(any("deprecated GitHub owner" in v.message for v in violations))

    def test_enforces_agents_md_size_cap(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "AGENTS.md").write_text("x" * 1600, encoding="utf-8")
            violations = check_agents_md(root, strict_docs=True)
            self.assertEqual(len(violations), 1)
            self.assertEqual(violations[0].rule, "LINT-06")


class SteamModStopHookTests(unittest.TestCase):
    def test_non_no_tool_call_stops_immediately(self) -> None:
        res = STOP_HOOK.evaluate_stop_hook({"terminationReason": "USER_CANCELLED"}, repo_root=REPO_ROOT)
        self.assertEqual(res, {"decision": "stop"})

    def test_continuation_cap_prevents_infinite_loop(self) -> None:
        res = STOP_HOOK.evaluate_stop_hook(
            {"terminationReason": "NO_TOOL_CALL", "continuationActive": True, "executionNum": 2},
            repo_root=REPO_ROOT,
        )
        self.assertEqual(res, {"decision": "stop"})

    def test_hooks_json_valid(self) -> None:
        cfg = json.loads((REPO_ROOT / ".agents/hooks.json").read_text(encoding="utf-8"))
        self.assertIn("steam-game-mod-stop-verify", cfg)
        self.assertIn("Stop", cfg["steam-game-mod-stop-verify"])


if __name__ == "__main__":
    unittest.main()
