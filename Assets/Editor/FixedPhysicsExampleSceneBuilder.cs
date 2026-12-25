using System.Collections.Generic;
using ECSLock.Example;
using ECSLock.Physics;
using FixMath.NET;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ECSLock.Editor
{
    public static class FixedPhysicsExampleSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/FixedPhysicsExample.unity";

        [MenuItem("Tools/ECS Lock/Create Fixed Physics Example Scene")]
        public static void Create()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateCamera();
            CreateLight();
            CreateEnvironment();

            CreateBody("Falling Sphere A", PrimitiveType.Sphere, V(-4, 5, 0), V(1.2m, 1.2m, 1.2m),
                FixedShape.Sphere(V(-4, 5, 0), F(0.6m)));
            CreateBody("Falling Cube B", PrimitiveType.Cube, V(-2, 7, 0.5m), V(1.2m, 1.2m, 1.2m),
                FixedShape.Box(V(-2, 7, 0.5m), V(1.2m, 1.2m, 1.2m)));
            CreateBody("Falling Capsule C", PrimitiveType.Capsule, V(0, 6, -0.5m), V(1.1m, 1.1m, 1.1m),
                FixedShape.Capsule(V(0, 6, -0.5m), F(0.55m), F(2.2m), FixedVector3.UnitY));
            CreateBody("Falling Sphere D", PrimitiveType.Sphere, V(2, 8, 0.75m), V(0.9m, 0.9m, 0.9m),
                FixedShape.Sphere(V(2, 8, 0.75m), F(0.45m)));
            CreateBody("Falling Cube E", PrimitiveType.Cube, V(4, 4.5m, -0.75m), V(1, 1, 1),
                FixedShape.Box(V(4, 4.5m, -0.75m), V(1, 1, 1)));

            var player = CreateBody("Player", PrimitiveType.Capsule, V(-4, 3, 2), V(0.9m, 0.9m, 0.9m),
                FixedShape.Capsule(V(-4, 3, 2), F(0.45m), F(1.8m), FixedVector3.UnitY));
            player.AddComponent<MotorAuthoring>();
            CreateBody("Rope Anchor", PrimitiveType.Cube, V(1, 1, 2), V(1, 1, 1),
                FixedShape.Box(V(1, 1, 2), V(1, 1, 1)), true);

            var runner = new GameObject("Fixed Physics Example");
            runner.AddComponent<FixedPhysicsExample>();
            Selection.activeGameObject = runner;

            ValidateSceneRotations(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("Created " + ScenePath + ". Press Play: WASD moves, Space jumps, E fires/releases the rope.");
        }

        private static void CreateEnvironment()
        {
            var environment = new GameObject("Environment");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.SetParent(environment.transform, false);
            ground.transform.position = V(0, -0.5m, 0).ToUnity();
            ground.transform.localScale = V(12, 1, 12).ToUnity();

            var shape = new ShapeComponent();
            shape.Shapes.Add(FixedShape.Box(V(0, -0.5m, 0), V(12, 1, 12)));
            environment.AddComponent<ShapeAuthoring>().Configure(shape, true);
        }

        private static GameObject CreateBody(
            string name,
            PrimitiveType primitive,
            FixedVector3 position,
            FixedVector3 scale,
            FixedShape fixedShape,
            bool isEnvironment = false)
        {
            var body = GameObject.CreatePrimitive(primitive);
            body.name = name;
            body.transform.position = position.ToUnity();
            body.transform.localScale = scale.ToUnity();
            var shape = new ShapeComponent();
            shape.Shapes.Add(fixedShape);
            body.AddComponent<ShapeAuthoring>().Configure(shape, isEnvironment);
            return body;
        }

        private static void CreateCamera()
        {
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(9f, 7f, -13f);
            cameraObject.transform.rotation = Quaternion.Normalize(
                Quaternion.LookRotation(new Vector3(0f, 2f, 0f) - cameraObject.transform.position));
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.08f, 0.11f, 0.17f);
            cameraObject.AddComponent<AudioListener>();
        }

        private static void CreateLight()
        {
            var lightObject = new GameObject("Directional Light");
            lightObject.transform.rotation = Quaternion.Normalize(Quaternion.Euler(50f, -30f, 0f));
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.5f;
            light.shadows = LightShadows.Soft;
        }

        private static void ValidateSceneRotations(Scene scene)
        {
            var validatedCount = 0;
            foreach (var transform in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (transform.gameObject.scene != scene)
                {
                    continue;
                }

                var rotation = transform.localRotation;
                var lengthSquared = rotation.x * rotation.x
                    + rotation.y * rotation.y
                    + rotation.z * rotation.z
                    + rotation.w * rotation.w;
                if (float.IsNaN(lengthSquared) || float.IsInfinity(lengthSquared))
                {
                    throw new System.InvalidOperationException(
                        "Cannot save example scene: " + transform.name + " has a non-finite quaternion.");
                }

                var length = Mathf.Sqrt(lengthSquared);
                if (Mathf.Abs(length - 1f) > 1e-6f)
                {
                    throw new System.InvalidOperationException(
                        "Cannot save example scene: " + transform.name
                        + " has a non-normalized quaternion with length " + length + ".");
                }

                validatedCount++;
            }

            if (validatedCount == 0)
            {
                throw new System.InvalidOperationException(
                    "Cannot save example scene: no scene Transforms were found for quaternion validation.");
            }

            Debug.Log("Quaternion validation passed for " + validatedCount + " scene Transforms.");
        }

        private static void AddToBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(entry => entry.path == scenePath))
            {
                return;
            }

            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static Fix64 F(decimal value) => (Fix64)value;
        private static FixedVector3 V(decimal x, decimal y, decimal z) => new FixedVector3(F(x), F(y), F(z));
    }

    internal static class FixedVector3ExampleExtensions
    {
        public static Vector3 ToUnity(this FixedVector3 value)
        {
            return new Vector3((float)value.X, (float)value.Y, (float)value.Z);
        }
    }
}
