using UnityEngine;

public class PigeonMover : MonoBehaviour
{
    [Header("移动设置")]
    [Tooltip("鸽子的移动速度")]
    public float moveSpeed = 4.0f;
    
    [Tooltip("移动方向 (默认向右)")]
    public Vector3 moveDirection = Vector3.right;

    [Tooltip("当鸽子的 X 坐标超过这个值时，自动销毁")]
    public float destroyXBoundary = 15.0f;

    void Update()
    {
        // Move at a constant speed and in a constant direction.
        transform.position += moveDirection * moveSpeed * Time.deltaTime;

        // Check if it has run off the edge of the screen
// Assuming the pigeon is running to the right (X increases), destroy itself if it crosses the boundary
        if (transform.position.x > destroyXBoundary)
        {
            Destroy(gameObject);
        }
    }
}