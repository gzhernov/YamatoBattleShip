using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace BattleShip.Navigation
{
    internal sealed class NavigationChartRuler
    {
        private const string ResourcePath = "NavigationChartTools/";
        private readonly List<Measurement> measurements = new List<Measurement>();
        private Texture2D atlas;
        private Texture2D cursorTexture;
        private ChartLabelStyle labelStyle;
        private ChartLabelStyle activeLabelStyle;
        private Coordinate start;
        private bool active;
        private bool drafting;
        private bool cursorHidden;
        private bool previousCursorVisible;

        public bool IsActive => active;

        public bool ContainsButton(Rect view, Vector2 pointer) => ButtonRect(view).Contains(pointer);

        public void Load()
        {
            active = false;
            drafting = false;
            atlas = Resources.Load<Texture2D>(ResourcePath + "NavigationTools");
            cursorTexture = Resources.Load<Texture2D>(ResourcePath + "Line");
        }

        public void Deactivate()
        {
            active = false;
            drafting = false;
            ReleaseCursor();
        }

        public bool HandlePointer(Rect view, Vector2 pointer, bool pressed, bool rightPressed,
            double longitude, double latitude, double pixelsPerDegree)
        {
            if (rightPressed && active)
            {
                Deactivate();
                return true;
            }

            if (!pressed || !view.Contains(pointer))
                return false;

            if (ContainsButton(view, pointer))
            {
                if (active)
                    Deactivate();
                else
                    active = true;
                return true;
            }

            if (!active)
                return false;

            if (!TryCoordinate(view, pointer, longitude, latitude, pixelsPerDegree, out Coordinate point))
                return true;

            if (!drafting)
            {
                start = point;
                drafting = true;
            }
            else
            {
                Vector2 origin = Project(view, longitude, latitude, pixelsPerDegree, start);
                if ((pointer - origin).sqrMagnitude >= 9)
                {
                    measurements.Add(new Measurement(start, point));
                    drafting = false;
                }
            }
            return true;
        }

        public void UpdateCursor(Rect view, Vector2 pointer, bool focused, bool overOtherTool)
        {
            bool show = active && focused && cursorTexture != null && view.Contains(pointer)
                && !ContainsButton(view, pointer) && !overOtherTool;
            if (show == cursorHidden)
                return;

            if (show)
            {
                previousCursorVisible = Cursor.visible;
                Cursor.visible = false;
                cursorHidden = true;
            }
            else
                ReleaseCursor();
        }

        public void ReleaseCursor()
        {
            if (!cursorHidden)
                return;
            Cursor.visible = previousCursorVisible;
            cursorHidden = false;
        }

        public bool FindEraseCandidate(Rect view, Vector2 pointer, double longitude,
            double latitude, double pixelsPerDegree, float maxDistanceSquared,
            out int index, out float distanceSquared)
        {
            index = -1;
            distanceSquared = maxDistanceSquared;
            for (int candidate = measurements.Count - 1; candidate >= 0; candidate--)
            {
                Measurement measurement = measurements[candidate];
                Vector2 from = Project(view, longitude, latitude, pixelsPerDegree, measurement.From);
                Vector2 to = EndPoint(from, measurement, pixelsPerDegree);
                Vector2 segment = to - from;
                float t = segment.sqrMagnitude > 0
                    ? Mathf.Clamp01(Vector2.Dot(pointer - from, segment) / segment.sqrMagnitude) : 0;
                float distance = (pointer - from - segment * t).sqrMagnitude;
                if (distance > distanceSquared)
                    continue;
                index = candidate;
                distanceSquared = distance;
            }
            return index >= 0;
        }

        public void EraseAt(int index) => measurements.RemoveAt(index);

        public void Draw(Rect view, Vector2 pointer, double longitude, double latitude,
            double pixelsPerDegree, float lineThickness, Color savedLineColor, Color activeLineColor)
        {
            float unit = Mathf.Clamp(view.width / 1100f, 0.75f, 3f);
            if (labelStyle == null)
            {
                labelStyle = new ChartLabelStyle() { Alignment = TextAnchor.MiddleCenter };
                activeLabelStyle = new ChartLabelStyle(labelStyle);
            }
            labelStyle.TextColor = savedLineColor;
            activeLabelStyle.TextColor = activeLineColor;
            labelStyle.FontSize = Mathf.RoundToInt(11 * unit);
            activeLabelStyle.FontSize = labelStyle.FontSize;
            float stroke = Mathf.Max(1, lineThickness * unit);

            for (int i = 0; i < measurements.Count; i++)
            {
                Measurement measurement = measurements[i];
                Vector2 from = Project(view, longitude, latitude, pixelsPerDegree, measurement.From);
                Vector2 to = EndPoint(from, measurement, pixelsPerDegree);
                bool highlighted = active && !drafting && i == measurements.Count - 1;
                DrawMeasurement(from, to, DistanceKm(measurement.From, measurement.To), unit,
                    stroke, highlighted ? activeLineColor : savedLineColor,
                    highlighted ? activeLabelStyle : labelStyle);
            }

            if (active && drafting)
            {
                Vector2 from = Project(view, longitude, latitude, pixelsPerDegree, start);
                if (TryCoordinate(view, pointer, longitude, latitude, pixelsPerDegree, out Coordinate end))
                {
                    var measurement = new Measurement(start, end);
                    DrawMeasurement(from, EndPoint(from, measurement, pixelsPerDegree),
                        DistanceKm(start, end), unit, stroke, activeLineColor, activeLabelStyle);
                }
            }

            Rect button = ButtonRect(view);
            if (atlas != null)
            {
                float top = active ? 443 : 0;
                Rect source = new Rect(0, 1 - (top + 407) / 1024f, 200f / 1024f, 407f / 1024f);
                ChartDrawing.DrawTextureWithTexCoords(button, atlas, source, true);
            }
            else
                ChartDrawing.Label(button, "Линейка", labelStyle);

            if (cursorHidden)
            {
                float toolUnit = ToolUnit(view);
                ChartDrawing.DrawTexture(new Rect(pointer.x - toolUnit, pointer.y - toolUnit,
                    32 * toolUnit, 32 * toolUnit), cursorTexture, ScaleMode.StretchToFill, true);
            }
        }

        private static void DrawMeasurement(Vector2 from, Vector2 to, double distance, float unit,
            float stroke, Color color, ChartLabelStyle style)
        {
            Color previous = ChartDrawing.Color;
            ChartDrawing.Color = color;
            DrawLine(from, to, stroke);
            float cross = 4 * unit;
            DrawLine(from - Vector2.right * cross, from + Vector2.right * cross, stroke);
            DrawLine(from - Vector2.up * cross, from + Vector2.up * cross, stroke);
            DrawLine(to - Vector2.right * cross, to + Vector2.right * cross, stroke);
            DrawLine(to - Vector2.up * cross, to + Vector2.up * cross, stroke);
            ChartDrawing.Color = previous;
            ChartDrawing.Label(new Rect(from.x - 52 * unit, from.y - 9 * unit, 44 * unit, 18 * unit), "0.0", style);
            string text = distance.ToString("0.0", CultureInfo.InvariantCulture) + " км";
            ChartDrawing.Label(new Rect(to.x + 5 * unit, to.y - 19 * unit, 90 * unit, 18 * unit), text, style);
        }

        private static void DrawLine(Vector2 from, Vector2 to, float stroke)
        {
            Vector2 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.01f)
                return;
            Vector2 middle = (from + to) * 0.5f;
            Matrix4x4 previous = ChartDrawing.Matrix;
            ChartDrawing.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, middle);
            ChartDrawing.DrawTexture(new Rect(middle.x - length / 2, middle.y - stroke / 2,
                length, stroke), Texture2D.whiteTexture);
            ChartDrawing.Matrix = previous;
        }

        private static bool TryCoordinate(Rect view, Vector2 pointer, double longitude,
            double latitude, double pixelsPerDegree, out Coordinate coordinate)
        {
            double lat = latitude - (pointer.y - view.center.y) / pixelsPerDegree;
            coordinate = new Coordinate(Wrap(longitude + (pointer.x - view.center.x) / pixelsPerDegree), lat);
            return lat >= -90 && lat <= 90;
        }

        private static Vector2 Project(Rect view, double longitude, double latitude,
            double pixelsPerDegree, Coordinate point) =>
            new Vector2(view.center.x + (float)(Wrap(point.Longitude - longitude) * pixelsPerDegree),
                view.center.y - (float)((point.Latitude - latitude) * pixelsPerDegree));

        private static Vector2 EndPoint(Vector2 from, Measurement measurement, double pixelsPerDegree) =>
            from + new Vector2((float)(Wrap(measurement.To.Longitude - measurement.From.Longitude) * pixelsPerDegree),
                (float)((measurement.From.Latitude - measurement.To.Latitude) * pixelsPerDegree));

        private static double DistanceKm(Coordinate from, Coordinate to)
        {
            const double radians = Math.PI / 180;
            double a = Math.Pow(Math.Sin((to.Latitude - from.Latitude) * radians / 2), 2)
                + Math.Cos(from.Latitude * radians) * Math.Cos(to.Latitude * radians)
                * Math.Pow(Math.Sin(Wrap(to.Longitude - from.Longitude) * radians / 2), 2);
            a = Math.Max(0, Math.Min(1, a));
            return 2 * ChartData.MetresPerDegree * 180 / Math.PI
                * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a)) / 1000;
        }

        private static Rect ButtonRect(Rect view)
        {
            float unit = ToolUnit(view);
            return new Rect(view.xMin + 265 * unit, view.yMax - 220 * unit, 100 * unit, 203.5f * unit);
        }

        private static float ToolUnit(Rect view) => Mathf.Clamp(view.width / 1920f, 0.5f, 1.5f);

        private static double Wrap(double value) => value - Math.Floor((value + 180) / 360) * 360;

        private readonly struct Coordinate
        {
            public readonly double Longitude;
            public readonly double Latitude;

            public Coordinate(double longitude, double latitude)
            {
                Longitude = longitude;
                Latitude = latitude;
            }
        }

        private readonly struct Measurement
        {
            public readonly Coordinate From;
            public readonly Coordinate To;

            public Measurement(Coordinate from, Coordinate to)
            {
                From = from;
                To = to;
            }
        }
    }
}
