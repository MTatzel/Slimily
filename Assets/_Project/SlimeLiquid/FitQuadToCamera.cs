using UnityEngine;

[ExecuteAlways]
[DefaultExecutionOrder(100)]
public class FitQuadToCamera : MonoBehaviour
{
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Camera metaballCamera;

    private void LateUpdate()
    {
        if (targetCamera == null) targetCamera = GetComponentInParent<Camera>();
        if (targetCamera == null || !targetCamera.orthographic) return;

        float height = targetCamera.orthographicSize * 2f;
        float width = height * targetCamera.aspect;
        transform.localScale = new Vector3(width, height, 1f);

        if (metaballCamera != null)
            metaballCamera.orthographicSize = targetCamera.orthographicSize;
    }
}