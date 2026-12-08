"""File-based IPC helpers shared by the FloodLens dashboard and its tests."""

from __future__ import annotations

import json
import os
import time
import uuid
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, MutableMapping


SCHEMA_VERSION = 2
STALE_AFTER_SECONDS = 2.0
HISTORY_LIMIT = 5_000


def get_data_directory() -> Path:
    configured = os.getenv("FLOODLENS_DATA_DIR")
    if configured:
        return Path(configured).expanduser().resolve()
    local_app_data = os.getenv("LOCALAPPDATA")
    base = Path(local_app_data) if local_app_data else Path.home() / "AppData" / "Local"
    return base / "FloodLens" / "Realtime"


def _read_json(path: Path) -> dict[str, Any] | None:
    try:
        payload = json.loads(path.read_text(encoding="utf-8"))
        return payload if isinstance(payload, dict) else None
    except (FileNotFoundError, PermissionError, OSError, UnicodeDecodeError, json.JSONDecodeError):
        return None


def read_snapshot(data_directory: Path | None = None) -> dict[str, Any] | None:
    snapshot = _read_json((data_directory or get_data_directory()) / "snapshot.json")
    if not snapshot or snapshot.get("schemaVersion") != SCHEMA_VERSION:
        return None
    required = ("runId", "sequence", "capturedAtUtc", "simulation", "scenario", "summary")
    return snapshot if all(key in snapshot for key in required) else None


def read_acknowledgement(data_directory: Path | None = None) -> dict[str, Any] | None:
    return _read_json((data_directory or get_data_directory()) / "acknowledgement.json")


def parse_utc(value: str) -> datetime:
    parsed = datetime.fromisoformat(value.replace("Z", "+00:00"))
    return parsed if parsed.tzinfo else parsed.replace(tzinfo=timezone.utc)


def snapshot_age_seconds(snapshot: dict[str, Any], now: datetime | None = None) -> float:
    current = now or datetime.now(timezone.utc)
    try:
        return max(0.0, (current - parse_utc(str(snapshot["capturedAtUtc"]))).total_seconds())
    except (KeyError, TypeError, ValueError):
        return float("inf")


def connection_status(snapshot: dict[str, Any] | None) -> tuple[bool, float]:
    if snapshot is None:
        return False, float("inf")
    age = snapshot_age_seconds(snapshot)
    return age <= STALE_AFTER_SECONDS, age


def write_command(command_type: str, data_directory: Path | None = None, **values: Any) -> str:
    root = data_directory or get_data_directory()
    commands = root / "commands"
    commands.mkdir(parents=True, exist_ok=True)
    command_id = uuid.uuid4().hex
    payload: dict[str, Any] = {
        "commandId": command_id,
        "type": command_type,
        "createdAtUtc": datetime.now(timezone.utc).isoformat(),
        "boolValue": False,
        "rainfall": 0.0,
        "drainage": 0.0,
        "riverLevel": 0.0,
    }
    payload.update(values)
    destination = commands / f"{time.time_ns()}_{command_id}.json"
    temporary = destination.with_suffix(".tmp")
    temporary.write_text(json.dumps(payload, separators=(",", ":")), encoding="utf-8")
    os.replace(temporary, destination)
    return command_id


def append_history(state: MutableMapping[str, Any], snapshot: dict[str, Any], limit: int = HISTORY_LIMIT) -> bool:
    run_id = str(snapshot.get("runId", ""))
    sequence = int(snapshot.get("sequence", -1))
    if state.get("history_run_id") != run_id:
        state["history_run_id"] = run_id
        state["history_last_sequence"] = -1
        state["history"] = []
    if sequence <= int(state.get("history_last_sequence", -1)):
        return False

    simulation = snapshot.get("simulation", {})
    scenario = snapshot.get("scenario", {})
    summary = snapshot.get("summary", {})
    state.setdefault("history", []).append(
        {
            "capturedAtUtc": snapshot.get("capturedAtUtc"),
            "unityTimeSeconds": snapshot.get("unityTimeSeconds", 0.0),
            "phase": scenario.get("phase", "Unknown"),
            "rainfall": simulation.get("rainfallMmPerHour", 0.0),
            "riverLevel": simulation.get("riverLevel", 0.0),
            "waterLevel": simulation.get("waterLevel", 0.0),
            "floodedBuildings": summary.get("floodedBuildings", 0),
            "floodedRoads": summary.get("floodedRoads", 0),
            "blockedRoads": summary.get("blockedRoads", 0),
        }
    )
    state["history"] = state["history"][-max(1, limit) :]
    state["history_last_sequence"] = sequence
    return True
