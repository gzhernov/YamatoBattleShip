using UnityEngine;

namespace BattleShip.Navigation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavigationChart))]
    public sealed class NavigationChartSelectionLogger : MonoBehaviour
    {
        private NavigationChart chart;

        private void OnEnable()
        {
            chart = GetComponent<NavigationChart>();
            chart.TileSelected += LogSelection;
        }

        private void OnDisable()
        {
            if (chart != null)
                chart.TileSelected -= LogSelection;
        }

        private void LogSelection(string tileName)
        {
            Debug.Log($"Выбран квадрат TerrainData: {tileName}", this);
        }
    }
}