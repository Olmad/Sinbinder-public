"""The legacy portable wrapper must not launch Unity or erase local saves."""
from pathlib import Path
import unittest


class LauncherSafety(unittest.TestCase):
    def test_portable_wrapper_only_warns_and_exits(self):
        script = Path(__file__).resolve().parents[2] / "Tools/play/build-game.ps1"
        body = script.read_text(encoding="utf-8-sig").split("$launcher = @'\n", 1)[1].split("\n'@", 1)[0]
        lines = body.splitlines()
        self.assertEqual(lines[:2], ["@echo off", "chcp 65001 >nul"])
        self.assertEqual(lines[-2:], ["pause >nul", "exit /b 1"])
        self.assertIn("сохранениями", body)
        for line in lines[2:-2]:
            self.assertRegex(line, r"^echo [^&|<>%^!]+$")
