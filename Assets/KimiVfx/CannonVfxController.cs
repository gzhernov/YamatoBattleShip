using UnityEngine;
using GptSol61Vfx;

namespace KimiVfx
{
    /// <summary>
    /// Управляет проигрыванием эффекта выстрела орудия (CannonFire).
    /// Запускает все дочерние системы частиц и заново включает свет вспышки.
    /// </summary>
    public class CannonVfxController : MonoBehaviour
    {
        [Tooltip("Корень эффекта выстрела. Если не задан, ищется среди дочерних объектов.")]
        [SerializeField] private GameObject vfxRoot;

        /// <summary>
        /// Проигрывает эффект выстрела полностью: вспышка, искры, дым и свет.
        /// Работает и в Play-режиме, и в редакторе (из кнопки инспектора).
        /// </summary>
        public void Play()
        {
            // Корень ищем при каждом вызове: Awake в редакторе не срабатывает
            GameObject root = ResolveVfxRoot();
            if (root == null)
            {
                Debug.LogWarning("[KimiVfx] Эффект не найден: у " + name + " нет дочерних объектов");
                return;
            }

            var graphPlayer = root.GetComponent<NavalGunV3Player>();
            if (graphPlayer != null)
            {
                graphPlayer.Play();
                return;
            }

            // Свет гасит сам себя и отключается, поэтому перед выстрелом включаем заново
            Transform lightTransform = root.transform.Find("FlashLight");
            if (lightTransform != null)
            {
                lightTransform.gameObject.SetActive(true);
            }

            // Перезапускаем все дочерние системы частиц с начала
            ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
            foreach (ParticleSystem ps in systems)
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Play(true);
            }
        }

        /// <summary>
        /// Возвращает корень эффекта: заданный в инспекторе или первый дочерний объект.
        /// </summary>
        private GameObject ResolveVfxRoot()
        {
            if (vfxRoot != null)
            {
                return vfxRoot;
            }
            return transform.childCount > 0 ? transform.GetChild(0).gameObject : null;
        }
    }
}
