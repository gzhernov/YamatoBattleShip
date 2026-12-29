using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace KimiVfx
{
    /// <summary>
    /// Добавляет контроллер выстрела (CannonVfxController) на объект VfxPoint
    /// сцены ArtilerryVfx и привязывает к нему эффект CannonFire.
    /// </summary>
    public static class KimiCannonControllerInstaller
    {
        private const string ScenePath = "Assets/ArtilerryVfx.unity";
        private const string TargetName = "VfxPoint";

        [MenuItem("KimiVfx/Добавить контроллер на VfxPoint")]
        public static void Install()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject target = GameObject.Find(TargetName);
            if (target == null)
            {
                Debug.LogError("[KimiVfx] Объект " + TargetName + " не найден на сцене " + ScenePath);
                return;
            }

            // Не дублируем компонент, если он уже добавлен
            CannonVfxController controller = target.GetComponent<CannonVfxController>();
            if (controller == null)
            {
                controller = target.AddComponent<CannonVfxController>();
                Debug.Log("[KimiVfx] Контроллер добавлен на " + TargetName);
            }
            else
            {
                Debug.Log("[KimiVfx] Контроллер уже есть на " + TargetName);
            }

            // Привязываем корень эффекта, если он лежит внутри VfxPoint
            Transform vfxRoot = target.transform.Find("CannonFire");
            if (vfxRoot != null)
            {
                SerializedObject so = new SerializedObject(controller);
                so.FindProperty("vfxRoot").objectReferenceValue = vfxRoot.gameObject;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning("[KimiVfx] CannonFire не найден внутри " + TargetName +
                    ", контроллер возьмёт первый дочерний объект автоматически.");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[KimiVfx] Сцена сохранена: " + ScenePath);
        }
    }
}
