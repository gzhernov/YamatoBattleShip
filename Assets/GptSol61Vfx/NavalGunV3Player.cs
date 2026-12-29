using UnityEngine;
using UnityEngine.VFX;

namespace GptSol61Vfx
{
    [ExecuteAlways]
    [RequireComponent(typeof(VisualEffect))]
    public sealed class NavalGunV3Player : MonoBehaviour
    {
        [SerializeField] private VisualEffect visualEffect;
        [SerializeField] private Light flashLight;
        [SerializeField, Min(0f)] private float peakIntensity = 18f;
        [SerializeField, Min(0.01f)] private float lightDuration = 0.12f;

        private float flashStartedAt = float.NegativeInfinity;

        private void Awake()
        {
            if (visualEffect == null) visualEffect = GetComponent<VisualEffect>();
            SetLightIntensity(0f);
        }

        [ContextMenu("Запустить эффект выстрела V3")]
        public void Play()
        {
            if (visualEffect == null) visualEffect = GetComponent<VisualEffect>();
            if (visualEffect == null) return;

            visualEffect.Reinit();
            flashStartedAt = Time.realtimeSinceStartup;
            SetLightIntensity(peakIntensity);
        }

        private void Update()
        {
            if (flashLight == null) return;
            float progress = Mathf.Clamp01((Time.realtimeSinceStartup - flashStartedAt) / lightDuration);
            float fade = 1f - progress;
            SetLightIntensity(peakIntensity * fade * fade);
        }

        private void OnDisable()
        {
            SetLightIntensity(0f);
        }

        private void SetLightIntensity(float intensity)
        {
            if (flashLight == null) return;
            flashLight.intensity = intensity;
            flashLight.enabled = intensity > 0.01f;
        }
    }
}
