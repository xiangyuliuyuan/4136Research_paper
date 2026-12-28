using UnityEngine;

public class HUD_Follower : MonoBehaviour
{
    [Header("追踪目标 (通常是主摄像机)")]
    public Transform targetCamera;

    [Header("跟随参数配置")]
    [Tooltip("UI 距离眼睛有多远 (米)")]
    public float distance = 1.0f;
    
    [Tooltip("UI 在垂直方向上的偏移量 (正数偏上，负数偏下)")]
    public float heightOffset = -0.2f;

    [Tooltip("位置跟随的平滑度 (数值越小，跟随越丝滑，延迟感越强)")]
    public float followSpeed = 5.0f;
    
    [Tooltip("旋转跟随的平滑度")]
    public float rotationSpeed = 5.0f;

    private void Start()
    {
        // If no camera is manually assigned, automatically find the main camera
        if (targetCamera == null && Camera.main != null)
        {
            targetCamera = Camera.main.transform;
        }
    }

    private void LateUpdate()
    {
        if (targetCamera == null) return;

        // 1. Compute the target position: distance meters in front of the camera, plus the height offset
        Vector3 targetPosition = targetCamera.position + (targetCamera.forward * distance);
        targetPosition.y += heightOffset; // Apply the height offset, e.g. keep the prompt slightly lower so it doesn't block the central view

        // 2. Smooth movement: use Lerp to let the UI drift toward the target position
        transform.position = Vector3.Lerp(transform.position, targetPosition, Time.deltaTime * followSpeed);

        // 3. Compute the target orientation: keep the UI always facing the camera
        Vector3 targetDirection = transform.position - targetCamera.position;
        if (targetDirection != Vector3.zero)
        {
            Quaternion targetRotation = Quaternion.LookRotation(targetDirection);

            // 4. Smooth rotation: use Slerp to let the UI turn to face the player
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * rotationSpeed);
        }
    }
}