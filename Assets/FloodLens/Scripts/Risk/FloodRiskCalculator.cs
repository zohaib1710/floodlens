using UnityEngine;

namespace FloodLens.Risk
{
    public sealed class FloodRiskCalculator : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float lowThreshold = 0f;
        [SerializeField, Min(0f)] private float moderateThreshold = 0.25f;
        [SerializeField, Min(0f)] private float highThreshold = 0.5f;
        [SerializeField, Min(0f)] private float criticalThreshold = 1f;

        public FloodRiskLevel Evaluate(float floodDepth)
        {
            if (floodDepth <= lowThreshold) return FloodRiskLevel.Safe;
            if (floodDepth <= moderateThreshold) return FloodRiskLevel.Low;
            if (floodDepth <= highThreshold) return FloodRiskLevel.Moderate;
            if (floodDepth <= criticalThreshold) return FloodRiskLevel.High;
            return FloodRiskLevel.Critical;
        }

        private void OnValidate()
        {
            lowThreshold = Mathf.Max(0f, lowThreshold);
            moderateThreshold = Mathf.Max(lowThreshold, moderateThreshold);
            highThreshold = Mathf.Max(moderateThreshold, highThreshold);
            criticalThreshold = Mathf.Max(highThreshold, criticalThreshold);
        }
    }
}
