using System;
using System.Collections.Generic;
using System.IO;
using FloodLens.Buildings;
using FloodLens.City;
using FloodLens.Core;
using FloodLens.Flood;
using FloodLens.Integration;
using FloodLens.Risk;
using FloodLens.Roads;
using FloodLens.Routing;
using FloodLens.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace FloodLens.Editor
{
    // Generates a validated recovery candidate before replacing the saved environment.
    public static class FloodLensCityGenerator
    {
        private const string ScenePath = "Assets/FloodLens/Scenes/FloodLens_Main.unity";
        private const string MaterialsPath = "Assets/FloodLens/Materials";
        private const string DefinitionPath = "Assets/FloodLens/Data/FloodLensEnvironmentDefinition.asset";
        private const string ScenarioPath = "Assets/FloodLens/Data/VillageMonsoonScenario.asset";
        private const string ThirdPartyPath = "Assets/FloodLens/ThirdParty";
        private const string PbrBuildingPath = "Assets/Free_Building_01/Prefab/Building.prefab";
        private const string PbrBuildingMaterialPath = "Assets/Free_Building_01/Materials/House_Day_Mat.mat";
        private const string MountainRockPath = "Assets/TheTalesFactory/Photoscanned MoutainsRocks PBR/Prefabs";
        private const string ForestPrefabPath = "Assets/Supercyan Free Forest Sample/Prefabs/High Quality";
        private const float BlockSize = 14f;
        private const float RoadWidth = 4f;
        private const float BlockPitch = 18f;
        private const float CitySize = 76f;
        private const int ExpectedTrackedBuildings = 24;
        private const int ExpectedDecorativeBuildings = 12;
        private const int ExpectedTrackedRoads = 24;
        private static readonly List<string> GenerationErrors = new List<string>();

        private sealed class MaterialSet
        {
            public Material Ground;
            public Material Rock;
            public Material Road;
            public Material Sidewalk;
            public Material Foundation;
            public Material Residential;
            public Material ResidentialBrick;
            public Material Commercial;
            public Material Hospital;
            public Material FireStation;
            public Material School;
            public Material Shelter;
            public Material Agricultural;
            public Material Community;
            public Material Roof;
            public Material Metal;
            public Material SolarPanel;
            public Material Window;
            public Material Door;
            public Material LaneMarking;
            public Material River;
            public Material FloodWater;
            public Material Trunk;
            public Material Foliage;
            public Material RiskSafe;
            public Material RiskCaution;
            public Material RiskHigh;
            public Material RiskExtreme;
            public Material Rain;
        }

        [MenuItem("FloodLens/Generate Realistic Village")]
        public static void GeneratePrototypeCity()
        {
            EnsureProjectFolders();
            ConfigureDownloadedTextureImporters();
            FloodLensEnvironmentDefinition definition = LoadOrCreateDefinition();
            FloodScenarioDefinition scenarioDefinition = LoadOrCreateScenarioDefinition();
            BindDownloadedAssets(definition);

            bool sceneExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null;
            if (sceneExists && !Application.isBatchMode && !EditorUtility.DisplayDialog(
                    "Regenerate FloodLens Environment",
                    "This replaces only roots marked as FloodLens-generated. Unrelated root objects are preserved.",
                    "Regenerate", "Cancel"))
            {
                return;
            }

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = sceneExists
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Generate FloodLens Recovery Environment");
            GenerationErrors.Clear();

            MaterialSet materials = CreateMaterials(definition);
            GameObject systemsRoot = CreateGeneratedRoot("__FloodLensCandidate_Systems");
            GameObject cityRoot = CreateGeneratedRoot("__FloodLensCandidate_City");
            GameObject environmentRoot = CreateGeneratedRoot("__FloodLensCandidate_Environment");
            GameObject cameraRoot = CreateGeneratedRoot("__FloodLensCandidate_Camera");
            GameObject[] candidateRoots = { systemsRoot, cityRoot, environmentRoot, cameraRoot };

            GameObject buildingsRoot = CreateChild("Buildings", cityRoot.transform);
            GameObject decorativeRoot = CreateChild("DecorativeStructures", cityRoot.transform);
            GameObject roadsRoot = CreateChild("Roads", cityRoot.transform);
            GameObject pathsRoot = CreateChild("Access Paths", cityRoot.transform);
            GameObject infrastructureRoot = CreateChild("Infrastructure", cityRoot.transform);
            GameObject sheltersRoot = CreateChild("Shelters", cityRoot.transform);
            GameObject riverRoot = CreateChild("River", cityRoot.transform);
            GameObject terrainRoot = CreateChild("Terrain", cityRoot.transform);
            GameObject vegetationRoot = CreateChild("TerrainDetails", environmentRoot.transform);
            GameObject fieldsRoot = CreateChild("Agricultural Fields", cityRoot.transform);

            CreateTerrain(terrainRoot.transform, definition, materials);
            CreateTerrainRegionMarkers(terrainRoot.transform, definition);
            int roadCount = CreateRoadNetwork(roadsRoot.transform, definition, materials);
            CreateBuildings(buildingsRoot.transform, infrastructureRoot.transform, sheltersRoot.transform,
                pathsRoot.transform, definition, materials);
            CreateDecorativeStructures(decorativeRoot.transform, pathsRoot.transform, definition, materials);
            CreateRetainingFeatures(infrastructureRoot.transform, definition, materials);
            CreateAgriculturalFields(fieldsRoot.transform, definition, materials);
            CreateRiverAndBridges(riverRoot.transform, roadsRoot.transform, definition, materials);
            CreateVegetation(vegetationRoot.transform, definition, materials);

            FloodSimulationController simulation = CreateSystems(systemsRoot.transform, definition, scenarioDefinition,
                out FloodRiskCalculator risk, out FloodScenarioController scenario);
            CreateEnvironment(environmentRoot.transform, simulation, definition, materials,
                out FloodWaterVisualizer visualizer, out Light sun, out ParticleSystem rain);
            GameObject overlayRoot = CreateRiskOverlay(environmentRoot.transform, definition, scenarioDefinition, materials);
            TerrainRiskOverlayController overlay = CreateChild("TerrainRiskOverlayController", systemsRoot.transform)
                .AddComponent<TerrainRiskOverlayController>();
            overlay.Configure(simulation, overlayRoot);
            Camera overviewCamera = CreateCamera(cameraRoot.transform, definition);

            GameObject managerObject = CreateChild("DigitalTwinManager", systemsRoot.transform);
            DigitalTwinManager manager = managerObject.AddComponent<DigitalTwinManager>();
            manager.Configure(simulation, visualizer, risk, cityRoot.transform);
            Transform scenarioSystems = systemsRoot.transform.Find("ScenarioSystems");
            FloodWeatherController weather = scenarioSystems.gameObject.AddComponent<FloodWeatherController>();
            weather.Configure(simulation, rain, sun);
            FloodLensInputController input = scenarioSystems.gameObject.AddComponent<FloodLensInputController>();
            input.Configure(simulation, scenario, overlay);
            FloodLensDashboard dashboard = scenarioSystems.gameObject.AddComponent<FloodLensDashboard>();
            dashboard.Configure(simulation, scenario, manager, overlay);
            EvacuationRoutingController routing = scenarioSystems.gameObject.AddComponent<EvacuationRoutingController>();
            routing.Configure(manager, cityRoot.transform, simulation);
            FloodLensRealtimeBridge realtimeBridge = scenarioSystems.gameObject.AddComponent<FloodLensRealtimeBridge>();
            realtimeBridge.Configure(simulation, scenario, manager, overlay, cityRoot.transform, routing);

            bool valid = ValidateGeneratedContent(cityRoot, definition, roadCount, overviewCamera);
            if (!valid)
            {
                foreach (GameObject candidate in candidateRoots)
                    if (candidate != null) Undo.DestroyObjectImmediate(candidate);
                Undo.CollapseUndoOperations(undoGroup);
                Debug.LogError("FloodLens recovery generation was cancelled. The existing generated scene was preserved.\n- " +
                               string.Join("\n- ", GenerationErrors));
                return;
            }

            RemovePreviouslyGeneratedRoots(scene, candidateRoots);
            systemsRoot.name = "FloodLens";
            cityRoot.name = "GeneratedCity";
            environmentRoot.name = "Environment";
            cameraRoot.name = "CameraRig";
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = null;
            Debug.Log($"FloodLens recovery environment generated: 24 tracked buildings, 12 decorative structures, " +
                      $"{roadCount} tracked road segments, terrain, river, bridges, and flood systems.");
            Debug.Log($"FloodLens imported assets applied: {CountNamedChildren(cityRoot.transform, "PBR Building Visual")} PBR buildings, " +
                      $"{CountNamedChildren(decorativeRoot.transform, "Decorative ")} decorative structures, " +
                      $"{CountNamedChildren(vegetationRoot.transform, "Mountain Rock_")} photoscanned rocks, " +
                      $"{CountNamedChildren(vegetationRoot.transform, "Tree_")} trees, and " +
                      $"{CountNamedChildren(vegetationRoot.transform, "Ground Detail_")} ground details.");
        }

        private static FloodLensEnvironmentDefinition LoadOrCreateDefinition()
        {
            FloodLensEnvironmentDefinition definition = AssetDatabase.LoadAssetAtPath<FloodLensEnvironmentDefinition>(DefinitionPath);
            if (definition != null) return definition;
            definition = ScriptableObject.CreateInstance<FloodLensEnvironmentDefinition>();
            AssetDatabase.CreateAsset(definition, DefinitionPath);
            return definition;
        }

        private static FloodScenarioDefinition LoadOrCreateScenarioDefinition()
        {
            FloodScenarioDefinition definition = AssetDatabase.LoadAssetAtPath<FloodScenarioDefinition>(ScenarioPath);
            if (definition != null) return definition;
            definition = ScriptableObject.CreateInstance<FloodScenarioDefinition>();
            AssetDatabase.CreateAsset(definition, ScenarioPath);
            return definition;
        }

        private static void BindDownloadedAssets(FloodLensEnvironmentDefinition definition)
        {
            SerializedObject serialized = new SerializedObject(definition);
            AssignTexture(serialized, "grassAlbedo", $"{ThirdPartyPath}/PolyHaven/leafy_grass_diff_1k.png");
            AssignTexture(serialized, "grassNormal", $"{ThirdPartyPath}/PolyHaven/leafy_grass_nor_gl_1k.png");
            AssignTexture(serialized, "asphaltAlbedo", $"{ThirdPartyPath}/PolyHaven/aerial_asphalt_01_diff_1k.png");
            AssignTexture(serialized, "asphaltNormal", $"{ThirdPartyPath}/PolyHaven/aerial_asphalt_01_nor_gl_1k.png");
            AssignTexture(serialized, "rockAlbedo", $"{ThirdPartyPath}/PolyHaven/rocky_terrain_diff_1k.png");
            AssignTexture(serialized, "rockNormal", $"{ThirdPartyPath}/PolyHaven/rocky_terrain_nor_gl_1k.png");
            AssignTexture(serialized, "pavementAlbedo", $"{ThirdPartyPath}/PolyHaven/grass_concrete_pavement_diff_1k.png");
            AssignTexture(serialized, "pavementNormal", $"{ThirdPartyPath}/PolyHaven/grass_concrete_pavement_nor_gl_1k.png");
            Texture sky = AssetDatabase.LoadAssetAtPath<Texture>($"{ThirdPartyPath}/PolyHaven/hilly_terrain_01_2k.hdr");
            if (sky != null) serialized.FindProperty("skyTexture").objectReferenceValue = sky;
            AssignObject(serialized, "pbrBuildingPrefab", PbrBuildingPath);
            AssignObject(serialized, "pbrBuildingDayMaterial", PbrBuildingMaterialPath);
            AssignObjectArray(serialized, "mountainRockPrefabs",
                $"{MountainRockPath}/MountainRocks01.prefab",
                $"{MountainRockPath}/MountainRocks01_A.prefab",
                $"{MountainRockPath}/MountainRocks01_B.prefab",
                $"{MountainRockPath}/MountainRocks01_C.prefab",
                $"{MountainRockPath}/MountainRocks01_D.prefab",
                $"{MountainRockPath}/MountainRocks02.prefab",
                $"{MountainRockPath}/MountainRocks02_A.prefab",
                $"{MountainRockPath}/MountainRocks02_B.prefab",
                $"{MountainRockPath}/MountainsRocks03.prefab");
            AssignObjectArray(serialized, "forestTreePrefabs",
                $"{ForestPrefabPath}/Tree/Fir/forestpack_tree_fir_tall.prefab",
                $"{ForestPrefabPath}/Tree/Leaf/Normal/forestpack_tree_1_leaf_1.prefab");
            AssignObjectArray(serialized, "forestDetailPrefabs",
                $"{ForestPrefabPath}/Tree/Treestump/forestpack_tree_stump_1.prefab",
                $"{ForestPrefabPath}/Stone/forestpack_stone_large_1.prefab",
                $"{ForestPrefabPath}/Stone/forestpack_stone_medium_1.prefab",
                $"{ForestPrefabPath}/Foliage/Grass/forestpack_foliage_grassPatch_small_1.prefab",
                $"{ForestPrefabPath}/Foliage/Grass/forestpack_foliage_grassPatch_small_2.prefab");
            serialized.FindProperty("vegetationCount").intValue = 90;
            serialized.FindProperty("groundDetailCount").intValue = 120;
            serialized.FindProperty("rockCount").intValue = 30;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(definition);

            if (definition.PbrBuildingPrefab == null)
                Debug.LogWarning($"FloodLens: realistic building prefab is missing at '{PbrBuildingPath}'. Procedural buildings will be used.");
            if (definition.MountainRockPrefabs == null || definition.MountainRockPrefabs.Length == 0)
                Debug.LogWarning($"FloodLens: photoscanned rock prefabs are missing under '{MountainRockPath}'. Procedural rocks will be used.");
            if (definition.ForestTreePrefabs == null || definition.ForestTreePrefabs.Length == 0)
                Debug.LogWarning($"FloodLens: high-quality forest prefabs are missing under '{ForestPrefabPath}'. Procedural trees will be used.");
        }

        private static void AssignTexture(SerializedObject serialized, string propertyName, string path)
        {
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture != null) serialized.FindProperty(propertyName).objectReferenceValue = texture;
        }

        private static void AssignObject(SerializedObject serialized, string propertyName, string path)
        {
            Object asset = AssetDatabase.LoadAssetAtPath<Object>(path);
            if (asset != null) serialized.FindProperty(propertyName).objectReferenceValue = asset;
        }

        private static void AssignObjectArray(SerializedObject serialized, string propertyName, params string[] paths)
        {
            SerializedProperty property = serialized.FindProperty(propertyName);
            var assets = new List<Object>();
            foreach (string path in paths)
            {
                Object asset = AssetDatabase.LoadAssetAtPath<Object>(path);
                if (asset != null) assets.Add(asset);
            }
            property.arraySize = assets.Count;
            for (int index = 0; index < assets.Count; index++)
                property.GetArrayElementAtIndex(index).objectReferenceValue = assets[index];
        }

        private static void ConfigureDownloadedTextureImporters()
        {
            string[] normalNames = { "leafy_grass_nor_gl_1k.png", "aerial_asphalt_01_nor_gl_1k.png", "rocky_terrain_nor_gl_1k.png", "grass_concrete_pavement_nor_gl_1k.png" };
            foreach (string name in normalNames)
            {
                string path = $"{ThirdPartyPath}/PolyHaven/{name}";
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null || importer.textureType == TextureImporterType.NormalMap) continue;
                importer.textureType = TextureImporterType.NormalMap;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }
        }

        private static void CreateTerrain(Transform parent, FloodLensEnvironmentDefinition definition, MaterialSet materials)
        {
            const string terrainDataPath = "Assets/FloodLens/Data/FloodLensTerrain.asset";
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(terrainDataPath);
            bool createTerrainAsset = data == null;
            if (createTerrainAsset) data = new TerrainData();
            data.heightmapResolution = definition.HeightmapResolution;
            data.size = new Vector3(definition.TerrainSize, definition.TerrainHeight, definition.TerrainSize);
            float[,] heights = new float[definition.HeightmapResolution, definition.HeightmapResolution];
            float half = definition.TerrainSize * 0.5f;
            for (int z = 0; z < definition.HeightmapResolution; z++)
            {
                float worldZ = Mathf.Lerp(-half, half, z / (definition.HeightmapResolution - 1f));
                for (int x = 0; x < definition.HeightmapResolution; x++)
                {
                    float worldX = Mathf.Lerp(-half, half, x / (definition.HeightmapResolution - 1f));
                    heights[z, x] = ProceduralElevation.SampleNormalizedHeight(definition, worldX, worldZ);
                }
            }
            data.SetHeights(0, 0, heights);
            // Unity expects a main asset's internal name to match its filename.
            data.name = "FloodLensTerrain";
            if (createTerrainAsset) AssetDatabase.CreateAsset(data, terrainDataPath);
            else EditorUtility.SetDirty(data);

            TerrainLayer grass = CreateTerrainLayer("GrassTerrainLayer", definition.GrassAlbedo, definition.GrassNormal, new Color(0.32f, 0.46f, 0.22f), 12f);
            TerrainLayer rock = CreateTerrainLayer("RockTerrainLayer", definition.RockAlbedo, definition.RockNormal, new Color(0.34f, 0.31f, 0.27f), 18f);
            TerrainLayer floodplain = CreateTerrainLayer("FloodplainTerrainLayer", definition.RockAlbedo, definition.RockNormal,
                new Color(0.42f, 0.29f, 0.16f), 10f);
            data.terrainLayers = new[] { grass, rock, floodplain };
            data.alphamapResolution = 256;
            float[,,] splats = new float[256, 256, 3];
            for (int z = 0; z < 256; z++)
            for (int x = 0; x < 256; x++)
            {
                float nx = x / 255f;
                float nz = z / 255f;
                float steepness = data.GetSteepness(nx, nz) / 50f;
                float rockWeight = Mathf.Clamp01((steepness - 0.28f) * 2.5f);
                float worldX = Mathf.Lerp(-half, half, nx);
                float worldZ = Mathf.Lerp(-half, half, nz);
                float elevation = ProceduralElevation.SampleWorldHeight(definition, worldX, worldZ);
                float floodplainWeight = Mathf.Clamp01(Mathf.InverseLerp(2.65f, 0.7f, elevation)) * (1f - rockWeight) * 0.82f;
                splats[z, x, 0] = Mathf.Max(0f, 1f - rockWeight - floodplainWeight);
                splats[z, x, 1] = rockWeight;
                splats[z, x, 2] = floodplainWeight;
            }
            data.SetAlphamaps(0, 0, splats);

            GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
            terrainObject.name = "River Valley Terrain";
            Undo.RegisterCreatedObjectUndo(terrainObject, "Create FloodLens Terrain");
            terrainObject.transform.SetParent(parent, false);
            terrainObject.transform.localPosition = new Vector3(-half, 0f, -half);
            Terrain terrain = terrainObject.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 5f;
            terrain.basemapDistance = 250f;
        }

        private static TerrainLayer CreateTerrainLayer(string name, Texture2D albedo, Texture2D normal, Color tint, float tileSize)
        {
            string path = $"{MaterialsPath}/{name}.terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer { name = name };
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = albedo;
            layer.normalMapTexture = normal;
            layer.diffuseRemapMax = tint;
            layer.tileSize = Vector2.one * tileSize;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static void CreateTerrainRegionMarkers(Transform parent, FloodLensEnvironmentDefinition definition)
        {
            GameObject regions = CreateChild("Terrain Regions", parent);
            CreateRegionMarker(regions.transform, definition, "Low River Corridor - Extreme Risk",
                TerrainRegionType.RiverCorridor, new Vector2(definition.RiverCenterX, 0f), 0.4f, 1.2f);
            CreateRegionMarker(regions.transform, definition, "Floodplain and Fields - High Risk",
                TerrainRegionType.Floodplain, new Vector2(31f, -42f), 1.2f, 2.4f);
            CreateRegionMarker(regions.transform, definition, "Central Village Plain - Moderate Risk",
                TerrainRegionType.VillagePlain, new Vector2(-3f, 0f), 2.4f, 3.6f);
            CreateRegionMarker(regions.transform, definition, "Foothills - Low Risk",
                TerrainRegionType.Foothills, new Vector2(-42f, 20f), 3.6f, 5.5f);
            CreateRegionMarker(regions.transform, definition, "Mountain Evacuation Ridge - Safe",
                TerrainRegionType.MountainRidge, new Vector2(-68f, 56f), 5.5f, 8f);
        }

        private static void CreateRegionMarker(Transform parent, FloodLensEnvironmentDefinition definition,
            string name, TerrainRegionType type, Vector2 location, float minimum, float maximum)
        {
            GameObject markerObject = CreateChild(name, parent);
            markerObject.transform.position = new Vector3(location.x,
                ProceduralElevation.SampleWorldHeight(definition, location.x, location.y), location.y);
            markerObject.AddComponent<TerrainRegionMarker>().Configure(type, minimum, maximum);
        }

        private static int CreateRoadNetwork(Transform parent, FloodLensEnvironmentDefinition definition, MaterialSet materials)
        {
            GameObject segments = CreateChild("RoadSegments", parent);
            GameObject expanded = CreateChild("Expanded Village Network", parent);
            GameObject footpaths = CreateChild("Village Footpaths", parent);
            int roadId = 1;
            CreateRoadPath("Village Main Road", segments.transform, definition, materials, ref roadId, 6.0f, true,
                VillageLayout.LegacyRoadPaths[0]);
            CreateRoadPath("Hill Shelter Road", segments.transform, definition, materials, ref roadId, 4.5f, true,
                VillageLayout.LegacyRoadPaths[1]);
            CreateRoadPath("Farm Road", segments.transform, definition, materials, ref roadId, 4.0f, false,
                VillageLayout.LegacyRoadPaths[2]);
            CreateRoadPath("North Village Road", segments.transform, definition, materials, ref roadId, 4.5f, true,
                VillageLayout.LegacyRoadPaths[3]);

            // ROAD_014 and ROAD_015 are reserved for the historic south and north bridges.
            roadId = 16;
            string[] expandedNames =
            {
                "Central Village Loop", "Lower Village Road", "Upper Contour Road",
                "North Bridge Connector"
            };
            float[] expandedWidths = { 4.8f, 4.3f, 4.3f, 4.8f };
            for (int index = 0; index < VillageLayout.ExpandedRoadPaths.Length; index++)
                CreateRoadPath(expandedNames[index], expanded.transform, definition, materials, ref roadId,
                    expandedWidths[index], index == 0, VillageLayout.ExpandedRoadPaths[index]);

            int unusedId = 0;
            CreateRoadPath("Footpath West", footpaths.transform, definition, materials, ref unusedId, 1.2f, false,
                new Vector2(-46f, 8f), new Vector2(-28f, 16f), new Vector2(-8f, 18f));
            CreateRoadPath("Footpath Fields", footpaths.transform, definition, materials, ref unusedId, 1.1f, false,
                new Vector2(-18f, -42f), new Vector2(2f, -55f), new Vector2(22f, -58f));
            CreateRoadPath("Ridge Walking Trail", footpaths.transform, definition, materials, ref unusedId, 1.0f, false,
                new Vector2(-70f, 60f), new Vector2(-58f, 65f), new Vector2(-43f, 60f));
            return roadId - 1;
        }

        private static void CreateRoadPath(string pathName, Transform parent, FloodLensEnvironmentDefinition definition,
            MaterialSet materials, ref int roadId, float width, bool addMarkings, params Vector2[] points)
        {
            GameObject pathRoot = CreateChild(pathName, parent);
            bool isTrackedRoad = roadId > 0;
            for (int i = 0; i < points.Length - 1; i++)
            {
                Vector2 previous = i > 0 ? points[i - 1] : points[i];
                Vector2 next = i + 2 < points.Length ? points[i + 2] : points[i + 1];
                CreateCurvedRoadRibbon($"{pathName} Shoulder {i + 1}", pathRoot.transform, definition,
                    previous, points[i], points[i + 1], next, width + 1.8f, 0.16f, materials.Sidewalk, false);
                GameObject road = CreateCurvedRoadRibbon($"{pathName} {i + 1}", pathRoot.transform, definition,
                    previous, points[i], points[i + 1], next, width, 0.24f,
                    isTrackedRoad ? materials.Road : materials.Sidewalk, true);
                if (isTrackedRoad)
                {
                    float minimum = SampleRoadMinimum(definition, previous, points[i], points[i + 1], next, width, 16) + 0.24f;
                    RoadSegment segment = road.AddComponent<RoadSegment>();
                    segment.Configure($"ROAD_{roadId:000}", $"{pathName} Segment {i + 1}", minimum);
                    segment.ConfigureRouting(GetRoadNodeId(points[i]), GetRoadNodeId(points[i + 1]), width,
                        BuildCurveWorldCenterline(definition, previous, points[i], points[i + 1], next, 0.24f));
                    roadId++;
                }
                if (addMarkings)
                    CreateCurvedRoadRibbon($"{pathName} Center Marking {i + 1}", pathRoot.transform, definition,
                        previous, points[i], points[i + 1], next, 0.14f, 0.275f, materials.LaneMarking, false);
            }
        }

        private static string GetRoadNodeId(Vector2 point)
        {
            return $"NODE_{Mathf.RoundToInt(point.x * 10f)}_{Mathf.RoundToInt(point.y * 10f)}";
        }

        private static Vector3[] BuildCurveWorldCenterline(FloodLensEnvironmentDefinition definition,
            Vector2 previous, Vector2 start, Vector2 end, Vector2 next, float heightOffset)
        {
            const int samples = 11;
            var points = new Vector3[samples];
            for (int index = 0; index < samples; index++)
            {
                float t = index / (samples - 1f);
                Vector2 point = EvaluateCatmullRom(previous, start, end, next, t);
                points[index] = new Vector3(point.x,
                    ProceduralElevation.SampleWorldHeight(definition, point.x, point.y) + heightOffset, point.y);
            }
            return points;
        }

        private static float SampleRoadMinimum(FloodLensEnvironmentDefinition definition, Vector2 previous,
            Vector2 start, Vector2 end, Vector2 next, float width, int samples)
        {
            float minimum = float.MaxValue;
            for (int index = 0; index <= samples; index++)
            {
                float t = index / (float)samples;
                Vector2 center = EvaluateCatmullRom(previous, start, end, next, t);
                Vector2 tangent = EvaluateCurveTangent(previous, start, end, next, t);
                Vector2 side = new Vector2(-tangent.y, tangent.x) * width * 0.5f;
                minimum = Mathf.Min(minimum,
                    ProceduralElevation.SampleWorldHeight(definition, center.x, center.y),
                    ProceduralElevation.SampleWorldHeight(definition, center.x - side.x, center.y - side.y),
                    ProceduralElevation.SampleWorldHeight(definition, center.x + side.x, center.y + side.y));
            }
            return minimum;
        }

        private static GameObject CreateCurvedRoadRibbon(string name, Transform parent,
            FloodLensEnvironmentDefinition definition, Vector2 previous, Vector2 start, Vector2 end, Vector2 next,
            float width, float heightOffset, Material material, bool collider)
        {
            const int subdivisions = 10;
            Vector3 origin = new Vector3(start.x, 0f, start.y);
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            float distance = 0f;
            Vector2 lastCenter = start;
            for (int index = 0; index <= subdivisions; index++)
            {
                float t = index / (float)subdivisions;
                Vector2 center = EvaluateCatmullRom(previous, start, end, next, t);
                Vector2 tangent = EvaluateCurveTangent(previous, start, end, next, t);
                Vector2 side = new Vector2(-tangent.y, tangent.x) * width * 0.5f;
                if (index > 0) distance += Vector2.Distance(lastCenter, center);
                lastCenter = center;
                foreach (Vector2 point in new[] { center - side, center + side })
                {
                    Vector3 world = new Vector3(point.x,
                        ProceduralElevation.SampleWorldHeight(definition, point.x, point.y) + heightOffset, point.y);
                    vertices.Add(world - origin);
                }
                uvs.Add(new Vector2(0f, distance / 4f));
                uvs.Add(new Vector2(1f, distance / 4f));
                if (index == subdivisions) continue;
                int vertex = index * 2;
                triangles.Add(vertex); triangles.Add(vertex + 2); triangles.Add(vertex + 1);
                triangles.Add(vertex + 1); triangles.Add(vertex + 2); triangles.Add(vertex + 3);
            }

            GameObject ribbon = CreateChild(name, parent);
            ribbon.transform.position = origin;
            Mesh mesh = new Mesh { name = name + " Mesh" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            ValidateMeshGeometry(mesh, Vector2.Distance(start, end) + width * 3f, name);
            ribbon.AddComponent<MeshFilter>().sharedMesh = mesh;
            ribbon.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (collider) ribbon.AddComponent<MeshCollider>().sharedMesh = mesh;
            return ribbon;
        }

        private static Vector2 EvaluateCatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t +
                           (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                           (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private static Vector2 EvaluateCurveTangent(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float before = Mathf.Max(0f, t - 0.01f);
            float after = Mathf.Min(1f, t + 0.01f);
            Vector2 tangent = EvaluateCatmullRom(p0, p1, p2, p3, after) -
                              EvaluateCatmullRom(p0, p1, p2, p3, before);
            return tangent.sqrMagnitude < 0.0001f ? (p2 - p1).normalized : tangent.normalized;
        }

        private static GameObject CreateRibbonBetween(string name, Transform parent, FloodLensEnvironmentDefinition definition,
            Vector2 start, Vector2 end, float width, float heightOffset, Material material, bool collider)
        {
            const int subdivisions = 8;
            Vector2 direction = (end - start).normalized;
            Vector2 side = new Vector2(-direction.y, direction.x) * width * 0.5f;
            Vector3 origin = new Vector3(start.x, 0f, start.y);
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int i = 0; i <= subdivisions; i++)
            {
                float t = i / (float)subdivisions;
                Vector2 center = Vector2.Lerp(start, end, t);
                foreach (Vector2 point in new[] { center - side, center + side })
                {
                    Vector3 world = new Vector3(point.x,
                        ProceduralElevation.SampleWorldHeight(definition, point.x, point.y) + heightOffset, point.y);
                    vertices.Add(world - origin);
                }
                uvs.Add(new Vector2(0f, t * Vector2.Distance(start, end) / 4f));
                uvs.Add(new Vector2(1f, t * Vector2.Distance(start, end) / 4f));
                if (i == subdivisions) continue;
                int index = i * 2;
                triangles.Add(index); triangles.Add(index + 2); triangles.Add(index + 1);
                triangles.Add(index + 1); triangles.Add(index + 2); triangles.Add(index + 3);
            }
            GameObject ribbon = CreateChild(name, parent);
            ribbon.transform.position = origin;
            Mesh mesh = new Mesh { name = name + " Mesh" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            ValidateMeshGeometry(mesh, Vector2.Distance(start, end) + width * 2f, name);
            ribbon.AddComponent<MeshFilter>().sharedMesh = mesh;
            ribbon.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (collider) ribbon.AddComponent<MeshCollider>().sharedMesh = mesh;
            return ribbon;
        }

        private static GameObject CreateConformingSurface(string name, Transform parent, FloodLensEnvironmentDefinition definition,
            Vector2 center, Vector2 size, int xSegments, int zSegments, float offset, Material material)
        {
            GameObject surface = CreateChild(name, parent);
            Vector3 origin = new Vector3(center.x, 0f, center.y);
            surface.transform.position = origin;
            Mesh mesh = new Mesh { name = name + " Mesh" };
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int z = 0; z <= zSegments; z++)
            for (int x = 0; x <= xSegments; x++)
            {
                float tx = x / (float)xSegments;
                float tz = z / (float)zSegments;
                float worldX = center.x + (tx - 0.5f) * size.x;
                float worldZ = center.y + (tz - 0.5f) * size.y;
                vertices.Add(new Vector3(worldX - center.x,
                    ProceduralElevation.SampleWorldHeight(definition, worldX, worldZ) + offset,
                    worldZ - center.y));
                uvs.Add(new Vector2(tx * size.x / 4f, tz * size.y / 4f));
            }
            for (int z = 0; z < zSegments; z++)
            for (int x = 0; x < xSegments; x++)
            {
                int index = z * (xSegments + 1) + x;
                triangles.Add(index); triangles.Add(index + zSegments * 0 + xSegments + 1); triangles.Add(index + 1);
                triangles.Add(index + 1); triangles.Add(index + xSegments + 1); triangles.Add(index + xSegments + 2);
            }
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            ValidateMeshGeometry(mesh, size.magnitude * 1.15f, name);
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            surface.AddComponent<MeshRenderer>().sharedMaterial = material;
            surface.AddComponent<MeshCollider>().sharedMesh = mesh;
            return surface;
        }

        private static bool ValidateMeshGeometry(Mesh mesh, float maximumSpan, string context)
        {
            int[] indices = mesh.triangles;
            Vector3[] vertices = mesh.vertices;
            bool valid = mesh.bounds.size.magnitude <= maximumSpan + 0.5f;
            for (int index = 0; index < indices.Length; index += 3)
            {
                if (index + 2 >= indices.Length || indices[index] < 0 || indices[index] >= vertices.Length ||
                    indices[index + 1] < 0 || indices[index + 1] >= vertices.Length ||
                    indices[index + 2] < 0 || indices[index + 2] >= vertices.Length)
                {
                    valid = false;
                    break;
                }
                Vector3 a = vertices[indices[index]];
                Vector3 b = vertices[indices[index + 1]];
                Vector3 c = vertices[indices[index + 2]];
                float longest = Mathf.Max(Vector3.Distance(a, b), Vector3.Distance(b, c), Vector3.Distance(c, a));
                if (Vector3.Cross(b - a, c - a).sqrMagnitude < 0.000001f || longest > maximumSpan)
                {
                    valid = false;
                    break;
                }
            }
            if (!valid)
                AddGenerationError($"Mesh '{context}' has invalid bounds or triangle geometry.");
            return valid;
        }

        private static float SampleMinimum(FloodLensEnvironmentDefinition definition, Vector2 center, Vector2 size, int samples)
        {
            float min = float.MaxValue;
            for (int z = 0; z < samples; z++)
            for (int x = 0; x < samples; x++)
            {
                float wx = center.x + (x / (samples - 1f) - 0.5f) * size.x;
                float wz = center.y + (z / (samples - 1f) - 0.5f) * size.y;
                min = Mathf.Min(min, ProceduralElevation.SampleWorldHeight(definition, wx, wz));
            }
            return min;
        }

        private static void CreateBuildings(Transform buildings, Transform infrastructure, Transform shelters,
            Transform accessPaths, FloodLensEnvironmentDefinition definition, MaterialSet materials)
        {
            Vector2[] positions = VillageLayout.TrackedBuildingPositions;
            BuildingType[] types =
            {
                BuildingType.Residential, BuildingType.Residential, BuildingType.Residential, BuildingType.Residential,
                BuildingType.Residential, BuildingType.Residential, BuildingType.Agricultural, BuildingType.Agricultural,
                BuildingType.Residential, BuildingType.Residential, BuildingType.Commercial, BuildingType.Residential,
                BuildingType.Commercial, BuildingType.Residential, BuildingType.Residential, BuildingType.Residential,
                BuildingType.School, BuildingType.Clinic, BuildingType.RescuePost, BuildingType.Shelter,
                BuildingType.Shelter, BuildingType.CommunityBuilding, BuildingType.Commercial, BuildingType.Agricultural
            };

            for (int index = 0; index < positions.Length; index++)
            {
                int number = index + 1;
                BuildingType type = types[index];
                Transform parent = type == BuildingType.Shelter ? shelters :
                    type == BuildingType.Residential || type == BuildingType.Commercial || type == BuildingType.Agricultural
                        ? buildings : infrastructure;
                float width = type == BuildingType.Agricultural ? 8f : type == BuildingType.School ? 9f : 5.5f + number % 3;
                float depth = type == BuildingType.Agricultural ? 6f : 5.5f + number % 2;
                float height = GetBuildingHeight(type, number);
                float ground = ProceduralElevation.SampleWorldHeight(definition, positions[index].x, positions[index].y);
                bool critical = type == BuildingType.School || type == BuildingType.Clinic ||
                    type == BuildingType.RescuePost || type == BuildingType.Shelter;
                float foundation = type == BuildingType.Shelter ? 0.85f : critical ? 0.62f : number <= 6 ? 0.32f : 0.45f;
                BuildingConstructionType construction = GetConstructionType(type, number);
                float vulnerability = construction == BuildingConstructionType.Adobe ? 0.9f :
                    construction == BuildingConstructionType.CorrugatedMetal ? 0.75f : critical ? 0.22f : 0.5f;
                CreateDetailedBuilding(parent, definition, materials, number, type,
                    new Vector3(positions[index].x, ground + foundation, positions[index].y),
                    ground, foundation, construction, vulnerability, width, depth, height, accessPaths);
            }
        }

        private static void CreateDetailedBuilding(Transform parent, FloodLensEnvironmentDefinition definition, MaterialSet materials,
            int number, BuildingType type, Vector3 basePosition, float groundElevation, float raisedFoundation,
            BuildingConstructionType construction, float vulnerability, float width, float depth, float height,
            Transform accessPaths)
        {
            string displayName = GetBuildingName(type, number);
            GameObject root = CreateChild(displayName, parent);
            root.transform.position = basePosition;
            VillageLayout.LotDefinition lot = VillageLayout.TrackedLots[number - 1];
            root.transform.rotation = Quaternion.Euler(0f,
                VillageLayout.GetLotYaw(lot) + number % 3 * 2f - 2f, 0f);
            BuildingTwin twin = root.AddComponent<BuildingTwin>();
            bool isCriticalFacility = type == BuildingType.School || type == BuildingType.Clinic ||
                type == BuildingType.RescuePost || type == BuildingType.Shelter;
            twin.Configure($"BLDG_{number:000}", displayName, type, groundElevation,
                GetOccupantEstimate(type, number), isCriticalFacility);
            twin.ConfigureFloodVulnerability(basePosition.y, raisedFoundation, construction, vulnerability);

            float terrainMinimum = SampleMinimum(definition, new Vector2(basePosition.x, basePosition.z), new Vector2(width, depth), 4);
            float foundationHeight = Mathf.Max(raisedFoundation + 0.2f, basePosition.y - terrainMinimum + 0.2f);
            bool usesImportedBuilding = (type == BuildingType.Residential || type == BuildingType.Commercial) &&
                                        definition.PbrBuildingPrefab != null;
            float foundationScale = usesImportedBuilding ? 1.2f : 1f;
            CreatePrimitive("Foundation", PrimitiveType.Cube, root.transform,
                new Vector3(0f, -foundationHeight * 0.5f, 0f),
                new Vector3((width + 0.25f) * foundationScale, foundationHeight, (depth + 0.25f) * foundationScale), materials.Foundation);

            if (usesImportedBuilding && CreateImportedBuildingVisual(root.transform, definition, number, width, depth))
            {
                CreateLotAccessPath($"Tracked Access {number:000}", accessPaths, definition, materials,
                    lot, new Vector2(basePosition.x, basePosition.z), depth);
                return;
            }

            CreatePrimitive("Building Body", PrimitiveType.Cube, root.transform,
                new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, depth),
                GetBuildingMaterial(type, construction, number, materials));
            CreatePrimitive("Roof", PrimitiveType.Cube, root.transform,
                new Vector3(0f, height + 0.18f, 0f), new Vector3(width + 0.35f, 0.36f, depth + 0.35f), materials.Roof);
            CreatePrimitive("Roof Parapet Front", PrimitiveType.Cube, root.transform,
                new Vector3(0f, height + 0.55f, -depth * 0.5f), new Vector3(width + 0.4f, 0.45f, 0.18f), materials.Foundation);
            CreatePrimitive("Roof Parapet Back", PrimitiveType.Cube, root.transform,
                new Vector3(0f, height + 0.55f, depth * 0.5f), new Vector3(width + 0.4f, 0.45f, 0.18f), materials.Foundation);
            CreatePrimitive("Door", PrimitiveType.Cube, root.transform,
                new Vector3(0f, 1.15f, -depth * 0.5f - 0.035f), new Vector3(1.1f, 2.3f, 0.08f), materials.Door);

            int floors = Mathf.Max(1, Mathf.FloorToInt(height / 2.6f));
            for (int floor = 0; floor < floors; floor++)
            {
                float y = 1.7f + floor * 2.45f;
                CreatePrimitive($"Windows Front {floor + 1}", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, y, -depth * 0.5f - 0.045f), new Vector3(width * 0.68f, 0.75f, 0.06f), materials.Window);
                CreatePrimitive($"Windows Back {floor + 1}", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, y, depth * 0.5f + 0.045f), new Vector3(width * 0.68f, 0.75f, 0.06f), materials.Window);
            }

            CreatePrimitive("Porch Awning", PrimitiveType.Cube, root.transform,
                new Vector3(0f, 2.5f, -depth * 0.5f - 0.7f), new Vector3(width * 0.55f, 0.16f, 1.4f), materials.Metal);

            if (type == BuildingType.School || type == BuildingType.Clinic || type == BuildingType.RescuePost ||
                type == BuildingType.Shelter || type == BuildingType.CommunityBuilding)
            {
                CreatePrimitive("Facility Sign", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, height * 0.68f, -depth * 0.5f - 0.09f), new Vector3(width * 0.72f, 0.85f, 0.12f), materials.Door);
            }
            if (number % 3 == 0)
            {
                CreatePrimitive("Roof Equipment", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, height + 0.65f, 0f), new Vector3(1.4f, 0.6f, 1.2f), materials.Foundation);
            }
            if (number % 2 == 0 && type != BuildingType.Agricultural)
            {
                CreatePrimitive("Water Tank", PrimitiveType.Cylinder, root.transform,
                    new Vector3(width * 0.22f, height + 0.9f, 0f), new Vector3(0.6f, 0.65f, 0.6f), materials.Foundation);
            }
            if (number % 3 == 1 || type == BuildingType.Shelter || type == BuildingType.Clinic)
            {
                GameObject solar = CreatePrimitive("Solar Panel", PrimitiveType.Cube, root.transform,
                    new Vector3(-width * 0.2f, height + 0.72f, 0f), new Vector3(1.9f, 0.08f, 1.1f), materials.SolarPanel);
                solar.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            }
            if (isCriticalFacility || type == BuildingType.CommunityBuilding)
                CreateCourtyardWalls(root.transform, materials, width, depth);
            CreateLotAccessPath($"Tracked Access {number:000}", accessPaths, definition, materials,
                lot, new Vector2(basePosition.x, basePosition.z), depth);
        }

        private static void CreateRetainingFeatures(Transform parent, FloodLensEnvironmentDefinition definition,
            MaterialSet materials)
        {
            GameObject root = CreateChild("Hillside Retaining Walls", parent);
            int[] trackedLotIndices = { 16, 17, 18, 19, 20, 21 };
            int[] decorativeLotIndices = { 10, 11 };
            int wallNumber = 1;
            foreach (int lotIndex in trackedLotIndices)
            {
                CreateLotRetainingWall(root.transform, definition, materials,
                    VillageLayout.TrackedLots[lotIndex], wallNumber++);
            }
            foreach (int lotIndex in decorativeLotIndices)
                CreateLotRetainingWall(root.transform, definition, materials,
                    VillageLayout.DecorativeLots[lotIndex], wallNumber++);
        }

        private static void CreateLotRetainingWall(Transform parent, FloodLensEnvironmentDefinition definition,
            MaterialSet materials, VillageLayout.LotDefinition lot, int wallNumber)
        {
            VillageLayout.EvaluateLot(lot, out Vector2 building, out _, out Vector2 tangent, out Vector2 away);
            Vector2 center = building + away * 4.1f;
            float elevation = ProceduralElevation.SampleWorldHeight(definition, center.x, center.y);
            float yaw = Mathf.Atan2(tangent.x, tangent.y) * Mathf.Rad2Deg;
            GameObject wall = CreatePrimitive($"Retaining Wall {wallNumber:00}", PrimitiveType.Cube, parent,
                new Vector3(center.x, elevation + 0.7f, center.y),
                new Vector3(10f + wallNumber % 3 * 1.5f, 1.4f, 0.45f), materials.Rock);
            wall.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private static void CreateDecorativeStructures(Transform parent, Transform accessPaths,
            FloodLensEnvironmentDefinition definition, MaterialSet materials)
        {
            for (int index = 0; index < VillageLayout.DecorativeBuildingPositions.Length; index++)
            {
                Vector2 position = VillageLayout.DecorativeBuildingPositions[index];
                int number = index + 1;
                bool house = index < 8;
                bool shop = index >= 8 && index < 10;
                bool farm = index >= 10;
                string category = house ? "House" : shop ? "Workshop" : farm ? "Farm Structure" : "Utility Building";
                GameObject root = CreateChild($"Decorative {category} {number:000}", parent);

                float ground = ProceduralElevation.SampleWorldHeight(definition, position.x, position.y);
                float foundation = 0.28f + number % 4 * 0.09f;
                float width = farm ? 6.3f + number % 2 : shop ? 5.4f : 4.5f + number % 3 * 0.45f;
                float depth = farm ? 5.2f : 4.2f + number % 2 * 0.6f;
                float height = farm ? 3.6f : shop ? 4.3f : 3.8f + number % 3 * 0.35f;
                root.transform.position = new Vector3(position.x, ground + foundation, position.y);
                VillageLayout.LotDefinition lot = VillageLayout.DecorativeLots[index];
                root.transform.rotation = Quaternion.Euler(0f,
                    VillageLayout.GetLotYaw(lot) + number % 3 * 2f - 2f, 0f);

                float terrainMinimum = SampleMinimum(definition, position, new Vector2(width, depth), 4);
                float foundationHeight = Mathf.Max(foundation + 0.18f, root.transform.position.y - terrainMinimum + 0.18f);
                CreatePrimitive("Foundation", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, -foundationHeight * 0.5f, 0f),
                    new Vector3(width + 0.35f, foundationHeight, depth + 0.35f), materials.Foundation);

                bool useImportedHouse = definition.PbrBuildingPrefab != null &&
                                        ((house && index % 2 == 0) || (shop && index % 2 == 0));
                if (!useImportedHouse || !CreateImportedBuildingVisual(root.transform, definition, 100 + number, width, depth))
                {
                    Material bodyMaterial = farm ? materials.Agricultural : shop ? materials.Commercial :
                        number % 3 == 0 ? materials.ResidentialBrick : materials.Residential;
                    CreatePrimitive("Building Body", PrimitiveType.Cube, root.transform,
                        new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, depth), bodyMaterial);
                    GameObject roof = CreatePrimitive("Pitched Roof", PrimitiveType.Cube, root.transform,
                        new Vector3(0f, height + 0.22f, 0f), new Vector3(width + 0.4f, 0.42f, depth + 0.5f),
                        farm ? materials.Metal : materials.Roof);
                    roof.transform.localRotation = Quaternion.Euler(0f, 0f, number % 2 == 0 ? 5f : -5f);
                    CreatePrimitive("Door", PrimitiveType.Cube, root.transform,
                        new Vector3(0f, 1.05f, -depth * 0.5f - 0.04f), new Vector3(0.9f, 2.1f, 0.08f), materials.Door);
                    if (!farm)
                        CreatePrimitive("Front Window", PrimitiveType.Cube, root.transform,
                            new Vector3(width * 0.25f, 1.65f, -depth * 0.5f - 0.05f),
                            new Vector3(1.05f, 0.8f, 0.07f), materials.Window);
                    if (shop)
                        CreatePrimitive("Shop Awning", PrimitiveType.Cube, root.transform,
                            new Vector3(0f, 2.5f, -depth * 0.5f - 0.65f),
                            new Vector3(width * 0.8f, 0.14f, 1.3f), materials.Metal);
                }

                CreateLotAccessPath($"Decorative Access {number:000}", accessPaths, definition, materials,
                    lot, position, depth);
            }
        }

        private static void CreateLotAccessPath(string name, Transform parent,
            FloodLensEnvironmentDefinition definition, MaterialSet materials, VillageLayout.LotDefinition lot,
            Vector2 buildingPoint, float buildingDepth)
        {
            VillageLayout.EvaluateLot(lot, out _, out Vector2 roadPoint, out _, out Vector2 awayFromRoad);
            Vector2 entrance = buildingPoint - awayFromRoad * (buildingDepth * 0.5f + 0.2f);
            Vector2 roadEdge = roadPoint + awayFromRoad * 1.9f;
            CreateRibbonBetween(name, parent, definition, roadEdge, entrance, 1.05f, 0.085f,
                materials.Sidewalk, false);
        }

        private static bool CreateImportedBuildingVisual(Transform parent, FloodLensEnvironmentDefinition definition,
            int number, float footprintWidth, float footprintDepth)
        {
            if (definition.PbrBuildingPrefab == null) return false;
            GameObject instance = PrefabUtility.InstantiatePrefab(definition.PbrBuildingPrefab, parent) as GameObject;
            if (instance == null) return false;
            Undo.RegisterCreatedObjectUndo(instance, "Create realistic village building");
            instance.name = "PBR Building Visual";
            instance.transform.localPosition = Vector3.zero;
            // The prefab keeps one consistent frontage; its parent lot supplies the road-facing yaw.
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Undo.DestroyObjectImmediate(instance);
                return false;
            }

            Bounds bounds = renderers[0].bounds;
            for (int index = 1; index < renderers.Length; index++) bounds.Encapsulate(renderers[index].bounds);
            if (bounds.size.x < 0.01f || bounds.size.z < 0.01f)
            {
                Undo.DestroyObjectImmediate(instance);
                return false;
            }

            float variation = 1.12f + number % 5 * 0.035f;
            float fittedScale = Mathf.Min(footprintWidth / bounds.size.x, footprintDepth / bounds.size.z) * variation;
            instance.transform.localScale = Vector3.one * fittedScale;

            bounds = renderers[0].bounds;
            for (int index = 1; index < renderers.Length; index++) bounds.Encapsulate(renderers[index].bounds);
            instance.transform.position += Vector3.up * (parent.position.y + 0.035f - bounds.min.y);

            if (definition.PbrBuildingDayMaterial != null)
                foreach (Renderer renderer in renderers) renderer.sharedMaterial = definition.PbrBuildingDayMaterial;
            return true;
        }

        private static void CreateCourtyardWalls(Transform parent, MaterialSet materials, float width, float depth)
        {
            CreatePrimitive("Courtyard Wall Left", PrimitiveType.Cube, parent,
                new Vector3(-width * 0.5f - 1.8f, 0.75f, -depth * 0.15f), new Vector3(0.18f, 1.5f, depth + 3f), materials.Foundation);
            CreatePrimitive("Courtyard Wall Right", PrimitiveType.Cube, parent,
                new Vector3(width * 0.5f + 1.8f, 0.75f, -depth * 0.15f), new Vector3(0.18f, 1.5f, depth + 3f), materials.Foundation);
        }

        private static void CreateRiverAndBridges(Transform riverParent, Transform roadsParent,
            FloodLensEnvironmentDefinition definition, MaterialSet materials)
        {
            float waterY = definition.RiverBedElevation + 0.35f;
            GameObject banks = CreateChild("River Banks and Sediment", riverParent);
            CreateRiverRibbon("Riverbed", banks.transform, definition, definition.RiverWidth * 2.0f,
                0.02f, materials.Rock, true);
            CreateRiverRibbon("RiverSurface", riverParent, definition, definition.RiverWidth * 1.35f,
                waterY, materials.River, false);
            foreach (float channelZ in new[] { -27f, 27f })
            {
                CreateConformingSurface($"Drainage Channel {(channelZ < 0 ? "South" : "North")}", riverParent,
                    definition, new Vector2(38f, channelZ), new Vector2(28f, 1.15f), 12, 1, 0.035f, materials.River);
            }

            for (int index = 0; index < 24; index++)
            {
                float z = Mathf.Lerp(-86f, 86f, index / 23f);
                float side = index % 2 == 0 ? -1f : 1f;
                float x = VillageLayout.RiverCenterX(z) + side * (definition.RiverWidth * 0.75f + index % 4 * 0.7f);
                float y = ProceduralElevation.SampleWorldHeight(definition, x, z);
                GameObject bankStone = CreatePrimitive($"Riverbank Stone {index + 1:00}", PrimitiveType.Sphere,
                    banks.transform, new Vector3(x, y + 0.12f, z),
                    new Vector3(0.8f + index % 3 * 0.25f, 0.35f, 0.65f), materials.Rock);
                bankStone.transform.rotation = Quaternion.Euler(0f, index * 47f % 360f, index % 2 == 0 ? 8f : -8f);
                Object.DestroyImmediate(bankStone.GetComponent<Collider>());
            }

            GameObject bridges = CreateChild("Bridges", roadsParent);
            float[] bridgeZ = { -12f, 24f };
            for (int bridgeIndex = 0; bridgeIndex < bridgeZ.Length; bridgeIndex++)
            {
                float z = bridgeZ[bridgeIndex];
                float bridgeX = VillageLayout.RiverCenterX(z);
                float westApproach = ProceduralElevation.SampleWorldHeight(definition, bridgeX - 13f, z);
                float eastApproach = ProceduralElevation.SampleWorldHeight(definition, bridgeX + 13f, z);
                float deckY = Mathf.Max(1.45f, Mathf.Max(westApproach, eastApproach) + 0.18f);
                GameObject bridge = CreateChild($"Bridge_{(z < 0 ? "South" : "North")}", bridges.transform);
                bridge.transform.position = new Vector3(bridgeX, deckY, z);
                RoadSegment bridgeSegment = bridge.AddComponent<RoadSegment>();
                bridgeSegment.Configure($"ROAD_{14 + bridgeIndex:000}",
                    $"{(z < 0 ? "South" : "North")} River Bridge", deckY + 0.25f);
                Vector2 westNode = new Vector2(24f, z);
                Vector2 eastNode = new Vector2(bridgeX + 20f, z);
                bridgeSegment.ConfigureRouting(GetRoadNodeId(westNode), GetRoadNodeId(eastNode), 6f,
                    new[]
                    {
                        new Vector3(westNode.x, deckY + 0.25f, z),
                        new Vector3(bridgeX - 14f, deckY + 0.25f, z),
                        new Vector3(bridgeX + 14f, deckY + 0.25f, z),
                        new Vector3(eastNode.x, deckY + 0.25f, z)
                    });
                CreatePrimitive("Bridge Deck", PrimitiveType.Cube, bridge.transform, Vector3.zero, new Vector3(28f, 0.5f, 6f), materials.Road);
                CreatePrimitive("Left Rail", PrimitiveType.Cube, bridge.transform, new Vector3(0f, 0.65f, -1.85f), new Vector3(28f, 0.45f, 0.18f), materials.Foundation);
                CreatePrimitive("Right Rail", PrimitiveType.Cube, bridge.transform, new Vector3(0f, 0.65f, 1.85f), new Vector3(28f, 0.45f, 0.18f), materials.Foundation);
                for (int support = -1; support <= 1; support++)
                {
                    float x = support * 7f;
                    CreatePrimitive("Bridge Support", PrimitiveType.Cube, bridge.transform,
                        new Vector3(x, -(deckY - waterY) * 0.5f, 0f), new Vector3(0.8f, deckY - waterY + 0.2f, 3f), materials.Foundation);
                }
                CreateRibbonBetween($"{(z < 0 ? "South" : "North")} West Bridge Approach", bridges.transform, definition,
                    new Vector2(bridgeX - 20f, z), new Vector2(bridgeX - 14f, z), RoadWidth, 0.12f, materials.Road, true);
                CreateRibbonBetween($"{(z < 0 ? "South" : "North")} East Bridge Approach", bridges.transform, definition,
                    new Vector2(bridgeX + 14f, z), new Vector2(bridgeX + 20f, z), RoadWidth, 0.12f, materials.Road, true);
            }
        }

        private static GameObject CreateRiverRibbon(string name, Transform parent,
            FloodLensEnvironmentDefinition definition, float width, float heightOrOffset, Material material, bool conformToTerrain)
        {
            const int segments = 40;
            float half = definition.TerrainSize * 0.5f;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int index = 0; index <= segments; index++)
            {
                float t = index / (float)segments;
                float z = Mathf.Lerp(-half, half, t);
                float centerX = VillageLayout.RiverCenterX(z);
                float localWidth = width * (0.88f + 0.14f * Mathf.Sin(z * 0.07f + 1.3f));
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = centerX + side * localWidth * 0.5f;
                    float y = conformToTerrain
                        ? ProceduralElevation.SampleWorldHeight(definition, x, z) + heightOrOffset
                        : heightOrOffset;
                    vertices.Add(new Vector3(x, y, z));
                    uvs.Add(new Vector2(side < 0 ? 0f : 1f, t * 12f));
                }
                if (index == segments) continue;
                int vertex = index * 2;
                triangles.Add(vertex); triangles.Add(vertex + 2); triangles.Add(vertex + 1);
                triangles.Add(vertex + 1); triangles.Add(vertex + 2); triangles.Add(vertex + 3);
            }
            GameObject ribbon = CreateChild(name, parent);
            Mesh mesh = new Mesh { name = name + " Mesh" };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            ribbon.AddComponent<MeshFilter>().sharedMesh = mesh;
            ribbon.AddComponent<MeshRenderer>().sharedMaterial = material;
            return ribbon;
        }

        private static void CreateAgriculturalFields(Transform parent, FloodLensEnvironmentDefinition definition, MaterialSet materials)
        {
            Vector2[] centers = VillageLayout.FieldCenters;
            Vector2[] sizes = VillageLayout.FieldSizes;
            for (int field = 0; field < centers.Length; field++)
            {
                GameObject fieldRoot = CreateChild($"Terraced Field {field + 1}", parent);
                CreateConformingSurface("Cultivated Soil", fieldRoot.transform, definition, centers[field], sizes[field],
                    8, 6, 0.025f, materials.Ground);
                for (int row = -3; row <= 3; row++)
                {
                    float z = centers[field].y + row * (sizes[field].y / 8f);
                    CreateRibbonBetween($"Crop Row {row + 4}", fieldRoot.transform, definition,
                        new Vector2(centers[field].x - sizes[field].x * 0.43f, z),
                        new Vector2(centers[field].x + sizes[field].x * 0.43f, z),
                        0.28f, 0.10f, materials.Foliage, false);
                }
                CreateRibbonBetween("Irrigation Ditch", fieldRoot.transform, definition,
                    new Vector2(centers[field].x - sizes[field].x * 0.48f, centers[field].y - sizes[field].y * 0.46f),
                    new Vector2(centers[field].x + sizes[field].x * 0.48f, centers[field].y - sizes[field].y * 0.46f),
                    0.65f, 0.035f, materials.River, false);
            }
        }

        private static void CreateVegetation(Transform parent, FloodLensEnvironmentDefinition definition, MaterialSet materials)
        {
            Random random = new Random(definition.Seed + 431);
            GameObject treesRoot = CreateChild("Trees", parent);
            GameObject detailsRoot = CreateChild("Ground Details", parent);
            GameObject rocksRoot = CreateChild("Mountain Rocks", parent);
            GameObject[] treeModels = GetValidModels(definition.ForestTreePrefabs);
            GameObject[] detailModels = GetValidModels(definition.ForestDetailPrefabs);
            GameObject[] rockModels = GetValidModels(definition.MountainRockPrefabs);
            if (treeModels.Length == 0)
                treeModels = LoadModels($"{ThirdPartyPath}/KenneyNature/tree_detailed.fbx",
                    $"{ThirdPartyPath}/KenneyNature/tree_default.fbx");
            if (detailModels.Length == 0)
                detailModels = LoadModels($"{ThirdPartyPath}/KenneyNature/plant_bushDetailed.fbx");
            if (rockModels.Length == 0)
                rockModels = LoadModels($"{ThirdPartyPath}/KenneyNature/rock_largeA.fbx",
                    $"{ThirdPartyPath}/KenneyNature/rock_largeC.fbx", $"{ThirdPartyPath}/KenneyNature/rock_smallA.fbx");

            Vector2[] treeClusters =
            {
                new Vector2(-72f, 62f), new Vector2(-70f, 12f), new Vector2(-48f, -52f),
                new Vector2(-34f, 58f), new Vector2(-12f, 55f), new Vector2(20f, 42f),
                new Vector2(22f, -66f), new Vector2(38f, 56f), new Vector2(-6f, -66f)
            };
            int created = 0;
            int attempts = 0;
            while (created < definition.VegetationCount && attempts++ < definition.VegetationCount * 60)
            {
                Vector2 cluster = treeClusters[random.Next(treeClusters.Length)];
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float radius = Mathf.Sqrt((float)random.NextDouble()) * (8f + random.Next(0, 10));
                float x = cluster.x + Mathf.Cos(angle) * radius;
                float z = cluster.y + Mathf.Sin(angle) * radius;
                float y = ProceduralElevation.SampleWorldHeight(definition, x, z);
                if (Mathf.Abs(x) > 91f || Mathf.Abs(z) > 91f || y < 1.45f ||
                    !IsEnvironmentPlacementAllowed(definition, new Vector2(x, z), 3.6f)) continue;
                float scale = 1.05f + (float)random.NextDouble() * 0.75f;
                if (treeModels.Length > 0)
                {
                    int modelIndex = treeModels.Length == 1 ? 0 : y >= 4.2f ? 0 : 1;
                    InstantiateEnvironmentModel(treeModels[Mathf.Min(modelIndex, treeModels.Length - 1)], treesRoot.transform,
                        $"Tree_{created + 1:000}", new Vector3(x, y, z), scale, (float)random.NextDouble() * 360f);
                }
                else
                    CreateProceduralTree(treesRoot.transform, materials, new Vector3(x, y, z), scale, created);
                created++;
            }

            int detailsCreated = 0;
            attempts = 0;
            while (detailsCreated < definition.GroundDetailCount && attempts++ < definition.GroundDetailCount * 50)
            {
                float x = Mathf.Lerp(-89f, 89f, (float)random.NextDouble());
                float z = Mathf.Lerp(-89f, 89f, (float)random.NextDouble());
                float y = ProceduralElevation.SampleWorldHeight(definition, x, z);
                Vector2 point = new Vector2(x, z);
                if (y < 1.05f || !IsEnvironmentPlacementAllowed(definition, point, 1.35f)) continue;
                float scale = 0.65f + (float)random.NextDouble() * 0.75f;
                if (detailModels.Length > 0)
                    InstantiateEnvironmentModel(detailModels[random.Next(detailModels.Length)], detailsRoot.transform,
                        $"Ground Detail_{detailsCreated + 1:000}", new Vector3(x, y, z), scale,
                        (float)random.NextDouble() * 360f);
                else
                {
                    GameObject detail = CreatePrimitive($"Ground Detail_{detailsCreated + 1:000}", PrimitiveType.Sphere,
                        detailsRoot.transform, new Vector3(x, y + 0.12f, z), Vector3.one * 0.3f * scale, materials.Foliage);
                    Object.DestroyImmediate(detail.GetComponent<Collider>());
                }
                detailsCreated++;
            }

            int rocksCreated = 0;
            int rockAttempts = 0;
            Vector2[] rockClusters =
            {
                new Vector2(-82f, 70f), new Vector2(-80f, 10f), new Vector2(-72f, -55f),
                new Vector2(-58f, 68f), new Vector2(-48f, -70f)
            };
            while (rocksCreated < definition.RockCount && rockAttempts++ < definition.RockCount * 60)
            {
                Vector2 cluster = rockClusters[random.Next(rockClusters.Length)];
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float radius = 2f + (float)random.NextDouble() * 13f;
                float x = cluster.x + Mathf.Cos(angle) * radius;
                float z = cluster.y + Mathf.Sin(angle) * radius;
                float y = ProceduralElevation.SampleWorldHeight(definition, x, z);
                if (Mathf.Abs(x) > 92f || Mathf.Abs(z) > 92f || y < 4.2f ||
                    !IsEnvironmentPlacementAllowed(definition, new Vector2(x, z), 4.8f)) continue;
                if (rockModels.Length > 0)
                    InstantiateFittedRock(rockModels[random.Next(rockModels.Length)], rocksRoot.transform,
                        $"Mountain Rock_{rocksCreated + 1:00}", new Vector3(x, y, z),
                        10f + (float)random.NextDouble() * 10f, (float)random.NextDouble() * 360f, definition);
                else
                {
                    float scale = 0.7f + (float)random.NextDouble();
                    GameObject rock = CreatePrimitive($"Rock_{rocksCreated + 1:00}", PrimitiveType.Sphere, rocksRoot.transform,
                        new Vector3(x, y + 0.35f, z), new Vector3(1.2f, 0.7f, 1f) * scale, materials.Rock);
                    rock.transform.rotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, (float)random.NextDouble() * 18f);
                }
                rocksCreated++;
            }
            if (treeModels.Length == 0 || rockModels.Length == 0)
                Debug.LogWarning("FloodLens: one or more environment model groups are missing; procedural fallbacks were used.");
        }

        private static GameObject[] GetValidModels(GameObject[] candidates)
        {
            var valid = new List<GameObject>();
            if (candidates != null)
                foreach (GameObject candidate in candidates)
                    if (candidate != null) valid.Add(candidate);
            return valid.ToArray();
        }

        private static bool IsEnvironmentPlacementAllowed(FloodLensEnvironmentDefinition definition, Vector2 point, float clearance)
        {
            if (Mathf.Abs(point.x - VillageLayout.RiverCenterX(point.y)) < definition.RiverWidth * 1.15f) return false;
            if (point.x > 18f && Mathf.Min(Mathf.Abs(point.y - 27f), Mathf.Abs(point.y + 27f)) < 3.4f) return false;

            foreach (Vector2 building in VillageLayout.TrackedBuildingPositions)
                if (Vector2.Distance(point, building) < clearance + 4.5f) return false;
            foreach (Vector2 building in VillageLayout.DecorativeBuildingPositions)
                if (Vector2.Distance(point, building) < clearance + 4.5f) return false;

            for (int index = 0; index < VillageLayout.FieldCenters.Length; index++)
                if (Mathf.Abs(point.x - VillageLayout.FieldCenters[index].x) < VillageLayout.FieldSizes[index].x * 0.5f + clearance &&
                    Mathf.Abs(point.y - VillageLayout.FieldCenters[index].y) < VillageLayout.FieldSizes[index].y * 0.5f + clearance) return false;

            if (IsNearRoads(point, clearance, VillageLayout.LegacyRoadPaths) ||
                IsNearRoads(point, clearance, VillageLayout.ExpandedRoadPaths)) return false;
            return true;
        }

        private static bool IsNearRoads(Vector2 point, float clearance, Vector2[][] roads)
        {
            foreach (Vector2[] road in roads)
            for (int index = 0; index < road.Length - 1; index++)
                if (DistanceToSegment(point, road[index], road[index + 1]) < clearance) return true;
            return false;
        }

        private static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 segment = end - start;
            float lengthSquared = segment.sqrMagnitude;
            if (lengthSquared < 0.0001f) return Vector2.Distance(point, start);
            float t = Mathf.Clamp01(Vector2.Dot(point - start, segment) / lengthSquared);
            return Vector2.Distance(point, start + segment * t);
        }

        private static GameObject[] LoadModels(params string[] paths)
        {
            var models = new List<GameObject>();
            foreach (string path in paths)
            {
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model != null) models.Add(model);
            }
            return models.ToArray();
        }

        private static void InstantiateEnvironmentModel(GameObject model, Transform parent, string name,
            Vector3 position, float scale, float yaw)
        {
            GameObject instance = PrefabUtility.InstantiatePrefab(model, parent) as GameObject;
            if (instance == null) return;
            Undo.RegisterCreatedObjectUndo(instance, $"Create {name}");
            instance.name = name;
            instance.transform.position = position;
            instance.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            instance.transform.localScale = Vector3.one * scale;
            ConfigureDecorativeInstance(instance, position.sqrMagnitude < 72f * 72f);
        }

        private static void InstantiateFittedRock(GameObject model, Transform parent, string name,
            Vector3 terrainPosition, float targetHorizontalSize, float yaw, FloodLensEnvironmentDefinition definition)
        {
            GameObject instance = PrefabUtility.InstantiatePrefab(model, parent) as GameObject;
            if (instance == null) return;
            Undo.RegisterCreatedObjectUndo(instance, $"Create {name}");
            instance.name = name;
            instance.transform.position = terrainPosition;
            float east = ProceduralElevation.SampleWorldHeight(definition, terrainPosition.x + 1.5f, terrainPosition.z) -
                         ProceduralElevation.SampleWorldHeight(definition, terrainPosition.x - 1.5f, terrainPosition.z);
            float north = ProceduralElevation.SampleWorldHeight(definition, terrainPosition.x, terrainPosition.z + 1.5f) -
                          ProceduralElevation.SampleWorldHeight(definition, terrainPosition.x, terrainPosition.z - 1.5f);
            Vector3 normal = new Vector3(-east, 3f, -north).normalized;
            instance.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, yaw, 0f);
            instance.transform.localScale = Vector3.one;

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds bounds = renderers[0].bounds;
                for (int index = 1; index < renderers.Length; index++) bounds.Encapsulate(renderers[index].bounds);
                float currentSize = Mathf.Max(bounds.size.x, bounds.size.z);
                if (currentSize > 0.01f) instance.transform.localScale = Vector3.one * (targetHorizontalSize / currentSize);
                bounds = renderers[0].bounds;
                for (int index = 1; index < renderers.Length; index++) bounds.Encapsulate(renderers[index].bounds);
                instance.transform.position += Vector3.up * (terrainPosition.y - 0.32f - bounds.min.y);
            }
            ConfigureDecorativeInstance(instance, terrainPosition.sqrMagnitude < 72f * 72f);
        }

        private static void ConfigureDecorativeInstance(GameObject instance, bool castShadows)
        {
            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }
        }

        private static void CreateProceduralTree(Transform parent, MaterialSet materials, Vector3 position, float scale, int index)
        {
            GameObject root = CreateChild($"Tree_{index + 1:000}", parent);
            root.transform.position = position;
            CreatePrimitive("Trunk", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 1.7f * scale, 0f), new Vector3(0.38f, 1.7f, 0.38f) * scale, materials.Trunk);
            CreatePrimitive("Canopy Lower", PrimitiveType.Sphere, root.transform, new Vector3(0f, 3.7f * scale, 0f), new Vector3(2.5f, 1.8f, 2.5f) * scale, materials.Foliage);
            CreatePrimitive("Canopy Upper", PrimitiveType.Sphere, root.transform, new Vector3(0.4f * scale, 4.8f * scale, 0.1f), new Vector3(1.8f, 1.5f, 1.8f) * scale, materials.Foliage);
        }

        private static FloodSimulationController CreateSystems(Transform parent, FloodLensEnvironmentDefinition definition,
            FloodScenarioDefinition scenarioDefinition, out FloodRiskCalculator risk, out FloodScenarioController scenario)
        {
            FloodSimulationController simulation = CreateChild("FloodSimulationController", parent).AddComponent<FloodSimulationController>();
            simulation.ConfigureWaterRange(definition.RiverBedElevation + 0.22f, 6.25f);
            simulation.SetRiverLevel(scenarioDefinition.BaselineRiverLevel);
            simulation.SetDrainage(scenarioDefinition.BaselineDrainageRate);
            risk = CreateChild("FloodRiskCalculator", parent).AddComponent<FloodRiskCalculator>();
            CreateChild("ScenarioSystems", parent);
            scenario = CreateChild("FloodScenarioController", parent).AddComponent<FloodScenarioController>();
            scenario.Configure(scenarioDefinition, simulation);
            return simulation;
        }

        private static void CreateEnvironment(Transform parent, FloodSimulationController simulation,
            FloodLensEnvironmentDefinition definition, MaterialSet materials, out FloodWaterVisualizer visualizer,
            out Light sun, out ParticleSystem rain)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0038f;
            RenderSettings.fogColor = new Color(0.68f, 0.76f, 0.80f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.48f, 0.58f, 0.68f);
            RenderSettings.ambientEquatorColor = new Color(0.34f, 0.38f, 0.39f);
            RenderSettings.ambientGroundColor = new Color(0.18f, 0.20f, 0.17f);

            if (definition.SkyTexture != null)
            {
                Material skybox = CreateOrUpdateMaterial("FloodLensSkybox", Color.white, false, Shader.Find("Skybox/Panoramic"));
                skybox.SetTexture("_MainTex", definition.SkyTexture);
                RenderSettings.skybox = skybox;
            }

            GameObject lightObject = CreateChild("Directional Light", parent);
            sun = lightObject.AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.15f; sun.color = new Color(1f, 0.94f, 0.84f);
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.82f;
            lightObject.transform.rotation = Quaternion.Euler(48f, -32f, 0f);

            GameObject probeObject = CreateChild("City Reflection Probe", parent);
            probeObject.transform.position = new Vector3(0f, 18f, 0f);
            ReflectionProbe probe = probeObject.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.size = new Vector3(130f, 45f, 130f); probe.resolution = 128;

            GameObject water = CreatePrimitive("FloodWater", PrimitiveType.Cube, parent,
                new Vector3(0f, simulation.CurrentWaterLevel, 0f),
                new Vector3(definition.TerrainSize, 0.08f, definition.TerrainSize), materials.FloodWater);
            Object.DestroyImmediate(water.GetComponent<Collider>());
            visualizer = water.AddComponent<FloodWaterVisualizer>();
            visualizer.Configure(simulation, water.transform);

            GameObject rainObject = CreateChild("Monsoon Rain", parent);
            rainObject.transform.position = new Vector3(0f, 55f, 0f);
            rain = rainObject.AddComponent<ParticleSystem>();
            var main = rain.main;
            main.loop = true; main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 2.8f);
            main.startSpeed = 0f; main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.065f);
            main.gravityModifier = 0f; main.maxParticles = 6500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.72f, 0.82f, 0.92f, 0.72f);
            var emission = rain.emission; emission.rateOverTime = 0f;
            var shape = rain.shape; shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(170f, 1f, 170f); shape.randomDirectionAmount = 0f;
            var velocity = rain.velocityOverLifetime;
            velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-1.2f, 1.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(-38f, -30f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);
            ParticleSystemRenderer rainRenderer = rain.GetComponent<ParticleSystemRenderer>();
            rainRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            rainRenderer.lengthScale = 0.12f; rainRenderer.velocityScale = 0.08f;
            rainRenderer.sharedMaterial = materials.Rain;
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private static GameObject CreateRiskOverlay(Transform parent, FloodLensEnvironmentDefinition definition,
            FloodScenarioDefinition scenarioDefinition, MaterialSet materials)
        {
            GameObject root = CreateChild("Terrain Risk Overlay", parent);
            CreateRiskMesh(root.transform, definition, scenarioDefinition, TerrainRiskLevel.Safe, materials.RiskSafe);
            CreateRiskMesh(root.transform, definition, scenarioDefinition, TerrainRiskLevel.Caution, materials.RiskCaution);
            CreateRiskMesh(root.transform, definition, scenarioDefinition, TerrainRiskLevel.High, materials.RiskHigh);
            CreateRiskMesh(root.transform, definition, scenarioDefinition, TerrainRiskLevel.Extreme, materials.RiskExtreme);
            root.SetActive(false);
            return root;
        }

        private static void CreateRiskMesh(Transform parent, FloodLensEnvironmentDefinition definition,
            FloodScenarioDefinition scenarioDefinition, TerrainRiskLevel targetRisk, Material material)
        {
            const int grid = 28;
            float half = definition.TerrainSize * 0.5f;
            float cell = definition.TerrainSize / grid;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int z = 0; z < grid; z++)
            for (int x = 0; x < grid; x++)
            {
                float minX = -half + x * cell;
                float minZ = -half + z * cell;
                float centerX = minX + cell * 0.5f;
                float centerZ = minZ + cell * 0.5f;
                float elevation = ProceduralElevation.SampleWorldHeight(definition, centerX, centerZ);
                if (ClassifyTerrainRisk(definition, scenarioDefinition, centerX, centerZ, elevation) != targetRisk) continue;
                int index = vertices.Count;
                vertices.Add(new Vector3(minX, ProceduralElevation.SampleWorldHeight(definition, minX, minZ) + 0.14f, minZ));
                vertices.Add(new Vector3(minX + cell, ProceduralElevation.SampleWorldHeight(definition, minX + cell, minZ) + 0.14f, minZ));
                vertices.Add(new Vector3(minX, ProceduralElevation.SampleWorldHeight(definition, minX, minZ + cell) + 0.14f, minZ + cell));
                vertices.Add(new Vector3(minX + cell, ProceduralElevation.SampleWorldHeight(definition, minX + cell, minZ + cell) + 0.14f, minZ + cell));
                triangles.Add(index); triangles.Add(index + 2); triangles.Add(index + 1);
                triangles.Add(index + 1); triangles.Add(index + 2); triangles.Add(index + 3);
            }
            GameObject overlay = CreateChild(targetRisk + " Risk", parent);
            Mesh mesh = new Mesh { name = targetRisk + " Risk Mesh" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            overlay.AddComponent<MeshFilter>().sharedMesh = mesh;
            overlay.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static TerrainRiskLevel ClassifyTerrainRisk(FloodLensEnvironmentDefinition definition,
            FloodScenarioDefinition scenarioDefinition, float worldX, float worldZ, float elevation)
        {
            float riverDistance = Mathf.Abs(worldX - VillageLayout.RiverCenterX(worldZ));
            float dx = ProceduralElevation.SampleWorldHeight(definition, worldX + 1f, worldZ) -
                       ProceduralElevation.SampleWorldHeight(definition, worldX - 1f, worldZ);
            float dz = ProceduralElevation.SampleWorldHeight(definition, worldX, worldZ + 1f) -
                       ProceduralElevation.SampleWorldHeight(definition, worldX, worldZ - 1f);
            float slope = Mathf.Sqrt(dx * dx + dz * dz) * 0.5f;
            float potentialDepth = scenarioDefinition.PeakRiverLevel - elevation;
            if (potentialDepth >= 2.4f || riverDistance < definition.RiverWidth * 0.8f) return TerrainRiskLevel.Extreme;
            if (potentialDepth >= 1.1f || riverDistance < definition.RiverWidth * 1.7f) return TerrainRiskLevel.High;
            if (potentialDepth > 0f || slope > 0.24f) return TerrainRiskLevel.Caution;
            return TerrainRiskLevel.Safe;
        }

        private static Camera CreateCamera(Transform parent, FloodLensEnvironmentDefinition definition)
        {
            GameObject cameraObject = CreateChild("Main Camera", parent);
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(15f, 104f, -122f);
            cameraObject.transform.LookAt(new Vector3(-8f, 2.6f, 0f));
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 58f; camera.nearClipPlane = 0.25f; camera.farClipPlane = 700f;
            cameraObject.AddComponent<AudioListener>();
            cameraObject.AddComponent<OverviewCameraController>();
            return camera;
        }

        private static MaterialSet CreateMaterials(FloodLensEnvironmentDefinition definition)
        {
            return new MaterialSet
            {
                Ground = CreatePbrMaterial("Ground", new Color(0.34f, 0.47f, 0.24f), definition.GrassAlbedo, definition.GrassNormal, 0.08f, 8f),
                Rock = CreatePbrMaterial("Rock", new Color(0.38f, 0.35f, 0.31f), definition.RockAlbedo, definition.RockNormal, 0.05f, 5f),
                Road = CreatePbrMaterial("Road", new Color(0.13f, 0.14f, 0.15f), definition.AsphaltAlbedo, definition.AsphaltNormal, 0.12f, 6f),
                Sidewalk = CreatePbrMaterial("Sidewalk", new Color(0.57f, 0.58f, 0.56f), definition.PavementAlbedo, definition.PavementNormal, 0.15f, 4f),
                Foundation = CreateOrUpdateMaterial("Foundation", new Color(0.35f, 0.36f, 0.35f)),
                Residential = CreatePbrMaterial("VillagePlaster", new Color(0.72f, 0.65f, 0.53f),
                    definition.PavementAlbedo, definition.PavementNormal, 0.06f, 2.2f),
                ResidentialBrick = CreatePbrMaterial("VillageBrick", new Color(0.55f, 0.31f, 0.20f),
                    definition.RockAlbedo, definition.RockNormal, 0.04f, 3.2f),
                Commercial = CreateOrUpdateMaterial("Commercial", new Color(0.35f, 0.49f, 0.58f)),
                Hospital = CreateOrUpdateMaterial("Hospital", new Color(0.88f, 0.90f, 0.91f)),
                FireStation = CreateOrUpdateMaterial("FireStation", new Color(0.64f, 0.10f, 0.08f)),
                School = CreateOrUpdateMaterial("School", new Color(0.88f, 0.62f, 0.12f)),
                Shelter = CreateOrUpdateMaterial("Shelter", new Color(0.16f, 0.58f, 0.31f)),
                Agricultural = CreateOrUpdateMaterial("AgriculturalBuilding", new Color(0.48f, 0.32f, 0.19f)),
                Community = CreateOrUpdateMaterial("CommunityBuilding", new Color(0.72f, 0.66f, 0.52f)),
                Roof = CreateOrUpdateMaterial("Roof", new Color(0.16f, 0.17f, 0.18f)),
                Metal = CreateOrUpdateMaterial("CorrugatedMetal", new Color(0.34f, 0.38f, 0.40f)),
                SolarPanel = CreateOrUpdateMaterial("SolarPanel", new Color(0.035f, 0.12f, 0.22f)),
                Window = CreateOrUpdateMaterial("Window", new Color(0.12f, 0.30f, 0.42f)),
                Door = CreateOrUpdateMaterial("Door", new Color(0.22f, 0.12f, 0.07f)),
                LaneMarking = CreateOrUpdateMaterial("LaneMarking", new Color(0.92f, 0.78f, 0.24f)),
                River = CreateOrUpdateMaterial("River", new Color(0.08f, 0.34f, 0.42f, 0.94f), true),
                FloodWater = CreateOrUpdateMaterial("FloodWater", new Color(0.34f, 0.23f, 0.12f, 0.48f), true),
                Trunk = CreateOrUpdateMaterial("TreeTrunk", new Color(0.24f, 0.13f, 0.06f)),
                Foliage = CreateOrUpdateMaterial("TreeFoliage", new Color(0.15f, 0.38f, 0.12f)),
                RiskSafe = CreateOrUpdateMaterial("RiskSafe", new Color(0.12f, 0.82f, 0.25f, 0.28f), true),
                RiskCaution = CreateOrUpdateMaterial("RiskCaution", new Color(0.95f, 0.82f, 0.10f, 0.30f), true),
                RiskHigh = CreateOrUpdateMaterial("RiskHigh", new Color(1f, 0.42f, 0.05f, 0.32f), true),
                RiskExtreme = CreateOrUpdateMaterial("RiskExtreme", new Color(0.86f, 0.05f, 0.05f, 0.35f), true),
                Rain = CreateOrUpdateMaterial("Rain", new Color(0.68f, 0.80f, 0.94f, 0.62f), true,
                    Shader.Find("Particles/Standard Unlit"))
            };
        }

        private static Material CreatePbrMaterial(string name, Color color, Texture2D albedo, Texture2D normal, float smoothness, float tiling)
        {
            Material material = CreateOrUpdateMaterial(name, color);
            material.mainTexture = albedo;
            material.mainTextureScale = Vector2.one * tiling;
            if (normal != null)
            {
                material.SetTexture("_BumpMap", normal);
                material.SetTextureScale("_BumpMap", Vector2.one * tiling);
                material.EnableKeyword("_NORMALMAP");
            }
            material.SetFloat("_Glossiness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material CreateOrUpdateMaterial(string name, Color color, bool transparent = false, Shader shaderOverride = null)
        {
            string path = $"{MaterialsPath}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = shaderOverride != null ? shaderOverride : Shader.Find("Standard");
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (shaderOverride != null) material.shader = shaderOverride;
            material.color = color;
            if (shaderOverride == null)
            {
                material.SetFloat("_Mode", transparent ? 3f : 0f);
                material.SetInt("_SrcBlend", (int)(transparent ? BlendMode.SrcAlpha : BlendMode.One));
                material.SetInt("_DstBlend", (int)(transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
                material.SetInt("_ZWrite", transparent ? 0 : 1);
                material.renderQueue = transparent ? (int)RenderQueue.Transparent : -1;
                if (transparent) material.EnableKeyword("_ALPHABLEND_ON"); else material.DisableKeyword("_ALPHABLEND_ON");
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Vector3 GetBlockCenter(int row, int column)
        {
            float start = -CitySize * 0.5f + RoadWidth + BlockSize * 0.5f;
            return new Vector3(start + column * BlockPitch, 0f, start + row * BlockPitch);
        }

        private static BuildingType GetBuildingType(int number)
        {
            if (number == 14) return BuildingType.School;
            if (number == 15) return BuildingType.Clinic;
            if (number == 16) return BuildingType.RescuePost;
            if (number == 20 || number == 21) return BuildingType.Shelter;
            if (number == 22) return BuildingType.CommunityBuilding;
            if (number == 7 || number == 12 || number == 18 || number == 23) return BuildingType.Agricultural;
            return number == 9 || number == 10 || number == 17 ? BuildingType.Commercial : BuildingType.Residential;
        }

        private static string GetBuildingName(BuildingType type, int number)
        {
            switch (type)
            {
                case BuildingType.Clinic: return "Village Health Clinic";
                case BuildingType.RescuePost: return "Village Rescue Post";
                case BuildingType.School: return "Village School";
                case BuildingType.Shelter: return number == 20 ? "Hill Evacuation Shelter" : "Foothill Evacuation Shelter";
                case BuildingType.CommunityBuilding: return "Village Community Hall";
                case BuildingType.Agricultural: return $"Farm Building {number:000}";
                case BuildingType.Commercial: return $"Village Shop {number:000}";
                default: return $"Village House {number:000}";
            }
        }

        private static float GetBuildingHeight(BuildingType type, int number)
        {
            if (type == BuildingType.Clinic) return 6f;
            if (type == BuildingType.RescuePost) return 5.5f;
            if (type == BuildingType.School) return 6.5f;
            if (type == BuildingType.Shelter) return 7f;
            if (type == BuildingType.CommunityBuilding) return 6f;
            if (type == BuildingType.Agricultural) return 4.5f;
            if (type == BuildingType.Commercial) return 5.5f;
            return 4.8f + number % 3 * 0.5f;
        }

        private static int GetOccupantEstimate(BuildingType type, int number)
        {
            switch (type)
            {
                case BuildingType.Clinic: return 55;
                case BuildingType.RescuePost: return 28;
                case BuildingType.School: return 180;
                case BuildingType.Shelter: return 350;
                case BuildingType.CommunityBuilding: return 120;
                case BuildingType.Agricultural: return 12;
                case BuildingType.Commercial: return 30 + number;
                default: return 8 + number % 7;
            }
        }

        private static BuildingConstructionType GetConstructionType(BuildingType type, int number)
        {
            if (type == BuildingType.Shelter || type == BuildingType.Clinic || type == BuildingType.School ||
                type == BuildingType.RescuePost || type == BuildingType.CommunityBuilding)
                return BuildingConstructionType.ReinforcedConcrete;
            if (type == BuildingType.Agricultural) return BuildingConstructionType.CorrugatedMetal;
            if (number <= 6 && number % 2 == 0) return BuildingConstructionType.Adobe;
            if (number % 4 == 0) return BuildingConstructionType.StoneMasonry;
            return BuildingConstructionType.BrickMasonry;
        }

        private static Material GetBuildingMaterial(BuildingType type, BuildingConstructionType construction,
            int number, MaterialSet materials)
        {
            switch (type)
            {
                case BuildingType.Commercial: return materials.Commercial;
                case BuildingType.Clinic: return materials.Hospital;
                case BuildingType.RescuePost: return materials.FireStation;
                case BuildingType.School: return materials.School;
                case BuildingType.Shelter: return materials.Shelter;
                case BuildingType.Agricultural: return materials.Agricultural;
                case BuildingType.CommunityBuilding: return materials.Community;
                default:
                    return construction == BuildingConstructionType.BrickMasonry || number % 3 == 0
                        ? materials.ResidentialBrick : materials.Residential;
            }
        }

        private static int CountNamedChildren(Transform root, string nameOrPrefix)
        {
            int count = 0;
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == nameOrPrefix || child.name.StartsWith(nameOrPrefix, StringComparison.Ordinal)) count++;
            return count;
        }

        private static bool ValidateGeneratedContent(GameObject cityRoot,
            FloodLensEnvironmentDefinition definition, int expectedRoadCount, Camera overviewCamera)
        {
            BuildingTwin[] buildings = cityRoot.GetComponentsInChildren<BuildingTwin>(true);
            RoadSegment[] roads = cityRoot.GetComponentsInChildren<RoadSegment>(true);
            var buildingIds = new HashSet<string>();
            var roadIds = new HashSet<string>();

            if (buildings.Length != ExpectedTrackedBuildings)
                AddGenerationError($"Expected {ExpectedTrackedBuildings} BuildingTwin components, found {buildings.Length}.");
            foreach (BuildingTwin building in buildings)
            {
                if (string.IsNullOrWhiteSpace(building.BuildingId) || !buildingIds.Add(building.BuildingId))
                    AddGenerationError($"Duplicate or empty building ID on '{building.name}'.");
                float sampled = ProceduralElevation.SampleWorldHeight(definition,
                    building.transform.position.x, building.transform.position.z);
                if (Mathf.Abs(sampled - building.GroundElevation) > 0.035f)
                    AddGenerationError($"Visual and metadata elevation differ for {building.BuildingId}.");
                if (building.BuildingType == BuildingType.Shelter && building.FloorElevation <= 4.2f)
                    AddGenerationError($"Shelter {building.BuildingId} is not above the 4.2 m peak.");
            }

            if (expectedRoadCount != ExpectedTrackedRoads || roads.Length != ExpectedTrackedRoads)
                AddGenerationError($"Expected {ExpectedTrackedRoads} RoadSegment components, found {roads.Length}.");
            foreach (RoadSegment road in roads)
            {
                if (string.IsNullOrWhiteSpace(road.RoadId) || !roadIds.Add(road.RoadId))
                    AddGenerationError($"Duplicate or empty road ID on '{road.name}'.");

                MeshFilter filter = road.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue; // Bridge roots own primitive deck children.
                Vector3[] vertices = filter.sharedMesh.vertices;
                for (int index = 0; index < vertices.Length; index += Mathf.Max(1, vertices.Length / 8))
                {
                    Vector3 world = filter.transform.TransformPoint(vertices[index]);
                    float terrain = ProceduralElevation.SampleWorldHeight(definition, world.x, world.z);
                    if (world.y >= terrain + 0.07f) continue;
                    AddGenerationError($"Road {road.RoadId} is buried in the terrain.");
                    break;
                }
            }

            Transform decorative = cityRoot.transform.Find("DecorativeStructures");
            int decorativeCount = decorative == null ? 0 : CountNamedChildren(decorative, "Decorative ");
            if (decorativeCount != ExpectedDecorativeBuildings ||
                (decorative != null && decorative.GetComponentsInChildren<BuildingTwin>(true).Length != 0))
                AddGenerationError($"Expected {ExpectedDecorativeBuildings} non-simulated decorative structures, found {decorativeCount}.");

            var allPositions = new List<Vector2>(VillageLayout.TrackedBuildingPositions);
            allPositions.AddRange(VillageLayout.DecorativeBuildingPositions);
            for (int first = 0; first < allPositions.Count; first++)
            for (int second = first + 1; second < allPositions.Count; second++)
            {
                if (Vector2.Distance(allPositions[first], allPositions[second]) >= 7f) continue;
                AddGenerationError($"Building lots {first + 1} and {second + 1} are too close.");
            }

            Transform accessPaths = cityRoot.transform.Find("Access Paths");
            int accessCount = accessPaths == null
                ? 0
                : CountNamedChildren(accessPaths, "Tracked Access ") +
                  CountNamedChildren(accessPaths, "Decorative Access ");
            if (accessCount != ExpectedTrackedBuildings + ExpectedDecorativeBuildings)
                AddGenerationError($"Expected 36 road-connected access paths, found {accessCount}.");

            for (int field = 0; field < VillageLayout.FieldCenters.Length; field++)
            foreach (Vector2 buildingPosition in allPositions)
            {
                Vector2 delta = buildingPosition - VillageLayout.FieldCenters[field];
                Vector2 halfSize = VillageLayout.FieldSizes[field] * 0.5f + Vector2.one * 3f;
                if (Mathf.Abs(delta.x) >= halfSize.x || Mathf.Abs(delta.y) >= halfSize.y) continue;
                AddGenerationError($"Field {field + 1} overlaps a building lot.");
                break;
            }

            Transform riverSurface = cityRoot.transform.Find("River/RiverSurface");
            Renderer riverRenderer = riverSurface == null ? null : riverSurface.GetComponent<Renderer>();
            if (riverRenderer == null || riverRenderer.bounds.size.z < definition.TerrainSize * 0.9f ||
                riverRenderer.bounds.size.x < definition.RiverWidth)
                AddGenerationError("The river surface is missing or too small to read as a continuous river.");

            if (definition.RiverBedElevation + 0.35f <= definition.RiverBedElevation + 0.22f + 0.05f)
                AddGenerationError("The normal river surface is not sufficiently separated from baseline flood water.");

            if (overviewCamera == null)
                AddGenerationError("The overview camera is missing.");
            else
            {
                Plane[] planes = GeometryUtility.CalculateFrustumPlanes(overviewCamera);
                if (riverRenderer != null && !GeometryUtility.TestPlanesAABB(planes, riverRenderer.bounds))
                    AddGenerationError("The river is outside the overview camera frame.");

                int visibleRoads = 0;
                foreach (RoadSegment road in roads)
                {
                    Renderer[] renderers = road.GetComponentsInChildren<Renderer>(true);
                    foreach (Renderer renderer in renderers)
                    {
                        if (!GeometryUtility.TestPlanesAABB(planes, renderer.bounds)) continue;
                        visibleRoads++;
                        break;
                    }
                }
                if (visibleRoads < Mathf.CeilToInt(ExpectedTrackedRoads * 0.8f))
                    AddGenerationError($"Only {visibleRoads} of {ExpectedTrackedRoads} tracked roads are visible from the overview camera.");
            }

            bool valid = GenerationErrors.Count == 0;
            if (valid)
                Debug.Log($"FloodLens validation passed: {buildings.Length} tracked buildings, " +
                          $"{decorativeCount} decorative structures, and {roads.Length} tracked road segments.");
            return valid;
        }

        private static void AddGenerationError(string message)
        {
            if (!GenerationErrors.Contains(message)) GenerationErrors.Add(message);
        }

        private static void EnsureProjectFolders()
        {
            string[] folders = { "Assets/FloodLens/Scenes", "Assets/FloodLens/Data", MaterialsPath, ThirdPartyPath,
                $"{ThirdPartyPath}/PolyHaven", $"{ThirdPartyPath}/KenneyNature", "Assets/FloodLens/Models", "Assets/FloodLens/Prefabs" };
            foreach (string folder in folders) EnsureFolder(folder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static void RemovePreviouslyGeneratedRoots(Scene scene, GameObject[] candidates)
        {
            var keep = new HashSet<GameObject>(candidates);
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.GetComponent<GeneratedContentMarker>() != null && !keep.Contains(root))
                    Undo.DestroyObjectImmediate(root);
        }

        private static GameObject CreateGeneratedRoot(string name)
        {
            GameObject root = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(root, $"Create {name}");
            root.AddComponent<GeneratedContentMarker>();
            return root;
        }

        private static GameObject CreateChild(string name, Transform parent)
        {
            GameObject child = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(child, $"Create {name}");
            child.transform.SetParent(parent, false);
            return child;
        }

        private static GameObject CreatePrimitive(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            GameObject gameObject = GameObject.CreatePrimitive(type);
            Undo.RegisterCreatedObjectUndo(gameObject, $"Create {name}");
            gameObject.name = name; gameObject.transform.SetParent(parent, false);
            gameObject.transform.localPosition = position; gameObject.transform.localScale = scale;
            gameObject.GetComponent<Renderer>().sharedMaterial = material;
            return gameObject;
        }

        private static void AddSceneToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int index = scenes.FindIndex(item => item.path == ScenePath);
            if (index < 0) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            else scenes[index] = new EditorBuildSettingsScene(ScenePath, true);
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
