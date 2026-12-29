using UnityEngine;

namespace GptSol61Vfx
{
    [ExecuteAlways]
    [RequireComponent(typeof(Light))]
    public sealed class NavalGunFlashLight : MonoBehaviour
    {
        [Tooltip("Яркость светового импульса при каждом выстреле.")]
        [SerializeField, Min(0f)] private float peakIntensity = 18f;
        [Tooltip("Длительность светового импульса в секундах.")]
        [SerializeField, Min(0.01f)] private float duration = 0.12f;
        private Light flashLight;
        private ParticleSystem emitter;

        private void OnEnable()
        {
            flashLight = GetComponent<Light>();
            emitter = GetComponentInParent<ParticleSystem>();
            Update();
        }

        private void Update()
        {
            // Время корневой системы одинаково работает в игре, предпросмотре и при повторном запуске.
            float progress = emitter != null && (emitter.isPlaying || (!Application.isPlaying && emitter.time > 0f)) ? Mathf.Clamp01(emitter.time / duration) : 1f;
            flashLight.intensity = peakIntensity * (1f - progress) * (1f - progress);
            flashLight.enabled = flashLight.intensity > 0.01f;
        }

        private void OnDisable()
        {
            if (flashLight != null)
            {
                flashLight.intensity = 0f;
                flashLight.enabled = false;
            }
        }
    }
}

