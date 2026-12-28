using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerCrosswalkTracker : MonoBehaviour
{
    public GameManager1_2 manager;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("CrosswalkZone"))
        {
            // Left the safe zone and entered the road
            manager.SetPlayerSafe(false);
        }
        else if (other.CompareTag("Checkpoint1"))
        {
            // Reached the traffic light on the opposite side and entered the safe state
            manager.SetPlayerSafe(true);
            manager.SetCheckPointReached(1);
            Debug.Log("安全到达检查点！");
        }
        else if (other.CompareTag("Checkpoint2"))
        {
            // Reached the traffic light on the opposite side and entered the safe state
            manager.SetPlayerSafe(true);
            manager.SetCheckPointReached(2);
            Debug.Log("安全到达检查点！");
        }
        else if (other.CompareTag("TargetZone"))
        {
            manager.GoToNextScene();
        }
    }
}
