using System.Collections.Generic;
using FloodLens.Buildings;
using FloodLens.Flood;
using FloodLens.Risk;
using FloodLens.Roads;
using UnityEngine;

namespace FloodLens.Core
{
    /// <summary>Coordinates the simulation with the generated digital-twin entities.</summary>
    public sealed class DigitalTwinManager : MonoBehaviour
    {
        [SerializeField] private FloodSimulationController simulationController;
        [SerializeField] private FloodWaterVisualizer waterVisualizer;
        [SerializeField] private FloodRiskCalculator riskCalculator;
        [SerializeField] private Transform generatedCityRoot;

        private BuildingTwin[] buildings = new BuildingTwin[0];
        private RoadSegment[] roads = new RoadSegment[0];

        public int BuildingCount => buildings.Length;
        public int RoadCount => roads.Length;
        public IReadOnlyList<BuildingTwin> Buildings => buildings;
        public IReadOnlyList<RoadSegment> Roads => roads;
        public int FloodedBuildingCount
        {
            get
            {
                int count = 0;
                foreach (BuildingTwin building in buildings) if (building.IsFlooded) count++;
                return count;
            }
        }
        public int BlockedRoadCount
        {
            get
            {
                int count = 0;
                foreach (RoadSegment road in roads) if (road.IsBlocked) count++;
                return count;
            }
        }

        public void Configure(
            FloodSimulationController simulation,
            FloodWaterVisualizer visualizer,
            FloodRiskCalculator risk,
            Transform cityRoot)
        {
            simulationController = simulation;
            waterVisualizer = visualizer;
            riskCalculator = risk;
            generatedCityRoot = cityRoot;
        }

        private void OnEnable()
        {
            if (simulationController != null)
            {
                simulationController.WaterLevelChanged += HandleWaterLevelChanged;
            }
        }

        private void Start()
        {
            RefreshEntityCache();
            ValidateScene();

            if (simulationController != null)
            {
                HandleWaterLevelChanged(simulationController.CurrentWaterLevel);
                Debug.Log(
                    $"FloodLens initialized\nBuildings: {buildings.Length}\n" +
                    $"Road segments: {roads.Length}\nRainfall: {simulationController.RainfallIntensity:0.00}\n" +
                    $"Water level: {simulationController.CurrentWaterLevel:0.00}",
                    this);
            }
        }

        private void OnDisable()
        {
            if (simulationController != null)
            {
                simulationController.WaterLevelChanged -= HandleWaterLevelChanged;
            }
        }

        public void RefreshEntityCache()
        {
            if (generatedCityRoot == null)
            {
                buildings = new BuildingTwin[0];
                roads = new RoadSegment[0];
                return;
            }

            buildings = generatedCityRoot.GetComponentsInChildren<BuildingTwin>(true);
            roads = generatedCityRoot.GetComponentsInChildren<RoadSegment>(true);
        }

        public void ResetSimulation()
        {
            if (simulationController == null)
            {
                Debug.LogError("FloodLens cannot reset: FloodSimulationController is missing.", this);
                return;
            }

            simulationController.ResetSimulation();
        }

        private void HandleWaterLevelChanged(float waterLevel)
        {
            if (riskCalculator == null)
            {
                return;
            }

            foreach (BuildingTwin building in buildings)
            {
                building.UpdateFloodState(waterLevel, riskCalculator);
            }

            foreach (RoadSegment road in roads)
            {
                road.UpdateFloodState(waterLevel);
            }
        }

        private void ValidateScene()
        {
            if (simulationController == null)
            {
                Debug.LogError("FloodLens validation: assign a FloodSimulationController.", this);
            }

            if (riskCalculator == null)
            {
                Debug.LogError("FloodLens validation: assign a FloodRiskCalculator.", this);
            }

            if (waterVisualizer == null)
            {
                Debug.LogError("FloodLens validation: assign a FloodWaterVisualizer.", this);
            }

            if (generatedCityRoot == null)
            {
                Debug.LogError("FloodLens validation: GeneratedCity root is missing.", this);
            }

            ValidateUniqueIds(buildings, roads);

            if (Camera.main == null)
            {
                Debug.LogError("FloodLens validation: no camera tagged MainCamera was found.", this);
            }
        }

        private void ValidateUniqueIds(BuildingTwin[] buildingTwins, RoadSegment[] roadSegments)
        {
            var ids = new HashSet<string>();
            foreach (BuildingTwin building in buildingTwins)
            {
                if (string.IsNullOrWhiteSpace(building.BuildingId))
                {
                    Debug.LogError($"FloodLens validation: building '{building.name}' has no ID.", building);
                }
                else if (!ids.Add(building.BuildingId))
                {
                    Debug.LogError($"FloodLens validation: duplicate building ID '{building.BuildingId}'.", building);
                }
            }

            ids.Clear();
            foreach (RoadSegment road in roadSegments)
            {
                if (string.IsNullOrWhiteSpace(road.RoadId))
                {
                    Debug.LogError($"FloodLens validation: road '{road.name}' has no ID.", road);
                }
                else if (!ids.Add(road.RoadId))
                {
                    Debug.LogError($"FloodLens validation: duplicate road ID '{road.RoadId}'.", road);
                }
            }
        }
    }
}
