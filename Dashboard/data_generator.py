"""Generate deterministic, explicitly synthetic FloodLens rainfall and flood-training data."""

from __future__ import annotations

import csv
import math
import random
from collections import deque
from datetime import date, timedelta
from pathlib import Path


SEED = 42
DATA_VERSION = "1"
DATA_DIRECTORY = Path(__file__).resolve().parent / "data"
RAINFALL_PATH = DATA_DIRECTORY / "synthetic_rainfall_2016_2025.csv"
TRAINING_PATH = DATA_DIRECTORY / "synthetic_flood_training.csv"
HORIZONS = (5, 15, 30)


def historical_rows(seed: int = SEED) -> list[dict[str, object]]:
    rng = random.Random(seed)
    rows: list[dict[str, object]] = []
    recent: deque[float] = deque(maxlen=7)
    current = date(2016, 1, 1)
    end = date(2025, 12, 31)
    while current <= end:
        monsoon = current.month in (6, 7, 8, 9)
        transition = current.month in (3, 4, 5, 10)
        wet_probability = 0.44 if monsoon else 0.20 if transition else 0.10
        rainfall = 0.0
        if rng.random() < wet_probability:
            shape = 1.45 if monsoon else 1.05
            scale = 14.0 if monsoon else 6.5
            rainfall = min(235.0, rng.gammavariate(shape, scale))
            if monsoon and rng.random() < 0.035:
                rainfall = min(235.0, rainfall + rng.uniform(55.0, 125.0))
        intensity = 0.0 if rainfall == 0 else min(180.0, rainfall * rng.uniform(0.55, 1.9))
        recent.append(rainfall)
        rows.append(
            {
                "date": current.isoformat(),
                "rainfall_mm": round(rainfall, 2),
                "max_hourly_intensity_mm_h": round(intensity, 2),
                "antecedent_7d_mm": round(sum(recent), 2),
                "monsoon_season": monsoon,
                "synthetic": True,
                "source": "FloodLens deterministic synthetic sample; not observed station data",
                "data_version": DATA_VERSION,
            }
        )
        current += timedelta(days=1)
    return rows


def _sigmoid(value: float) -> float:
    return 1.0 / (1.0 + math.exp(-max(-20.0, min(20.0, value))))


def training_rows(count: int = 6000, seed: int = SEED) -> list[dict[str, object]]:
    rng = random.Random(seed + 101)
    rows: list[dict[str, object]] = []
    phases = ("Baseline", "HeavyRain", "RiverSurge", "PeakFlooding", "Recession")
    for sample_id in range(1, count + 1):
        phase_index = rng.randrange(len(phases))
        rainfall = min(220.0, rng.gammavariate(1.4, 30.0) if rng.random() < 0.72 else rng.uniform(0.0, 12.0))
        rain_15 = max(0.0, rainfall * 0.25 * rng.uniform(0.55, 1.15))
        rain_60 = max(rain_15, rainfall * rng.uniform(0.45, 1.2))
        trend = rng.uniform(-45.0, 55.0)
        river = rng.uniform(0.35, 4.45)
        water = max(-0.25, min(4.5, river * rng.uniform(0.55, 1.03) + rain_60 * 0.006 - rng.uniform(0.0, 0.65)))
        drainage = rng.uniform(0.0, 0.035)
        flooded_buildings = max(0, min(24, round((water - 1.0) * 6.0 + rng.gauss(0.0, 1.4))))
        blocked_roads = max(0, min(24, round((water - 0.8) * 6.8 + rng.gauss(0.0, 1.6))))
        row: dict[str, object] = {
            "sample_id": sample_id,
            "rainfall_intensity_mm_h": round(rainfall, 4),
            "rainfall_15m_mm": round(rain_15, 4),
            "rainfall_60m_mm": round(rain_60, 4),
            "rainfall_trend_mm_h": round(trend, 4),
            "river_level_m": round(river, 4),
            "water_level_m": round(water, 4),
            "drainage_rate": round(drainage, 5),
            "flooded_buildings": flooded_buildings,
            "blocked_roads": blocked_roads,
            "phase_index": phase_index,
            "phase": phases[phase_index],
            "synthetic": True,
            "data_version": DATA_VERSION,
        }
        for horizon in HORIZONS:
            horizon_factor = horizon / 30.0
            pressure = (
                rainfall / 105.0 + rain_60 / 85.0 + max(0.0, trend) / 130.0
                + river / 3.1 + max(0.0, water) / 3.4 + flooded_buildings / 30.0
                + blocked_roads / 35.0 + phase_index * 0.10 - drainage * 14.0
                + horizon_factor * 0.75 - 2.45
            )
            probability = _sigmoid(pressure)
            flood = 1 if rng.random() < probability else 0
            peak = max(-0.25, min(4.8, water + horizon_factor * (rainfall * 0.006 + max(0.0, river - water) * 0.42 - drainage * 7.0) + rng.gauss(0.0, 0.08)))
            predicted_buildings = max(flooded_buildings, min(24, round(flooded_buildings + max(0.0, peak - 1.0) * 4.8 * horizon_factor + flood * rng.uniform(0.0, 2.0))))
            predicted_roads = max(blocked_roads, min(24, round(blocked_roads + max(0.0, peak - 0.8) * 5.2 * horizon_factor + flood * rng.uniform(0.0, 2.0))))
            row[f"flood_{horizon}m"] = flood
            row[f"peak_water_{horizon}m"] = round(peak, 4)
            row[f"flooded_buildings_{horizon}m"] = predicted_buildings
            row[f"blocked_roads_{horizon}m"] = predicted_roads
        rows.append(row)
    return rows


def _write_rows(path: Path, rows: list[dict[str, object]]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_suffix(path.suffix + ".tmp")
    with temporary.open("w", newline="", encoding="utf-8") as handle:
        writer = csv.DictWriter(handle, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)
    temporary.replace(path)


def generate_datasets(output_directory: Path = DATA_DIRECTORY) -> tuple[Path, Path]:
    rainfall_path = output_directory / RAINFALL_PATH.name
    training_path = output_directory / TRAINING_PATH.name
    _write_rows(rainfall_path, historical_rows())
    _write_rows(training_path, training_rows())
    return rainfall_path, training_path


if __name__ == "__main__":
    generated = generate_datasets()
    print("Generated:")
    for path in generated:
        print(path)
