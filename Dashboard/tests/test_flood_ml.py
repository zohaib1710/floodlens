import shutil
import unittest
import uuid
from contextlib import contextmanager
from pathlib import Path

try:
    from flood_ml import (
        extract_live_features,
        predict_impacts,
        risk_label,
        train_or_load_models,
        validate_forecasts,
    )
    ML_AVAILABLE = True
except ImportError:
    ML_AVAILABLE = False


def snapshot():
    return {
        "simulation": {"rainfallMmPerHour": 110.0, "riverLevel": 3.2, "waterLevel": 2.4, "drainageRate": 0.004},
        "scenario": {"phase": "RiverSurge"},
        "summary": {"floodedBuildings": 6, "blockedRoads": 4},
    }


@unittest.skipUnless(ML_AVAILABLE, "scikit-learn dependencies are not installed")
class FloodMlTests(unittest.TestCase):
    @contextmanager
    def model_directory(self):
        path = Path(__file__).parent / ("model-work-" + uuid.uuid4().hex)
        path.mkdir()
        try:
            yield path
        finally:
            shutil.rmtree(path, ignore_errors=True)

    def test_feature_extraction_supports_cold_start_and_missing_fields(self):
        features = extract_live_features(snapshot(), [])
        self.assertEqual(features["rainfall_intensity_mm_h"], 110.0)
        self.assertGreater(features["rainfall_15m_mm"], 0)
        empty = extract_live_features({}, [])
        self.assertTrue(all(isinstance(value, float) for value in empty.values()))

    def test_risk_thresholds(self):
        self.assertEqual(risk_label(0.24), "Low")
        self.assertEqual(risk_label(0.25), "Moderate")
        self.assertEqual(risk_label(0.50), "High")
        self.assertEqual(risk_label(0.75), "Critical")

    def test_model_cache_and_forecast_contract(self):
        with self.model_directory() as directory:
            bundle = train_or_load_models(cache_directory=directory)
            self.assertTrue(all(0.5 <= values["roc_auc"] <= 1.0 for values in bundle["metrics"].values()))
            self.assertTrue(all(values["peak_water_mae"] >= 0 for values in bundle["metrics"].values()))
            cached = train_or_load_models(cache_directory=directory)
            self.assertEqual(bundle["fingerprint"], cached["fingerprint"])
            forecast = predict_impacts(bundle, extract_live_features(snapshot(), []))
            cached_forecast = predict_impacts(cached, extract_live_features(snapshot(), []))
            for original, repeated in zip(forecast, cached_forecast):
                self.assertEqual(original["probability"], repeated["probability"])
                self.assertEqual(original["peakWaterLevel"], repeated["peakWaterLevel"])
            validate_forecasts(forecast)
            self.assertEqual([row["horizonMinutes"] for row in forecast], [5, 15, 30])
            self.assertTrue(all(0 <= row["probability"] <= 1 for row in forecast))
            self.assertTrue(all(row["modelVersion"] for row in forecast))
            cache_file = next(directory.glob("*.joblib"))
            cache_file.write_bytes(b"not a joblib model")
            recovered = train_or_load_models(cache_directory=directory)
            self.assertEqual(recovered["fingerprint"], bundle["fingerprint"])


if __name__ == "__main__":
    unittest.main()
