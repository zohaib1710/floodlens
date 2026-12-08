using UnityEngine;

namespace FloodLens.City
{
    [CreateAssetMenu(menuName = "FloodLens/Environment Definition", fileName = "FloodLensEnvironmentDefinition")]
    public sealed class FloodLensEnvironmentDefinition : ScriptableObject
    {
        [Header("Terrain")]
        [SerializeField] private int seed = 2026;
        [SerializeField, Min(64f)] private float terrainSize = 192f;
        [SerializeField, Min(1f)] private float terrainHeight = 8f;
        [SerializeField] private int heightmapResolution = 257;

        [Header("River Valley")]
        [SerializeField] private float riverCenterX = 38f;
        [SerializeField, Min(2f)] private float riverWidth = 10f;
        [SerializeField, Min(0f)] private float riverBedElevation = 0.35f;

        [Header("Environment Detail")]
        [SerializeField, Range(0, 150)] private int vegetationCount = 90;
        [SerializeField, Range(0, 300)] private int groundDetailCount = 120;
        [SerializeField, Range(0, 40)] private int rockCount = 30;

        [Header("Optional CC0 Assets")]
        [SerializeField] private Texture2D grassAlbedo;
        [SerializeField] private Texture2D grassNormal;
        [SerializeField] private Texture2D asphaltAlbedo;
        [SerializeField] private Texture2D asphaltNormal;
        [SerializeField] private Texture2D rockAlbedo;
        [SerializeField] private Texture2D rockNormal;
        [SerializeField] private Texture2D pavementAlbedo;
        [SerializeField] private Texture2D pavementNormal;
        [SerializeField] private Texture skyTexture;
        [SerializeField] private GameObject[] vegetationPrefabs;
        [SerializeField] private GameObject[] rockPrefabs;

        [Header("Imported Realistic Asset Bundle")]
        [SerializeField] private GameObject pbrBuildingPrefab;
        [SerializeField] private Material pbrBuildingDayMaterial;
        [SerializeField] private GameObject[] mountainRockPrefabs;
        [SerializeField] private GameObject[] forestTreePrefabs;
        [SerializeField] private GameObject[] forestDetailPrefabs;

        public int Seed => seed;
        public float TerrainSize => terrainSize;
        public float TerrainHeight => terrainHeight;
        public int HeightmapResolution => heightmapResolution;
        public float RiverCenterX => riverCenterX;
        public float RiverWidth => riverWidth;
        public float RiverBedElevation => riverBedElevation;
        public int VegetationCount => vegetationCount;
        public int GroundDetailCount => groundDetailCount;
        public int RockCount => rockCount;
        public Texture2D GrassAlbedo => grassAlbedo;
        public Texture2D GrassNormal => grassNormal;
        public Texture2D AsphaltAlbedo => asphaltAlbedo;
        public Texture2D AsphaltNormal => asphaltNormal;
        public Texture2D RockAlbedo => rockAlbedo;
        public Texture2D RockNormal => rockNormal;
        public Texture2D PavementAlbedo => pavementAlbedo;
        public Texture2D PavementNormal => pavementNormal;
        public Texture SkyTexture => skyTexture;
        public GameObject[] VegetationPrefabs => vegetationPrefabs;
        public GameObject[] RockPrefabs => rockPrefabs;
        // Imported visuals are optional; the generator retains procedural fallbacks.
        public GameObject PbrBuildingPrefab => pbrBuildingPrefab;
        public Material PbrBuildingDayMaterial => pbrBuildingDayMaterial;
        public GameObject[] MountainRockPrefabs => mountainRockPrefabs;
        public GameObject[] ForestTreePrefabs => forestTreePrefabs;
        public GameObject[] ForestDetailPrefabs => forestDetailPrefabs;

        private void OnValidate()
        {
            terrainSize = Mathf.Max(64f, terrainSize);
            terrainHeight = Mathf.Max(1f, terrainHeight);
            heightmapResolution = Mathf.ClosestPowerOfTwo(Mathf.Max(32, heightmapResolution - 1)) + 1;
            riverWidth = Mathf.Max(2f, riverWidth);
            riverBedElevation = Mathf.Clamp(riverBedElevation, 0f, terrainHeight);
        }
    }
}
