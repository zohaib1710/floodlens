using FloodLens.Risk;
using UnityEngine;

namespace FloodLens.Buildings
{
    public sealed class BuildingTwin : MonoBehaviour
    {
        [Header("Identity")]
        [SerializeField] private string buildingId;
        [SerializeField] private string buildingName;
        [SerializeField] private BuildingType buildingType;

        [Header("Digital Twin Data")]
        [SerializeField] private float groundElevation;
        [SerializeField, Min(0)] private int estimatedOccupants;
        [SerializeField] private bool isCriticalInfrastructure;
        [SerializeField] private float floorElevation;
        [SerializeField, Min(0f)] private float foundationHeight;
        [SerializeField] private BuildingConstructionType constructionType = BuildingConstructionType.BrickMasonry;
        [SerializeField, Range(0f, 1f)] private float vulnerability = 0.5f;

        [Header("Runtime Flood State")]
        [SerializeField] private float currentFloodDepth;
        [SerializeField] private FloodRiskLevel currentRiskLevel = FloodRiskLevel.Safe;
        [SerializeField] private bool isFlooded;

        public string BuildingId => buildingId;
        public string BuildingName => buildingName;
        public BuildingType BuildingType => buildingType;
        public float GroundElevation => groundElevation;
        public int EstimatedOccupants => estimatedOccupants;
        public bool IsCriticalInfrastructure => isCriticalInfrastructure;
        public float FloorElevation => floorElevation;
        public float FoundationHeight => foundationHeight;
        public BuildingConstructionType ConstructionType => constructionType;
        public float Vulnerability => vulnerability;
        public float CurrentFloodDepth => currentFloodDepth;
        public FloodRiskLevel CurrentRiskLevel => currentRiskLevel;
        public bool IsFlooded => isFlooded;

        public void Configure(
            string id,
            string displayName,
            BuildingType type,
            float elevation,
            int occupants,
            bool criticalInfrastructure)
        {
            buildingId = id;
            buildingName = displayName;
            buildingType = type;
            groundElevation = elevation;
            estimatedOccupants = Mathf.Max(0, occupants);
            isCriticalInfrastructure = criticalInfrastructure;
            floorElevation = elevation;
            foundationHeight = 0f;
        }

        public void ConfigureFloodVulnerability(
            float raisedFloorElevation,
            float raisedFoundationHeight,
            BuildingConstructionType construction,
            float vulnerabilityFactor)
        {
            floorElevation = Mathf.Max(groundElevation, raisedFloorElevation);
            foundationHeight = Mathf.Max(0f, raisedFoundationHeight);
            constructionType = construction;
            vulnerability = Mathf.Clamp01(vulnerabilityFactor);
        }

        public void UpdateFloodState(float waterLevel, FloodRiskCalculator riskCalculator)
        {
            float nextDepth = Mathf.Max(0f, waterLevel - groundElevation);
            float interiorDepth = Mathf.Max(0f, waterLevel - floorElevation);
            FloodRiskLevel nextRisk = riskCalculator.Evaluate(interiorDepth * Mathf.Lerp(1f, 1.5f, vulnerability));

            if (nextRisk != currentRiskLevel)
            {
                Debug.Log($"Building {buildingId} reached {nextRisk.ToString().ToUpperInvariant()} flood risk", this);
            }

            currentFloodDepth = nextDepth;
            currentRiskLevel = nextRisk;
            isFlooded = interiorDepth > 0f;
        }
    }
}
