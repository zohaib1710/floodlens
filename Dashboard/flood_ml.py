"""Advisory synthetic flood-impact forecasting for the FloodLens dashboard."""

from __future__ import annotations

import hashlib
import os
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Mapping, Sequence

import joblib
import numpy as np
import pandas as pd
from sklearn.ensemble import RandomForestClassifier, RandomForestRegressor
from sklearn.metrics import mean_absolute_error, roc_auc_score
from sklearn.model_selection import train_test_split

from data_generator import HORIZONS, RAINFALL_PATH, TRAINING_PATH


MODEL_VERSION = "flood-impact-rf-v3"
RANDOM_STATE = 42
FEATURE_COLUMNS = [
    "rainfall_intensity_mm_h", "rainfall_15m_mm", "rainfall_60m_mm", "rainfall_trend_mm_h",
    "river_level_m", "water_level_m", "drainage_rate", "flooded_buildings", "blocked_roads", "phase_index",
]
PHASE_INDEX = {"Baseline": 0, "HeavyRain": 1, "RiverSurge": 2, "PeakFlooding": 3, "Recession": 4}


def model_cache_directory() -> Path:
    configured = os.getenv("FLOODLENS_MODEL_DIR")
    if configured:
        return Path(configured).expanduser().resolve()
    local = os.getenv("LOCALAPPDATA")
    base = Path(local) if local else Path.home() / "AppData" / "Local"
    return base / "FloodLens" / "Models"


def load_historical_rainfall(path: Path = RAINFALL_PATH) -> pd.DataFrame:
    frame = pd.read_csv(path, parse_dates=["date"])
    required = {"date", "rainfall_mm", "max_hourly_intensity_mm_h", "antecedent_7d_mm", "monsoon_season", "synthetic", "source"}
    missing = required.difference(frame.columns)
    if missing:
        raise ValueError("Rainfall data is missing columns: " + ", ".join(sorted(missing)))
    if frame.empty or (frame[["rainfall_mm", "max_hourly_intensity_mm_h", "antecedent_7d_mm"]].min().min() < 0):
        raise ValueError("Rainfall data is empty or contains negative values.")
    return frame


def dataset_fingerprint(path: Path = TRAINING_PATH) -> str:
    digest = hashlib.sha256(MODEL_VERSION.encode("utf-8"))
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()[:16]


def extract_live_features(snapshot: Mapping[str, Any], history: Sequence[Mapping[str, Any]]) -> dict[str, float]:
    simulation = snapshot.get("simulation", {}) or {}
    scenario = snapshot.get("scenario", {}) or {}
    summary = snapshot.get("summary", {}) or {}
    rainfall = float(simulation.get("rainfallMmPerHour", 0.0) or 0.0)
    recent = [float(row.get("rainfall", rainfall) or 0.0) for row in history[-240:]]
    if not recent:
        recent = [rainfall]
    mean_rain = float(np.mean(recent))
    trend = rainfall - float(np.mean(recent[: max(1, len(recent) // 4)]))
    return {
        "rainfall_intensity_mm_h": max(0.0, rainfall),
        "rainfall_15m_mm": max(0.0, mean_rain * 0.25),
        "rainfall_60m_mm": max(0.0, mean_rain),
        "rainfall_trend_mm_h": trend,
        "river_level_m": float(simulation.get("riverLevel", 0.0) or 0.0),
        "water_level_m": float(simulation.get("waterLevel", 0.0) or 0.0),
        "drainage_rate": max(0.0, float(simulation.get("drainageRate", 0.0) or 0.0)),
        "flooded_buildings": max(0.0, float(summary.get("floodedBuildings", 0) or 0)),
        "blocked_roads": max(0.0, float(summary.get("blockedRoads", 0) or 0)),
        "phase_index": float(PHASE_INDEX.get(str(scenario.get("phase", "Baseline")), 0)),
    }


def _train_bundle(training_path: Path, fingerprint: str) -> dict[str, Any]:
    frame = pd.read_csv(training_path)
    missing = set(FEATURE_COLUMNS).difference(frame.columns)
    if missing:
        raise ValueError("Training data is missing columns: " + ", ".join(sorted(missing)))
    train_indices, test_indices = train_test_split(np.arange(len(frame)), test_size=0.20, random_state=RANDOM_STATE)
    features = frame[FEATURE_COLUMNS]
    bundle: dict[str, Any] = {"version": MODEL_VERSION, "fingerprint": fingerprint, "models": {}, "metrics": {}}
    for horizon in HORIZONS:
        classifier = RandomForestClassifier(
            n_estimators=120, min_samples_leaf=4, random_state=RANDOM_STATE + horizon, n_jobs=-1, class_weight="balanced"
        )
        regressor = RandomForestRegressor(
            n_estimators=120, min_samples_leaf=4, random_state=RANDOM_STATE + 100 + horizon, n_jobs=-1
        )
        flood_target = frame[f"flood_{horizon}m"]
        impact_columns = [f"peak_water_{horizon}m", f"flooded_buildings_{horizon}m", f"blocked_roads_{horizon}m"]
        impact_target = frame[impact_columns]
        classifier.fit(features.iloc[train_indices], flood_target.iloc[train_indices])
        regressor.fit(features.iloc[train_indices], impact_target.iloc[train_indices])
        # Parallelize the one-time fit, then avoid worker-start overhead for single-row live inference.
        classifier.set_params(n_jobs=1)
        regressor.set_params(n_jobs=1)
        probabilities = classifier.predict_proba(features.iloc[test_indices])[:, list(classifier.classes_).index(1)]
        impacts = regressor.predict(features.iloc[test_indices])
        bundle["models"][horizon] = {"classifier": classifier, "regressor": regressor}
        bundle["metrics"][horizon] = {
            "roc_auc": float(roc_auc_score(flood_target.iloc[test_indices], probabilities)),
            "peak_water_mae": float(mean_absolute_error(impact_target.iloc[test_indices, 0], impacts[:, 0])),
            "flooded_buildings_mae": float(mean_absolute_error(impact_target.iloc[test_indices, 1], impacts[:, 1])),
            "blocked_roads_mae": float(mean_absolute_error(impact_target.iloc[test_indices, 2], impacts[:, 2])),
        }
    return bundle


def train_or_load_models(training_path: Path = TRAINING_PATH, cache_directory: Path | None = None) -> dict[str, Any]:
    fingerprint = dataset_fingerprint(training_path)
    cache_root = cache_directory or model_cache_directory()
    cache_root.mkdir(parents=True, exist_ok=True)
    cache_path = cache_root / f"{MODEL_VERSION}-{fingerprint}.joblib"
    if cache_path.exists():
        try:
            bundle = joblib.load(cache_path)
            if bundle.get("version") == MODEL_VERSION and bundle.get("fingerprint") == fingerprint:
                return bundle
        except Exception:
            cache_path.unlink(missing_ok=True)
    bundle = _train_bundle(training_path, fingerprint)
    temporary = cache_path.with_suffix(".tmp")
    joblib.dump(bundle, temporary)
    os.replace(temporary, cache_path)
    return bundle


def risk_label(probability: float) -> str:
    if probability < 0.25:
        return "Low"
    if probability < 0.50:
        return "Moderate"
    if probability < 0.75:
        return "High"
    return "Critical"


def predict_impacts(bundle: Mapping[str, Any], features: Mapping[str, float]) -> list[dict[str, Any]]:
    feature_frame = pd.DataFrame([[float(features.get(column, 0.0)) for column in FEATURE_COLUMNS]], columns=FEATURE_COLUMNS)
    forecasts: list[dict[str, Any]] = []
    timestamp = datetime.now(timezone.utc).isoformat()
    for horizon in HORIZONS:
        models = bundle["models"][horizon]
        classifier = models["classifier"]
        probability = float(classifier.predict_proba(feature_frame)[0, list(classifier.classes_).index(1)])
        peak, buildings, roads = models["regressor"].predict(feature_frame)[0]
        forecasts.append(
            {
                "horizonMinutes": horizon,
                "probability": min(1.0, max(0.0, probability)),
                "risk": risk_label(probability),
                "peakWaterLevel": min(4.8, max(-0.25, float(peak))),
                "floodedBuildings": min(24, max(0, int(round(buildings)))),
                "blockedRoads": min(24, max(0, int(round(roads)))),
                "predictedAtUtc": timestamp,
                "modelVersion": str(bundle["version"]),
            }
        )
    return forecasts


def validate_forecasts(forecasts: Sequence[Mapping[str, Any]]) -> None:
    if [row.get("horizonMinutes") for row in forecasts] != list(HORIZONS):
        raise ValueError("Forecast horizons are missing or out of order.")
    for row in forecasts:
        if not 0.0 <= float(row["probability"]) <= 1.0:
            raise ValueError("Forecast probability is outside 0-1.")
        if not 0 <= int(row["floodedBuildings"]) <= 24 or not 0 <= int(row["blockedRoads"]) <= 24:
            raise ValueError("Forecast impact count is outside generated scene bounds.")
