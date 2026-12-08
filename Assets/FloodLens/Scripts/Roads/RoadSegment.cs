using System;
using UnityEngine;

namespace FloodLens.Roads
{
    public sealed class RoadSegment : MonoBehaviour
    {
        [Header("Identity")]
        [SerializeField] private string roadId;
        [SerializeField] private string roadName;
        [SerializeField] private float groundElevation;

        [Header("Routing Topology")]
        [SerializeField] private string startNodeId;
        [SerializeField] private string endNodeId;
        [SerializeField] private float roadWidth = 4f;
        [SerializeField] private Vector3[] centerline = new Vector3[0];

        [Header("Flood Thresholds")]
        [SerializeField, Min(0f)] private float warningFloodDepth = 0.15f;
        [SerializeField, Min(0f)] private float blockedFloodDepth = 0.30f;

        [Header("Runtime Flood State")]
        [SerializeField] private float currentFloodDepth;
        [SerializeField] private bool isFlooded;
        [SerializeField] private bool isBlocked;

        public string RoadId => roadId;
        public string RoadName => roadName;
        public float GroundElevation => groundElevation;
        public float WarningFloodDepth => warningFloodDepth;
        public float BlockedFloodDepth => blockedFloodDepth;
        public float CurrentFloodDepth => currentFloodDepth;
        public bool IsFlooded => isFlooded;
        public bool IsBlocked => isBlocked;
        public string StartNodeId => startNodeId;
        public string EndNodeId => endNodeId;
        public float RoadWidth => roadWidth;
        public Vector3[] Centerline => centerline;
        public float Length
        {
            get
            {
                float length = 0f;
                for (int index = 1; index < centerline.Length; index++)
                    length += Vector3.Distance(centerline[index - 1], centerline[index]);
                return length;
            }
        }

        public event Action<RoadSegment> StateChanged;

        public void Configure(string id, string displayName, float elevation)
        {
            roadId = id;
            roadName = displayName;
            groundElevation = elevation;
        }

        public void ConfigureRouting(string startId, string endId, float width, Vector3[] worldCenterline)
        {
            startNodeId = startId;
            endNodeId = endId;
            roadWidth = Mathf.Max(1f, width);
            centerline = worldCenterline ?? new Vector3[0];
        }

        public void UpdateFloodState(float waterLevel)
        {
            float nextDepth = Mathf.Max(0f, waterLevel - groundElevation);
            bool nextFlooded = nextDepth >= warningFloodDepth;
            bool nextBlocked = nextDepth >= blockedFloodDepth;

            bool changed = nextFlooded != isFlooded || nextBlocked != isBlocked;
            if (nextFlooded != isFlooded)
            {
                Debug.Log($"Road {roadId} is now {(nextFlooded ? "FLOODED" : "CLEAR")}", this);
            }

            if (nextBlocked != isBlocked)
            {
                Debug.Log($"Road {roadId} is now {(nextBlocked ? "BLOCKED" : "OPEN")}", this);
            }

            currentFloodDepth = nextDepth;
            isFlooded = nextFlooded;
            isBlocked = nextBlocked;
            if (changed) StateChanged?.Invoke(this);
        }

        private void OnValidate()
        {
            warningFloodDepth = Mathf.Max(0f, warningFloodDepth);
            blockedFloodDepth = Mathf.Max(warningFloodDepth, blockedFloodDepth);
        }
    }
}
