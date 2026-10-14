using UnityEngine;

namespace MiniGameKit
{
    /// <summary>
    /// 通用 2D 正交跟随相机：平滑跟随一个目标 Transform，可选缩放到指定正交尺寸。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraFollow : MonoBehaviour
    {
        [Header("跟随")]
        [Tooltip("跟随目标（为空则相机不动）")]
        public Transform target;

        [Tooltip("位置平滑时间，越小越跟手")]
        public float smoothTime = 0.14f;

        [Tooltip("相机固定 Z（2D 一般为 -10）")]
        public float cameraZ = -10f;

        [Tooltip("跟随时的额外偏移")]
        public Vector2 offset = Vector2.zero;

        [Header("缩放（正交尺寸）")]
        public float minSize = 4f;
        public float maxSize = 12f;

        [Tooltip("缩放插值速度")]
        public float zoomLerpSpeed = 2.6f;

        private Camera cam;
        private Vector3 velocity;
        private float desiredSize;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            cam.orthographic = true;
            desiredSize = Mathf.Clamp(cam.orthographicSize, minSize, maxSize);
        }

        /// <summary>设置跟随目标，snap=true 时立即对齐（不平滑）。</summary>
        public void SetTarget(Transform followTarget, bool snap = true)
        {
            target = followTarget;
            if (snap && target != null)
            {
                transform.position = new Vector3(target.position.x + offset.x, target.position.y + offset.y, cameraZ);
                velocity = Vector3.zero;
            }
        }

        /// <summary>请求缩放到某个正交尺寸（会被 min/max 夹取，平滑过渡）。</summary>
        public void SetZoom(float orthographicSize)
        {
            desiredSize = Mathf.Clamp(orthographicSize, minSize, maxSize);
        }

        private void LateUpdate()
        {
            if (target != null)
            {
                Vector3 desired = new Vector3(target.position.x + offset.x, target.position.y + offset.y, cameraZ);
                transform.position = Vector3.SmoothDamp(transform.position, desired, ref velocity, smoothTime);
            }

            if (cam != null && !Mathf.Approximately(cam.orthographicSize, desiredSize))
            {
                float step = 1f - Mathf.Exp(-zoomLerpSpeed * Time.deltaTime);
                cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, desiredSize, step);
            }
        }
    }
}
