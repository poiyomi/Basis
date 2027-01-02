using System.Collections.Generic;
using System.Reflection;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Common;
using Basis.Scripts.Device_Management.Devices.Desktop;
using Basis.Scripts.TransformBinders.BoneControl;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Interactions
{
    public class BasisHeldBeamTests
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        private readonly List<Object> _cleanup = new();

        [TearDown]
        public void TearDown()
        {
            BasisPlayerInteract.Instance = null;
            foreach (Object made in _cleanup)
            {
                if (made != null) Object.DestroyImmediate(made);
            }
            _cleanup.Clear();
        }

        [Test]
        public void AMeshWithAGap_IsMetAtItsPostsAndNotInTheGap()
        {
            BasisPickupInteractable arch = MakeArch(new Vector3(0f, 1f, 3f));
            Vector3 eye = new Vector3(0.2f, 1f, 0f);
            Vector3 gap = new Vector3(0.2f, 1f, 3f);
            Collider mesh = arch.GetColliders()[0];

            Assert.AreEqual(gap, arch.GetClosestPoint(gap), "the bounds answer for the gap");
            Assert.IsFalse(BasisInteractableObject.TryFindSurface(mesh, eye, gap, null, out _), "nothing between there and the center");

            Assert.IsTrue(BasisInteractableObject.TryFindSurface(mesh, eye, new Vector3(1.3f, 1f, 2.9f), null, out Vector3 near));
            Assert.That(near.x, Is.EqualTo(1.1f).Within(0.03f), "the near edge of the near post, on the way to the empty center");

            Assert.IsTrue(BasisInteractableObject.TryFindSurface(mesh, eye, gap, new Vector3(0.9f, 1f, 2.9f), out Vector3 surface));
            Assert.That(surface.x, Is.EqualTo(0.9f).Within(0.03f), "the near edge of the post");
            Assert.That(surface.z, Is.InRange(2.89f, 3.11f));
        }

        [Test]
        public void ACornerOfTheBounds_IsPutOnTheMesh()
        {
            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _cleanup.Add(ball);
            Assert.IsTrue(ball.TryGetComponent(out MeshFilter filter));
            Assert.IsTrue(ball.TryGetComponent(out Collider round));
            Object.DestroyImmediate(round);
            ball.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            ball.transform.position = new Vector3(0f, 0f, 3f);
            BasisPickupInteractable pickup = ball.AddComponent<BasisPickupInteractable>();
            Physics.SyncTransforms();

            Vector3 corner = pickup.GetClosestPoint(new Vector3(2f, 2f, 0f));
            Assert.That(Vector3.Distance(corner, ball.transform.position), Is.GreaterThan(0.8f));

            Vector3 surface = pickup.OnSurface(new Vector3(2f, 2f, 0f), corner);
            Assert.That(Vector3.Distance(surface, ball.transform.position), Is.EqualTo(0.5f).Within(0.02f));
        }

        [Test]
        public void TheFlight_EndsTheBeamWhereItIsHeldAndNotAtTheOrigin()
        {
            BasisPickupInteractable pickup = MakeBox(new Vector3(0f, 0f, 3f), new Vector3(0f, 2f, 0f));
            Hold(pickup, out _, comesToHand: false);
            Set(pickup, "_lerping", true);
            Set(pickup, "_steeredFlight", true);

            Assert.IsTrue(pickup.TryGetFlight(out Vector3 end, out _));
            Assert.That(end.y, Is.InRange(1.9f, 2.1f));
        }

        [Test]
        public void WhatIsLockedToAnAxis_IsPulledFromWhereTheHandPoints()
        {
            BasisPickupInteractable slider = MakeBox(new Vector3(0f, 0f, 3f), Vector3.zero);
            slider.constrainToAxis = BasisAxisType.X;
            BasisInputWrapper hand = Hold(slider, out Vector3 held, comesToHand: true);

            typeof(BasisPickupInteractable).GetMethod("UpdateHeldPoseFromInput", Private).Invoke(slider, new object[] { hand, false });

            Assert.IsTrue(slider.TryGetHeldLine(out _, out Vector3 aim));
            Assert.That(Vector3.Distance(aim, held), Is.LessThan(0.001f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WhatIsGrabbed_IsHeldWhereItWasAimedAtAndNotNearestToTheHand(bool comesToHand)
        {
            BasisPickupInteractable pickup = MakeBox(new Vector3(-0.3f, 0f, 3f), Vector3.zero);
            Vector3 aimed = new Vector3(-0.3f, 0f, 2.9f);
            Hold(pickup, out Vector3 held, comesToHand, aimed);
            Assert.That(Vector3.Distance(held, aimed), Is.LessThan(0.001f));
        }

        /// <summary>A hand at the origin that points ahead takes hold.</summary>
        private BasisInputWrapper Hold(BasisPickupInteractable pickup, out Vector3 held, bool comesToHand, Vector3? aimed = null)
        {
            var device = new GameObject("hand");
            _cleanup.Add(device);
            BasisDesktopEye input = device.AddComponent<BasisDesktopEye>();
            input.RaycastCoord = new BasisCalibratedCoords { position = Vector3.zero, rotation = Quaternion.identity };

            if (aimed is Vector3 point)
            {
                BasisPlayerInteract.Instance = device.AddComponent<BasisPlayerInteract>();
                BasisPlayerInteract.Instance.InteractInputs = new[] { new BasisInteractInput { input = input, targetPoint = point, targetPointOwner = pickup } };
            }

            Transform body = pickup.transform;
            Vector3 seat = Vector3.zero;
            if (comesToHand) Assert.IsTrue(pickup.TryFindSeat(Vector3.zero, out seat));
            pickup.InputConstraint = new BasisParentConstraint { sources = new BasisConstraintSourceData[] { new() { weight = 1f } } };
            pickup.InputConstraint.SetOffsetPositionAndRotation(0, body.position - seat, body.rotation);
            typeof(BasisPickupInteractable).GetMethod("TakeHeldPoint", Private).Invoke(pickup, new object[] { input, comesToHand, Vector3.zero, body.position, body.rotation });
            held = body.TransformPoint((Vector3)typeof(BasisPickupInteractable).GetField("_heldPoint", Private).GetValue(pickup));
            return new BasisInputWrapper { Source = input, BoneControl = new BasisLocalBoneControl(), Role = BasisBoneTrackedRole.RightHand };
        }

        private static void Set(BasisPickupInteractable pickup, string field, object value) =>
            typeof(BasisPickupInteractable).GetField(field, Private).SetValue(pickup, value);

        private BasisPickupInteractable MakeBox(Vector3 position, Vector3 center)
        {
            var go = new GameObject("box");
            _cleanup.Add(go);
            go.transform.position = position;
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = Vector3.one * 0.2f;
            box.center = center;
            BasisPickupInteractable pickup = go.AddComponent<BasisPickupInteractable>();
            Physics.SyncTransforms();
            return pickup;
        }

        /// <summary>Two posts a metre to either side, as one mesh.</summary>
        private BasisPickupInteractable MakeArch(Vector3 position)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _cleanup.Add(cube);
            Assert.IsTrue(cube.TryGetComponent(out MeshFilter filter));
            Mesh post = filter.sharedMesh;
            cube.SetActive(false);
            var mesh = new Mesh();
            _cleanup.Add(mesh);
            Vector3 size = new Vector3(0.2f, 2f, 0.2f);
            mesh.CombineMeshes(new[]
            {
                new CombineInstance { mesh = post, transform = Matrix4x4.TRS(Vector3.left, Quaternion.identity, size) },
                new CombineInstance { mesh = post, transform = Matrix4x4.TRS(Vector3.right, Quaternion.identity, size) },
            });

            var go = new GameObject("arch");
            _cleanup.Add(go);
            go.transform.position = position;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            BasisPickupInteractable pickup = go.AddComponent<BasisPickupInteractable>();
            Physics.SyncTransforms();
            return pickup;
        }
    }
}
