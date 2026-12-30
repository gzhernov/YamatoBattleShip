using System;
using System.Collections.Generic;
using UnityEngine;

namespace BattleShip.Navigation
{
    internal sealed class NavigationChartProtractor
    {
        private readonly List<Mark> marks = new List<Mark>();
        private Texture2D atlas, cursor;
        private ChartLabelStyle label;
        private Point vertex, first;
        private int stage;
        private bool active, cursorHidden, previousCursorVisible;

        public bool IsActive => active;
        public bool ContainsButton(Rect view, Vector2 p) => ButtonRect(view).Contains(p);
        public void Load()
        {
            active = false;
            stage = 0;
            atlas = Resources.Load<Texture2D>("NavigationChartTools/NavigationTools 1");
            cursor = Resources.Load<Texture2D>("NavigationChartTools/MouseCurs/Protractor");
        }
        public void Deactivate() { active = false; stage = 0; ReleaseCursor(); }
        public bool HandlePointer(Rect view, Vector2 p, bool pressed, bool rightPressed, double lon, double lat, double scale)
        {
            if (rightPressed && active) { Deactivate(); return true; }
            if (!pressed || !view.Contains(p)) return false;
            if (ContainsButton(view, p)) { if (active) Deactivate(); else active = true; return true; }
            if (!active) return false;
            double pointLat = lat - (p.y - view.center.y) / scale;
            if (pointLat < -90 || pointLat > 90) return true;
            Point point = new Point(Wrap(lon + (p.x - view.center.x) / scale), pointLat);
            if (stage == 0) { vertex = point; stage = 1; }
            else if ((p - Project(view, lon, lat, scale, vertex)).sqrMagnitude >= 9)
            {
                if (stage == 1) { first = point; stage = 2; }
                else { marks.Add(new Mark(vertex, first, point)); stage = 0; }
            }
            return true;
        }
        public void UpdateCursor(Rect view, Vector2 p, bool focused, bool overTool)
        {
            bool show = active && focused && cursor != null && view.Contains(p) && !overTool;
            if (show == cursorHidden) return;
            if (show) { previousCursorVisible = Cursor.visible; Cursor.visible = false; cursorHidden = true; }
            else ReleaseCursor();
        }
        public void ReleaseCursor()
        {
            if (!cursorHidden) return;
            Cursor.visible = previousCursorVisible;
            cursorHidden = false;
        }
        public bool FindEraseCandidate(Rect view, Vector2 p, double lon, double lat, double scale,
            float maxDistanceSquared, out int index, out float distanceSquared)
        {
            index = -1;
            distanceSquared = maxDistanceSquared;
            for (int i = marks.Count - 1; i >= 0; i--)
            {
                Mark m = marks[i];
                Vector2 center = Project(view, lon, lat, scale, m.Vertex);
                float d = Mathf.Min(Distance(p, center, Endpoint(center, m.Vertex, m.First, scale)),
                    Distance(p, center, Endpoint(center, m.Vertex, m.Second, scale)));
                if (d > distanceSquared) continue;
                index = i;
                distanceSquared = d;
            }
            return index >= 0;
        }
        public void EraseAt(int index) => marks.RemoveAt(index);
        public void Draw(Rect view, Vector2 pointer, double lon, double lat, double scale,
            float lineThickness, Color savedColor, Color activeColor)
        {
            float unit = Mathf.Clamp(view.width / 1100f, 0.75f, 3f);
            if (label == null) label = new ChartLabelStyle() { Alignment = TextAnchor.MiddleCenter };
            label.FontSize = Mathf.RoundToInt(11 * unit);
            float stroke = Mathf.Max(1, lineThickness * unit);
            for (int i = 0; i < marks.Count; i++)
            {
                Mark m = marks[i];
                Vector2 center = Project(view, lon, lat, scale, m.Vertex);
                DrawAngle(center, Endpoint(center, m.Vertex, m.First, scale), Endpoint(center, m.Vertex, m.Second, scale),
                    unit, stroke, active && stage == 0 && i == marks.Count - 1 ? activeColor : savedColor);
            }
            if (active && stage > 0)
            {
                Vector2 center = Project(view, lon, lat, scale, vertex);
                if (stage == 1) { Color old = ChartDrawing.Color; ChartDrawing.Color = activeColor; Arrow(center, pointer, unit, stroke); ChartDrawing.Color = old; }
                else DrawAngle(center, Endpoint(center, vertex, first, scale), pointer, unit, stroke, activeColor);
            }
            Rect button = ButtonRect(view);
            if (atlas != null)
            {
                float top = active ? 443 : 0;
                ChartDrawing.DrawTextureWithTexCoords(button, atlas,
                    new Rect(744f / 1024f, 1 - (top + 210) / 1024f, 90f / 1024f, 210f / 1024f), true);
            }
            else ChartDrawing.Label(button, "Угломер", label);
            if (cursorHidden)
            {
                float u = ToolUnit(view);
                ChartDrawing.DrawTexture(new Rect(pointer.x - u, pointer.y - u, 32 * u, 32 * u), cursor, ScaleMode.StretchToFill, true);
            }
        }
        private void DrawAngle(Vector2 center, Vector2 a, Vector2 b, float unit, float stroke, Color color)
        {
            Vector2 da = a - center, db = b - center;
            if (da.sqrMagnitude < 1 || db.sqrMagnitude < 1) return;
            Color old = ChartDrawing.Color;
            ChartDrawing.Color = color;
            Arrow(center, a, unit, stroke);
            Arrow(center, b, unit, stroke);
            float angle = Vector2.SignedAngle(da, db);
            float radius = Mathf.Min(16 * unit, Mathf.Min(da.magnitude, db.magnitude) * 0.4f);
            float start = Mathf.Atan2(da.y, da.x);
            Vector2 last = center + da.normalized * radius;
            int segments = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(angle) / 8));
            for (int i = 1; i <= segments; i++)
            {
                float radians = start + angle * Mathf.Deg2Rad * i / segments;
                Vector2 next = center + new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * radius;
                Line(last, next, stroke);
                last = next;
            }
            ChartDrawing.Color = old;
            label.TextColor = color;
            ChartDrawing.Label(new Rect(center.x + 5 * unit, center.y - 20 * unit, 60 * unit, 18 * unit),
                Mathf.RoundToInt(Mathf.Abs(angle)) + "°", label);
        }
        private static void Arrow(Vector2 from, Vector2 to, float unit, float stroke)
        {
            Vector2 delta = to - from;
            if (delta.sqrMagnitude < 1) return;
            Vector2 d = delta.normalized, side = new Vector2(-d.y, d.x);
            Line(from, to, stroke);
            Line(to, to - d * (10 * unit) + side * (4 * unit), stroke);
            Line(to, to - d * (10 * unit) - side * (4 * unit), stroke);
        }
        private static void Line(Vector2 from, Vector2 to, float stroke)
        {
            Vector2 delta = to - from, mid = (from + to) * 0.5f;
            if (delta.sqrMagnitude < 0.0001f) return;
            Matrix4x4 old = ChartDrawing.Matrix;
            ChartDrawing.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, mid);
            ChartDrawing.DrawTexture(new Rect(mid.x - delta.magnitude / 2, mid.y - stroke / 2, delta.magnitude, stroke), Texture2D.whiteTexture);
            ChartDrawing.Matrix = old;
        }
        private static float Distance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            float t = d.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude) : 0;
            return (p - a - d * t).sqrMagnitude;
        }
        private static Rect ButtonRect(Rect view) { float u = ToolUnit(view); return new Rect(view.xMin + 375 * u, view.yMax - 125 * u, 45 * u, 105 * u); }
        private static float ToolUnit(Rect view) => Mathf.Clamp(view.width / 1920f, 0.5f, 1.5f);
        private static double Wrap(double value) => value - Math.Floor((value + 180) / 360) * 360;
        private static Vector2 Project(Rect view, double lon, double lat, double scale, Point p) =>
            new Vector2(view.center.x + (float)(Wrap(p.Lon - lon) * scale), view.center.y - (float)((p.Lat - lat) * scale));
        private static Vector2 Endpoint(Vector2 center, Point origin, Point p, double scale) =>
            center + new Vector2((float)(Wrap(p.Lon - origin.Lon) * scale), (float)((origin.Lat - p.Lat) * scale));
        private readonly struct Point
        {
            public readonly double Lon, Lat;
            public Point(double lon, double lat) { Lon = lon; Lat = lat; }
        }
        private readonly struct Mark
        {
            public readonly Point Vertex, First, Second;
            public Mark(Point vertex, Point first, Point second) { Vertex = vertex; First = first; Second = second; }
        }
    }
}
