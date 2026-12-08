using System;
using UnityEngine;

namespace FloodLens.Flood
{
    public sealed class FloodSimulationController : MonoBehaviour
    {
        [Header("Environmental Inputs")]
        [SerializeField, Min(0f)] private float rainfallIntensity;
        [SerializeField, Min(0f)] private float drainageRate = 0.002f;
        [SerializeField, Min(0f)] private float riverLevel;

        [Header("Simulation")]
        [SerializeField] private float minimumWaterLevel = -0.25f;
        [SerializeField] private float maximumWaterLevel = 1.5f;
        [SerializeField, Min(0f)] private float rainfallRunoffScale = 0.00015f;
        [SerializeField, Min(0f)] private float riverResponseRate = 0.12f;
        [SerializeField, Min(0f)] private float simulationSpeed = 1f;

        private float currentWaterLevel;
        private bool isRunning;

        public event Action<float> WaterLevelChanged;
        public event Action<bool> SimulationStateChanged;
        public event Action SimulationReset;

        public float RainfallIntensity => rainfallIntensity;
        public float DrainageRate => drainageRate;
        public float RiverLevel => riverLevel;
        public float CurrentWaterLevel => currentWaterLevel;
        public bool IsRunning => isRunning;

        private void Awake()
        {
            currentWaterLevel = minimumWaterLevel;
        }

        private void Update()
        {
            if (!isRunning)
            {
                return;
            }

            float rainfallGain = rainfallIntensity * rainfallRunoffScale;
            float riverGain = Mathf.Max(0f, riverLevel - currentWaterLevel) * riverResponseRate;
            float gain = rainfallGain + riverGain;
            float netChange = (gain - drainageRate) * simulationSpeed * Time.deltaTime;
            SetCurrentWaterLevel(currentWaterLevel + netChange);
        }

        public void StartSimulation()
        {
            if (isRunning) return;
            isRunning = true;
            SimulationStateChanged?.Invoke(true);
            Debug.Log("FloodLens simulation started.", this);
        }

        public void PauseSimulation()
        {
            if (!isRunning) return;
            isRunning = false;
            SimulationStateChanged?.Invoke(false);
            Debug.Log("FloodLens simulation paused.", this);
        }

        public void ResetSimulation()
        {
            isRunning = false;
            rainfallIntensity = 0f;
            riverLevel = minimumWaterLevel;
            SetCurrentWaterLevel(minimumWaterLevel, true);
            SimulationStateChanged?.Invoke(false);
            SimulationReset?.Invoke();
            Debug.Log("FloodLens simulation reset.", this);
        }

        public void SetRainfall(float value)
        {
            rainfallIntensity = Mathf.Max(0f, value);
        }

        public void SetDrainage(float value)
        {
            drainageRate = Mathf.Max(0f, value);
        }

        public void SetRiverLevel(float value)
        {
            riverLevel = Mathf.Max(minimumWaterLevel, value);
        }

        public void SetSimulationSpeed(float value)
        {
            simulationSpeed = Mathf.Max(0f, value);
        }

        public void ConfigureWaterRange(float minimumLevel, float maximumLevel)
        {
            minimumWaterLevel = minimumLevel;
            maximumWaterLevel = Mathf.Max(minimumLevel, maximumLevel);
            currentWaterLevel = minimumWaterLevel;
        }

        private void SetCurrentWaterLevel(float value, bool forceNotification = false)
        {
            float nextLevel = Mathf.Clamp(value, minimumWaterLevel, maximumWaterLevel);
            if (!forceNotification && Mathf.Approximately(nextLevel, currentWaterLevel))
            {
                return;
            }

            currentWaterLevel = nextLevel;
            WaterLevelChanged?.Invoke(currentWaterLevel);
        }

        private void OnValidate()
        {
            maximumWaterLevel = Mathf.Max(minimumWaterLevel, maximumWaterLevel);
            rainfallIntensity = Mathf.Max(0f, rainfallIntensity);
            drainageRate = Mathf.Max(0f, drainageRate);
            riverLevel = Mathf.Max(0f, riverLevel);
            rainfallRunoffScale = Mathf.Max(0f, rainfallRunoffScale);
            riverResponseRate = Mathf.Max(0f, riverResponseRate);
            simulationSpeed = Mathf.Max(0f, simulationSpeed);
        }
    }
}
