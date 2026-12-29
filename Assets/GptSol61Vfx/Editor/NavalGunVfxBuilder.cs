using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KimiVfx;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace GptSol61Vfx.Editor
{
    public static class NavalGunVfxBuilder
    {
        private const string Folder = "Assets/GptSol61Vfx";
        private const string ScenePath = Folder + "/ArtilerryVfx.unity";
        private const string PrefabPath = Folder + "/BattleshipMuzzleFlash.prefab";
        private const string WarFx = "Assets/Example/JMO Assets/WarFX/";
        private const string Eldamar = "Assets/Example/EldamarStudio/Massive Explosion System/Textures/";
        private const string ReportFolder = "Temp/GptSol61Vfx";
        private const float ForwardSmokeTravelMultiplier = 1.4f;

        [MenuItem("Tools/Корабельный выстрел/Собрать эффект и сцену %#&F6")]
        public static void Build()
        {
            if (EditorApplication.isPlaying)
                throw new InvalidOperationException("Перед сборкой эффекта выйдите из режима игры.");
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath);
            }
            EnsureFolder(Folder + "/Materials");
            EnsureFolder(Folder + "/Textures");
            var smoke = CreateMaterial("NavalSmoke", Load<Texture2D>(Eldamar + "Cloud02_8x8.tga"), false, true);
            var fire = CreateMaterial("NavalFireball", Load<Texture2D>(Eldamar + "FireBall04_8x8.png"), true, true);
            var root = new GameObject("BattleshipMuzzleFlash");
            try
            {
                // Пустая корневая система запускает весь префаб через стандартный ParticleSystem.Play.
                var master = root.AddComponent<ParticleSystem>();
                master.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = master.main;
                main.duration = 10f;
                main.loop = false;
                main.playOnAwake = true;
                main.maxParticles = 1;
                var emission = master.emission;
                emission.enabled = false;
                root.GetComponent<ParticleSystemRenderer>().enabled = false;
                BuildMuzzleFlash(root.transform);
                BuildFireball(root.transform, fire);
                var donor = Object.Instantiate(Load<GameObject>(WarFx + "_Effects/Explosions/WFX_ExplosiveSmoke Big.prefab"));
                donor.SetActive(false);
                var template = donor.GetComponentsInChildren<ParticleSystem>(true).First(p => p.name == "Smoke");
                try
                {
                    BuildSmoke(template, root.transform, smoke, "Smoke_Forward", 42, 28f, 48f, 16f, 3.8f, 6.8f, 5.5f, 7.5f, 0f);
                    BuildSmoke(template, root.transform, smoke, "Smoke_Expansion", 32, 12f, 24f, 65f, 3.5f, 6f, 6f, 8.5f, 0.025f);
                    BuildSmoke(template, root.transform, smoke, "Smoke_Muzzle", 24, 4f, 12f, 30f, 3.5f, 5.5f, 4.5f, 6f, 0.025f);
                    EnsureContinuousSmoke(root.transform);
                }
                finally { Object.DestroyImmediate(donor); }
                var lightObject = new GameObject("FlashLight");
                lightObject.transform.SetParent(root.transform, false);
                lightObject.transform.localPosition = Vector3.forward * 3f;
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1f, 0.64f, 0.28f);
                light.range = 40f;
                light.shadows = LightShadows.None;
                lightObject.AddComponent<NavalGunFlashLight>();
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                var point = scene.GetRootGameObjects().Single(g => g.name == "VfxPoint");
                var previous = point.transform.Find(root.name);
                if (previous != null) Object.DestroyImmediate(previous.gameObject);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, point.transform);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                var controller = point.GetComponent<CannonVfxController>();
                if (controller == null) controller = point.AddComponent<CannonVfxController>();
                var serialized = new SerializedObject(controller);
                serialized.FindProperty("vfxRoot").objectReferenceValue = instance;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                // Временный образец не должен попадать в сохраняемую сцену.
                Object.DestroyImmediate(root);
                root = null;
                var camera = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Camera>()).First();
                camera.transform.position = point.transform.position + new Vector3(57f, 23f, -28f);
                camera.transform.LookAt(point.transform.position + new Vector3(0f, 4f, 17f));
                camera.fieldOfView = 55f;
                camera.nearClipPlane = 0.2f;
                camera.farClipPlane = 500f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.21f, 0.29f, 0.36f);
                camera.allowHDR = true;
                camera.GetUniversalAdditionalCameraData().requiresDepthTexture = true;
                if (SceneView.lastActiveSceneView != null)
                    SceneView.lastActiveSceneView.LookAt(point.transform.position + Vector3.forward * 16f + Vector3.up * 4f,
                        camera.transform.rotation, 45f);
                Selection.activeGameObject = point;
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                AssetDatabase.SaveAssets();
                Directory.CreateDirectory(ReportFolder);
                File.WriteAllText(ReportFolder + "/build.txt", "Сборка завершена. Префаб назначен VfxPoint.\n");
                Debug.Log("[NavalGunVfx] Эффект собран и сохранён в " + ScenePath);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void BuildMuzzleFlash(Transform parent)
        {
            var flash = Object.Instantiate(Load<GameObject>(WarFx + "_Effects/MuzzleFlashes/Sprites/WFX_MF Spr RIFLE3.prefab"), parent);
            flash.name = "Flash_WarFX";
            flash.transform.localPosition = Vector3.zero;
            flash.transform.localRotation = Quaternion.identity;
            flash.transform.localScale = Vector3.one * 12f;
            foreach (var script in flash.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(script);
            foreach (var light in flash.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(light.gameObject);
            foreach (var ps in flash.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = false;
                main.duration = 0.18f;
                main.startLifetime = ps.name == "Glow" ? 0.11f : 0.09f;
                main.startColor = ps.name == "Glow" ? new Color(12f, 8f, 3f, 0.85f) : new Color(5f, 3f, 1f, 0.95f);
                if (ps.name == "Glow") main.startSize = 1.25f;
                main.playOnAwake = true;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.rateOverDistance = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                var source = renderer.sharedMaterial;
                renderer.sharedMaterial = CreateMaterial("NavalFlash_" + ps.name.Replace(' ', '_'), PrepareFlashTexture(source.mainTexture), true, false);
                renderer.maxParticleSize = 2f;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private static void BuildFireball(Transform parent, Material material)
        {
            var go = new GameObject("Flash_Fireball");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.forward * 1.5f;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.duration = 0.25f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.13f, 0.22f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(24f, 44f);
            main.startSize = new ParticleSystem.MinMaxCurve(8f, 13f);
            main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
            main.startColor = new Color(6f, 4f, 2f, 0.95f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 12;
            var emission = ps.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 7) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 22f;
            shape.radius = 0.5f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.45f, 1f, 1.65f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(new Color(1f, 0.92f, 0.72f), new Color(1f, 0.35f, 0.08f), 0.95f);
            Flipbook(ps);
            ConfigureRenderer(ps, material);
        }

        private static void BuildSmoke(ParticleSystem template, Transform parent, Material material, string name,
            short count, float speedMin, float speedMax, float angle, float sizeMin, float sizeMax,
            float lifeMin, float lifeMax, float delay)
        {
            var ps = Object.Instantiate(template, parent);
            ps.name = name;
            ps.gameObject.SetActive(false);
            foreach (Transform child in ps.transform) Object.DestroyImmediate(child.gameObject);
            foreach (var script in ps.GetComponents<MonoBehaviour>()) Object.DestroyImmediate(script);
            ps.transform.localPosition = Vector3.forward * 0.8f;
            ps.transform.localRotation = Quaternion.identity;
            ps.transform.localScale = Vector3.one;
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.35f;
            main.loop = false;
            main.playOnAwake = true;
            main.prewarm = false;
            main.startDelay = delay;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize3D = false;
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation3D = false;
            main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
            main.startColor = Color.white;
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = count + 4;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.stopAction = ParticleSystemStopAction.None;
            ps.useAutoRandomSeed = false;
            ps.randomSeed = (uint)(3300 + count);
            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = 0.7f;
            shape.length = 0.1f;
            shape.rotation = Vector3.zero;
            shape.position = Vector3.zero;
            shape.scale = Vector3.one;
            shape.radiusThickness = 1f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.separateAxes = false;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f), new Keyframe(0.12f, 1.5f), new Keyframe(0.45f, 2.6f), new Keyframe(1f, 3.9f)));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(new Color(0.52f, 0.48f, 0.43f), new Color(0.72f, 0.73f, 0.74f), 0.9f);
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(0.45f, 0.45f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.7f, 1.8f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.separateAxes = false;
            limit.limit = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, speedMax), new Keyframe(0.06f, 12f), new Keyframe(0.2f, 3f), new Keyframe(1f, 1.8f)));
            limit.dampen = 0.18f;
            var rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.8f;
            noise.frequency = 0.14f;
            noise.scrollSpeed = 0.22f;
            noise.damping = true;
            noise.octaveCount = 2;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            var collision = ps.collision;
            collision.enabled = false;
            var sub = ps.subEmitters;
            sub.enabled = false;
            Flipbook(ps);
            ConfigureRenderer(ps, material);
            if (name == "Smoke_Forward") SetForwardSmokeTravel(ps);
            ps.gameObject.SetActive(true);
        }

        private static void EnsureContinuousSmoke(Transform root)
        {
            var existing = root.Find("Smoke_Bridge");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);
            var template = root.Find("Smoke_Muzzle").GetComponent<ParticleSystem>();
            var material = template.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            // Скорости от почти нулевой до головных клубов заполняют весь путь от дула.
            BuildSmoke(template, root, material, "Smoke_Bridge", 72, 0.5f, 58f, 12f, 4.5f, 7f, 5.5f, 8f, 0f);
            var bridge = root.Find("Smoke_Bridge").GetComponent<ParticleSystem>();
            var emission = bridge.emission;
            // Короткая подпитка у основания соединяет растущее облако с началом выброса.
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 48),
                new ParticleSystem.Burst(0.1f, 16), new ParticleSystem.Burst(0.2f, 8) });
            var noise = bridge.noise;
            noise.strength = 0.35f;
            var color = bridge.colorOverLifetime;
            color.color = Fade(new Color(0.52f, 0.48f, 0.43f), new Color(0.72f, 0.73f, 0.74f), 0.72f);
        }

        [MenuItem("Tools/Корабельный выстрел/Обновить непрерывное облако %#&F9")]
        public static void UpdateContinuousSmoke()
        {
            if (EditorApplication.isPlaying)
                throw new InvalidOperationException("Перед настройкой дыма выйдите из режима игры.");
            var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                EnsureContinuousSmoke(contents.transform);
                PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path == ScenePath)
            {
                var point = scene.GetRootGameObjects().Single(g => g.name == "VfxPoint");
                var root = point.transform.Find("BattleshipMuzzleFlash");
                if (root.Find("Smoke_Bridge") == null)
                    EnsureContinuousSmoke(root);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[NavalGunVfx] Добавлены перекрывающиеся клубы от основания до передней части облака.");
        }

        [MenuItem("Tools/Корабельный выстрел/Проверить облако сбоку %#&F10")]
        public static void ValidateSideView()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
                throw new InvalidOperationException("Откройте сцену " + ScenePath);
            var camera = Camera.main;
            Vector3 position = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            try
            {
                var point = GameObject.Find("VfxPoint").transform;
                camera.transform.position = point.TransformPoint(new Vector3(75f, 7f, 18f));
                camera.transform.LookAt(point.TransformPoint(new Vector3(0f, 4f, 18f)), point.up);
                ValidateAndCapture();
            }
            finally { camera.transform.SetPositionAndRotation(position, rotation); }
        }

        private static void SetForwardSmokeTravel(ParticleSystem ps)
        {
            // Увеличиваем путь передних клубов, сохраняя их размер и время жизни.
            var main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(28f * ForwardSmokeTravelMultiplier, 48f * ForwardSmokeTravelMultiplier);
            var limit = ps.limitVelocityOverLifetime;
            limit.limit = new ParticleSystem.MinMaxCurve(ForwardSmokeTravelMultiplier, new AnimationCurve(
                new Keyframe(0f, 48f), new Keyframe(0.06f, 12f), new Keyframe(0.2f, 3f), new Keyframe(1f, 1.8f)));
        }

        [MenuItem("Tools/Корабельный выстрел/Обновить дальность дыма %#&F8")]
        public static void UpdateSmokeTravel()
        {
            if (EditorApplication.isPlaying)
                throw new InvalidOperationException("Перед настройкой дыма выйдите из режима игры.");
            var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                SetForwardSmokeTravel(contents.transform.Find("Smoke_Forward").GetComponent<ParticleSystem>());
                PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path == ScenePath)
            {
                var point = scene.GetRootGameObjects().Single(g => g.name == "VfxPoint");
                var forward = point.transform.Find("BattleshipMuzzleFlash/Smoke_Forward").GetComponent<ParticleSystem>();
                forward.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                SetForwardSmokeTravel(forward);
                PrefabUtility.RecordPrefabInstancePropertyModifications(forward);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[NavalGunVfx] Дальность передних клубов дыма увеличена на 40%.");
        }

        private static Gradient Fade(Color hot, Color cold, float alpha)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(hot, 0f), new GradientColorKey(cold, 0.65f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, 0.035f),
                    new GradientAlphaKey(alpha * 0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        private static void Flipbook(ParticleSystem ps)
        {
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = 8;
            sheet.numTilesY = 8;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            sheet.cycleCount = 1;
            sheet.startFrame = 0f;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));
        }

        private static void ConfigureRenderer(ParticleSystem ps, Material material)
        {
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.sharedMaterial = material;
            renderer.maxParticleSize = 2f;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2, ParticleSystemVertexStream.AnimBlend });
        }

        private static Texture2D PrepareFlashTexture(Texture source)
        {
            // В старых материалах WarFX используется только альфа. URP также читает цветовые каналы.
            string path = Folder + "/Textures/" + Path.GetFileName(AssetDatabase.GetAssetPath(source));
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(path) == null)
                if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source), path))
                    throw new InvalidOperationException("Не удалось скопировать текстуру: " + source.name);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromGrayScale;
            importer.alphaIsTransparency = true;
            importer.sRGBTexture = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            var settings = importer.GetDefaultPlatformTextureSettings();
            settings.format = TextureImporterFormat.RGBA32;
            settings.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(settings);
            importer.SaveAndReimport();
            return Load<Texture2D>(path);
        }

        private static Material CreateMaterial(string name, Texture texture, bool additive, bool flipbook)
        {
            string path = Folder + "/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", additive ? new Color(3f, 2.6f, 2f, 1f) : Color.white);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", additive ? 2f : 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_FlipbookBlending", flipbook ? 1f : 0f);
            material.SetFloat("_SoftParticlesEnabled", 1f);
            material.SetFloat("_SoftParticlesNearFadeDistance", 0f);
            material.SetFloat("_SoftParticlesFarFadeDistance", 1.5f);
            material.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1f / 1.5f, 0f, 0f));
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_SOFTPARTICLES_ON");
            if (flipbook) material.EnableKeyword("_FLIPBOOKBLENDING_ON");
            else material.DisableKeyword("_FLIPBOOKBLENDING_ON");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent + (additive ? 10 : 0);
            material.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static T Load<T>(string path) where T : Object
        {
            return AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Не найден ресурс: " + path);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        [MenuItem("Tools/Корабельный выстрел/Проверить и сохранить кадры %#&F7")]
        public static void ValidateAndCapture()
        {
            var point = GameObject.Find("VfxPoint");
            if (EditorSceneManager.GetActiveScene().path != ScenePath || point == null)
                throw new InvalidOperationException("Откройте сцену " + ScenePath);
            var root = point.transform.Find("BattleshipMuzzleFlash");
            if (root == null) throw new InvalidOperationException("Префаб не назначен VfxPoint.");
            var systems = root.GetComponentsInChildren<ParticleSystem>(true);
            foreach (var ps in systems)
            {
                if (ps.main.loop) throw new InvalidOperationException("Зациклена система " + ps.name);
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                if (renderer.enabled && (renderer.sharedMaterial == null || !renderer.sharedMaterial.shader.isSupported ||
                    ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader)))
                    throw new InvalidOperationException("Ошибка материала у " + ps.name);
            }
            Directory.CreateDirectory(ReportFolder);
            var camera = Camera.main;
            var texture = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            texture.Create();
            var counts = new List<string>();
            try
            {
                foreach (float time in new[] { 0.055f, 0.18f, 0.35f, 0.7f, 1.2f, 2.5f, 5.5f, 10f })
                {
                    // Каждый кадр начинается с одинакового состояния для воспроизводимого сравнения.
                    foreach (var ps in systems) ps.Simulate(time, false, true, true);
                    counts.Add(time.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + ": " +
                        string.Join(", ", systems.Select(p => p.name + "=" + p.particleCount)));
                    RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = texture });
                    var previous = RenderTexture.active;
                    RenderTexture.active = texture;
                    var pixels = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
                    try
                    {
                        pixels.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                        pixels.Apply();
                        File.WriteAllBytes(ReportFolder + "/shot_" + Mathf.RoundToInt(time * 1000) + ".png", pixels.EncodeToPNG());
                    }
                    finally { RenderTexture.active = previous; Object.DestroyImmediate(pixels); }
                }
                if (systems.Any(p => p.particleCount != 0))
                    throw new InvalidOperationException("Частицы не завершились за 10 секунд.");
                point.GetComponent<CannonVfxController>().Play();
                foreach (var ps in systems) ps.Simulate(0.7f, false, false, true);
                if (!systems.Any(p => p.particleCount > 0))
                    throw new InvalidOperationException("Повторный запуск не создал частицы.");
                File.WriteAllText(ReportFolder + "/validation.txt", "Проверка пройдена. Систем: " + systems.Length +
                    ". Материалы URP поддерживаются. Повторный запуск работает.\n" + string.Join("\n", counts));
                Debug.Log("[NavalGunVfx] Проверка пройдена; кадры: " + ReportFolder);
            }
            finally
            {
                foreach (var ps in systems) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                texture.Release();
                Object.DestroyImmediate(texture);
            }
        }
    }
}
