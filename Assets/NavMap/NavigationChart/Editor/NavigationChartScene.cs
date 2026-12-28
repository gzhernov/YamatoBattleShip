using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BattleShip.Navigation.Editor
{
    internal static class NavigationChartScene
    {
        private const string ScenePath = "Assets/NavMap/NavigationChart/NavigationChart.unity";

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
            camera.cullingMask = 0;
            camera.orthographic = true;
            GameObject chartObject = new GameObject("Navigation Chart");
            chartObject.AddComponent<NavigationChart>();
            chartObject.AddComponent<NavigationChartSelectionLogger>();
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
    }
}
