using UnityEngine;

namespace PathSystem
{
    /// <summary>
    /// Path System - additional system for nodes (node boost, manual turn value...).
    /// Written by Matej Vanco in 2020, last update in July 2022
    /// </summary>
    [AddComponentMenu("Matej Vanco/Path System/PathSystem_Node")]
    public class PathSystem_Node : MonoBehaviour
    {
        [Space(10)]
        public float NodeBoost = 0;
        [Tooltip("Less number - Left Direction Turn, Higher number - Right Direction Turn")]
        [Range(-2,2)]
        public float NodeTurnValue = 0.0f;
        [Space]
        public UnityEngine.Events.UnityEvent NodeEvent;
        [Space]
        public bool enableGizmos = true;

        private void OnDrawGizmos()
        {
            if (!enableGizmos)
                return;
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position, transform.localScale.magnitude);
        }
    }
}
