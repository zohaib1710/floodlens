using UnityEngine;

namespace FloodLens.City
{
    /// <summary>
    /// Stable, hand-authored recovery layout shared by terrain sampling and scene generation.
    /// Every lot is tied to a road frontage; there is no random or iterative lot placement.
    /// </summary>
    public static class VillageLayout
    {
        public readonly struct LotDefinition
        {
            public readonly int PathIndex;
            public readonly float Distance01;
            public readonly int Side;
            public readonly float Setback;

            public LotDefinition(int pathIndex, float distance01, int side, float setback)
            {
                PathIndex = pathIndex;
                Distance01 = Mathf.Clamp01(distance01);
                Side = side < 0 ? -1 : 1;
                Setback = Mathf.Max(4f, setback);
            }
        }

        // Thirteen sections retain ROAD_001 through ROAD_013. The two bridges retain 014/015.
        public static readonly Vector2[][] LegacyRoadPaths =
        {
            new[] { new Vector2(-88f,-40f), new Vector2(-70f,-34f), new Vector2(-52f,-28f), new Vector2(-34f,-21f), new Vector2(-14f,-15f), new Vector2(6f,-12f), new Vector2(24f,-12f) },
            new[] { new Vector2(-34f,-21f), new Vector2(-45f,-4f), new Vector2(-55f,17f), new Vector2(-64f,39f), new Vector2(-70f,60f) },
            new[] { new Vector2(-14f,-15f), new Vector2(-4f,-38f), new Vector2(18f,-55f) },
            new[] { new Vector2(6f,-12f), new Vector2(12f,6f) }
        };

        // Nine sections become ROAD_016 through ROAD_024.
        public static readonly Vector2[][] ExpandedRoadPaths =
        {
            new[] { new Vector2(6f,-12f), new Vector2(-4f,2f), new Vector2(7f,15f), new Vector2(21f,6f), new Vector2(6f,-12f) },
            new[] { new Vector2(24f,-12f), new Vector2(19f,-31f), new Vector2(8f,-47f) },
            new[] { new Vector2(-55f,17f), new Vector2(-35f,28f), new Vector2(-15f,29f) },
            new[] { new Vector2(12f,6f), new Vector2(24f,24f) }
        };

        // BLDG_001-BLDG_024. The ordering preserves all existing identities and roles.
        public static readonly LotDefinition[] TrackedLots =
        {
            new LotDefinition(5,.10f,-1,9.0f), new LotDefinition(5,.10f, 1,6.0f),
            new LotDefinition(5,.50f,-1,9.0f), new LotDefinition(5,.50f, 1,6.0f),
            new LotDefinition(5,.90f,-1,9.0f), new LotDefinition(5,.90f, 1,6.0f),
            new LotDefinition(2,.50f,-1,9.5f), new LotDefinition(2,.10f, 1,11.0f),
            new LotDefinition(4,.50f, 1,9.0f), new LotDefinition(0,.35f, 1,9.0f),
            new LotDefinition(4,.35f, 1,9.0f), new LotDefinition(0,.55f, 1,9.0f),
            new LotDefinition(4,.70f, 1,9.0f), new LotDefinition(0,.65f,-1,9.0f),
            new LotDefinition(0,.10f,-1,9.0f), new LotDefinition(4,.35f,-1,9.0f),
            new LotDefinition(1,.90f, 1,10.0f), new LotDefinition(6,.50f, 1,10.0f),
            new LotDefinition(1,.50f, 1,10.0f), new LotDefinition(1,.35f,-1,10.0f),
            new LotDefinition(6,.90f, 1,10.0f), new LotDefinition(1,.85f,-1,10.0f),
            new LotDefinition(0,.35f,-1,9.0f), new LotDefinition(2,.80f,-1,9.5f)
        };

        // Twelve restrained scenery structures: four lowland, six central, two hillside.
        public static readonly LotDefinition[] DecorativeLots =
        {
            new LotDefinition(5,.30f,-1,17.0f), new LotDefinition(5,.75f, 1,17.0f),
            new LotDefinition(0,.20f, 1,17.0f), new LotDefinition(0,.45f, 1,17.0f),
            new LotDefinition(4,.65f, 1,17.0f), new LotDefinition(0,.65f, 1,17.0f),
            new LotDefinition(4,.45f, 1,17.0f), new LotDefinition(6,.10f, 1,15.0f),
            new LotDefinition(6,.70f,-1,15.0f), new LotDefinition(2,.40f,-1,19.0f),
            new LotDefinition(1,.70f, 1,21.0f), new LotDefinition(0,.25f,-1,21.0f)
        };

        public static readonly Vector2[] FieldCenters =
        {
            new Vector2(-47f,-72f), new Vector2(-16f,-73f),
            new Vector2(72f,-52f), new Vector2(72f,55f)
        };

        public static readonly Vector2[] FieldSizes =
        {
            new Vector2(20f,10f), new Vector2(22f,10f),
            new Vector2(20f,13f), new Vector2(18f,13f)
        };

        public static readonly Vector2[] TrackedBuildingPositions = BuildPositions(TrackedLots);
        public static readonly Vector2[] DecorativeBuildingPositions = BuildPositions(DecorativeLots);

        public static float RiverCenterX(float worldZ)
        {
            return 38f + Mathf.Sin((worldZ + 10f) * 0.043f) * 3.2f + Mathf.Sin(worldZ * 0.095f) * 0.9f;
        }

        public static Vector2[] GetPath(int pathIndex)
        {
            return pathIndex < LegacyRoadPaths.Length
                ? LegacyRoadPaths[pathIndex]
                : ExpandedRoadPaths[pathIndex - LegacyRoadPaths.Length];
        }

        public static void EvaluateLot(LotDefinition lot, out Vector2 buildingPoint,
            out Vector2 roadPoint, out Vector2 tangent, out Vector2 awayFromRoad)
        {
            EvaluatePath(GetPath(lot.PathIndex), lot.Distance01, out roadPoint, out tangent);
            awayFromRoad = new Vector2(-tangent.y, tangent.x) * lot.Side;
            buildingPoint = roadPoint + awayFromRoad * lot.Setback;
        }

        public static float GetLotYaw(LotDefinition lot)
        {
            EvaluateLot(lot, out _, out _, out _, out Vector2 awayFromRoad);
            return Mathf.Atan2(awayFromRoad.x, awayFromRoad.y) * Mathf.Rad2Deg;
        }

        public static float GetNearestRoadHeading(Vector2 point)
        {
            float bestDistance = float.MaxValue;
            Vector2 bestDirection = Vector2.right;
            EvaluateRoads(LegacyRoadPaths, point, ref bestDistance, ref bestDirection);
            EvaluateRoads(ExpandedRoadPaths, point, ref bestDistance, ref bestDirection);
            return Mathf.Atan2(bestDirection.x, bestDirection.y) * Mathf.Rad2Deg;
        }

        private static Vector2[] BuildPositions(LotDefinition[] lots)
        {
            var positions = new Vector2[lots.Length];
            for (int index = 0; index < lots.Length; index++)
                EvaluateLot(lots[index], out positions[index], out _, out _, out _);
            return positions;
        }

        private static void EvaluatePath(Vector2[] path, float distance01, out Vector2 point, out Vector2 tangent)
        {
            float totalLength = 0f;
            for (int index = 0; index < path.Length - 1; index++)
                totalLength += Vector2.Distance(path[index], path[index + 1]);

            float target = Mathf.Clamp01(distance01) * totalLength;
            float traversed = 0f;
            for (int index = 0; index < path.Length - 1; index++)
            {
                Vector2 segment = path[index + 1] - path[index];
                float length = segment.magnitude;
                if (traversed + length < target)
                {
                    traversed += length;
                    continue;
                }
                float t = length < 0.001f ? 0f : (target - traversed) / length;
                point = Vector2.Lerp(path[index], path[index + 1], t);
                tangent = length < 0.001f ? Vector2.right : segment / length;
                return;
            }
            point = path[path.Length - 1];
            tangent = (path[path.Length - 1] - path[path.Length - 2]).normalized;
        }

        private static void EvaluateRoads(Vector2[][] paths, Vector2 point,
            ref float bestDistance, ref Vector2 bestDirection)
        {
            foreach (Vector2[] path in paths)
            for (int index = 0; index < path.Length - 1; index++)
            {
                Vector2 segment = path[index + 1] - path[index];
                float lengthSquared = segment.sqrMagnitude;
                if (lengthSquared < 0.001f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(point - path[index], segment) / lengthSquared);
                Vector2 nearest = path[index] + segment * t;
                float distance = Vector2.Distance(point, nearest);
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                Vector2 away = point - nearest;
                bestDirection = away.sqrMagnitude > 0.001f
                    ? away.normalized
                    : new Vector2(-segment.y, segment.x).normalized;
            }
        }
    }
}
