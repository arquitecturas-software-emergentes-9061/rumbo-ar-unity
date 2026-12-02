using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Rumbo.Ar.Domain;
using UnityEngine;
using UnityEngine.TestTools;

namespace Rumbo.Ar.Tests
{
    // Synthetic messages and a plain GameObject arrow. Does not simulate or certify an ARCore provider.
    public sealed class NavigationControllerTests
    {
        GameObject root;
        Component controller;
        Type type;
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        object Get(string name) => type.GetField(name, Private).GetValue(controller);
        void Set(string name, object value) => type.GetField(name, Private).SetValue(controller, value);
        void Send(string name, string value) => type.GetMethod(name, new[] { typeof(string) }).Invoke(controller, new object[] { value });

        [SetUp]
        public void SetUp()
        {
            type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Rumbo.Ar.Application.RumboArController")).First(t => t != null);
            root = new GameObject("Test controller");
            controller = root.AddComponent(type);
            ((Behaviour)controller).enabled = false; // exercise public receivers without starting camera/session services
        }

        [UnityTearDown]
        public IEnumerator TearDown() { UnityEngine.Object.Destroy(root); yield return null; }

        static T Context<T>() where T : NavigationContext, new() => new T {
            protocolVersion = 1, sessionId = "synthetic-session", siteId = "site", floorId = "floor", mapVersion = "v1"
        };
        static RouteMessage Route(int revision = 1)
        {
            var r = Context<RouteMessage>();
            r.routeId = "route"; r.revision = revision; r.originNodeId = "a"; r.destinationNodeId = "c"; r.activeNodeId = "b";
            r.nodes = new[] {
                new NavigationNode { nodeId = "a", floorId = "floor", position = new[] { 0d, 0d, 0d } },
                new NavigationNode { nodeId = "b", floorId = "floor", position = new[] { 0d, 5d, 0d } },
                new NavigationNode { nodeId = "c", floorId = "floor", position = new[] { 5d, 5d, 0d } }
            };
            return r;
        }
        GameObject Arrow()
        {
            var arrow = new GameObject("Synthetic arrow");
            arrow.transform.SetParent(root.transform);
            Set("arrow", arrow);
            return arrow;
        }

        NavigationSession Calibrate()
        {
            Send("ReceiveRoute", JsonUtility.ToJson(Route()));
            var nav = (NavigationSession)Get("navigation");
            var c = Context<CalibrationMessage>();
            c.arSpaceId = (string)Get("arSpaceId"); c.calibrationId = "cal"; c.referenceId = "ref";
            c.mapOrigin = new double[3]; c.yawDegrees = new[] { 0d }; c.metersPerMapUnit = new[] { 1d }; c.confidence = new[] { .9 };
            Assert.That(nav.Calibrate(c, c.arSpaceId, "ref", new VioSample(Now, default), Now, out var error), Is.True, error);
            return nav;
        }

        [UnityTest]
        public IEnumerator TurningSwitchesBetweenExtrudedGuidesWithoutMovingTheRoute()
        {
            var nav = Calibrate();
            var camera = new GameObject("Synthetic camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform);
            Set("arCamera", camera);
            var prefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prefab.transform.SetParent(root.transform);
            prefab.SetActive(false);
            Set("arrowPrefab", prefab);
            var arrow = (GameObject)type.GetMethod("CreateRouteArrow", Private)
                .Invoke(controller, new object[] { root.transform });
            Set("arrow", arrow);
            var update = type.GetMethod("UpdateGuideVisibility", Private);
            update.Invoke(controller, new object[] { new Vector3(.5f, .5f, 1f), 0d });
            Assert.That(arrow.activeSelf, Is.True);

            update.Invoke(controller, new object[] { new Vector3(1.2f, .5f, 1f), 90d });
            var indicator = (Component)Get("reorientation");
            var meshFilter = indicator.GetComponent<MeshFilter>();
            var straight = meshFilter.sharedMesh;
            Assert.That(indicator.gameObject.activeSelf, Is.True);
            Assert.That(indicator.GetComponent<MeshRenderer>(), Is.Not.Null);
            Assert.That(straight.bounds.size.y, Is.GreaterThan(0));
            Assert.That(straight.GetTriangles(1), Is.Not.Empty);
            Assert.That(camera.WorldToViewportPoint(indicator.transform.position).x, Is.GreaterThan(.5f));
            Assert.That(Vector3.Dot(indicator.transform.forward, camera.transform.right), Is.GreaterThan(.5f));
            Assert.That(arrow.activeSelf, Is.False);

            update.Invoke(controller, new object[] { new Vector3(-.2f, .5f, 1f), -90d });
            Assert.That(camera.WorldToViewportPoint(indicator.transform.position).x, Is.LessThan(.5f));
            Assert.That(Vector3.Dot(indicator.transform.forward, camera.transform.right), Is.LessThan(-.5f));

            update.Invoke(controller, new object[] { new Vector3(.5f, .5f, -1f), -180d });
            var around = meshFilter.sharedMesh;
            Assert.That(around, Is.Not.SameAs(straight));
            Assert.That(around.bounds.size.y, Is.GreaterThan(0));
            Assert.That(around.GetTriangles(1), Is.Not.Empty);
            Assert.That(camera.WorldToViewportPoint(indicator.transform.position).x, Is.EqualTo(.5f).Within(.05f));
            Assert.That(indicator.gameObject.activeSelf, Is.True);

            update.Invoke(controller, new object[] { new Vector3(.5f, .5f, 1f), 0d });
            Assert.That(arrow.activeSelf, Is.True);
            Assert.That(indicator.gameObject.activeSelf, Is.False);
            Assert.That(nav.ActiveNodeId, Is.EqualTo("b"));
            Assert.That(nav.CalibrationId, Is.EqualTo("cal"));

            update.Invoke(controller, new object[] { new Vector3(.5f, .5f, -1f), -180d });
            type.GetMethod("SetGuideState", Private).Invoke(controller, new object[] { "tracking_unreliable" });
            Assert.That(indicator.gameObject.activeSelf, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PreparingRealNavigationHidesDiagnosticControlsBeforeTheRouteArrives()
        {
            var controls = new GameObject("Diagnostic controls", typeof(Canvas));
            controls.transform.SetParent(root.transform);
            controls.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            Send("PrepareNavigation", "");
            Assert.That(controls.activeSelf, Is.False);
            Send("ReceiveRoute", JsonUtility.ToJson(Route()));
            Assert.That(controls.activeSelf, Is.False);
            Send("ResetDemo", "0");
            Assert.That(controls.activeSelf, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PublicReceiversPreserveArrowSessionAndProgressDuringReroute()
        {
            var nav = Calibrate();
            var arrow = Arrow();
            var reroute = Route(2); reroute.activeNodeId = "c";
            Send("ReceiveRoute", JsonUtility.ToJson(reroute));
            Assert.That(Get("arrow"), Is.SameAs(arrow));
            Assert.That(Get("navigation"), Is.SameAs(nav));
            Assert.That(nav.ActiveNodeId, Is.EqualTo("c"));
            Assert.That(nav.CalibrationId, Is.EqualTo("cal"));
            var heading = (float)Get("heading");
            Send("SetHeading", "150");
            Assert.That((float)Get("heading"), Is.EqualTo(heading));
            arrow.SetActive(true);
            var p = Context<ProgressMessage>();
            p.routeId = "route"; p.revision = 2; p.activeNodeId = "c"; p.state = "unknown"; p.capturedAtUnixMs = Now;
            Send("ReceiveProgress", JsonUtility.ToJson(p));
            Assert.That(arrow.activeSelf, Is.False);
            Assert.That(nav.CanGuide(true, true, true), Is.False);
            p.state = "navigating"; p.confidence = new[] { .9 }; p.capturedAtUnixMs++;
            yield return null;
            Send("ReceiveProgress", JsonUtility.ToJson(p));
            Assert.That(nav.CanGuide(true, true, true), Is.True);
            Assert.That(Get("arrow"), Is.SameAs(arrow));
            Assert.That(nav.SessionId, Is.EqualTo("synthetic-session"));
        }

        [UnityTest]
        public IEnumerator InsufficientSessionTrackingHidesActualArrowAndKeepsRoute()
        {
            Send("ReceiveRoute", JsonUtility.ToJson(Route()));
            var nav = (NavigationSession)Get("navigation");
            var arrow = Arrow();
            Set("currentStatus", ArTrackingStatus.Normal);
            type.GetMethod("UpdateTracking", Private).Invoke(controller, null);
            Assert.That(arrow.activeSelf, Is.False);
            Assert.That(nav.SessionId, Is.EqualTo("synthetic-session"));
            Assert.That(nav.ActiveNodeId, Is.EqualTo("b"));
            yield return null;
        }

        [UnityTest]
        public IEnumerator BleReceiverMatchesObservationArrivingBetweenVioFrames()
        {
            var nav = Calibrate();
            var cameraObject = new GameObject("Synthetic tracked camera", typeof(Camera));
            cameraObject.transform.SetParent(root.transform);
            cameraObject.transform.localPosition = new Vector3(.5f, 1.6f, 0);
            Set("arCamera", cameraObject.GetComponent<Camera>());
            Set("sessionSpace", root.transform);
            Set("currentStatus", ArTrackingStatus.Normal);
            var at = Now;
            ((VioHistory)Get("vioHistory")).Add(new VioSample(at - 30, new SpatialPoint(.5, 1.6, 0)));
            var b = Context<BleReferenceMessage>();
            b.arSpaceId = (string)Get("arSpaceId"); b.calibrationId = "cal";
            b.capturedAtUnixMs = at; b.position = new[] { 0d, 0d, 1.6 }; b.confidence = new[] { .9 };
            Send("ReceiveBleReference", JsonUtility.ToJson(b));
            Assert.That(nav.CorrectionTarget.X, Is.EqualTo(.5).Within(1e-6));
            Assert.That(nav.Correction.X, Is.Zero); // receiver sets a target, never teleports the guide
            yield return null;
        }
    }
}
