using FloodLens.Core;
using FloodLens.Flood;
using FloodLens.Risk;
using UnityEngine;

namespace FloodLens.UI
{
    public sealed class FloodLensDashboard : MonoBehaviour
    {
        [SerializeField] private FloodSimulationController simulation;
        [SerializeField] private FloodScenarioController scenario;
        [SerializeField] private DigitalTwinManager manager;
        [SerializeField] private TerrainRiskOverlayController riskOverlay;

        private GUIStyle headingStyle;
        private GUIStyle labelStyle;

        public void Configure(FloodSimulationController simulationController, FloodScenarioController scenarioController,
            DigitalTwinManager digitalTwinManager, TerrainRiskOverlayController overlayController)
        {
            simulation = simulationController;
            scenario = scenarioController;
            manager = digitalTwinManager;
            riskOverlay = overlayController;
        }

        private void OnGUI()
        {
            if (simulation == null || scenario == null || manager == null) return;
            EnsureStyles();
            GUI.Box(new Rect(16f, 16f, 300f, 222f), string.Empty);
            GUI.Label(new Rect(30f, 27f, 270f, 28f), "FloodLens - Village Scenario", headingStyle);
            GUI.Label(new Rect(30f, 61f, 270f, 22f), $"Phase: {scenario.CurrentPhase}", labelStyle);
            GUI.Label(new Rect(30f, 84f, 270f, 22f), $"Rainfall: {simulation.RainfallIntensity:0} mm/h", labelStyle);
            GUI.Label(new Rect(30f, 107f, 270f, 22f), $"River: {simulation.RiverLevel:0.00} m   Water: {simulation.CurrentWaterLevel:0.00} m", labelStyle);
            GUI.Label(new Rect(30f, 130f, 270f, 22f), $"Flooded buildings: {manager.FloodedBuildingCount}/{manager.BuildingCount}", labelStyle);
            GUI.Label(new Rect(30f, 153f, 270f, 22f), $"Blocked roads: {manager.BlockedRoadCount}/{manager.RoadCount}", labelStyle);
            GUI.Label(new Rect(30f, 178f, 270f, 20f), $"Risk overlay: {(riskOverlay != null && riskOverlay.IsVisible ? "ON" : "OFF")}", labelStyle);
            GUI.Label(new Rect(30f, 201f, 270f, 22f), "F Start  |  Space Pause  |  R Reset  |  V Risk", labelStyle);
        }

        private void EnsureStyles()
        {
            if (headingStyle != null) return;
            headingStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
            labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12 };
        }
    }
}
