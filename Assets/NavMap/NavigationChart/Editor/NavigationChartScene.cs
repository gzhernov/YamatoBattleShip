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
            terrain.FindProperty("terrainShader").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader");
            terrain.FindProperty("heightPalette").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>(TerrainPalettePath);
            terrain.ApplyModifiedPropertiesWithoutUndo();
            var visibility = new SerializedObject(camera.gameObject.AddComponent<MapVisibilityController>());
            visibility.FindProperty("mapObject").objectReferenceValue = canvasObject;
            visibility.ApplyModifiedPropertiesWithoutUndo();

            var light = new GameObject("Направленный свет").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(45, -30, 0);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
    }
}
