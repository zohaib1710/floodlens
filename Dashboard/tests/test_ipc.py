import json
import os
import unittest
import shutil
import uuid
from contextlib import contextmanager
from datetime import datetime, timedelta, timezone
from pathlib import Path
from unittest.mock import patch

from ipc import append_history, connection_status, get_data_directory, read_snapshot, write_command


def snapshot(run_id="run-a", sequence=1, captured=None):
    return {
        "schemaVersion": 2,
        "runId": run_id,
        "sequence": sequence,
        "capturedAtUtc": (captured or datetime.now(timezone.utc)).isoformat(),
        "unityTimeSeconds": 3.0,
        "simulation": {"rainfallMmPerHour": 10, "riverLevel": 1.2, "waterLevel": 0.8},
        "scenario": {"phase": "HeavyRain"},
        "summary": {"floodedBuildings": 2, "floodedRoads": 3, "blockedRoads": 1},
    }


class IpcTests(unittest.TestCase):
    @contextmanager
    def temporary_directory(self):
        path = Path(__file__).parent / ("test-work-" + uuid.uuid4().hex)
        path.mkdir()
        try:
            yield str(path)
        finally:
            shutil.rmtree(path, ignore_errors=True)

    def test_environment_override_selects_exchange_directory(self):
        with self.temporary_directory() as directory, patch.dict(os.environ, {"FLOODLENS_DATA_DIR": directory}):
            self.assertEqual(get_data_directory(), Path(directory).resolve())

    def test_snapshot_parser_accepts_valid_and_rejects_malformed_data(self):
        with self.temporary_directory() as directory:
            root = Path(directory)
            (root / "snapshot.json").write_text(json.dumps(snapshot()), encoding="utf-8")
            self.assertEqual(read_snapshot(root)["runId"], "run-a")
            (root / "snapshot.json").write_text("{broken", encoding="utf-8")
            self.assertIsNone(read_snapshot(root))

    def test_stale_snapshot_is_disconnected(self):
        old = snapshot(captured=datetime.now(timezone.utc) - timedelta(seconds=3))
        connected, age = connection_status(old)
        self.assertFalse(connected)
        self.assertGreaterEqual(age, 2.0)

    def test_history_deduplicates_and_resets_for_new_run(self):
        state = {}
        self.assertTrue(append_history(state, snapshot(sequence=1)))
        self.assertFalse(append_history(state, snapshot(sequence=1)))
        self.assertTrue(append_history(state, snapshot(sequence=2)))
        self.assertEqual(len(state["history"]), 2)
        self.assertTrue(append_history(state, snapshot(run_id="run-b", sequence=1)))
        self.assertEqual(len(state["history"]), 1)

    def test_history_limit_is_enforced(self):
        state = {}
        for sequence in range(1, 8):
            append_history(state, snapshot(sequence=sequence), limit=3)
        self.assertEqual(len(state["history"]), 3)

    def test_command_is_written_as_complete_json(self):
        with self.temporary_directory() as directory:
            root = Path(directory)
            command_id = write_command("set_overlay", root, boolValue=True)
            files = list((root / "commands").glob("*.json"))
            self.assertEqual(len(files), 1)
            self.assertEqual(list((root / "commands").glob("*.tmp")), [])
            payload = json.loads(files[0].read_text(encoding="utf-8"))
            self.assertEqual(payload["commandId"], command_id)
            self.assertTrue(payload["boolValue"])


if __name__ == "__main__":
    unittest.main()
