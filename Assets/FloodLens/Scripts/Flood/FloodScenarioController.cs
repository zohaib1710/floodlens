using System;
using UnityEngine;

namespace FloodLens.Flood
{
    public sealed class FloodScenarioController : MonoBehaviour
    {
        [SerializeField] private FloodScenarioDefinition definition;
        [SerializeField] private FloodSimulationController simulation;

        private float elapsedTime;
        private bool isRunning;
        private bool isPaused;
        private FloodScenarioPhase currentPhase = FloodScenarioPhase.Ready;

        public event Action<FloodScenarioPhase> PhaseChanged;
        public FloodScenarioPhase CurrentPhase => currentPhase;
        public float ElapsedTime => elapsedTime;
        public float NormalizedProgress => definition == null ? 0f : Mathf.Clamp01(elapsedTime / definition.TotalDuration);
        public bool IsRunning => isRunning;
        public bool IsPaused => isPaused;

        public void Configure(FloodScenarioDefinition scenarioDefinition, FloodSimulationController simulationController)
        {
            definition = scenarioDefinition;
            simulation = simulationController;
        }

        private void Update()
        {
            if (!isRunning || isPaused || definition == null || simulation == null) return;
            elapsedTime += Time.deltaTime;
            ApplyScenarioAtTime(elapsedTime);
        }

        public void StartScenario()
        {
            if (definition == null || simulation == null)
            {
                Debug.LogError("FloodLens scenario requires a definition and simulation controller.", this);
                return;
            }

            ResetScenario();
            isRunning = true;
            isPaused = false;
            SetPhase(FloodScenarioPhase.Baseline);
            simulation.StartSimulation();
            Debug.Log("FloodLens remote-village monsoon scenario started.", this);
        }

        public void TogglePause()
        {
            if (!isRunning) return;
            isPaused = !isPaused;
            if (isPaused) simulation.PauseSimulation(); else simulation.StartSimulation();
        }

        public void ResetScenario()
        {
            elapsedTime = 0f;
            isRunning = false;
            isPaused = false;
            if (simulation != null)
            {
                simulation.ResetSimulation();
                if (definition != null)
                {
                    simulation.SetRiverLevel(definition.BaselineRiverLevel);
                    simulation.SetDrainage(definition.BaselineDrainageRate);
                }
            }
            SetPhase(FloodScenarioPhase.Ready);
        }

        private void ApplyScenarioAtTime(float time)
        {
            float cursor = 0f;
            if (time < (cursor += definition.BaselineDuration))
            {
                SetPhase(FloodScenarioPhase.Baseline);
                simulation.SetRainfall(0f);
                simulation.SetRiverLevel(definition.BaselineRiverLevel);
                simulation.SetDrainage(definition.BaselineDrainageRate);
                return;
            }

            float phaseStart = cursor;
            if (time < (cursor += definition.HeavyRainDuration))
            {
                SetPhase(FloodScenarioPhase.HeavyRain);
                float t = Mathf.InverseLerp(phaseStart, cursor, time);
                simulation.SetRainfall(Mathf.Lerp(0f, definition.PeakRainfallMmPerHour, t));
                simulation.SetRiverLevel(definition.BaselineRiverLevel);
                return;
            }

            phaseStart = cursor;
            if (time < (cursor += definition.RiverSurgeDuration))
            {
                SetPhase(FloodScenarioPhase.RiverSurge);
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(phaseStart, cursor, time));
                simulation.SetRainfall(Mathf.Lerp(definition.PeakRainfallMmPerHour, 75f, t));
                simulation.SetRiverLevel(Mathf.Lerp(definition.BaselineRiverLevel, definition.PeakRiverLevel, t));
                return;
            }

            phaseStart = cursor;
            if (time < (cursor += definition.PeakDuration))
            {
                SetPhase(FloodScenarioPhase.PeakFlood);
                float t = Mathf.InverseLerp(phaseStart, cursor, time);
                simulation.SetRainfall(Mathf.Lerp(75f, 35f, t));
                simulation.SetRiverLevel(definition.PeakRiverLevel);
                return;
            }

            phaseStart = cursor;
            if (time < (cursor += definition.RecessionDuration))
            {
                SetPhase(FloodScenarioPhase.Recession);
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(phaseStart, cursor, time));
                simulation.SetRainfall(Mathf.Lerp(35f, 0f, t));
                simulation.SetRiverLevel(Mathf.Lerp(definition.PeakRiverLevel, definition.BaselineRiverLevel, t));
                simulation.SetDrainage(Mathf.Lerp(definition.BaselineDrainageRate, definition.RecessionDrainageRate, t));
                return;
            }

            simulation.SetRainfall(0f);
            simulation.SetRiverLevel(definition.BaselineRiverLevel);
            simulation.SetDrainage(definition.RecessionDrainageRate);
            simulation.PauseSimulation();
            isRunning = false;
            SetPhase(FloodScenarioPhase.Complete);
        }

        private void SetPhase(FloodScenarioPhase nextPhase)
        {
            if (currentPhase == nextPhase) return;
            currentPhase = nextPhase;
            PhaseChanged?.Invoke(currentPhase);
            Debug.Log($"FloodLens scenario phase: {currentPhase}", this);
        }
    }
}
