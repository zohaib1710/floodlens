using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FloodLens.Buildings;
using FloodLens.City;
using FloodLens.Core;
using FloodLens.Flood;
using FloodLens.Risk;
using FloodLens.Roads;
using FloodLens.Routing;
using UnityEngine;

namespace FloodLens.Integration
{
    /// <summary>
    /// Dependency-free, same-machine bridge for the Streamlit dashboard.
    /// Unity remains authoritative: snapshots flow out and commands are applied on the main thread.
    /// </summary>
    public sealed class FloodLensRealtimeBridge : MonoBehaviour
    {
        private const string DataDirectoryVariable = "FLOODLENS_DATA_DIR";
        private const float PublishIntervalSeconds = 0.25f;
        private const int ProcessedCommandLimit = 256;

        [SerializeField] private FloodSimulationController simulation;
        [SerializeField] private FloodScenarioController scenario;
        [SerializeField] private DigitalTwinManager manager;
        [SerializeField] private TerrainRiskOverlayController riskOverlay;
        [SerializeField] private Transform generatedCityRoot;
        [SerializeField] private EvacuationRoutingController routing;

        private readonly HashSet<string> processedCommandIds = new HashSet<string>();
        private readonly Queue<string> processedCommandOrder = new Queue<string>();
        private readonly UTF8Encoding utf8WithoutBom = new UTF8Encoding(false);
        private string dataDirectory;
        private string commandDirectory;
        private string failedCommandDirectory;
        private string runId;
        private long sequence;
        private float nextPublishTime;
        private bool bridgeErrorReported;

        public string DataDirectory => dataDirectory;

        public void Configure(FloodSimulationController simulationController,
            FloodScenarioController scenarioController, DigitalTwinManager digitalTwinManager,
            TerrainRiskOverlayController overlayController, Transform cityRoot,
            EvacuationRoutingController routingController)
        {
            simulation = simulationController;
            scenario = scenarioController;
            manager = digitalTwinManager;
            riskOverlay = overlayController;
            generatedCityRoot = cityRoot;
            routing = routingController;
        }

        private void Start()
        {
            runId = Guid.NewGuid().ToString("N");
            dataDirectory = ResolveDataDirectory();
            commandDirectory = Path.Combine(dataDirectory, "commands");
            failedCommandDirectory = Path.Combine(dataDirectory, "failed");

            try
            {
                Directory.CreateDirectory(dataDirectory);
                Directory.CreateDirectory(commandDirectory);
                Directory.CreateDirectory(failedCommandDirectory);
                manager?.RefreshEntityCache();
                PublishSnapshot();
                Debug.Log($"FloodLens realtime dashboard bridge: {dataDirectory}", this);
            }
            catch (Exception exception)
            {
                ReportBridgeError("initialize", exception);
            }
        }

        private void Update()
        {
            if (string.IsNullOrEmpty(dataDirectory)) return;

            ProcessCommands();
            if (Time.unscaledTime < nextPublishTime) return;
            nextPublishTime = Time.unscaledTime + PublishIntervalSeconds;
            PublishSnapshot();
        }

        private static string ResolveDataDirectory()
        {
            string configured = Environment.GetEnvironmentVariable(DataDirectoryVariable);
            if (!string.IsNullOrWhiteSpace(configured)) return Path.GetFullPath(configured);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(local, "FloodLens", "Realtime");
        }

        private void PublishSnapshot()
        {
            if (simulation == null || scenario == null || manager == null) return;

            try
            {
                DashboardSnapshot snapshot = BuildSnapshot();
                WriteAtomically(Path.Combine(dataDirectory, "snapshot.json"), JsonUtility.ToJson(snapshot));
                bridgeErrorReported = false;
            }
            catch (Exception exception)
            {
                ReportBridgeError("publish snapshot", exception);
            }
        }

        private DashboardSnapshot BuildSnapshot()
        {
            var buildingRecords = new List<BuildingRecord>(manager.BuildingCount);
            var roadRecords = new List<RoadRecord>(manager.RoadCount);
            int affectedOccupants = 0;
            int criticalFacilities = 0;
            int floodedCriticalFacilities = 0;
            int floodedRoads = 0;
            int safe = 0, low = 0, moderate = 0, high = 0, critical = 0;

            foreach (BuildingTwin building in manager.Buildings)
            {
                Vector3 position = building.transform.position;
                buildingRecords.Add(new BuildingRecord
                {
                    id = building.BuildingId,
                    name = building.BuildingName,
                    type = building.BuildingType.ToString(),
                    construction = building.ConstructionType.ToString(),
                    x = position.x,
                    z = position.z,
                    groundElevation = building.GroundElevation,
                    floorElevation = building.FloorElevation,
                    foundationHeight = building.FoundationHeight,
                    occupants = building.EstimatedOccupants,
                    remainingOccupants = routing == null ? building.EstimatedOccupants : routing.GetRemainingOccupants(building.BuildingId),
                    criticalInfrastructure = building.IsCriticalInfrastructure,
                    vulnerability = building.Vulnerability,
                    floodDepth = building.CurrentFloodDepth,
                    risk = building.CurrentRiskLevel.ToString(),
                    flooded = building.IsFlooded
                });

                if (building.IsFlooded) affectedOccupants += building.EstimatedOccupants;
                if (building.IsCriticalInfrastructure)
                {
                    criticalFacilities++;
                    if (building.IsFlooded) floodedCriticalFacilities++;
                }
                switch (building.CurrentRiskLevel)
                {
                    case FloodRiskLevel.Low: low++; break;
                    case FloodRiskLevel.Moderate: moderate++; break;
                    case FloodRiskLevel.High: high++; break;
                    case FloodRiskLevel.Critical: critical++; break;
                    default: safe++; break;
                }
            }

            foreach (RoadSegment road in manager.Roads)
            {
                Vector3 position = GetRoadPosition(road);
                roadRecords.Add(new RoadRecord
                {
                    id = road.RoadId,
                    name = road.RoadName,
                    x = position.x,
                    z = position.z,
                    groundElevation = road.GroundElevation,
                    warningDepth = road.WarningFloodDepth,
                    blockedDepth = road.BlockedFloodDepth,
                    floodDepth = road.CurrentFloodDepth,
                    flooded = road.IsFlooded,
                    blocked = road.IsBlocked,
                    startNodeId = road.StartNodeId,
                    endNodeId = road.EndNodeId,
                    width = road.RoadWidth,
                    centerline = ConvertPoints(road.Centerline)
                });
                if (road.IsFlooded) floodedRoads++;
            }

            TerrainRegionMarker[] markers = generatedCityRoot == null
                ? new TerrainRegionMarker[0]
                : generatedCityRoot.GetComponentsInChildren<TerrainRegionMarker>(true);
            var regionRecords = new TerrainRegionRecord[markers.Length];
            for (int index = 0; index < markers.Length; index++)
            {
                TerrainRegionMarker marker = markers[index];
                Vector3 position = marker.transform.position;
                regionRecords[index] = new TerrainRegionRecord
                {
                    name = marker.name,
                    type = marker.RegionType.ToString(),
                    x = position.x,
                    z = position.z,
                    minimumElevation = marker.MinimumElevation,
                    maximumElevation = marker.MaximumElevation
                };
            }

            return new DashboardSnapshot
            {
                schemaVersion = 2,
                runId = runId,
                sequence = ++sequence,
                capturedAtUtc = DateTime.UtcNow.ToString("o"),
                unityTimeSeconds = Time.unscaledTime,
                simulation = new SimulationRecord
                {
                    running = simulation.IsRunning,
                    rainfallMmPerHour = simulation.RainfallIntensity,
                    drainageRate = simulation.DrainageRate,
                    riverLevel = simulation.RiverLevel,
                    waterLevel = simulation.CurrentWaterLevel
                },
                scenario = new ScenarioRecord
                {
                    phase = scenario.CurrentPhase.ToString(),
                    progress = scenario.NormalizedProgress,
                    elapsedSeconds = scenario.ElapsedTime,
                    running = scenario.IsRunning,
                    paused = scenario.IsPaused
                },
                overlayVisible = riskOverlay != null && riskOverlay.IsVisible,
                summary = new SummaryRecord
                {
                    buildingCount = manager.BuildingCount,
                    floodedBuildings = manager.FloodedBuildingCount,
                    affectedOccupants = affectedOccupants,
                    criticalFacilities = criticalFacilities,
                    floodedCriticalFacilities = floodedCriticalFacilities,
                    roadCount = manager.RoadCount,
                    floodedRoads = floodedRoads,
                    blockedRoads = manager.BlockedRoadCount,
                    safeRisk = safe,
                    lowRisk = low,
                    moderateRisk = moderate,
                    highRisk = high,
                    criticalRisk = critical
                },
                buildings = buildingRecords.ToArray(),
                roads = roadRecords.ToArray(),
                terrainRegions = regionRecords,
                rescue = BuildRescueRecord()
            };
        }

        private RescueRecord BuildRescueRecord()
        {
            if (routing == null) return new RescueRecord { vehicles = new VehicleRecord[0] };
            var records = new List<VehicleRecord>();
            foreach (EvacuationRoutingController.VehicleRuntime vehicle in routing.Vehicles)
            {
                Vector3 position = vehicle.Transform.position;
                records.Add(new VehicleRecord
                {
                    id = vehicle.VehicleId,
                    state = vehicle.State.ToString(),
                    routeStatus = vehicle.RouteStatus.ToString(),
                    leg = vehicle.LegType.ToString(),
                    x = position.x,
                    z = position.z,
                    speed = vehicle.CurrentSpeed,
                    capacity = vehicle.Capacity,
                    passengers = vehicle.Passengers,
                    assignedBuildingId = vehicle.AssignedBuilding == null ? "" : vehicle.AssignedBuilding.BuildingId,
                    destination = vehicle.DestinationName,
                    progress = vehicle.Progress,
                    failureReason = vehicle.FailureReason,
                    route = ConvertPoints(vehicle.Path.ToArray()),
                    roadIds = vehicle.RoadIds.ToArray()
                });
            }
            return new RescueRecord
            {
                evacuatedOccupants = routing.EvacuatedOccupants,
                unreachableIncidents = routing.UnreachableIncidentCount,
                lastRerouteReason = routing.LastRerouteReason,
                lastRerouteAtUtc = routing.LastRerouteAtUtc,
                vehicles = records.ToArray()
            };
        }

        private static PointRecord[] ConvertPoints(Vector3[] points)
        {
            if (points == null) return new PointRecord[0];
            var result = new PointRecord[points.Length];
            for (int index = 0; index < points.Length; index++)
                result[index] = new PointRecord { x = points[index].x, y = points[index].y, z = points[index].z };
            return result;
        }

        private static Vector3 GetRoadPosition(RoadSegment road)
        {
            Renderer[] renderers = road.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return road.transform.position;
            Bounds bounds = renderers[0].bounds;
            for (int index = 1; index < renderers.Length; index++) bounds.Encapsulate(renderers[index].bounds);
            return bounds.center;
        }

        private void ProcessCommands()
        {
            try
            {
                string[] files = Directory.GetFiles(commandDirectory, "*.json");
                Array.Sort(files, StringComparer.Ordinal);
                foreach (string file in files) ProcessCommandFile(file);
            }
            catch (Exception exception)
            {
                ReportBridgeError("process commands", exception);
            }
        }

        private void ProcessCommandFile(string path)
        {
            DashboardCommand command = null;
            try
            {
                command = JsonUtility.FromJson<DashboardCommand>(File.ReadAllText(path));
                if (command == null || string.IsNullOrWhiteSpace(command.commandId) || string.IsNullOrWhiteSpace(command.type))
                    throw new InvalidDataException("Command requires commandId and type.");

                if (processedCommandIds.Contains(command.commandId))
                {
                    File.Delete(path);
                    return;
                }

                string message = ApplyCommand(command);
                RememberCommand(command.commandId);
                WriteAcknowledgement(command.commandId, true, message);
                File.Delete(path);
            }
            catch (Exception exception)
            {
                string commandId = command == null || string.IsNullOrWhiteSpace(command.commandId)
                    ? Path.GetFileNameWithoutExtension(path)
                    : command.commandId;
                WriteAcknowledgement(commandId, false, exception.Message);
                QuarantineCommand(path);
            }
        }

        private string ApplyCommand(DashboardCommand command)
        {
            switch (command.type.Trim().ToLowerInvariant())
            {
                case "start_scenario":
                    scenario.StartScenario();
                    return "Staged flood scenario started.";
                case "toggle_pause":
                    if (scenario.IsRunning) scenario.TogglePause();
                    else if (simulation.IsRunning) simulation.PauseSimulation();
                    else simulation.StartSimulation();
                    return "Pause state toggled.";
                case "reset":
                    scenario.ResetScenario();
                    return "Simulation reset.";
                case "set_overlay":
                    riskOverlay?.SetVisible(command.boolValue);
                    return $"Risk overlay {(command.boolValue ? "enabled" : "disabled")}.";
                case "apply_manual_inputs":
                    scenario.ResetScenario();
                    simulation.SetRainfall(command.rainfall);
                    simulation.SetDrainage(command.drainage);
                    simulation.SetRiverLevel(command.riverLevel);
                    simulation.StartSimulation();
                    return "Manual environmental inputs applied.";
                default:
                    throw new InvalidDataException($"Unsupported command type '{command.type}'.");
            }
        }

        private void RememberCommand(string commandId)
        {
            processedCommandIds.Add(commandId);
            processedCommandOrder.Enqueue(commandId);
            while (processedCommandOrder.Count > ProcessedCommandLimit)
                processedCommandIds.Remove(processedCommandOrder.Dequeue());
        }

        private void WriteAcknowledgement(string commandId, bool success, string message)
        {
            var acknowledgement = new CommandAcknowledgement
            {
                commandId = commandId,
                success = success,
                message = message,
                processedAtUtc = DateTime.UtcNow.ToString("o")
            };
            WriteAtomically(Path.Combine(dataDirectory, "acknowledgement.json"), JsonUtility.ToJson(acknowledgement));
        }

        private void QuarantineCommand(string path)
        {
            if (!File.Exists(path)) return;
            string destination = Path.Combine(failedCommandDirectory,
                Path.GetFileNameWithoutExtension(path) + "_" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".json");
            File.Move(path, destination);
        }

        private void WriteAtomically(string destination, string contents)
        {
            string temporary = destination + ".tmp";
            File.WriteAllText(temporary, contents, utf8WithoutBom);
            if (!File.Exists(destination))
            {
                File.Move(temporary, destination);
                return;
            }

            try
            {
                File.Replace(temporary, destination, null);
            }
            catch (PlatformNotSupportedException)
            {
                File.Copy(temporary, destination, true);
                File.Delete(temporary);
            }
            catch (IOException)
            {
                File.Copy(temporary, destination, true);
                File.Delete(temporary);
            }
        }

        private void ReportBridgeError(string operation, Exception exception)
        {
            if (bridgeErrorReported) return;
            bridgeErrorReported = true;
            Debug.LogError($"FloodLens dashboard bridge could not {operation}: {exception.Message}", this);
        }

        [Serializable] private sealed class DashboardSnapshot
        {
            public int schemaVersion;
            public string runId;
            public long sequence;
            public string capturedAtUtc;
            public float unityTimeSeconds;
            public SimulationRecord simulation;
            public ScenarioRecord scenario;
            public bool overlayVisible;
            public SummaryRecord summary;
            public BuildingRecord[] buildings;
            public RoadRecord[] roads;
            public TerrainRegionRecord[] terrainRegions;
            public RescueRecord rescue;
        }

        [Serializable] private sealed class SimulationRecord
        {
            public bool running;
            public float rainfallMmPerHour;
            public float drainageRate;
            public float riverLevel;
            public float waterLevel;
        }

        [Serializable] private sealed class ScenarioRecord
        {
            public string phase;
            public float progress;
            public float elapsedSeconds;
            public bool running;
            public bool paused;
        }

        [Serializable] private sealed class SummaryRecord
        {
            public int buildingCount;
            public int floodedBuildings;
            public int affectedOccupants;
            public int criticalFacilities;
            public int floodedCriticalFacilities;
            public int roadCount;
            public int floodedRoads;
            public int blockedRoads;
            public int safeRisk;
            public int lowRisk;
            public int moderateRisk;
            public int highRisk;
            public int criticalRisk;
        }

        [Serializable] private sealed class BuildingRecord
        {
            public string id;
            public string name;
            public string type;
            public string construction;
            public float x;
            public float z;
            public float groundElevation;
            public float floorElevation;
            public float foundationHeight;
            public int occupants;
            public int remainingOccupants;
            public bool criticalInfrastructure;
            public float vulnerability;
            public float floodDepth;
            public string risk;
            public bool flooded;
        }

        [Serializable] private sealed class RoadRecord
        {
            public string id;
            public string name;
            public float x;
            public float z;
            public float groundElevation;
            public float warningDepth;
            public float blockedDepth;
            public float floodDepth;
            public bool flooded;
            public bool blocked;
            public string startNodeId;
            public string endNodeId;
            public float width;
            public PointRecord[] centerline;
        }

        [Serializable] private sealed class PointRecord { public float x; public float y; public float z; }

        [Serializable] private sealed class RescueRecord
        {
            public int evacuatedOccupants;
            public int unreachableIncidents;
            public string lastRerouteReason;
            public string lastRerouteAtUtc;
            public VehicleRecord[] vehicles;
        }

        [Serializable] private sealed class VehicleRecord
        {
            public string id;
            public string state;
            public string routeStatus;
            public string leg;
            public float x;
            public float z;
            public float speed;
            public int capacity;
            public int passengers;
            public string assignedBuildingId;
            public string destination;
            public float progress;
            public string failureReason;
            public PointRecord[] route;
            public string[] roadIds;
        }

        [Serializable] private sealed class TerrainRegionRecord
        {
            public string name;
            public string type;
            public float x;
            public float z;
            public float minimumElevation;
            public float maximumElevation;
        }

        [Serializable] private sealed class DashboardCommand
        {
            public string commandId;
            public string type;
            public string createdAtUtc;
            public bool boolValue;
            public float rainfall;
            public float drainage;
            public float riverLevel;
        }

        [Serializable] private sealed class CommandAcknowledgement
        {
            public string commandId;
            public bool success;
            public string message;
            public string processedAtUtc;
        }
    }
}
