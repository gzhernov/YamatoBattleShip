using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BattleShip.Navigation.Editor
{
    internal static class NavigationChartScene
    {
        private const string ScenePath = "Assets/NavMap/NavigationChart/NavigationChart.unity";
        private const string MaterialPath = "Assets/NavMap/NavigationChart/Resources/NavigationChart.mat";
        private const string TerrainPalettePath = "Assets/NavMap/NavigationChart/Resources/NavigationChartTerrainPalette.png";

        [MenuItem("Tools/Navigation Chart/Open Scene")]
        private static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                CreateScene();
            else
                EditorSceneManager.OpenScene(ScenePath);
        }

        public static void CreateScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Chart Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(32, 62, 69, 255);
            camera.cullingMask = ~0;
            camera.orthographic = true;
            var canvasObject = new GameObject("Navigation Chart Canvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.layer = LayerMask.NameToLayer("UI");
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var chartObject = new GameObject("Navigation Chart", typeof(RectTransform), typeof(RectMask2D));
            chartObject.layer = canvasObject.layer;
            RectTransform viewport = chartObject.GetComponent<RectTransform>();
            viewport.SetParent(canvasObject.transform, false);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            NavigationChart chart = chartObject.AddComponent<NavigationChart>();
            var serializedChart = new SerializedObject(chart);
            serializedChart.FindProperty("mapViewport").objectReferenceValue = viewport;
            serializedChart.FindProperty("chartMaterial").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            serializedChart.ApplyModifiedPropertiesWithoutUndo();
            chartObject.AddComponent<NavigationChartSelectionLogger>();

            var terrain = new SerializedObject(camera.gameObject.AddComponent<NavigationChartTerrain>());
            terrain.FindProperty("chart").objectReferenceValue = chart;
            terrain.FindProperty("previewCamera").objectReferenceValue = camera;
            terrain.FindProperty("heightPalette").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>(TerrainPalettePath);
            ConfigureForestProfiles(terrain);
            terrain.ApplyModifiedPropertiesWithoutUndo();
            var visibility = new SerializedObject(camera.gameObject.AddComponent<MapVisibilityController>());
            visibility.FindProperty("mapObject").objectReferenceValue = canvasObject;
            visibility.ApplyModifiedPropertiesWithoutUndo();

            var light = new GameObject("Направленный свет").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(45, -30, 0);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
        private static void ConfigureForestProfiles(SerializedObject terrain)
        {
            const string root = "Assets/Plugins/Crest/Crest-Examples/PirateCove/Props/";
            GameObject palm = AssetDatabase.LoadAssetAtPath<GameObject>(root + "Yughues Free Palm Trees/Palm_single_LOD.prefab");
            GameObject tree = AssetDatabase.LoadAssetAtPath<GameObject>(root + "Sketchfab_FREE/by_v124entkl/low-poly-realistic-trees-pack/real-tree_01_LOD.prefab");
            GameObject bush = AssetDatabase.LoadAssetAtPath<GameObject>(root + "Stylized Vegetation Pack Free/Prefabs/Bush_01.prefab");
            string[] names = { "Forest", "Forest_autumn", "Forest_winter", "Alpine", "Alpine_winter", "Jungle" };
            SerializedProperty profiles = terrain.FindProperty("forestProfiles");
            profiles.arraySize = names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                SerializedProperty profile = profiles.GetArrayElementAtIndex(i);
                profile.FindPropertyRelative("forestName").stringValue = names[i];
                SerializedProperty plants = profile.FindPropertyRelative("plants");
                bool jungle = names[i] == "Jungle";
                bool hasBush = jungle || names[i].StartsWith("Forest");
                plants.arraySize = 1 + (jungle ? 1 : 0) + (hasBush ? 1 : 0);
                int index = 0;
                if (jungle)
                    ConfigurePlant(plants.GetArrayElementAtIndex(index++), palm, 5f, new Vector2(0.3f, 0.53f));
                ConfigurePlant(plants.GetArrayElementAtIndex(index++), tree, 3f, new Vector2(0.65f, 1.05f));
                if (hasBush)
                    ConfigurePlant(plants.GetArrayElementAtIndex(index), bush, 2f, new Vector2(1f, 1.4f));
            }
        }

        private static void ConfigurePlant(SerializedProperty plant, GameObject prefab, float weight, Vector2 scale)
        {
            plant.FindPropertyRelative("prefab").objectReferenceValue = prefab;
            plant.FindPropertyRelative("weight").floatValue = weight;
            plant.FindPropertyRelative("scaleRange").vector2Value = scale;
        }
    }
}
