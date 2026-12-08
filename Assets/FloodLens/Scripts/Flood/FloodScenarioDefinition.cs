using UnityEngine;

namespace FloodLens.Flood
{
    [CreateAssetMenu(menuName = "FloodLens/Flood Scenario Definition", fileName = "VillageMonsoonScenario")]
    public sealed class FloodScenarioDefinition : ScriptableObject
    {
        [Header("Phase Durations (seconds)")]
        [SerializeField, Min(1f)] private float baselineDuration = 10f;
        [SerializeField, Min(1f)] private float heavyRainDuration = 25f;
        [SerializeField, Min(1f)] private float riverSurgeDuration = 45f;
        [SerializeField, Min(1f)] private float peakDuration = 25f;
        [SerializeField, Min(1f)] private float recessionDuration = 40f;

        [Header("Hydrology")]
        [SerializeField, Min(0f)] private float peakRainfallMmPerHour = 110f;
        [SerializeField, Min(0f)] private float baselineRiverLevel = 0.57f;
        [SerializeField, Min(0f)] private float peakRiverLevel = 4.2f;
        [SerializeField, Min(0f)] private float baselineDrainageRate = 0.002f;
        [SerializeField, Min(0f)] private float recessionDrainageRate = 0.035f;

        public float BaselineDuration => baselineDuration;
        public float HeavyRainDuration => heavyRainDuration;
        public float RiverSurgeDuration => riverSurgeDuration;
        public float PeakDuration => peakDuration;
        public float RecessionDuration => recessionDuration;
        public float PeakRainfallMmPerHour => peakRainfallMmPerHour;
        public float BaselineRiverLevel => baselineRiverLevel;
        public float PeakRiverLevel => peakRiverLevel;
        public float BaselineDrainageRate => baselineDrainageRate;
        public float RecessionDrainageRate => recessionDrainageRate;
        public float TotalDuration => baselineDuration + heavyRainDuration + riverSurgeDuration + peakDuration + recessionDuration;
    }
}
