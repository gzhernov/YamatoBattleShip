using System;
using UnityEngine;

namespace BattleShip.Navigation
{
    internal sealed class NavigationChartGrid
    {
        private const int SecondsPerDegree = 3600;
        private const int HalfTurn = 180 * SecondsPerDegree;
        private const int FullTurn = 2 * HalfTurn;
        private const int LatitudeLimit = 90 * SecondsPerDegree;
        private static readonly int[] Steps =
        {
            1, 2, 3, 5, 10, 15, 20, 30, 60, 120, 180, 300, 600, 900, 1200, 1800,
            3600, 7200, 10800, 18000, 36000, 54000, 72000, 108000, 162000, 216000, 324000
        };

        private static readonly Color GridInk = new Color32(36, 51, 48, 72);
        private static readonly Color EquatorInk = new Color32(129, 53, 42, 139);
        private static readonly Color LabelInk = new Color32(22, 32, 31, 255);
        private static readonly Color FrameEdge = new Color32(38, 36, 31, 255);
        private static readonly Color LightDivision = new Color32(220, 203, 154, 255);
        private static readonly Color DarkDivision = new Color32(87, 75, 52, 255);

        private ChartLabelStyle labelStyle;

        public void Draw(Rect view, double longitude, double latitude, double pixelsPerDegree)
        {
            float unit = Mathf.Clamp(view.width / 1100f, 0.75f, 3f);
            float frameWidth = Mathf.Ceil(6 * unit);
            if (view.width <= 2 * frameWidth || view.height <= 2 * frameWidth)
                return;

            Rect field = Rect.MinMaxRect(view.xMin + frameWidth, view.yMin + frameWidth,
                view.xMax - frameWidth, view.yMax - frameWidth);
            float inset = Mathf.Max(1, Mathf.Round(unit));
            Rect band = Rect.MinMaxRect(view.xMin + inset, view.yMin + inset, view.xMax - inset, view.yMax - inset);
            float minimumSpacing = Mathf.Max(36 * unit, view.width / 18);
            double pixelsPerSecond = pixelsPerDegree / SecondsPerDegree;
            int step = SelectStep(pixelsPerSecond, minimumSpacing);
            float spacing = (float)(step * pixelsPerSecond);
            float labelHeight = Mathf.Ceil(16 * unit);
            float labelWidth = (step >= SecondsPerDegree ? 47 : step >= 60 ? 65 : 86) * unit;
            float lineWidth = Mathf.Max(1, 0.65f * unit);

            if (labelStyle == null)
            {
                labelStyle = new ChartLabelStyle() { Alignment = TextAnchor.MiddleCenter };
                labelStyle.TextColor = LabelInk;
            }
            labelStyle.FontSize = Mathf.RoundToInt(11 * unit);

            Fill(new Rect(view.xMin, view.yMin, view.width, frameWidth), FrameEdge);
            Fill(new Rect(view.xMin, field.yMax, view.width, frameWidth), FrameEdge);
            Fill(new Rect(view.xMin, field.yMin, frameWidth, field.height), FrameEdge);
            Fill(new Rect(field.xMax, field.yMin, frameWidth, field.height), FrameEdge);

            float scaleWidth = Mathf.Min(field.width * 0.34f, 330 * unit);
            float scaleHeight = labelHeight + Mathf.Ceil(8 * unit);
            Rect scaleArea = scaleWidth >= 150 * unit && field.height > labelHeight + scaleHeight + 8 * unit
                ? new Rect(field.xMin, field.yMin + labelHeight + 5 * unit, scaleWidth, scaleHeight)
                : default;
            DrawMeridians(view, field, band, longitude, pixelsPerSecond, step, spacing, lineWidth, labelWidth, labelHeight);
            DrawParallels(view, field, band, latitude, pixelsPerSecond, step, spacing, lineWidth, labelWidth, labelHeight, scaleArea);
            if (scaleArea.width > 0)
                DrawScale(scaleArea, pixelsPerDegree, unit, labelHeight);
        }

        private static int SelectStep(double pixelsPerSecond, float minimumSpacing)
        {
            foreach (int step in Steps)
            {
                if (step * pixelsPerSecond >= minimumSpacing)
                    return step;
            }
            return Steps[Steps.Length - 1];
        }

        private void DrawMeridians(Rect view, Rect field, Rect band, double longitude, double pixelsPerSecond,
            int step, float spacing, float lineWidth, float labelWidth, float labelHeight)
        {
            double center = longitude * SecondsPerDegree;
            double halfWidth = field.width / (2 * pixelsPerSecond);
            int first = (int)Math.Floor((center - halfWidth) / step);
            int last = (int)Math.Floor((center + halfWidth) / step);
            int labelEvery = Mathf.Max(1, Mathf.CeilToInt(labelWidth / spacing));
            for (int index = first; index <= last; index++)
            {
                int coordinate = index * step;
                float x = view.center.x + (float)((coordinate - center) * pixelsPerSecond);
                float left = Mathf.Max(field.xMin, x);
                float right = Mathf.Min(field.xMax, x + spacing);
                Color division = DivisionColor(index);
                Fill(Rect.MinMaxRect(left, band.yMin, right, field.yMin - 1), division);
                Fill(Rect.MinMaxRect(left, field.yMax + 1, right, band.yMax), division);

                if (x < field.xMin || x >= field.xMax)
                    continue;
                Fill(new Rect(Mathf.Floor(x), field.yMin, lineWidth, field.height), GridInk);
                if (index % labelEvery != 0 || x - labelWidth / 2 < field.xMin || x + labelWidth / 2 > field.xMax)
                    continue;

                string label = FormatCoordinate(coordinate, step, isLatitude: false);
                ChartDrawing.Label(new Rect(x - labelWidth / 2, field.yMin + 1, labelWidth, labelHeight), label, labelStyle);
                ChartDrawing.Label(new Rect(x - labelWidth / 2, field.yMax - labelHeight - 1, labelWidth, labelHeight), label, labelStyle);
            }
        }

        private void DrawParallels(Rect view, Rect field, Rect band, double latitude, double pixelsPerSecond,
            int step, float spacing, float lineWidth, float labelWidth, float labelHeight, Rect scaleArea)
        {
            double center = latitude * SecondsPerDegree;
            double halfHeight = field.height / (2 * pixelsPerSecond);
            double south = Math.Max(-LatitudeLimit, center - halfHeight);
            double north = Math.Min(LatitudeLimit, center + halfHeight);
            float topLimit = view.center.y - (float)((north - center) * pixelsPerSecond);
            float bottomLimit = view.center.y - (float)((south - center) * pixelsPerSecond);
            Fill(Rect.MinMaxRect(band.xMin, field.yMin, field.xMin - 1, field.yMax), DarkDivision);
            Fill(Rect.MinMaxRect(field.xMax + 1, field.yMin, band.xMax, field.yMax), DarkDivision);

            int first = (int)Math.Floor(south / step);
            int last = (int)Math.Floor(north / step);
            for (int index = first; index <= last; index++)
            {
                int coordinate = index * step;
                float y = view.center.y - (float)((coordinate - center) * pixelsPerSecond);
                float top = Mathf.Max(topLimit, y - spacing);
                float bottom = Mathf.Min(bottomLimit, y);
                Color division = DivisionColor(index);
                Fill(Rect.MinMaxRect(band.xMin, top, field.xMin - 1, bottom), division);
                Fill(Rect.MinMaxRect(field.xMax + 1, top, band.xMax, bottom), division);

                if (y < topLimit || y >= bottomLimit || Math.Abs(coordinate) > LatitudeLimit)
                    continue;
                Fill(new Rect(field.xMin, Mathf.Floor(y), field.width, lineWidth), coordinate == 0 ? EquatorInk : GridInk);
                if (y < field.yMin + labelHeight || y > field.yMax - labelHeight || labelWidth * 2 > field.width)
                    continue;

                string label = FormatCoordinate(coordinate, step, isLatitude: true);
                var leftLabel = new Rect(field.xMin, y - labelHeight / 2, labelWidth, labelHeight);
                if (!scaleArea.Overlaps(leftLabel))
                    ChartDrawing.Label(leftLabel, label, labelStyle);
                ChartDrawing.Label(new Rect(field.xMax - labelWidth, y - labelHeight / 2, labelWidth, labelHeight), label, labelStyle);
            }
        }

        private void DrawScale(Rect area, double pixelsPerDegree, float unit, float labelHeight)
        {
            const int divisions = 4;
            double metresPerPixel = ChartData.MetresPerDegree / pixelsPerDegree;
            double targetDivision = (area.width - 42 * unit) * metresPerPixel / divisions;
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(targetDivision)));
            double ratio = targetDivision / magnitude;
            double divisionMetres = magnitude * (ratio >= 5 ? 5 : ratio >= 2.5 ? 2.5 : ratio >= 2 ? 2 : 1);
            float divisionWidth = (float)(divisionMetres / metresPerPixel);
            float xStart = area.xMin + 13 * unit;
            float height = Mathf.Ceil(5 * unit);
            float stroke = Mathf.Max(1, Mathf.Round(unit * 0.7f));
            float tickHeight = height + Mathf.Ceil(3 * unit);
            bool useKilometres = divisionMetres * divisions >= 1000;
            float labelWidth = 74 * unit;

            Fill(new Rect(xStart, area.yMin, divisions * divisionWidth, height), FrameEdge);
            for (int index = 0; index <= divisions; index++)
            {
                float x = xStart + index * divisionWidth;
                if (index < divisions)
                {
                    Fill(new Rect(x, area.yMin + stroke, divisionWidth, height - 2 * stroke), DivisionColor(index));
                }
                Fill(new Rect(x - stroke / 2, area.yMin, stroke, tickHeight), FrameEdge);

                double distance = index * divisionMetres / (useKilometres ? 1000 : 1);
                string value = distance.ToString("0.##");
                if (index == divisions)
                    value += useKilometres ? " км" : " м";
                ChartDrawing.Label(new Rect(x - labelWidth / 2, area.yMin + tickHeight, labelWidth, labelHeight), value, labelStyle);
            }
        }

        private static Color DivisionColor(int index) => (index & 1) == 0 ? LightDivision : DarkDivision;

        private static string FormatCoordinate(int coordinate, int step, bool isLatitude)
        {
            if (!isLatitude)
                coordinate = ((coordinate + HalfTurn) % FullTurn + FullTurn) % FullTurn - HalfTurn;

            int magnitude = Math.Abs(coordinate);
            int degrees = magnitude / SecondsPerDegree;
            int minutes = magnitude / 60 % 60;
            int seconds = magnitude % 60;
            string hemisphere = string.Empty;
            if (coordinate != 0 && magnitude != HalfTurn)
                hemisphere = isLatitude ? (coordinate < 0 ? " S" : " N") : (coordinate < 0 ? " W" : " E");

            if (step >= SecondsPerDegree)
                return $"{degrees}°{hemisphere}";
            if (step >= 60)
                return $"{degrees}°{minutes:00}′{hemisphere}";
            return $"{degrees}°{minutes:00}′{seconds:00}″{hemisphere}";
        }

        private static void Fill(Rect rect, Color color)
        {
            if (rect.width <= 0 || rect.height <= 0)
                return;

            Color previous = ChartDrawing.Color;
            ChartDrawing.Color = color;
            ChartDrawing.DrawTexture(rect, Texture2D.whiteTexture);
            ChartDrawing.Color = previous;
        }
    }
}
