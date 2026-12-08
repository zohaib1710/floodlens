using FloodLens.Flood;
using UnityEngine;

namespace FloodLens.Risk
{
    public sealed class TerrainRiskOverlayController : MonoBehaviour
    {
        [SerializeField] private FloodSimulationController simulation;
        [SerializeField] private GameObject overlayRoot;
        [SerializeField] private bool visibleOnStart;

        public bool IsVisible => overlayRoot != null && overlayRoot.activeSelf;
        public float CurrentWaterLevel { get; private set; }

        public void Configure(FloodSimulationController simulationController, GameObject generatedOverlayRoot)
        {
            simulation = simulationController;
            overlayRoot = generatedOverlayRoot;
        }

        private void OnEnable()
        {
            if (simulation != null) simulation.WaterLevelChanged += HandleWaterLevelChanged;
        }

        private void Start()
        {
            SetVisible(visibleOnStart);
            if (simulation != null) CurrentWaterLevel = simulation.CurrentWaterLevel;
        }

        private void OnDisable()
        {
            if (simulation != null) simulation.WaterLevelChanged -= HandleWaterLevelChanged;
        }

        public void ToggleOverlay()
        {
            SetVisible(!IsVisible);
        }

        public void SetVisible(bool visible)
        {
            if (overlayRoot != null) overlayRoot.SetActive(visible);
        }

        private void HandleWaterLevelChanged(float waterLevel)
        {
            CurrentWaterLevel = waterLevel;
        }
    }
}
