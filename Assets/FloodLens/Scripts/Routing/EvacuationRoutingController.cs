using System;
using System.Collections.Generic;
using FloodLens.Buildings;
using FloodLens.Core;
using FloodLens.Flood;
using FloodLens.Risk;
using FloodLens.Roads;
using UnityEngine;

namespace FloodLens.Routing
{
    /// <summary>Deterministic road-graph routing and illustrative three-vehicle rescue simulation.</summary>
    public sealed class EvacuationRoutingController : MonoBehaviour
    {
        [SerializeField] private DigitalTwinManager manager;
        [SerializeField] private Transform generatedCityRoot;
        [SerializeField] private FloodSimulationController simulation;
        [SerializeField, Min(1)] private int vehicleCount = 3;
        [SerializeField, Min(1)] private int vehicleCapacity = 20;
        [SerializeField, Min(0.1f)] private float clearRoadSpeed = 8f;
        [SerializeField, Min(0.1f)] private float floodedRoadSpeed = 4f;

        private readonly List<VehicleRuntime> vehicles = new List<VehicleRuntime>();
        private readonly Dictionary<string, int> remainingOccupants = new Dictionary<string, int>();
        private readonly Dictionary<string, Node> nodes = new Dictionary<string, Node>();
        private readonly List<Edge> edges = new List<Edge>();
        private readonly HashSet<string> assignedBuildings = new HashSet<string>();
        private BuildingTwin rescuePost;
        private float nextDispatchTime;
        private bool graphDirty = true;
        private int evacuatedOccupants;
        private string lastRerouteReason = "Initial graph build";
        private string lastRerouteAtUtc;

        public IReadOnlyList<VehicleRuntime> Vehicles => vehicles;
        public int EvacuatedOccupants => evacuatedOccupants;
        public string LastRerouteReason => lastRerouteReason;
        public string LastRerouteAtUtc => lastRerouteAtUtc;
        public int UnreachableIncidentCount
        {
            get { int count = 0; foreach (VehicleRuntime vehicle in vehicles) if (vehicle.State == RescueVehicleState.Unreachable) count++; return count; }
        }

        public void Configure(DigitalTwinManager twinManager, Transform cityRoot, FloodSimulationController simulationController)
        {
            manager = twinManager;
            generatedCityRoot = cityRoot;
            simulation = simulationController;
        }

        public int GetRemainingOccupants(string buildingId)
        {
            int value;
            return remainingOccupants.TryGetValue(buildingId, out value) ? value : 0;
        }

        private void Start()
        {
            manager.RefreshEntityCache();
            BuildGraph();
            foreach (BuildingTwin building in manager.Buildings)
            {
                remainingOccupants[building.BuildingId] = building.EstimatedOccupants;
                if (building.BuildingType == BuildingType.RescuePost) rescuePost = building;
            }
            if (rescuePost == null)
            {
                Debug.LogError("FloodLens routing: no RescuePost building was generated.", this);
                enabled = false;
                return;
            }
            CreateFleet();
            if (simulation != null) simulation.SimulationReset += ResetOperations;
            nextDispatchTime = Time.unscaledTime + 0.5f;
        }

        private void OnDestroy()
        {
            foreach (Edge edge in edges) if (edge.Road != null) edge.Road.StateChanged -= HandleRoadStateChanged;
            if (simulation != null) simulation.SimulationReset -= ResetOperations;
        }

        private void ResetOperations()
        {
            evacuatedOccupants = 0;
            assignedBuildings.Clear();
            foreach (BuildingTwin building in manager.Buildings) remainingOccupants[building.BuildingId] = building.EstimatedOccupants;
            for (int index = 0; index < vehicles.Count; index++)
            {
                VehicleRuntime vehicle = vehicles[index];
                vehicle.AssignedBuilding = null; vehicle.Passengers = 0; vehicle.SetIdle();
                vehicle.Transform.position = rescuePost.transform.position + new Vector3(index * 1.8f - 1.8f, 0.45f, 0f);
            }
            lastRerouteReason = "Simulation reset"; lastRerouteAtUtc = DateTime.UtcNow.ToString("o");
        }

        private void Update()
        {
            if (graphDirty)
            {
                graphDirty = false;
                RerouteActiveVehicles();
            }
            foreach (VehicleRuntime vehicle in vehicles) UpdateVehicle(vehicle, Time.deltaTime);
            if (Time.unscaledTime >= nextDispatchTime)
            {
                nextDispatchTime = Time.unscaledTime + 0.5f;
                DispatchIdleVehicles();
            }
        }

        private void BuildGraph()
        {
            nodes.Clear(); edges.Clear();
            foreach (RoadSegment road in manager.Roads)
            {
                if (road.Centerline == null || road.Centerline.Length < 2) continue;
                Node start = GetOrCreateNode(road.StartNodeId, road.Centerline[0]);
                Node end = GetOrCreateNode(road.EndNodeId, road.Centerline[road.Centerline.Length - 1]);
                var edge = new Edge { Road = road, A = start, B = end };
                edges.Add(edge); start.Edges.Add(edge); end.Edges.Add(edge);
                road.StateChanged += HandleRoadStateChanged;
            }
        }

        private Node GetOrCreateNode(string id, Vector3 position)
        {
            Node node;
            if (!nodes.TryGetValue(id, out node))
            {
                node = new Node { Id = id, Position = position };
                nodes.Add(id, node);
            }
            return node;
        }

        private void HandleRoadStateChanged(RoadSegment road)
        {
            graphDirty = true;
            lastRerouteReason = road.RoadId + " changed to " + (road.IsBlocked ? "blocked" : road.IsFlooded ? "flooded" : "open");
            lastRerouteAtUtc = DateTime.UtcNow.ToString("o");
        }

        private void CreateFleet()
        {
            for (int index = 0; index < vehicleCount; index++)
            {
                GameObject root = new GameObject("Rescue Vehicle " + (index + 1).ToString("00"));
                root.transform.SetParent(transform, false);
                root.transform.position = rescuePost.transform.position + new Vector3(index * 1.8f - 1.8f, 0.45f, 0f);
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                body.name = "Vehicle Body"; body.transform.SetParent(root.transform, false);
                body.transform.localPosition = new Vector3(0f, 0.35f, 0f); body.transform.localScale = new Vector3(1.4f, 0.7f, 2.5f);
                Destroy(body.GetComponent<Collider>());
                Renderer renderer = body.GetComponent<Renderer>();
                renderer.material.color = new Color(0.90f, 0.16f, 0.10f);
                LineRenderer line = root.AddComponent<LineRenderer>();
                line.material = new Material(Shader.Find("Sprites/Default")); line.widthMultiplier = 0.32f;
                line.positionCount = 0; line.startColor = line.endColor = new Color(0.1f, 0.9f, 1f, 0.95f);
                vehicles.Add(new VehicleRuntime(index + 1, root.transform, line, vehicleCapacity));
            }
        }

        private void DispatchIdleVehicles()
        {
            foreach (VehicleRuntime vehicle in vehicles)
            {
                if (vehicle.State != RescueVehicleState.Idle && vehicle.State != RescueVehicleState.Unreachable) continue;
                BuildingTwin incident = SelectIncident();
                if (incident == null) { if (vehicle.State == RescueVehicleState.Unreachable) vehicle.SetIdle(); continue; }
                assignedBuildings.Add(incident.BuildingId);
                vehicle.AssignedBuilding = incident;
                if (!AssignRoute(vehicle, vehicle.Transform.position, incident.transform.position, RouteLegType.RescueToIncident))
                    vehicle.SetUnreachable("No passable route to " + incident.BuildingId);
            }
        }

        private BuildingTwin SelectIncident()
        {
            BuildingTwin best = null;
            foreach (BuildingTwin building in manager.Buildings)
            {
                if (!building.IsFlooded || GetRemainingOccupants(building.BuildingId) <= 0 || assignedBuildings.Contains(building.BuildingId)) continue;
                if (best == null || ComparePriority(building, best) < 0) best = building;
            }
            return best;
        }

        private static int ComparePriority(BuildingTwin a, BuildingTwin b)
        {
            int result = b.IsCriticalInfrastructure.CompareTo(a.IsCriticalInfrastructure); if (result != 0) return result;
            result = RiskRank(b.CurrentRiskLevel).CompareTo(RiskRank(a.CurrentRiskLevel)); if (result != 0) return result;
            result = b.Vulnerability.CompareTo(a.Vulnerability); if (result != 0) return result;
            result = b.EstimatedOccupants.CompareTo(a.EstimatedOccupants); if (result != 0) return result;
            return string.CompareOrdinal(a.BuildingId, b.BuildingId);
        }

        private static int RiskRank(FloodRiskLevel risk) { return (int)risk; }

        private void UpdateVehicle(VehicleRuntime vehicle, float deltaTime)
        {
            if (vehicle.State == RescueVehicleState.Loading || vehicle.State == RescueVehicleState.Unloading)
            {
                vehicle.WaitRemaining -= deltaTime;
                if (vehicle.WaitRemaining <= 0f)
                {
                    if (vehicle.State == RescueVehicleState.Loading) FinishLoading(vehicle); else FinishUnloading(vehicle);
                }
                return;
            }
            if (vehicle.State != RescueVehicleState.TravellingToIncident && vehicle.State != RescueVehicleState.TravellingToShelter && vehicle.State != RescueVehicleState.Returning) return;
            if (vehicle.PathIndex >= vehicle.Path.Count) { Arrive(vehicle); return; }
            Vector3 target = vehicle.Path[vehicle.PathIndex];
            float speed = PathHasFloodedRoad(vehicle.RoadIds) ? floodedRoadSpeed : clearRoadSpeed;
            vehicle.CurrentSpeed = speed;
            Vector3 next = Vector3.MoveTowards(vehicle.Transform.position, target, speed * deltaTime);
            Vector3 direction = next - vehicle.Transform.position;
            vehicle.Transform.position = next;
            if (direction.sqrMagnitude > 0.001f) vehicle.Transform.rotation = Quaternion.Slerp(vehicle.Transform.rotation, Quaternion.LookRotation(direction), deltaTime * 7f);
            if (Vector3.Distance(next, target) < 0.12f) vehicle.PathIndex++;
            vehicle.Progress = vehicle.Path.Count == 0 ? 0f : Mathf.Clamp01(vehicle.PathIndex / (float)vehicle.Path.Count);
        }

        private bool PathHasFloodedRoad(List<string> roadIds)
        {
            foreach (Edge edge in edges) if (roadIds.Contains(edge.Road.RoadId) && edge.Road.IsFlooded) return true;
            return false;
        }

        private void Arrive(VehicleRuntime vehicle)
        {
            vehicle.CurrentSpeed = 0f;
            if (vehicle.LegType == RouteLegType.RescueToIncident) { vehicle.State = RescueVehicleState.Loading; vehicle.WaitRemaining = 2f; }
            else if (vehicle.LegType == RouteLegType.IncidentToShelter) { vehicle.State = RescueVehicleState.Unloading; vehicle.WaitRemaining = 2f; }
            else vehicle.SetIdle();
        }

        private void FinishLoading(VehicleRuntime vehicle)
        {
            int remaining = GetRemainingOccupants(vehicle.AssignedBuilding.BuildingId);
            vehicle.Passengers = Mathf.Min(vehicle.Capacity, remaining);
            remainingOccupants[vehicle.AssignedBuilding.BuildingId] = remaining - vehicle.Passengers;
            BuildingTwin shelter = SelectNearestSafeShelter(vehicle.Transform.position);
            if (shelter == null || !AssignRoute(vehicle, vehicle.Transform.position, shelter.transform.position, RouteLegType.IncidentToShelter))
                vehicle.SetUnreachable("No safe shelter route");
            else vehicle.DestinationName = shelter.BuildingName;
        }

        private void FinishUnloading(VehicleRuntime vehicle)
        {
            evacuatedOccupants += vehicle.Passengers; vehicle.Passengers = 0;
            if (vehicle.AssignedBuilding != null) assignedBuildings.Remove(vehicle.AssignedBuilding.BuildingId);
            if (vehicle.AssignedBuilding != null && vehicle.AssignedBuilding.IsFlooded && GetRemainingOccupants(vehicle.AssignedBuilding.BuildingId) > 0 &&
                AssignRoute(vehicle, vehicle.Transform.position, vehicle.AssignedBuilding.transform.position, RouteLegType.RescueToIncident)) return;
            vehicle.AssignedBuilding = null;
            if (!AssignRoute(vehicle, vehicle.Transform.position, rescuePost.transform.position, RouteLegType.ReturnToBase)) vehicle.SetIdle();
        }

        private BuildingTwin SelectNearestSafeShelter(Vector3 from)
        {
            BuildingTwin best = null; float bestDistance = float.MaxValue;
            foreach (BuildingTwin building in manager.Buildings)
            {
                if (building.BuildingType != BuildingType.Shelter || building.IsFlooded) continue;
                List<Vector3> path; List<string> ids;
                if (!FindPath(from, building.transform.position, out path, out ids)) continue;
                float distance = PathLength(path);
                if (distance < bestDistance) { bestDistance = distance; best = building; }
            }
            return best;
        }

        private void RerouteActiveVehicles()
        {
            foreach (VehicleRuntime vehicle in vehicles)
            {
                Vector3 destination;
                if (vehicle.State == RescueVehicleState.TravellingToIncident && vehicle.AssignedBuilding != null) destination = vehicle.AssignedBuilding.transform.position;
                else if (vehicle.State == RescueVehicleState.TravellingToShelter)
                {
                    BuildingTwin shelter = SelectNearestSafeShelter(vehicle.Transform.position);
                    if (shelter == null) { vehicle.SetUnreachable("All shelters unreachable"); continue; }
                    destination = shelter.transform.position; vehicle.DestinationName = shelter.BuildingName;
                }
                else if (vehicle.State == RescueVehicleState.Returning) destination = rescuePost.transform.position;
                else continue;
                if (!AssignRoute(vehicle, vehicle.Transform.position, destination, vehicle.LegType)) vehicle.SetUnreachable("Route blocked by flood water");
            }
        }

        private bool AssignRoute(VehicleRuntime vehicle, Vector3 from, Vector3 to, RouteLegType leg)
        {
            List<Vector3> path; List<string> roadIds;
            if (!FindPath(from, to, out path, out roadIds)) return false;
            vehicle.SetRoute(path, roadIds, leg);
            return true;
        }

        private bool FindPath(Vector3 from, Vector3 to, out List<Vector3> points, out List<string> roadIds)
        {
            points = new List<Vector3>(); roadIds = new List<string>();
            Node start = NearestNode(from), goal = NearestNode(to);
            if (start == null || goal == null) return false;
            var open = new List<Node> { start }; var distance = new Dictionary<Node, float>(); var previous = new Dictionary<Node, Edge>();
            distance[start] = 0f;
            while (open.Count > 0)
            {
                Node current = open[0];
                for (int index = 1; index < open.Count; index++) if (distance[open[index]] < distance[current]) current = open[index];
                open.Remove(current); if (current == goal) break;
                foreach (Edge edge in current.Edges)
                {
                    if (edge.Road.IsBlocked) continue;
                    Node next = edge.Other(current);
                    float candidate = distance[current] + Mathf.Max(0.1f, edge.Road.Length) * (edge.Road.IsFlooded ? 6f : 1f);
                    float known; if (distance.TryGetValue(next, out known) && candidate >= known) continue;
                    distance[next] = candidate; previous[next] = edge; if (!open.Contains(next)) open.Add(next);
                }
            }
            if (!distance.ContainsKey(goal)) return false;
            var routeEdges = new List<Edge>(); Node cursor = goal;
            while (cursor != start) { Edge edge = previous[cursor]; routeEdges.Add(edge); cursor = edge.Other(cursor); }
            routeEdges.Reverse(); cursor = start; points.Add(from);
            foreach (Edge edge in routeEdges)
            {
                bool forward = edge.A == cursor;
                Vector3[] line = edge.Road.Centerline;
                if (forward) for (int i = 0; i < line.Length; i++) points.Add(line[i] + Vector3.up * 0.45f);
                else for (int i = line.Length - 1; i >= 0; i--) points.Add(line[i] + Vector3.up * 0.45f);
                roadIds.Add(edge.Road.RoadId); cursor = edge.Other(cursor);
            }
            points.Add(to + Vector3.up * 0.45f); return true;
        }

        private Node NearestNode(Vector3 point)
        {
            Node best = null; float distance = float.MaxValue;
            foreach (Node node in nodes.Values) { float candidate = (node.Position - point).sqrMagnitude; if (candidate < distance) { distance = candidate; best = node; } }
            return best;
        }

        private static float PathLength(List<Vector3> points) { float value = 0f; for (int i = 1; i < points.Count; i++) value += Vector3.Distance(points[i - 1], points[i]); return value; }

        private sealed class Node { public string Id; public Vector3 Position; public readonly List<Edge> Edges = new List<Edge>(); }
        private sealed class Edge { public RoadSegment Road; public Node A; public Node B; public Node Other(Node node) { return node == A ? B : A; } }

        [Serializable]
        public sealed class VehicleRuntime
        {
            public int VehicleNumber { get; private set; }
            public string VehicleId => "RESCUE_" + VehicleNumber.ToString("000");
            public Transform Transform { get; private set; }
            public RescueVehicleState State { get; set; }
            public RouteStatus RouteStatus { get; private set; }
            public RouteLegType LegType { get; private set; }
            public BuildingTwin AssignedBuilding { get; set; }
            public int Capacity { get; private set; }
            public int Passengers { get; set; }
            public float CurrentSpeed { get; set; }
            public float Progress { get; set; }
            public string DestinationName { get; set; }
            public string FailureReason { get; private set; }
            public List<Vector3> Path { get; private set; }
            public List<string> RoadIds { get; private set; }
            public int PathIndex { get; set; }
            public float WaitRemaining { get; set; }
            private readonly LineRenderer line;

            public VehicleRuntime(int number, Transform vehicleTransform, LineRenderer routeLine, int capacity)
            { VehicleNumber = number; Transform = vehicleTransform; line = routeLine; Capacity = capacity; Path = new List<Vector3>(); RoadIds = new List<string>(); State = RescueVehicleState.Idle; DestinationName = "Rescue Post"; }

            public void SetRoute(List<Vector3> path, List<string> ids, RouteLegType leg)
            {
                Path = path; RoadIds = ids; LegType = leg; PathIndex = 1; Progress = 0f; FailureReason = ""; RouteStatus = RouteStatus.Active;
                State = leg == RouteLegType.RescueToIncident ? RescueVehicleState.TravellingToIncident : leg == RouteLegType.IncidentToShelter ? RescueVehicleState.TravellingToShelter : RescueVehicleState.Returning;
                DestinationName = leg == RouteLegType.RescueToIncident && AssignedBuilding != null ? AssignedBuilding.BuildingName : DestinationName;
                line.positionCount = path.Count; line.SetPositions(path.ToArray());
                Color color = leg == RouteLegType.IncidentToShelter ? new Color(0.2f, 1f, 0.35f, 0.95f) : new Color(0.1f, 0.9f, 1f, 0.95f);
                line.startColor = line.endColor = color;
            }
            public void SetIdle() { State = RescueVehicleState.Idle; RouteStatus = RouteStatus.None; CurrentSpeed = 0f; Progress = 0f; line.positionCount = 0; FailureReason = ""; }
            public void SetUnreachable(string reason) { State = RescueVehicleState.Unreachable; RouteStatus = RouteStatus.Unreachable; FailureReason = reason; CurrentSpeed = 0f; line.positionCount = 0; }
        }
    }
}
