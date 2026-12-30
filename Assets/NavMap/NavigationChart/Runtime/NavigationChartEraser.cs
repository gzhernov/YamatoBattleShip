using UnityEngine;

namespace BattleShip.Navigation
{
    internal sealed class NavigationChartEraser
    {
        private const string ResourcePath = "NavigationChartTools/";
        private static readonly Color FallbackInk = new Color32(45, 48, 45, 255);

        private Texture2D atlas;
        private Texture2D cursorTexture;
        private ChartLabelStyle fallbackStyle;
        private bool active;
        private bool cursorHidden;
        private bool previousCursorVisible;

        private enum EraseTarget { None, Route, Pencil, Compass, Ruler, Protractor }

        public bool IsActive => active;

        public bool ContainsButton(Rect view, Vector2 pointer) => ButtonRect(view).Contains(pointer);

        public void Load()
        {
            active = false;
            atlas = Resources.Load<Texture2D>(ResourcePath + "NavigationTools");
            cursorTexture = Resources.Load<Texture2D>(ResourcePath + "Eraser");
        }

        public void Deactivate()
        {
            active = false;
            ReleaseCursor();
        }

        public bool HandlePointer(Rect view, Vector2 pointer, bool pressed, bool rightPressed,
            double longitude, double latitude, double pixelsPerDegree,
            NavigationChartPencil pencil, NavigationChartCompass compass, NavigationChartRoute route,
            NavigationChartRuler ruler, NavigationChartProtractor protractor)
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
                    ReleaseCursor();
                return true;
            }

            if (!active)
                return false;

            float radius = 18 * ToolUnit(view);
            float bestDistance = radius * radius;
            int bestIndex = -1;
            EraseTarget target = EraseTarget.None;
            if (route.FindEraseCandidate(view, pointer, longitude, latitude, pixelsPerDegree,
                bestDistance, out int index, out float distance))
            {
                bestIndex = index;
                bestDistance = distance;
                target = EraseTarget.Route;
            }
            if (pencil.FindEraseCandidate(view, pointer, longitude, latitude, pixelsPerDegree,
                bestDistance, out index, out distance) && distance < bestDistance)
            {
                bestIndex = index;
                bestDistance = distance;
                target = EraseTarget.Pencil;
            }
            if (compass.FindEraseCandidate(view, pointer, longitude, latitude, pixelsPerDegree,
                bestDistance, out index, out distance) && distance < bestDistance)
            {
                bestIndex = index;
                bestDistance = distance;
                target = EraseTarget.Compass;
            }

            if (ruler.FindEraseCandidate(view, pointer, longitude, latitude, pixelsPerDegree,
                bestDistance, out index, out distance) && distance < bestDistance)
            {
                bestIndex = index;
                bestDistance = distance;
                target = EraseTarget.Ruler;
            }

            if (protractor.FindEraseCandidate(view, pointer, longitude, latitude, pixelsPerDegree,
                bestDistance, out index, out distance) && distance < bestDistance)
            {
                bestIndex = index;
                target = EraseTarget.Protractor;
            }

            switch (target)
            {
                case EraseTarget.Protractor:
                    protractor.EraseAt(bestIndex);
                    break;
                case EraseTarget.Ruler:
                    ruler.EraseAt(bestIndex);
                    break;
                case EraseTarget.Route:
                    route.EraseAt(bestIndex);
                    break;
                case EraseTarget.Pencil:
                    pencil.EraseAt(bestIndex);
                    break;
                case EraseTarget.Compass:
                    compass.EraseAt(bestIndex);
                    break;
            }
            return true;
        }

        public void UpdateCursor(Rect view, Vector2 pointer, bool focused, bool overOtherTool)
        {
            bool showEraser = active && focused && cursorTexture != null && view.Contains(pointer)
                && !ContainsButton(view, pointer) && !overOtherTool;
            if (showEraser == cursorHidden)
                return;

            if (showEraser)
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

        public void Draw(Rect view, Vector2 pointer)
        {
            float unit = ToolUnit(view);
            Rect button = ButtonRect(view);
            if (atlas != null)
            {
                float top = active ? 443 : 0;
                Rect source = new Rect(960f / 1024f, 1 - (top + 105) / 1024f,
                    64f / 1024f, 105f / 1024f);
                ChartDrawing.DrawTextureWithTexCoords(button, atlas, source, true);
            }
            else
            {
                if (fallbackStyle == null)
                {
                    fallbackStyle = new ChartLabelStyle() { Alignment = TextAnchor.MiddleCenter };
                    fallbackStyle.TextColor = FallbackInk;
                }
                fallbackStyle.FontSize = Mathf.RoundToInt(22 * unit);
                ChartDrawing.Label(button, "Л", fallbackStyle);
            }

            if (cursorHidden)
                ChartDrawing.DrawTexture(new Rect(pointer.x - unit, pointer.y - unit, 32 * unit, 32 * unit),
                    cursorTexture, ScaleMode.StretchToFill, true);
        }

        private static Rect ButtonRect(Rect view)
        {
            float unit = ToolUnit(view);
            return new Rect(view.xMin + 8 * unit, view.yMax - 280 * unit,
                56 * unit, 100 * unit);
        }

        private static float ToolUnit(Rect view) => Mathf.Clamp(view.width / 1920f, 0.5f, 1.5f);
    }
}
