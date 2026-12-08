using UnityEngine;

namespace FloodLens.City
{
    public sealed class OverviewCameraController : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float movementSpeed = 20f;
        [SerializeField, Min(0f)] private float lookSensitivity = 2f;
        [SerializeField, Min(0f)] private float zoomSpeed = 80f;
        [SerializeField] private Vector2 horizontalLimits = new Vector2(-115f, 115f);
        [SerializeField] private Vector2 heightLimits = new Vector2(10f, 130f);

        private void Update()
        {
            float horizontal = Input.GetAxisRaw("Horizontal");
            float vertical = Input.GetAxisRaw("Vertical");
            Vector3 planarForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 movement = (transform.right * horizontal + planarForward * vertical) * movementSpeed * Time.deltaTime;
            transform.position += movement;

            float scroll = Input.mouseScrollDelta.y;
            transform.position += transform.forward * scroll * zoomSpeed * Time.deltaTime;

            if (Input.GetMouseButton(1))
            {
                float yaw = Input.GetAxis("Mouse X") * lookSensitivity;
                float pitch = -Input.GetAxis("Mouse Y") * lookSensitivity;
                transform.Rotate(Vector3.up, yaw, Space.World);
                transform.Rotate(Vector3.right, pitch, Space.Self);
            }

            Vector3 position = transform.position;
            position.x = Mathf.Clamp(position.x, horizontalLimits.x, horizontalLimits.y);
            position.z = Mathf.Clamp(position.z, horizontalLimits.x, horizontalLimits.y);
            position.y = Mathf.Clamp(position.y, heightLimits.x, heightLimits.y);
            transform.position = position;
        }
    }
}
