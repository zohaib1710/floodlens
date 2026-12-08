using FloodLens.Flood;
using FloodLens.Risk;
using UnityEngine;

namespace FloodLens.Core
{
    public sealed class FloodLensInputController : MonoBehaviour
    {
        [SerializeField] private FloodSimulationController simulationController;
        [SerializeField] private FloodScenarioController scenarioController;
        [SerializeField] private TerrainRiskOverlayController riskOverlay;
        [SerializeField, Min(1f)] private float rainfallStep = 10f;

        public void Configure(FloodSimulationController simulation)
        {
            simulationController = simulation;
        }

        public void Configure(FloodSimulationController simulation, FloodScenarioController scenario,
            TerrainRiskOverlayController overlay)
        {
            simulationController = simulation;
            scenarioController = scenario;
            riskOverlay = overlay;
        }

        private void Update()
        {
            if (simulationController == null) return;

            if (Input.GetKeyDown(KeyCode.F) && scenarioController != null)
            {
                scenarioController.StartScenario();
            }

            if (Input.GetKeyDown(KeyCode.Space))
            {
                if (scenarioController != null && scenarioController.IsRunning) scenarioController.TogglePause();
                else if (simulationController.IsRunning) simulationController.PauseSimulation();
                else simulationController.StartSimulation();
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                if (scenarioController != null) scenarioController.ResetScenario();
                else simulationController.ResetSimulation();
            }

            if (Input.GetKeyDown(KeyCode.V) && riskOverlay != null)
            {
                riskOverlay.ToggleOverlay();
            }

            if (Input.GetKeyDown(KeyCode.UpArrow))
            {
                ChangeRainfall(rainfallStep);
            }

            if (Input.GetKeyDown(KeyCode.DownArrow))
            {
                ChangeRainfall(-rainfallStep);
            }
        }

        private void ChangeRainfall(float delta)
        {
            simulationController.SetRainfall(simulationController.RainfallIntensity + delta);
            Debug.Log($"FloodLens rainfall: {simulationController.RainfallIntensity:0.00}", simulationController);
        }
    }
}
