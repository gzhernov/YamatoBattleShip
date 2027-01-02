using UnityEngine;

namespace BattleShip.Navigation
{
    public enum ChartMarkerType
    {
        Generic,
        PlayerShip
    }

    public sealed class ChartMarker
    {
        public ChartMarkerType Type { get; set; }
        public double Longitude { get; set; }
        public double Latitude { get; set; }
        public bool Visible { get; set; } = true;
        public float Size { get; set; } = 18f;
        public float Rotation { get; set; } = 45f;
        public Color Color { get; set; } = new Color32(108, 239, 255, 255);
        public Color OutlineColor { get; set; } = new Color32(9, 35, 44, 255);
    }

    public readonly struct ChartGeoReference
    {
        private readonly double originLongitude;
        private readonly double originLatitude;

        public ChartGeoReference(double originLongitude, double originLatitude)
        {
            this.originLongitude = originLongitude;
            this.originLatitude = originLatitude;
        }

        public (double longitude, double latitude) ToChartCoordinates(double x, double z)
        {
            return (originLongitude + x / ChartData.MetresPerDegree,
                originLatitude + z / ChartData.MetresPerDegree);
        }
    }

    [DisallowMultipleComponent]
    public sealed class ShipMapMarker : MonoBehaviour
    {
        private NavigationChart chart;
        private ShipMovementController ship;
        private ChartGeoReference geoReference;
        private ChartMarker marker;

        public void Initialize(NavigationChart chart, ShipMovementController ship,
            double originLongitude, double originLatitude)
        {
            Disconnect();
            this.chart = chart;
            this.ship = ship;
            geoReference = new ChartGeoReference(originLongitude, originLatitude);
            marker = new ChartMarker { Type = ChartMarkerType.PlayerShip };
            if (isActiveAndEnabled)
                Connect();
        }

        private void OnEnable()
        {
            Connect();
        }

        private void OnDisable()
        {
            Disconnect();
        }

        private void Connect()
        {
            if (ship == null || chart == null || marker == null)
                return;

            ship.WorldPositionChanged += UpdatePosition;
            UpdatePosition(ship.WorldPositionX, ship.WorldPositionZ);
            chart.RegisterMarker(marker);
        }

        private void Disconnect()
        {
            if (ship != null)
                ship.WorldPositionChanged -= UpdatePosition;
            if (chart != null && marker != null)
                chart.UnregisterMarker(marker);
        }

        private void UpdatePosition(double x, double z)
        {
            (marker.Longitude, marker.Latitude) = geoReference.ToChartCoordinates(x, z);
        }
    }
}
