using UnityEngine;

namespace FloodLens.City
{
    public sealed class TerrainRegionMarker : MonoBehaviour
    {
        [SerializeField] private TerrainRegionType regionType;
        [SerializeField] private float minimumElevation;
        [SerializeField] private float maximumElevation;

        public TerrainRegionType RegionType => regionType;
        public float MinimumElevation => minimumElevation;
        public float MaximumElevation => maximumElevation;

        public void Configure(TerrainRegionType type, float minimum, float maximum)
        {
            regionType = type;
            minimumElevation = minimum;
            maximumElevation = Mathf.Max(minimum, maximum);
        }
    }
}
