using UnityEngine;

public class PenTipCollider : MonoBehaviour
{
    // Record the target area where the pen tip is currently positioned.
    public GameObject currentHoveredTarget = null;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("TargetZone"))
        {
            currentHoveredTarget = other.gameObject;

            if (DrawConnectionManager.Instance != null)
            {
                DrawConnectionManager.Instance.NotifyTargetEntered(other.gameObject);
            }
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("TargetZone") && currentHoveredTarget == other.gameObject)
        {
            if (DrawConnectionManager.Instance != null)
            {
                DrawConnectionManager.Instance.NotifyTargetExited(other.gameObject);
            }

            currentHoveredTarget = null;
        }
    }
}