using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rumbo.Ar.Infrastructure
{
    // The indicator sits in the camera's 3D view when the guide on the route is out of frame.
    public sealed class ArReorientationIndicator : MonoBehaviour
    {
        Camera cameraView;
        MeshFilter meshFilter;
        Mesh straight;
        Mesh around;

        public static ArReorientationIndicator Create(Camera cameraView, Mesh routeArrow, Material material)
        {
            var marker = new GameObject("3D reorientation arrow", typeof(MeshFilter), typeof(MeshRenderer));
            marker.SetActive(false);
            marker.transform.SetParent(cameraView.transform, false);

            var indicator = marker.AddComponent<ArReorientationIndicator>();
            indicator.cameraView = cameraView;
            indicator.meshFilter = marker.GetComponent<MeshFilter>();
            indicator.straight = ShadedCopy(routeArrow);
            indicator.around = CreateTurnAround();

            var renderer = marker.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { material, material };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", new Color32(49, 89, 244, 255));
            renderer.SetPropertyBlock(tint, 0);
            tint.SetColor("_BaseColor", new Color32(16, 37, 124, 255));
            renderer.SetPropertyBlock(tint, 1);
            return indicator;
        }

        public void Show(float relativeYaw, bool turnAround, float projectedHeight)
        {
            var side = !turnAround && Mathf.Abs(relativeYaw) >= 28f;
            var x = side ? (relativeYaw > 0 ? .82f : .18f) : .5f;
            var y = side || turnAround ? .53f : (projectedHeight > .5f ? .72f : .36f);
            var depth = Mathf.Max(.65f, cameraView.nearClipPlane + .2f);
            var viewPoint = new Vector3(x, y, depth);
            var frameWidth = Vector3.Distance(cameraView.ViewportToWorldPoint(new Vector3(0f, y, depth)),
                cameraView.ViewportToWorldPoint(new Vector3(1f, y, depth)));
            transform.position = cameraView.ViewportToWorldPoint(viewPoint);
            transform.localScale = Vector3.one * (frameWidth * .29f);
            // Keep the tip readable and expose the solid side walls in the camera view.
            var roll = turnAround ? 0f : -Mathf.Clamp(relativeYaw, -100f, 100f);
            transform.localRotation = Quaternion.AngleAxis(roll, Vector3.forward) *
                Quaternion.Euler(-58f, -10f, 0f);
            meshFilter.sharedMesh = turnAround ? around : straight;
            gameObject.SetActive(true);
        }

        public void Hide() => gameObject.SetActive(false);

        void OnDestroy()
        {
            Destroy(straight);
            Destroy(around);
        }

        static Mesh ShadedCopy(Mesh source)
        {
            var vertices = source.vertices;
            var indices = source.triangles;
            var faces = new List<int>();
            var sides = new List<int>();
            for (var i = 0; i < indices.Length; i += 3)
            {
                var a = indices[i];
                var b = indices[i + 1];
                var c = indices[i + 2];
                var flat = vertices[a].y == vertices[b].y && vertices[a].y == vertices[c].y;
                (flat ? faces : sides).AddRange(new[] { a, b, c });
            }
            var mesh = new Mesh { name = "Extruded direction arrow", vertices = vertices, subMeshCount = 2 };
            mesh.SetTriangles(faces, 0);
            mesh.SetTriangles(sides, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh CreateTurnAround()
        {
            const int steps = 16;
            const float radius = .19f;
            const float halfWidth = .055f;
            const float thickness = .085f;
            var strip = new List<Vector2>
            {
                new(radius + halfWidth, -.22f), new(radius - halfWidth, -.22f)
            };
            for (var i = 0; i <= steps; i++)
            {
                var theta = i * Mathf.PI / steps;
                var radial = new Vector2(Mathf.Cos(theta), Mathf.Sin(theta));
                strip.Add(radial * (radius + halfWidth));
                strip.Add(radial * (radius - halfWidth));
            }
            strip.Add(new Vector2(-radius - halfWidth, -.105f));
            strip.Add(new Vector2(-radius + halfWidth, -.105f));
            strip.Add(new Vector2(-radius - .135f, -.125f));
            strip.Add(new Vector2(-radius + .135f, -.125f));

            var count = strip.Count + 1;
            strip.Add(new Vector2(-radius, -.33f));
            var vertices = new Vector3[count * 2];
            for (var i = 0; i < count; i++)
            {
                vertices[i] = new Vector3(strip[i].x, 0f, strip[i].y);
                vertices[count + i] = new Vector3(strip[i].x, thickness, strip[i].y);
            }

            var faces = new List<int>();
            var sides = new List<int>();
            void Face(int a, int b, int c)
            {
                faces.AddRange(new[] { a, c, b, a + count, b + count, c + count });
            }
            void Side(int a, int b)
            {
                sides.AddRange(new[] { a, a + count, b, b, a + count, b + count });
            }

            var tip = count - 1;
            Side(1, 0);
            for (var i = 0; i + 3 < tip; i += 2)
            {
                Face(i, i + 1, i + 2);
                Face(i + 2, i + 1, i + 3);
                Side(i, i + 2);
                Side(i + 3, i + 1);
            }
            Face(tip - 2, tip - 1, tip);
            Side(tip - 2, tip);
            Side(tip, tip - 1);

            var mesh = new Mesh { name = "Extruded U-turn arrow", vertices = vertices, subMeshCount = 2 };
            mesh.SetTriangles(faces, 0);
            mesh.SetTriangles(sides, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
