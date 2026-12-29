using UnityEngine;
using UnityEditor;
using UnityEngine.VFX;

namespace KimiVfx
{
    /// <summary>
    /// Проигрывает выстрел в инспекторе, включая симуляцию без входа в режим игры.
    /// </summary>
    [CustomEditor(typeof(CannonVfxController))]
    public class CannonVfxControllerEditor : Editor
    {
        private CannonVfxController previewController;
        private ParticleSystem[] previewSystems;
        private VisualEffect previewEffect;
        private double previewEndTime;
        private double previousTime;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space(10f);
            var controller = (CannonVfxController)target;
            var buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                fixedHeight = 32f
            };
            if (GUILayout.Button("Проиграть выстрел", buttonStyle)) StartPreview(controller);
            if (previewController == controller)
                EditorGUILayout.HelpBox("Эффект проигрывается в окне Scene…", MessageType.None);
        }

        private void StartPreview(CannonVfxController controller)
        {
            StopPreview();
            controller.Play();
            if (Application.isPlaying) return;
            var root = serializedObject.FindProperty("vfxRoot").objectReferenceValue as GameObject;
            if (root == null && controller.transform.childCount > 0)
                root = controller.transform.GetChild(0).gameObject;
            if (root == null) return;
            previewEffect = root.GetComponent<VisualEffect>();
            if (previewEffect != null)
            {
                previewController = controller;
                previousTime = EditorApplication.timeSinceStartup;
                previewEndTime = previousTime + 10.0;
                EditorApplication.update += PreviewUpdate;
                return;
            }
            previewSystems = root.GetComponentsInChildren<ParticleSystem>(true);
            foreach (var system in previewSystems) system.Simulate(0f, false, true, false);
            previewController = controller;
            previousTime = EditorApplication.timeSinceStartup;
            previewEndTime = previousTime + 10.0;
            EditorApplication.update += PreviewUpdate;
        }

        private void PreviewUpdate()
        {
            double now = EditorApplication.timeSinceStartup;
            if (previewController == null || now > previewEndTime || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                StopPreview();
                return;
            }
            // Перерисовка сама по себе не двигает невыбранные системы частиц в редакторе.
            float delta = Mathf.Min((float)(now - previousTime), 0.1f);
            previousTime = now;
            if (previewEffect != null && previewEffect.isActiveAndEnabled)
                previewEffect.Simulate(delta, 1u);
            if (previewSystems != null)
                foreach (var system in previewSystems)
                    if (system != null && system.gameObject.activeInHierarchy)
                        system.Simulate(delta, false, false, false);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            Repaint();
        }

        private void StopPreview()
        {
            EditorApplication.update -= PreviewUpdate;
            if (previewSystems != null)
                foreach (var system in previewSystems)
                    if (system != null) system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            previewSystems = null;
            previewEffect = null;
            previewController = null;
        }

        private void OnDisable()
        {
            StopPreview();
        }
    }
}
