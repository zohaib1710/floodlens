using UnityEngine;

namespace FloodLens.Flood
{
    public sealed class FloodWaterVisualizer : MonoBehaviour
    {
        [SerializeField] private FloodSimulationController simulationController;
        [SerializeField] private Transform floodWaterTransform;
        [SerializeField] private float verticalOffset;
        [SerializeField, Min(0f)] private float smoothingSpeed = 3f;

        public void Configure(
            FloodSimulationController simulation,
            Transform waterTransform,
            float offset = 0f)
        {
            simulationController = simulation;
            floodWaterTransform = waterTransform;
            verticalOffset = offset;
        }

        private void Start()
        {
            if (simulationController == null || floodWaterTransform == null)
            {
                Debug.LogError("FloodLens water visualizer requires a simulation controller and water Transform.", this);
                enabled = false;
                return;
            }

            SetHeight(simulationController.CurrentWaterLevel, true);
        }

        private void Update()
        {
            SetHeight(simulationController.CurrentWaterLevel, false);
        }

        private void SetHeight(float waterLevel, bool immediate)
        {
            Vector3 position = floodWaterTransform.position;
            float targetY = waterLevel + verticalOffset;
            position.y = immediate
                ? targetY
                : Mathf.Lerp(position.y, targetY, 1f - Mathf.Exp(-smoothingSpeed * Time.deltaTime));
            floodWaterTransform.position = position;
        }
    }
}
