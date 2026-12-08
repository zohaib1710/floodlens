using UnityEngine;

namespace FloodLens.Routing
{
    public sealed class RoutingAnchor : MonoBehaviour
    {
        [SerializeField] private string nodeId;
        public string NodeId => nodeId;
        public void Configure(string value) { nodeId = value; }
    }
}
