using UnityEngine;

namespace FloodLens.City
{
    public static class ProceduralElevation
    {
        public static float SampleWorldHeight(FloodLensEnvironmentDefinition definition, float worldX, float worldZ)
        {
            float height = SampleRoadGradedHeight(definition, worldX, worldZ);
            height = ApplyBuildingPads(definition, worldX, worldZ, height, VillageLayout.TrackedBuildingPositions, 4.8f);
            height = ApplyBuildingPads(definition, worldX, worldZ, height, VillageLayout.DecorativeBuildingPositions, 3.7f);
            return Mathf.Clamp(height, 0f, definition.TerrainHeight - 0.05f);
        }

        private static float SampleGeographicHeight(FloodLensEnvironmentDefinition definition, float worldX, float worldZ)
        {
            float halfSize = definition.TerrainSize * 0.5f;
            float westRise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, -78f, worldX));
            float height = 1.35f + westRise * 4.65f;

            float northRise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(20f, 88f, worldZ));
            height += northRise * (0.35f + westRise * 0.9f);
            float ridgeDistance = new Vector2((worldX + 63f) / 34f, (worldZ - 48f) / 46f).sqrMagnitude;
            height += Mathf.Exp(-ridgeDistance * 1.45f) * 1.15f;

            float seedOffset = definition.Seed * 0.0137f;
            float broadNoise = Mathf.PerlinNoise(
                (worldX + halfSize) * 0.014f + seedOffset,
                (worldZ + halfSize) * 0.014f + seedOffset * 0.73f);
            float detailNoise = Mathf.PerlinNoise(
                (worldX + halfSize) * 0.043f + seedOffset * 1.31f,
                (worldZ + halfSize) * 0.043f + seedOffset * 0.41f);
            height += (broadNoise - 0.5f) * 0.38f + (detailNoise - 0.5f) * 0.10f;

            float edgeDistance = Mathf.Max(Mathf.Abs(worldX), Mathf.Abs(worldZ));
            height += Mathf.SmoothStep(0f, 0.55f, Mathf.InverseLerp(78f, halfSize, edgeDistance));

            float riverCenter = VillageLayout.RiverCenterX(worldZ);
            float riverDistance = Mathf.Abs(worldX - riverCenter);
            float riverBlend = 1f - Mathf.SmoothStep(definition.RiverWidth * 0.42f,
                definition.RiverWidth * 1.7f, riverDistance);
            float riverBed = definition.RiverBedElevation + 0.08f * Mathf.Sin(worldZ * 0.055f);
            height = Mathf.Lerp(height, riverBed, riverBlend);

            float channelDistance = Mathf.Min(Mathf.Abs(worldZ - 27f), Mathf.Abs(worldZ + 27f));
            float channelBlend = (1f - Mathf.SmoothStep(0.6f, 3.2f, channelDistance)) *
                                 Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(18f, riverCenter, worldX));
            float channelTarget = Mathf.Lerp(2.15f, riverBed,
                Mathf.InverseLerp(18f, riverCenter, worldX));
            return Mathf.Lerp(height, channelTarget, channelBlend * 0.82f);
        }

        private static float SampleRoadGradedHeight(FloodLensEnvironmentDefinition definition, float worldX, float worldZ)
        {
            float height = SampleGeographicHeight(definition, worldX, worldZ);
            Vector2 point = new Vector2(worldX, worldZ);
            height = GradeRoadPaths(definition, point, height, VillageLayout.LegacyRoadPaths);
            height = GradeRoadPaths(definition, point, height, VillageLayout.ExpandedRoadPaths);
            return height;
        }

        private static float GradeRoadPaths(FloodLensEnvironmentDefinition definition, Vector2 point, float height, Vector2[][] paths)
        {
            foreach (Vector2[] path in paths)
            for (int index = 0; index < path.Length - 1; index++)
            {
                Vector2 start = path[index];
                Vector2 end = path[index + 1];
                Vector2 segment = end - start;
                float lengthSquared = segment.sqrMagnitude;
                if (lengthSquared < 0.001f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(point - start, segment) / lengthSquared);
                Vector2 nearest = start + segment * t;
                float distance = Vector2.Distance(point, nearest);
                if (distance >= 4.8f) continue;
                float target = Mathf.Lerp(SampleGeographicHeight(definition, start.x, start.y),
                    SampleGeographicHeight(definition, end.x, end.y), t);
                float blend = 1f - Mathf.SmoothStep(2.1f, 4.8f, distance);
                height = Mathf.Lerp(height, target, blend * 0.82f);
            }
            return height;
        }

        private static float ApplyBuildingPads(FloodLensEnvironmentDefinition definition, float worldX, float worldZ,
            float height, Vector2[] positions, float radius)
        {
            Vector2 point = new Vector2(worldX, worldZ);
            foreach (Vector2 position in positions)
            {
                float distance = Vector2.Distance(point, position);
                if (distance >= radius) continue;
                float target = SampleRoadGradedHeight(definition, position.x, position.y);
                float blend = 1f - Mathf.SmoothStep(radius * 0.55f, radius, distance);
                height = Mathf.Lerp(height, target, blend * 0.94f);
            }
            return height;
        }

        public static float SampleNormalizedHeight(FloodLensEnvironmentDefinition definition, float worldX, float worldZ)
        {
            return SampleWorldHeight(definition, worldX, worldZ) / definition.TerrainHeight;
        }
    }
}
