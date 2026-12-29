using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace KimiVfx
{
    /// <summary>
    /// Собирает префаб выстрела корабельного орудия (CannonFire) по референсам:
    /// яркое ядро вспышки, свечение, искры, долгоживущий дым и импульс света.
    /// Структура повторяет подход WarFX, но с шейдерами URP.
    /// </summary>
    public static class KimiCannonVfxBuilder
    {
        private const string Folder = "Assets/KimiVfx";
        private const string MaterialsFolder = Folder + "/Materials";
        private const string PrefabPath = Folder + "/CannonFire.prefab";
        private const string ScenePath = "Assets/ArtilerryVfx.unity";
        private const string SceneParentName = "VfxPoint";

        /// <summary>
        /// Точка входа для пакетного режима и меню Unity.
        /// </summary>
        [MenuItem("KimiVfx/Собрать префаб выстрела орудия")]
        public static void Build()
        {
            EnsureFolders();

            // Материалы на шейдере URP Particles/Unlit
            Material flashMat = CreateParticleMaterial("CannonFlash_Additive", additive: true,
                new Color(4f, 3f, 1.6f, 1f)); // яркость выше 1 — для Bloom
            Material glowMat = CreateParticleMaterial("CannonGlow_Additive", additive: true,
                new Color(2f, 1.1f, 0.4f, 0.7f));
            Material sparksMat = CreateParticleMaterial("CannonSparks_Additive", additive: true,
                new Color(3f, 1.6f, 0.5f, 1f));
            Material smokeMat = CreateParticleMaterial("CannonSmoke_Alpha", additive: false,
                new Color(0.25f, 0.24f, 0.23f, 1f)); // тёмно-серый дым как на референсах

            // Корень эффекта
            GameObject root = new GameObject("CannonFire");

            BuildFlashCore(root, flashMat);
            BuildGlow(root, glowMat);
            BuildSparks(root, sparksMat);
            BuildSmoke(root, smokeMat);
            BuildFlashLight(root);

            // Сохраняем префаб
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("[KimiVfx] Префаб сохранён: " + PrefabPath);

            AddToScene(prefab);
            AssetDatabase.SaveAssets();
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                AssetDatabase.CreateFolder("Assets", "KimiVfx");
            }
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
            {
                AssetDatabase.CreateFolder(Folder, "Materials");
            }
        }

        private static Material CreateParticleMaterial(string name, bool additive, Color color)
        {
            string path = MaterialsFolder + "/" + name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }

            // _Blend: 0 — Alpha, 2 — Additive
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetColor("_BaseColor", color);

            // Стандартная мягкая круглая частица Unity
            Texture2D tex = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
            mat.SetTexture("_BaseMap", tex);
            return mat;
        }

        /// <summary>
        /// Ядро вспышки: одна очень яркая частица на пару кадров (приём из WarFX).
        /// </summary>
        private static void BuildFlashCore(GameObject root, Material mat)
        {
            ParticleSystem ps = CreateChildSystem(root, "FlashCore", mat, ParticleSystemRenderMode.Billboard);
            var main = ps.main;
            main.duration = 0.3f;
            main.startLifetime = 0.06f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(3f, 4.5f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.maxParticles = 4;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        }

        /// <summary>
        /// Мягкое оранжевое свечение вокруг ядра, живёт чуть дольше вспышки.
        /// </summary>
        private static void BuildGlow(GameObject root, Material mat)
        {
            ParticleSystem ps = CreateChildSystem(root, "Glow", mat, ParticleSystemRenderMode.Billboard);
            var main = ps.main;
            main.duration = 0.3f;
            main.startLifetime = 0.12f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(6f, 8f);

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        }

        /// <summary>
        /// Искры и несгоревшие частицы пороха: быстрый веер по конусу вдоль ствола.
        /// </summary>
        private static void BuildSparks(GameObject root, Material mat)
        {
            ParticleSystem ps = CreateChildSystem(root, "Sparks", mat, ParticleSystemRenderMode.Stretch);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.lengthScale = 4f; // вытягиваем искры по направлению движения

            var main = ps.main;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(30f, 55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.2f);
            main.gravityModifier = 1f;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 25) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.3f;
        }

        /// <summary>
        /// Дым — главный носитель масштаба: тёмное облако, долго расширяется и поднимается.
        /// </summary>
        private static void BuildSmoke(GameObject root, Material mat)
        {
            ParticleSystem ps = CreateChildSystem(root, "Smoke", mat, ParticleSystemRenderMode.Billboard);
            var main = ps.main;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 12f);
            main.startSize = new ParticleSystem.MinMaxCurve(5f, 8f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.05f; // лёгкая всплывучесть горячего дыма
            main.maxParticles = 64;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 12) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 30f;
            shape.radius = 0.5f;

            // Дым разрастается к концу жизни
            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 2.5f)));

            // Появление и затухание по альфе
            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.85f, 0.1f),
                    new GradientAlphaKey(0.6f, 0.5f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = gradient;

            // Медленное вращение клубов
            var rotationOverLifetime = ps.rotationOverLifetime;
            rotationOverLifetime.enabled = true;
            rotationOverLifetime.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        }

        /// <summary>
        /// Импульс точечного света: резко вспыхивает и гаснет скриптом CannonFlashLightFade.
        /// </summary>
        private static void BuildFlashLight(GameObject root)
        {
            GameObject lightObj = new GameObject("FlashLight");
            lightObj.transform.SetParent(root.transform, false);

            Light light = lightObj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.7f, 0.35f);
            light.intensity = 6f;
            light.range = 40f;
            light.shadows = LightShadows.None;

            lightObj.AddComponent<CannonFlashLightFade>();
        }

        private static ParticleSystem CreateChildSystem(GameObject root, string name, Material mat,
            ParticleSystemRenderMode renderMode)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(root.transform, false);

            ParticleSystem ps = child.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = true;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = renderMode;
            renderer.material = mat;
            return ps;
        }

        /// <summary>
        /// Добавляет экземпляр префаба в объект VfxPoint на сцене ArtilerryVfx.
        /// </summary>
        private static void AddToScene(GameObject prefab)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject parent = GameObject.Find(SceneParentName);
            if (parent == null)
            {
                Debug.LogError("[KimiVfx] Объект " + SceneParentName + " не найден на сцене " + ScenePath);
                return;
            }

            // Не дублируем, если эффект уже добавлен
            if (parent.transform.Find("CannonFire") != null)
            {
                Debug.Log("[KimiVfx] CannonFire уже есть в " + SceneParentName);
                return;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.transform.SetParent(parent.transform, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[KimiVfx] CannonFire добавлен в " + SceneParentName + " на сцене " + ScenePath);
        }
    }
}
