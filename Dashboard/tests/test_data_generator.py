import unittest
from datetime import date, datetime, timedelta

from data_generator import historical_rows, training_rows


class SyntheticDataTests(unittest.TestCase):
    def test_history_is_ten_complete_deterministic_years(self):
        first = historical_rows()
        second = historical_rows()
        self.assertEqual(first, second)
        self.assertEqual(first[0]["date"], date(2016, 1, 1).isoformat())
        self.assertEqual(first[-1]["date"], date(2025, 12, 31).isoformat())
        self.assertEqual(len(first), 3653)
        dates = [datetime.fromisoformat(row["date"]).date() for row in first]
        self.assertTrue(all(right - left == timedelta(days=1) for left, right in zip(dates, dates[1:])))
        self.assertTrue(all(row["synthetic"] for row in first))
        self.assertTrue(all(float(row["rainfall_mm"]) >= 0 for row in first))

    def test_monsoon_has_higher_mean_rainfall(self):
        rows = historical_rows()
        monsoon = [float(row["rainfall_mm"]) for row in rows if row["monsoon_season"]]
        other = [float(row["rainfall_mm"]) for row in rows if not row["monsoon_season"]]
        self.assertGreater(sum(monsoon) / len(monsoon), sum(other) / len(other))

    def test_training_rows_have_all_horizon_labels_and_bounds(self):
        rows = training_rows(count=50)
        self.assertEqual(len(rows), 50)
        for row in rows:
            for horizon in (5, 15, 30):
                self.assertIn(row[f"flood_{horizon}m"], (0, 1))
                self.assertGreaterEqual(row[f"peak_water_{horizon}m"], -0.25)
                self.assertLessEqual(row[f"flooded_buildings_{horizon}m"], 24)
                self.assertLessEqual(row[f"blocked_roads_{horizon}m"], 24)


if __name__ == "__main__":
    unittest.main()
