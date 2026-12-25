using System;
using System.Collections.Generic;
using ECSLock.Physics;
using FixMath.NET;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ECSLock.Editor
{
    public static class EnvironmentShapeBaker
    {
        [MenuItem("Tools/ECS Lock/Bake Environment Colliders")]
        public static void BakeActiveScene()
        {
            var scene = SceneManager.GetActiveScene();
            var environments = FindEnvironments(scene);
            if (environments.Count == 0)
            {
                EditorUtility.DisplayDialog(
                    "Environment Shape Baker",
                    "No GameObject named 'Environment' was found in the active scene. No changes were made.",
                    "OK");
                return;
            }

            var bakedColliderCount = 0;
            var bakedEnvironmentCount = 0;
            var skipped = new List<string>();

            foreach (var environment in environments)
            {
                var colliders = environment.GetComponentsInChildren<Collider>(true);
                if (colliders.Length == 0)
                {
                    skipped.Add(GetPath(environment) + ": no Collider found; existing authoring data was preserved.");
                    continue;
                }

                var component = new ShapeComponent();
                foreach (var collider in colliders)
                {
                    if (collider == null)
                    {
                        continue;
                    }

                    if (TryConvert(collider, out var shape, out var warning))
                    {
                        component.Shapes.Add(shape);
                        bakedColliderCount++;
                    }
                    else
                    {
                        skipped.Add(GetPath(collider.transform) + ": " + warning);
                    }
                }

                var authoring = environment.GetComponent<ShapeAuthoring>();
                if (authoring == null)
                {
                    authoring = Undo.AddComponent<ShapeAuthoring>(environment.gameObject);
                }
                else
                {
                    Undo.RecordObject(authoring, "Bake Environment Colliders");
                }

                authoring.Configure(component, true);
                EditorUtility.SetDirty(authoring);
                bakedEnvironmentCount++;
            }

            if (bakedEnvironmentCount > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
            }

            foreach (var warning in skipped)
            {
                Debug.LogWarning("[EnvironmentShapeBaker] " + warning);
            }

            var message = string.Format(
                "Baked {0} collider(s) into {1} Environment object(s). Unsupported or empty entries: {2}.\n\n" +
                "Shapes are stored in world space. Rebake after moving, rotating, or scaling baked objects.",
                bakedColliderCount,
                bakedEnvironmentCount,
                skipped.Count);
            Debug.Log("[EnvironmentShapeBaker] " + message);
            EditorUtility.DisplayDialog("Environment Shape Baker", message, "OK");
        }

        private static List<Transform> FindEnvironments(Scene scene)
        {
            var result = new List<Transform>();
            foreach (var transform in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (transform.name == "Environment"
                    && transform.gameObject.scene == scene
                    && !result.Contains(transform))
                {
                    result.Add(transform);
                }
            }

            return result;
        }

        private static bool TryConvert(Collider collider, out FixedShape shape, out string warning)
        {
            if (collider is BoxCollider box)
            {
                shape = ConvertBox(box);
                warning = null;
                return true;
            }

            if (collider is SphereCollider sphere)
            {
                shape = ConvertSphere(sphere);
                warning = null;
                return true;
            }

            if (collider is CapsuleCollider capsule)
            {
                shape = ConvertCapsule(capsule);
                warning = null;
                return true;
            }

            shape = null;
            warning = collider.GetType().Name
                + " is not supported (BoxCollider, SphereCollider, and CapsuleCollider only); it was skipped.";
            return false;
        }

        private static FixedShape ConvertBox(BoxCollider box)
        {
            var half = box.size * 0.5f;
            var min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

            for (var corner = 0; corner < 8; corner++)
            {
                var local = box.center + new Vector3(
                    (corner & 1) == 0 ? -half.x : half.x,
                    (corner & 2) == 0 ? -half.y : half.y,
                    (corner & 4) == 0 ? -half.z : half.z);
                var world = box.transform.TransformPoint(local);
                min = Vector3.Min(min, world);
                max = Vector3.Max(max, world);
            }

            // A rotated or non-uniformly scaled box becomes its conservative world AABB.
            var fixedMin = ToFixed(min);
            var fixedMax = ToFixed(max);
            return FixedShape.Box((fixedMin + fixedMax) / (Fix64)2, fixedMax - fixedMin);
        }

        private static FixedShape ConvertSphere(SphereCollider sphere)
        {
            var scale = Abs(ToFixed(sphere.transform.lossyScale));
            var radius = Fix64.Abs(ToFix(sphere.radius)) * MaxComponent(scale);
            return FixedShape.Sphere(ToFixed(sphere.transform.TransformPoint(sphere.center)), radius);
        }

        private static FixedShape ConvertCapsule(CapsuleCollider capsule)
        {
            var localAxis = GetAxis(capsule.direction);
            var localRadius = Mathf.Abs(capsule.radius);
            var localHeight = Mathf.Max(Mathf.Abs(capsule.height), localRadius * 2f);
            var localHalfSegment = (localHeight - localRadius * 2f) * 0.5f;
            var localStart = capsule.center - localAxis * localHalfSegment;
            var localEnd = capsule.center + localAxis * localHalfSegment;
            var start = ToFixed(capsule.transform.TransformPoint(localStart));
            var end = ToFixed(capsule.transform.TransformPoint(localEnd));
            var segment = end - start;
            var scale = Abs(ToFixed(capsule.transform.lossyScale));
            var radius = ToFix(localRadius) * MaxComponent(scale);
            var axis = segment.LengthSquared == Fix64.Zero
                ? ToFixed(capsule.transform.TransformDirection(localAxis)).Normalized
                : segment.Normalized;
            if (axis.LengthSquared == Fix64.Zero)
            {
                axis = FixedVector3.UnitY;
            }

            var height = segment.Length + radius * (Fix64)2;
            return FixedShape.Capsule((start + end) / (Fix64)2, radius, height, axis);
        }

        private static Vector3 GetAxis(int direction)
        {
            switch (direction)
            {
                case 0: return Vector3.right;
                case 2: return Vector3.forward;
                default: return Vector3.up;
            }
        }

        private static FixedVector3 Abs(FixedVector3 value)
        {
            return new FixedVector3(Fix64.Abs(value.X), Fix64.Abs(value.Y), Fix64.Abs(value.Z));
        }

        private static Fix64 MaxComponent(FixedVector3 value)
        {
            var xy = value.X > value.Y ? value.X : value.Y;
            return xy > value.Z ? xy : value.Z;
        }

        private static FixedVector3 ToFixed(Vector3 value)
        {
            return new FixedVector3(ToFix(value.x), ToFix(value.y), ToFix(value.z));
        }

        private static Fix64 ToFix(float value)
        {
            // Conversion is editor-only. Runtime collision and force code never use float.
            return (Fix64)(decimal)value;
        }

        private static string GetPath(Transform transform)
        {
            var path = transform.name;
            while (transform.parent != null)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }

            return path;
        }
    }
}
