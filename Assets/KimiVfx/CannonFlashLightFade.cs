using UnityEngine;

namespace KimiVfx
{
    /// <summary>
    /// Плавно гасит свет вспышки выстрела за короткое время,
    /// после чего отключает объект, чтобы не тратить ресурсы.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class CannonFlashLightFade : MonoBehaviour
    {
        [Tooltip("Время затухания света в секундах")]
        [SerializeField] private float fadeTime = 0.15f;

        private Light flashLight;
        private float startIntensity;
        private float timer;

        private void OnEnable()
        {
            // Запоминаем исходную яркость при каждом включении (важно при переиспользовании)
            flashLight = GetComponent<Light>();
            startIntensity = flashLight.intensity;
            timer = 0f;
        }

        private void Update()
        {
            timer += Time.deltaTime;
            float t = Mathf.Clamp01(timer / fadeTime);

            // Экспоненциальный спад выглядит естественнее линейного для вспышки
            flashLight.intensity = Mathf.Lerp(startIntensity, 0f, t * t);

            if (t >= 1f)
            {
                gameObject.SetActive(false);
            }
        }
    }
}
