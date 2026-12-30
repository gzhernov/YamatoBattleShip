using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace BattleShip.Navigation
{
    internal sealed class NavigationChartCompass
    {
        private const string ResourcePath = "NavigationChartTools/";
        private static readonly Color FallbackInk = new Color32(45, 48, 45, 255);

        private readonly List<CircleMark> circles = new List<CircleMark>();
        private Texture2D atlas;
        private Texture2D cursorTexture;
        private ChartLabelStyle fallbackStyle;
        private ChartLabelStyle labelStyle;
        private ChartLabelStyle activeLabelStyle;
        private double draftLongitude;
        private double draftLatitude;
        private bool active;
        private bool drafting;
        private bool cursorHidden;
        private bool previousCursorVisible;

        public bool IsActive => active;

        public bool ContainsButton(Rect view, Vector2 pointer) => ButtonRect(view).Contains(pointer);

        public bool FindEraseCandidate(Rect view, Vector2 pointer, double longitude,
            double latitude, double pixelsPerDegree, float maxDistanceSquared,
            out int index, out float distanceSquared)
        {
            index = -1;
            distanceSquared = maxDistanceSquared;
            for (int candidate = circles.Count - 1; candidate >= 0; candidate--)
            {
                CircleMark circle = circles[candidate];
                Vector2 center = Project(view, longitude, latitude, pixelsPerDegree,
                    circle.Longitude, circle.Latitude);
                Vector2 radius = new Vector2((float)(circle.DeltaLongitude * pixelsPerDegree),
                    (float)(-circle.DeltaLatitude * pixelsPerDegree));
                float centerDistance = (pointer - center).magnitude;
                float distance = Mathf.Min(centerDistance, Mathf.Abs(centerDistance - radius.magnitude));
                if (radius.sqrMagnitude > 0.01f)
                {
                    float t = Mathf.Clamp01(Vector2.Dot(pointer - center, radius) / radius.sqrMagnitude);
                    distance = Mathf.Min(distance, (pointer - center - radius * t).magnitude);
                }
                float candidateDistance = distance * distance;
                if (candidateDistance > distanceSquared)
                    continue;
                index = candidate;
                distanceSquared = candidateDistance;
            }
            return index >= 0;
        }

        public void EraseAt(int index) => circles.RemoveAt(index);

        public void Load()
        {
            active = false;
            drafting = false;
            atlas = Resources.Load<Texture2D>(ResourcePath + "NavigationTools");
            cursorTexture = Resources.Load<Texture2D>(ResourcePath + "Compass");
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
                active = !active;
                if (!active)
                    Deactivate();
                return true;
            }

            if (!active)
                return false;

            if (!drafting)
            {
                double pointLatitude = latitude - (pointer.y - view.center.y) / pixelsPerDegree;
                if (pointLatitude >= -90 && pointLatitude <= 90)
                {
                    draftLongitude = Wrap(longitude + (pointer.x - view.center.x) / pixelsPerDegree);
                    draftLatitude = pointLatitude;
                    drafting = true;
                }
                return true;
            }

            Vector2 center = Project(view, longitude, latitude, pixelsPerDegree,
                draftLongitude, draftLatitude);
            Vector2 delta = pointer - center;
            if (delta.sqrMagnitude >= 9)
            {
                circles.Add(new CircleMark(draftLongitude, draftLatitude,
                    delta.x / pixelsPerDegree, -delta.y / pixelsPerDegree));
                drafting = false;
            }
            return true;
        }

        public void UpdateCursor(Rect view, Vector2 pointer, bool focused, bool overOtherTool)
        {
            bool showCompass = active && focused && cursorTexture != null && view.Contains(pointer)
                && !ContainsButton(view, pointer) && !overOtherTool;
            if (showCompass == cursorHidden)
                return;

            if (showCompass)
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

        public void Draw(Rect view, Vector2 pointer, double longitude, double latitude,
            double pixelsPerDegree, float lineThickness, Color savedLineColor, Color activeLineColor)
        {
            float unit = Unit(view);
            PrepareLabels(unit, savedLineColor, activeLineColor);
            for (int index = 0; index < circles.Count; index++)
            {
                CircleMark circle = circles[index];
                Vector2 center = Project(view, longitude, latitude, pixelsPerDegree,
                    circle.Longitude, circle.Latitude);
                Vector2 endpoint = center + new Vector2((float)(circle.DeltaLongitude * pixelsPerDegree),
                    (float)(-circle.DeltaLatitude * pixelsPerDegree));
                bool newest = index == circles.Count - 1 && !drafting;
                DrawMeasurement(view, center, endpoint, pixelsPerDegree, unit, newest,
                    lineThickness, savedLineColor, activeLineColor);
            }

            if (active && drafting)
            {
                Vector2 center = Project(view, longitude, latitude, pixelsPerDegree,
                    draftLongitude, draftLatitude);
                DrawMeasurement(view, center, pointer, pixelsPerDegree, unit, true,
                    lineThickness, savedLineColor, activeLineColor);
            }

            DrawButton(view, ToolUnit(view));
            if (cursorHidden)
            {
                float toolUnit = ToolUnit(view);
                ChartDrawing.DrawTexture(new Rect(pointer.x - toolUnit, pointer.y - toolUnit,
                    32 * toolUnit, 32 * toolUnit),
                    cursorTexture, ScaleMode.StretchToFill, true);
            }
        }

        private void PrepareLabels(float unit, Color savedLineColor, Color activeLineColor)
        {
            if (labelStyle == null)
            {
                labelStyle = new ChartLabelStyle() { Alignment = TextAnchor.MiddleCenter };
                activeLabelStyle = new ChartLabelStyle(labelStyle);
            }
            labelStyle.TextColor = savedLineColor;
            activeLabelStyle.TextColor = activeLineColor;
            labelStyle.FontSize = Mathf.RoundToInt(11 * unit);
            activeLabelStyle.FontSize = labelStyle.FontSize;
        }

        private void DrawMeasurement(Rect view, Vector2 center, Vector2 endpoint,
            double pixelsPerDegree, float unit, bool highlighted, float lineThickness,
            Color savedLineColor, Color activeLineColor)
        {
            Vector2 delta = endpoint - center;
            float radius = delta.magnitude;
            if (radius < 3)
                return;

            Color ink = highlighted ? activeLineColor : savedLineColor;
            Color previous = ChartDrawing.Color;
            ChartDrawing.Color = ink;
            float stroke = Mathf.Max(1, lineThickness * unit);
            int segments = Mathf.Clamp(Mathf.CeilToInt(2 * Mathf.PI * radius / (6 * unit)), 48, 256);
            Vector2 last = center + new Vector2(radius, 0);
            for (int index = 1; index <= segments; index++)
            {
                float angle = index * (2 * Mathf.PI / segments);
                Vector2 next = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                DrawLine(view, last, next, stroke);
                last = next;
            }

            DrawLine(view, center, endpoint, stroke);
            Vector2 direction = delta / radius;
            Vector2 perpendicular = new Vector2(-direction.y, direction.x);
            Vector2 arrowBase = endpoint - direction * (12 * unit);
            DrawLine(view, endpoint, arrowBase + perpendicular * (4 * unit), stroke);
            DrawLine(view, endpoint, arrowBase - perpendicular * (4 * unit), stroke);
            ChartDrawing.Color = previous;

            double distanceKm = radius / pixelsPerDegree * (ChartData.MetresPerDegree / 1000);
            Vector2 labelCenter = center - direction * (34 * unit) + perpendicular * (8 * unit);
            string label = distanceKm.ToString("0.0", CultureInfo.InvariantCulture) + " км";
            ChartDrawing.Label(new Rect(labelCenter.x - 44 * unit, labelCenter.y - 9 * unit,
                88 * unit, 18 * unit), label, highlighted ? activeLabelStyle : labelStyle);
        }

        private static void DrawLine(Rect view, Vector2 from, Vector2 to, float stroke)
        {
            Rect bounds = Rect.MinMaxRect(Mathf.Min(from.x, to.x) - stroke,
                Mathf.Min(from.y, to.y) - stroke, Mathf.Max(from.x, to.x) + stroke,
                Mathf.Max(from.y, to.y) + stroke);
            if (!view.Overlaps(bounds))
                return;

            Vector2 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.01f)
                return;
            Vector2 midpoint = (from + to) * 0.5f;
            Matrix4x4 previous = ChartDrawing.Matrix;
            ChartDrawing.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, midpoint);
            ChartDrawing.DrawTexture(new Rect(midpoint.x - length / 2, midpoint.y - stroke / 2,
                length, stroke), Texture2D.whiteTexture);
            ChartDrawing.Matrix = previous;
        }

        private void DrawButton(Rect view, float unit)
        {
            Rect button = ButtonRect(view);
            if (atlas != null)
            {
                float top = active ? 443 : 0;
                Rect source = new Rect(744f / 1024f, 1 - (top + 210) / 1024f,
                    90f / 1024f, 210f / 1024f);
                ChartDrawing.DrawTextureWithTexCoords(button, atlas, source, true);
                return;
            }

            if (fallbackStyle == null)
            {
                fallbackStyle = new ChartLabelStyle() { Alignment = TextAnchor.MiddleCenter };
                fallbackStyle.TextColor = FallbackInk;
            }
            fallbackStyle.FontSize = Mathf.RoundToInt(22 * unit);
            ChartDrawing.Label(button, "Ц", fallbackStyle);
        }

        private static Rect ButtonRect(Rect view)
        {
            float unit = ToolUnit(view);
            return new Rect(view.xMin + 112 * unit, view.yMax - 167 * unit,
                60 * unit, 147 * unit);
        }

        private static Vector2 Project(Rect view, double longitude, double latitude,
            double pixelsPerDegree, double pointLongitude, double pointLatitude) =>
            new Vector2(view.center.x + (float)(Wrap(pointLongitude - longitude) * pixelsPerDegree),
                view.center.y - (float)((pointLatitude - latitude) * pixelsPerDegree));

        private static float Unit(Rect view) => Mathf.Clamp(view.width / 1100f, 0.75f, 3f);

        private static float ToolUnit(Rect view) => Mathf.Clamp(view.width / 1920f, 0.5f, 1.5f);

        private static double Wrap(double value) => value - Math.Floor((value + 180) / 360) * 360;

        private readonly struct CircleMark
        {
            public readonly double Longitude;
            public readonly double Latitude;
            public readonly double DeltaLongitude;
            public readonly double DeltaLatitude;

            public CircleMark(double longitude, double latitude, double deltaLongitude, double deltaLatitude)
            {
                Longitude = longitude;
                Latitude = latitude;
                DeltaLongitude = deltaLongitude;
                DeltaLatitude = deltaLatitude;
            }
        }
    }
}
