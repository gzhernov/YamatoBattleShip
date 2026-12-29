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
    public static class NavalGunV2SmokeLayer
    {
        private const string Folder = "Assets/GptSol61Vfx";
        private const string LayerName = "Smoke_RollingMid";
        private const string ReportFolder = "Temp/GptSol61Vfx/V2";
        private const string TextureSource = "Assets/Scenes/mazzle/";

        [MenuItem("Tools/Корабельный выстрел/V2 — добавить вращающиеся клубы %#&F11")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Выйдите из режима игры перед настройкой эффекта.");
            var root = FindV2();
            foreach (var system in root.GetComponentsInChildren<ParticleSystem>(true))
                system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            EnsureFolder(Folder + "/Textures/V2");
            var material = CreateMaterial();
            Transform layer = root.transform.Find(LayerName);
            if (layer == null)
            {
                layer = new GameObject(LayerName).transform;
                layer.SetParent(root.transform, false);
            }
            layer.localPosition = new Vector3(0f, 0.6f, 12f);
            layer.localRotation = Quaternion.identity;
            layer.localScale = Vector3.one;
            var ps = layer.GetComponent<ParticleSystem>();
            if (ps == null) ps = layer.gameObject.AddComponent<ParticleSystem>();
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.prewarm = false;
            main.playOnAwake = true;
            main.startDelay = 0.3f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(3f, 4.5f);
            main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
            main.startColor = Color.white;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 24;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            ps.useAutoRandomSeed = false;
            ps.randomSeed = 2718;
            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 8),
                new ParticleSystem.Burst(0.25f, 8), new ParticleSystem.Burst(0.5f, 8) });
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(6f, 3f, 9f);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.3f), new Keyframe(0.2f, 1.1f),
                new Keyframe(0.55f, 2f), new Keyframe(1f, 2.6f)));
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(new Color(0.92f, 0.89f, 0.84f), 0f),
                new GradientColorKey(new Color(0.85f, 0.86f, 0.87f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.16f),
                    new GradientAlphaKey(0.65f, 0.55f), new GradientAlphaKey(0f, 1f) });
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            velocity.z = new ParticleSystem.MinMaxCurve(0.7f, 1.5f);
            velocity.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.orbitalY = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.orbitalZ = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            var rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.75f, 0.75f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.2f;
            noise.frequency = 0.16f;
            noise.scrollSpeed = 0.12f;
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = 5;
            sheet.numTilesY = 5;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            sheet.cycleCount = 1;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.normalDirection = 0.8f;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.maxParticleSize = 2f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Tangent, ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV, ParticleSystemVertexStream.UV2, ParticleSystemVertexStream.AnimBlend });

            // Сохраняем V2 отдельным вариантом, чтобы добавленный слой не попал в V1.
            string prefabPath = Folder + "/BattleshipMuzzleFlashV2.prefab";
            if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root) == prefabPath)
                PrefabUtility.ApplyPrefabInstance(root, InteractionMode.AutomatedAction);
            else
                PrefabUtility.SaveAsPrefabAssetAndConnect(root, prefabPath, InteractionMode.AutomatedAction);
            var controller = root.transform.parent.GetComponent<CannonVfxController>();
            if (controller != null)
            {
                var serialized = new SerializedObject(controller);
                serialized.FindProperty("vfxRoot").objectReferenceValue = root;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorSceneManager.MarkSceneDirty(root.scene);
            EditorSceneManager.SaveScene(root.scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = root.transform.parent.gameObject;
            Debug.Log("[NavalGunV2] В V2 добавлены растущие и вращающиеся клубы в средней части облака.");
        }

        private static Material CreateMaterial()
        {
            string albedoPath = Folder + "/Textures/V2/SmokePuff02ParticleSheet.png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath) == null)
                AssetDatabase.CopyAsset(TextureSource + "SmokePuff02ParticleSheet.png", albedoPath);
            var albedoImporter = (TextureImporter)AssetImporter.GetAtPath(albedoPath);
            albedoImporter.textureType = TextureImporterType.Default;
            albedoImporter.alphaSource = TextureImporterAlphaSource.FromInput;
            albedoImporter.alphaIsTransparency = true;
            albedoImporter.mipmapEnabled = false;
            albedoImporter.textureCompression = TextureImporterCompression.Uncompressed;
            albedoImporter.wrapMode = TextureWrapMode.Clamp;
            albedoImporter.SaveAndReimport();

            // Исходная карта упакована в каналы A/G. Восстанавливаем обычную RGB-карту нормалей для URP.
            string normalPath = Folder + "/Textures/V2/SmokePuffNormalSheet_RGB.png";
            if (!File.Exists(normalPath))
            {
                var packed = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                try
                {
                    if (!packed.LoadImage(File.ReadAllBytes(TextureSource + "SmokePuffNormalSheet.png")))
                        throw new InvalidOperationException("Не удалось прочитать карту нормалей дыма.");
                    var pixels = packed.GetPixels32();
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        float x = pixels[i].a / 127.5f - 1f;
                        float y = pixels[i].g / 127.5f - 1f;
                        float z = Mathf.Sqrt(Mathf.Max(0f, 1f - x * x - y * y));
                        pixels[i] = new Color32(pixels[i].a, pixels[i].g, (byte)Mathf.RoundToInt((z * 0.5f + 0.5f) * 255f), 255);
                    }
                    packed.SetPixels32(pixels);
                    packed.Apply();
                    File.WriteAllBytes(normalPath, packed.EncodeToPNG());
                }
                finally { Object.DestroyImmediate(packed); }
                AssetDatabase.ImportAsset(normalPath, ImportAssetOptions.ForceSynchronousImport);
            }
            var normalImporter = (TextureImporter)AssetImporter.GetAtPath(normalPath);
            normalImporter.textureType = TextureImporterType.NormalMap;
            normalImporter.convertToNormalmap = false;
            normalImporter.sRGBTexture = false;
            normalImporter.alphaSource = TextureImporterAlphaSource.None;
            normalImporter.wrapMode = TextureWrapMode.Clamp;
            normalImporter.SaveAndReimport();

            string path = Folder + "/Materials/NavalSmoke_RollingV2.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Particles/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath));
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_BumpScale", 0.7f);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0f);
            material.SetFloat("_BlendModePreserveSpecular", 0f);
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.015f);
            material.SetFloat("_ReceiveShadows", 0f);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_FlipbookBlending", 1f);
            material.SetFloat("_SoftParticlesEnabled", 1f);
            material.SetFloat("_SoftParticlesFarFadeDistance", 1.5f);
            material.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1f / 1.5f, 0f, 0f));
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_FLIPBOOKBLENDING_ON");
            material.DisableKeyword("_FLIPBOOKBLENDING_OFF");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_SOFTPARTICLES_ON");
            material.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static GameObject FindV2()
        {
            var scene = EditorSceneManager.GetActiveScene();
            return scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .Single(t => t.name == "BattleshipMuzzleFlashV2").gameObject;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        [MenuItem("Tools/Корабельный выстрел/V2 — проверить вращение и рост %#&F12")]
        public static void ValidateAndCapture()
        {
            var root = FindV2();
            var layer = root.transform.Find(LayerName).GetComponent<ParticleSystem>();
            var systems = root.GetComponentsInChildren<ParticleSystem>(true);
            var camera = Camera.main;
            Vector3 position = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            var renderers = root.GetComponentsInChildren<ParticleSystemRenderer>(true);
            var enabledStates = renderers.Select(r => r.enabled).ToArray();
            var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            target.Create();
            var report = new List<string>();
            Directory.CreateDirectory(ReportFolder);
            try
            {
                camera.transform.position = root.transform.TransformPoint(new Vector3(65f, 12f, 16f));
                camera.transform.LookAt(root.transform.TransformPoint(new Vector3(0f, 4f, 16f)), root.transform.up);
                var material = layer.GetComponent<ParticleSystemRenderer>().sharedMaterial;
                if (!material.shader.isSupported || ShaderUtil.ShaderHasError(material.shader) || material.GetTexture("_BumpMap") == null)
                    throw new InvalidOperationException("Проверьте материал и карту нормалей нового слоя.");
                uint seed = 0;
                float firstRotation = 0f, firstSize = 0f;
                foreach (float time in new[] { 0.15f, 0.7f, 1.5f, 2.5f, 4f, 7f, 10f })
                {
                    foreach (var system in systems) system.Simulate(time, false, true, true);
                    var particles = new ParticleSystem.Particle[layer.main.maxParticles];
                    int count = layer.GetParticles(particles);
                    if (time < 0.3f && count != 0) throw new InvalidOperationException("Новый дым появился слишком рано.");
                    if (time == 0.7f)
                    {
                        if (count == 0) throw new InvalidOperationException("Новый слой не создаёт частицы.");
                        seed = particles[0].randomSeed;
                        firstRotation = particles[0].rotation;
                        firstSize = particles[0].GetCurrentSize(layer);
                    }
                    if (time == 2.5f)
                    {
                        var particle = particles.Take(count).Single(p => p.randomSeed == seed);
                        if (Mathf.Abs(Mathf.DeltaAngle(firstRotation, particle.rotation)) < 3f || particle.GetCurrentSize(layer) <= firstSize)
                            throw new InvalidOperationException("Не подтверждены вращение и рост клубов.");
                        report.Add("Вращение и увеличение размера частицы подтверждены.");
                    }
                    if (time == 10f && count != 0) throw new InvalidOperationException("Новый дым не завершился за 10 секунд.");
                    report.Add(time.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + ": частиц нового слоя " + count);
                    Capture(camera, target, "shot_" + Mathf.RoundToInt(time * 1000));
                    if (time == 2.5f)
                    {
                        foreach (var renderer in renderers) renderer.enabled = renderer.gameObject == layer.gameObject;
                        Capture(camera, target, "rolling_layer_2500");
                        for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = enabledStates[i];
                    }
                }
                File.WriteAllText(ReportFolder + "/validation.txt", string.Join("\n", report));
                Debug.Log("[NavalGunV2] Проверка появления, вращения, роста и завершения пройдена. Кадры: " + ReportFolder);
            }
            finally
            {
                for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = enabledStates[i];
                foreach (var system in systems) system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                camera.transform.SetPositionAndRotation(position, rotation);
                target.Release();
                Object.DestroyImmediate(target);
            }
        }

        private static void Capture(Camera camera, RenderTexture target, string name)
        {
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            var previous = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(ReportFolder + "/" + name + ".png", pixels.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(pixels); }
        }
    }
}
