using UnityEngine;
using UnityEngine.UI;

namespace Rumbo.Ar.Infrastructure
{
    // Unity owns both visual guides. This overlay only renders the direction it receives.
    public sealed class ArReorientationIndicator : MaskableGraphic
    {
        bool around;
        float yaw;

        public static ArReorientationIndicator Create(Transform parent)
        {
            var canvasObject = new GameObject("ArReorientation", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(parent, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);

            var marker = new GameObject("DirectionMarker", typeof(RectTransform), typeof(CanvasRenderer));
            marker.transform.SetParent(canvas.transform, false);
            var indicator = marker.AddComponent<ArReorientationIndicator>();
            indicator.raycastTarget = false;
            indicator.rectTransform.sizeDelta = new Vector2(120, 120);
            marker.SetActive(false);
            return indicator;
        }

        public Canvas Overlay => GetComponentInParent<Canvas>(true);

        public void Show(float relativeYaw, bool turnAround, float projectedHeight)
        {
            var x = turnAround ? .5f : Mathf.Abs(relativeYaw) < 28f ? .5f : relativeYaw > 0 ? .9f : .1f;
            var y = x == .5f && !turnAround ? (projectedHeight > .5f ? .76f : .36f) : .56f;
            var safe = Screen.safeArea;
            var position = new Vector2((safe.x + safe.width * x) / Screen.width,
                (safe.y + safe.height * y) / Screen.height);
            rectTransform.anchorMin = rectTransform.anchorMax = position;
            rectTransform.anchoredPosition = Vector2.zero;
            var displayYaw = 5f * Mathf.Round(relativeYaw / 5f);
            if (around != turnAround || yaw != displayYaw)
            {
                yaw = displayYaw;
                around = turnAround;
                SetVerticesDirty();
            }
            gameObject.SetActive(true);
        }

        public void Hide() => gameObject.SetActive(false);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var scale = rectTransform.rect.width;
            var blue = new Color32(22, 62, 216, 245);
            // A circular backing keeps the arrow readable over the camera image.
            for (var i = 0; i < 24; i++)
            {
                var angle = i * Mathf.PI / 12;
                var next = (i + 1) * Mathf.PI / 12;
                Triangle(mesh, Vector2.zero, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * scale * .49f,
                    new Vector2(Mathf.Cos(next), Mathf.Sin(next)) * scale * .49f, blue);
            }
            if (around)
            {
                var middle = Vector2.up * .02f;
                var previous = new Vector2(.21f, -.2f);
                for (var i = 0; i <= 12; i++)
                {
                    var angle = i * Mathf.PI / 12;
                    var next = middle + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * .21f;
                    Stroke(mesh, previous * scale, next * scale, scale * .08f);
                    previous = next;
                }
                Vector2 tip = new(-.21f, -.29f);
                Stroke(mesh, previous * scale, (tip + Vector2.up * .12f) * scale, scale * .08f);
                Head(mesh, tip, Vector2.down, scale);
                return;
            }

            var radians = yaw * Mathf.Deg2Rad;
            var direction = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            Stroke(mesh, -direction * scale * .27f, direction * scale * .13f, scale * .09f);
            Head(mesh, direction * .31f, direction, scale);
        }

        static void Head(VertexHelper mesh, Vector2 tip, Vector2 direction, float scale)
        {
            var center = tip - direction * .22f;
            var side = new Vector2(-direction.y, direction.x) * .14f;
            Triangle(mesh, tip * scale, (center + side) * scale, (center - side) * scale, Color.white);
        }

        static void Stroke(VertexHelper mesh, Vector2 a, Vector2 b, float width)
        {
            var direction = (b - a).normalized;
            var side = new Vector2(-direction.y, direction.x) * (width * .5f);
            Triangle(mesh, a + side, a - side, b - side, Color.white);
            Triangle(mesh, a + side, b - side, b + side, Color.white);
        }

        static void Triangle(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Color32 tint)
        {
            var start = mesh.currentVertCount;
            mesh.AddVert(a, tint, Vector2.zero);
            mesh.AddVert(b, tint, Vector2.zero);
            mesh.AddVert(c, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
        }
    }
}
